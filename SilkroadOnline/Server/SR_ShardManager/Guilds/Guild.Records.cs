using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Guilds;

// The operations of CGuild on the guild record (Guild.cpp).
public sealed partial class Guild
{
    /// <summary>The update group of the level.</summary>
    private const int GroupLevel = 2;
    /// <summary>The update group of the gathered SP.</summary>
    private const int GroupGatheredSP = 3;
    /// <summary>The update group of the alliance.</summary>
    private const int GroupAlliance = 4;
    /// <summary>The update group of the notice.</summary>
    private const int GroupNotice = 5;
    /// <summary>The update group of the booty.</summary>
    private const int GroupBooty = 6;
    /// <summary>The update group of the crest revisions.</summary>
    private const int GroupCrest = 7;
    /// <summary>The update group of the mercenary abilities.</summary>
    private const int GroupMercenary = 8;

    /// <summary>The longest notice title (bytes).</summary>
    public const int MaxNoticeTitle = 0x80;
    /// <summary>The longest notice text (bytes).</summary>
    public const int MaxNoticeBody = 0x800;

    /// <summary>
    /// g_anGuildLevelUpGP (dword_781A98): the GP a level-up from level n costs (index 1..4; index 0
    /// is the last entry of the member limit table before it, index 5 the zero after it).
    /// </summary>
    public static ReadOnlySpan<int> LevelUpGP => [50, 5400, 50400, 135000, 378000, 0];

    /// <summary>
    /// CGuild::DBDeleteGuild (0x436320): _GUILD_DELETEGUILD (-2000 not the master, -1000 no such
    /// guild), then the members are freed and their users lose the guild ID.
    /// </summary>
    public ushort DBDeleteGuild(uint dwCharID)
    {
        if (Record == null)
            return GuildResults.NoRecord;
        if (Record.ID == 0)
            return GuildResults.Failed;
        if (!Sql.ExecProcedure(GuildSql.DeleteGuild(Record.ID, dwCharID), out int nResult))
            return GuildResults.Failed;
        if (nResult <= 0)
        {
            if (nResult == -2000)
                return GuildResults.NotMaster;
            return nResult != -1000 ? GuildResults.Failed : GuildResults.GuildNotFound;
        }
        foreach (GuildMember value in Members.Values)
        {
            GuildMember? member = value;
            if (UserOf(member) is { } user)
                user.GuildID = 0;
            PooledObject.FreePtr(ref member);
        }
        Members.Clear();
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::LevelUp (0x436600): level + 1 for the GP of <see cref="LevelUpGP"/>, saved over
    /// every dirty group; restored on failure.
    /// </summary>
    public ushort LevelUp()
    {
        if (Record == null)
            return GuildResults.NoRecord;
        byte byLevel = Record.Lvl;
        if (byLevel >= 5)
            return GuildResults.MaxLevel;
        if (byLevel < 1)
            return GuildResults.Failed;
        int nCost = LevelUpGP[byLevel];
        if (Record.GatheredSP < nCost)
            return GuildResults.NotEnoughGP;
        int nPreviousSP = Record.GatheredSP;
        Record.Lvl = (byte)(byLevel + 1);
        Record.GatheredSP = Record.GatheredSP - nCost;
        if (Sql.ExecRecordUpdate(Record, -1) != 1)
        {
            Record.Lvl = byLevel;
            Record.GatheredSP = nPreviousSP;
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::UpdateNotice (0x436730): title 1..128 and text 1..2048 bytes (group 5); a failed
    /// update restores both and the dirty bit.
    /// </summary>
    public ushort UpdateNotice(string title, string notice)
    {
        if (Record == null)
            return GuildResults.NoRecord;
        int nTitle = Ansi.Encoding.GetByteCount(title);
        if (nTitle == 0 || nTitle > MaxNoticeTitle)
            return GuildResults.NoticeTitle;
        int nNotice = Ansi.Encoding.GetByteCount(notice);
        if (nNotice == 0 || nNotice > MaxNoticeBody)
            return GuildResults.NoticeBody;
        bool bWasDirty = Record.IsDirty(GroupNotice);
        string oldTitle = Record.MasterCommentTitle;
        string oldNotice = Record.MasterComment;
        Record.MasterCommentTitle = title;
        Record.MasterComment = notice;
        if (Sql.ExecRecordUpdate(Record, GroupNotice) != 1)
        {
            Record.MasterCommentTitle = oldTitle;
            Record.MasterComment = oldNotice;
            RestoreDirtyGroup(Record, GroupNotice, bWasDirty);
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>CGuild::SetAllianceID_DBUpdate (0x4368a0): the alliance of the record, saved (group 4) only with <paramref name="bSave"/> 1.</summary>
    public ushort SetAllianceID(Alliance? alliance, byte bSave)
    {
        if (Record == null || alliance?.Record == null)
            return GuildResults.Failed;
        int nPrevious = Record.Alliance;
        Record.Alliance = alliance.Record.ID;
        if (bSave == 1 && Sql.ExecRecordUpdate(Record, GroupAlliance) != 1)
        {
            Record.Alliance = nPrevious;
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::LeaveUnion (0x4369f0): the guild's slot of its alliance is cleared and saved; when
    /// the guild is the master or the last but one the alliance is disbanded
    /// (<paramref name="byResult"/> becomes 3), otherwise the guild record is saved without the
    /// alliance. A failing second step restores the slot.
    /// </summary>
    public ushort LeaveUnion(ref byte byResult)
    {
        if (Record == null)
            return GuildResults.NoRecord;
        uint dwAllianceID = (uint)Record.Alliance;
        if (Manager.FindAlliance(dwAllianceID) is not ShardAlliance { Record: { } allianceRecord } alliance)
            return GuildResults.NotInUnion;
        int nSlot = 0;
        while (nSlot < InstanceAlliedClan.AllyCount && allianceRecord.GetAlly(nSlot) != (int)GetID())
            ++nSlot;
        if (nSlot == InstanceAlliedClan.AllyCount)
            return GuildResults.NotInUnion;
        ushort wResult = alliance.RemoveGuildSlot(GetID());
        if (wResult != GuildResults.Ok)
            return wResult;

        Record.Alliance = 0;
        if (nSlot == 0 || alliance.CountGuilds() <= 1)
        {
            wResult = Manager.DisbandUnion(dwAllianceID);
            if (wResult == GuildResults.Ok)
            {
                byResult = 3;
                return GuildResults.Ok;     // DBRemove released the alliance record.
            }
        }
        else if (Sql.ExecRecordUpdate(Record, GroupAlliance) == 1)
        {
            return GuildResults.Ok;
        }
        else
        {
            wResult = GuildResults.Failed;
        }

        // Removing the slot was a separate write. Restore it if the second operation failed.
        Record.Alliance = (int)dwAllianceID;
        allianceRecord.SetAlly(nSlot, (int)GetID());
        if (Sql.ExecRecordUpdate(allianceRecord, ShardAlliance.GroupAllies) != 1)
            Log.Printf(LogFlags.FatalToFile, $"Failed to restore alliance {dwAllianceID} slot {nSlot} for guild {GetID()}");
        return wResult;
    }

    /// <summary>CGuild::ClearAllianceID (0x436b90): the alliance of the record 0 (no update).</summary>
    public ushort ClearAllianceID()
    {
        if (Record == null)
            return GuildResults.Failed;
        Record.Alliance = 0;
        return GuildResults.Ok;
    }

    /// <summary>GuildRecord::AddGold (0x437040): Booty += <paramref name="nGold"/> (record only).</summary>
    public void AddBooty(int nGold) => Record!.Booty = Record.Booty + nGold;

    /// <summary>CGuildManager::DBUpdateGuildWarRecord (0x437080, misnamed): Booty 0 and saved (group 6).</summary>
    public ushort DBClearBooty()
    {
        if (Table(ShardTableSlot.GuildWar) == null)
            return GuildResults.Failed;
        if (Record == null)
            return GuildResults.NoRecord;
        int nPrevious = Record.Booty;
        Record.Booty = 0;
        if (Sql.ExecRecordUpdate(Record, GroupBooty) != 1)
        {
            Record.Booty = nPrevious;
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::Rename (0x437210, a shard integration rename 0xB450): the name of the record (no
    /// update: the rename procedure changed the table) and 0x38F5 subtype 33.
    /// </summary>
    public ushort Rename(string name)
    {
        if (Record == null)
            return GuildResults.Failed;
        Record.Name = name;
        Record.ClearAllDirty();
        Manager.SendGuildRenamed(name, GetID());
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::SetCrestRev_DBUpdate (0x437680): the current crest revision (and the last one for a
    /// new crest), saved (group 7); restored on failure.
    /// </summary>
    public ushort SetCrestRev(int nCrestRev)
    {
        if (Record == null)
            return GuildResults.Failed;
        int nPrevious = Record.CurCrestRev;
        int nLast = Record.LastCrestRev;
        Record.CurCrestRev = nCrestRev;
        if (nCrestRev != 0)
            Record.LastCrestRev = nCrestRev;
        if (Sql.ExecRecordUpdate(Record, GroupCrest) != 1)
        {
            Record.CurCrestRev = nPrevious;
            Record.LastCrestRev = nLast;
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::OffsetGP (0x437800): the gathered SP moved by <paramref name="nOffset"/> (above
    /// int.MaxValue fails, below 0 is logged and fails), saved (group 3) with <paramref name="bSave"/>.
    /// </summary>
    public ushort OffsetGP(int nOffset, bool bSave)
    {
        if (Record == null)
            return GuildResults.NoRecord;
        int nPrevious = Record.GatheredSP;
        long nNext = (long)nPrevious + nOffset;
        if (nNext > int.MaxValue)
            return GuildResults.Failed;
        if (nNext < 0)
        {
            Log.Printf(LogFlags.FatalToFile,
                $"Offset GuildGP tryng to go minus!! GUILDID[{Record.ID}] CurGP[{Record.GatheredSP}] Offset[{nOffset}]");
            return GuildResults.Failed;
        }
        Record.GatheredSP = (int)nNext;
        if (bSave && Sql.ExecRecordUpdate(Record, GroupGatheredSP) != 1)
        {
            Record.GatheredSP = nPrevious;
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::SetMercenaryAttr (0x437950): the ability (0 resets them all) for its GP; the gold
    /// cost goes to <paramref name="dwGold"/>. Saved in groups 3 and 8 (a failure is not restored,
    /// as in the original).
    /// </summary>
    public ushort SetMercenaryAttr(byte byAbility, out uint dwGold, out uint dwGP)
    {
        dwGold = 0;
        dwGP = 0;
        if (Record == null)
            return GuildResults.Failed;
        GetMercenaryAbilityCost(byAbility, out dwGP, out dwGold);
        if ((uint)Record.GatheredSP < dwGP)
            return GuildResults.NotEnoughGP;
        byte byAttr;
        if (byAbility != 0)
        {
            if ((byAbility & Record.MercenaryAttr) != 0)
                return GuildResults.AbilitySet;
            byAttr = (byte)(byAbility | Record.MercenaryAttr);
        }
        else
        {
            byAttr = 0;
        }
        Record.MercenaryAttr = byAttr;
        Record.GatheredSP = (int)(Record.GatheredSP - dwGP);
        if (Sql.ExecRecordUpdate(Record, GroupGatheredSP) != 1 || Sql.ExecRecordUpdate(Record, GroupMercenary) != 1)
            return GuildResults.Failed;
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::GetMercenaryAbilityCost (0x440940): ability 0 (reset) 10000 GP, the single
    /// abilities 1, 2, 4, 8, 16 50000 GP, both for 500000 gold; anything else 100000000 of both.
    /// </summary>
    public static void GetMercenaryAbilityCost(byte byAbility, out uint dwGP, out uint dwGold)
    {
        switch (byAbility)
        {
            case 0:
                dwGold = 500000;
                dwGP = 10000;
                break;
            case 1:
            case 2:
            case 4:
            case 8:
            case 16:
                dwGold = 500000;
                dwGP = 50000;
                break;
            default:
                dwGold = 100000000;
                dwGP = 100000000;
                break;
        }
    }
}
