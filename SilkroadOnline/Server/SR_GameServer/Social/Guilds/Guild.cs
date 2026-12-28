using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Votes;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// The game server's guild (CGuild, Guild.cpp; a CGuildCommon): the copy of a guild of the shard
/// manager, its online members (the player in <see cref="GuildMember.User"/>) and the notices to
/// them. The shard DB part of the shared class (Initialize, Clear, PopGPHistory) comes from
/// the game server's GuildCommon.obj (Guild.cpp chunk 86).
/// </summary>
/// <param name="store">The shard DB statements of the guild tables.</param>
/// <param name="votes">The vote manager the candidate votes go back to (CGuildCommon::Clear).</param>
public sealed partial class Guild(IGuildStore store, VoteManager? votes) : GuildCommon
{
    /// <summary>g_anGuildChestSize (0xC6B5F0): the guild chest size by guild level.</summary>
    public static ReadOnlySpan<int> ChestSizes => [0, 0, 30, 60, 90, 120];
    /// <summary>GUILD_LEVEL_UP_GOLD (0xADE910) by the current level; index 0 is never read.</summary>
    public static ReadOnlySpan<long> LevelUpGold => [0, 3000000, 9000000, 15000000, 21000000];
    /// <summary>GUILD_LEVEL_UP_GP (0xADE8EC) by the current level; index 0 is never read.</summary>
    public static ReadOnlySpan<int> LevelUpGP => [0, 5400, 50400, 135000, 378000];
    /// <summary>GUILD_MERCENARY_COUNT (0xADE900) by guild level.</summary>
    public static ReadOnlySpan<byte> MercenaryCount => [0, 0, 0, 1, 3, 6];
    /// <summary>GUILD_MERCENARY_COUNT_ALLIANCE_MASTER (0xADE93C) by guild level.</summary>
    public static ReadOnlySpan<byte> MercenaryCountAllianceMaster => [0, 0, 0, 1, 5, 10];

    /// <summary>
    /// The alliance lookup of the guild manager (GetSingleton_CGuildManager()->FindAlliance, for
    /// the readers without the game: CGObjPC::WriteStateToStream).
    /// </summary>
    public Func<uint, GuildAlliance?>? AllianceLookup { get; init; }

    /// <summary>CGuild::GetByte44: the low byte of the hostile guild count (+0x44).</summary>
    public byte HostileCount => (byte)Hostile.Count;

    /// <summary>CGuild::GetLevelChecked: the level, 0 without a record.</summary>
    public byte LevelChecked => Record?.Lvl ?? 0;

    /// <summary>CGuild::GetAllianceIDChecked: the alliance, 0 without a record.</summary>
    public uint AllianceIDChecked => Record != null ? unchecked((uint)Record.Alliance) : 0;

    /// <summary>The name of the guild (CGuildCommon::GetName), empty without a record.</summary>
    public string Name => Record?.Name ?? string.Empty;

    /// <summary>The player of an online member (+0x10; CUser* in the shared class).</summary>
    public static PlayerCharacter? MemberPC(GuildMember? member) => member?.User as PlayerCharacter;

    // -- the shard DB part (GuildCommon.obj of the game server) ----------------------------------

    /// <summary>
    /// CGuildCommon::vf01 (0x5D05E0): binds the record (a bound guild or ID 0 asserts), loads the
    /// members (state 1; class 0 becomes the master record, a second one asserts), deletes the
    /// GP history older than 30 days ("Failed to delete gp history ..." for the results -3 / -1,
    /// the guild still loads) and loads the rest of it (newest first).
    /// </summary>
    public override bool Initialize(InstanceGuild record)
    {
        if (Record != null || record.ID == 0)
        {
            Diagnostics.AssertFail("CGuildCommon::Initialize: bound or ID 0");
            return false;
        }
        Record = record;
        List<InstanceGuildMember> members = [];
        if (!store.LoadMembers((uint)record.ID, members))
        {
            FreeRecords(members);
            return false;
        }
        foreach (InstanceGuildMember member in members)
        {
            AddMember(1, member, null);
            if (member.MemberClass == 0)
            {
                if (MasterRecord != null)
                    Diagnostics.AssertFail("CGuildCommon::Initialize: second master");
                MasterRecord = member;
            }
        }
        int nExec = store.DeleteGPHistory((uint)record.ID, out long llValue);
        if ((nExec & ~1) != 0)
        {
            Diagnostics.AssertFail("CGuildCommon::Initialize: _DeleteGPHistory " + nExec);
            return false;
        }
        int nResult = unchecked((int)llValue);
        if (nResult == -3)
            Diagnostics.Log(LogFlags.FatalToFile, $"Failed to delete gp history. Unknown DB Error[{nExec}]. GuildID[{record.ID}]");
        if (nResult == -1)
            Diagnostics.Log(LogFlags.FatalToFile, $"Failed to delete gp history. Not found guild[{record.ID}]");
        List<InstanceGPHistory> history = [];
        if (!store.LoadGPHistory((uint)record.ID, history))
        {
            FreeRecords(history);
            Diagnostics.AssertFail("CGuildCommon::Initialize: GP history select");
            return false;
        }
        foreach (InstanceGPHistory entry in history)
            AddGPHistory(entry, 0);
        return true;
    }

    /// <summary>
    /// CGuildCommon::vf02 (0x5D0340): the members are freed, the candidate votes go back to the
    /// vote manager, the hostile entries and the GP history go, the record is freed.
    /// </summary>
    public override void Clear()
    {
        foreach (GuildMember member in Members.Values)
        {
            GuildMember? freed = member;
            PooledObject.FreePtr(ref freed);
        }
        Members.Clear();
        foreach (IGuildVote vote in Candidates)
        {
            if (vote is Vote candidate)
                votes?.RemoveVote(candidate);
        }
        Candidates.Clear();
        Hostile.Clear();
        foreach (InstanceGPHistory entry in GPHistory)
            entry.Owner?.FreeRecord(entry);
        GPHistory.Clear();
        if (Record != null)
        {
            Record.Owner?.FreeRecord(Record);
            Record = null;
        }
    }

    /// <summary>
    /// CGuildCommon::PopGPHistory (0x5D1490): the <paramref name="bCount"/> oldest entries go; 0,
    /// an empty list or more than its size (low byte) asserts.
    /// </summary>
    public override void PopGPHistory(byte bCount)
    {
        if (bCount == 0)
        {
            Diagnostics.AssertFail("CGuildCommon::PopGPHistory: count 0");
            return;
        }
        int nSize = GPHistory.Count;
        if (nSize == 0 || bCount > (byte)nSize)
        {
            Diagnostics.AssertFail("CGuildCommon::PopGPHistory: count " + bCount);
            return;
        }
        for (int i = 0; i < bCount; ++i)
        {
            InstanceGPHistory last = GPHistory.Last!.Value;
            last.Owner?.FreeRecord(last);
            GPHistory.RemoveLast();
        }
    }

    private static void FreeRecords<T>(List<T> list) where T : BSLib.DB.DBRecord
    {
        foreach (T record in list)
            record.Owner?.FreeRecord(record);
        list.Clear();
    }

    /// <summary>
    /// CGuild::vf05 (0x5C37A0): the base's guild data, the candidate count (BYTE) and each master
    /// vote candidate (CVote::Serialize).
    /// </summary>
    public override void Serialize(ByteStream stream, byte bFlag)
    {
        base.Serialize(stream, bFlag);
        byte byCount = (byte)Candidates.Count;
        stream.WriteByte(byCount);
        for (int i = 0; i < byCount; ++i)
            (Candidates[i] as Vote)?.Serialize(stream);
    }

    /// <summary>CGuild::vf04 (0x5C3820): the same into a message (CVote::WriteInfo).</summary>
    public override void WriteToMsg(Msg msg, byte bFlag)
    {
        base.WriteToMsg(msg, bFlag);
        byte byCount = (byte)Candidates.Count;
        msg.WriteByte(byCount);
        for (int i = 0; i < byCount; ++i)
            (Candidates[i] as Vote)?.WriteInfo(msg);
    }

    /// <summary>
    /// CGuildCommon::WriteGPHistoryList (sub_5D1560): the entry count (BYTE) and each entry
    /// (<see cref="GuildRecords.WriteGPHistoryShort"/>), newest first.
    /// </summary>
    public void WriteGPHistoryList(Msg msg)
    {
        msg.WriteByte((byte)GPHistory.Count);
        foreach (InstanceGPHistory entry in GPHistory)
            GuildRecords.WriteGPHistoryShort(entry, msg);
    }

    // -- the rules --------------------------------------------------------------------------------

    /// <summary>
    /// CGuild::HasPermission (sub_5D0F80): the member of the CharID has every bit of
    /// <paramref name="dwPermission"/>; false for no such member (a member without record asserts).
    /// </summary>
    public static bool HasPermission(uint dwCharID, GuildCommon guild, uint dwPermission)
    {
        GuildMember? member = guild.FindMember(dwCharID);
        if (member == null)
            return false;
        if (member.Record is not { } record)
        {
            Diagnostics.AssertFail("CGuild::HasPermission: no record");
            return false;
        }
        return (dwPermission & unchecked((uint)record.Permission)) == dwPermission;
    }

    /// <summary>
    /// CGuild::FindMemberByName: the member whose name equals <paramref name="name"/> ignoring case
    /// (CompareStringA, NORM_IGNORECASE); null for a name shorter than 2.
    /// </summary>
    public GuildMember? FindMemberByName(string? name)
    {
        if (name == null || name.Length < 2)
            return null;
        foreach (GuildMember member in Members.Values)
        {
            if (string.Equals(member.Record!.CharName, name, StringComparison.CurrentCultureIgnoreCase))
                return member;
        }
        return null;
    }

    /// <summary>
    /// CGuild::GetMercenaryAttrCost: attribute 0 costs 500000 gold and 10000 GP; 1, 2, 4, 8, 0x10
    /// 500000 gold and 50000 GP; another 100000000 of both.
    /// </summary>
    public static void GetMercenaryAttrCost(byte byAttr, out uint dwGP, out uint dwGold)
    {
        switch (byAttr)
        {
            case 0:
                dwGold = 500000;
                dwGP = 10000;
                break;
            case 1:
            case 2:
            case 4:
            case 8:
            case 0x10:
                dwGold = 500000;
                dwGP = 50000;
                break;
            default:
                dwGold = 100000000;
                dwGP = 100000000;
                break;
        }
    }

    /// <summary>
    /// CGuild::CheckLevelUpCost (sub_5C6240): levels 1 .. 4 need the gold (0x4C31) of the player
    /// and the gathered GP (0x4C32) of <see cref="LevelUpGold"/> / <see cref="LevelUpGP"/>;
    /// another level asserts. 1 when it is paid.
    /// </summary>
    public static ushort CheckLevelUpCost(PlayerCharacter? pc, Guild guild, byte byLevel)
    {
        if (pc == null)
        {
            Diagnostics.AssertFail("CGuild::CheckLevelUpCost: no player");
            return GuildError.Failed;
        }
        long nGold = pc.Record.RemainGold;
        int nGP = guild.Record!.GatheredSP;
        switch (byLevel)
        {
            case 1:
            case 2:
            case 3:
            case 4:
                if (nGold < LevelUpGold[byLevel])
                    return GuildError.NotEnoughGold;
                if (nGP < LevelUpGP[byLevel])
                    return GuildError.NotEnoughGP;
                break;
            default:
                Diagnostics.AssertFail("CGuild::CheckLevelUpCost: level " + byLevel);
                break;
        }
        return 1;
    }

    /// <summary>CGuild::GetChestSize (sub_5C4BA0): <see cref="ChestSizes"/> of the level.</summary>
    public int ChestSize => ChestSizes[Math.Min((int)LevelChecked, 5)];

    /// <summary>
    /// CGuild::GetMercenaryCount (sub_5C56C0): the mercenaries of the guild level; the master guild
    /// of an alliance gets more. Deviation: a level above 5 (none exists) counts as 5, where the
    /// original reads the neighbouring data.
    /// </summary>
    public byte GetMercenaryCount(Game game)
    {
        int nLevel = Math.Min((int)Record!.Lvl, 5);
        uint dwAllianceID = AllianceIDChecked;
        if (dwAllianceID != 0 && game.Guilds.FindAlliance(dwAllianceID) is { } alliance && alliance.GetMasterGuildID() == GetID())
            return MercenaryCountAllianceMaster[nLevel];
        return MercenaryCount[nLevel];
    }

    /// <summary>
    /// CGuild::HasTwoMercenaryAttrs (sub_5D0FF0): two of the five attribute bits (0 .. 4) are set;
    /// more than two asserts.
    /// </summary>
    public bool HasTwoMercenaryAttrs()
    {
        byte byAttr = Record!.MercenaryAttr;
        int nCount = 0;
        for (int nBit = 0; nBit < 5; ++nBit)
        {
            if ((byAttr & (1 << nBit)) != 0)
                ++nCount;
        }
        if (nCount > 2)
            Diagnostics.AssertFail("CGuild::HasTwoMercenaryAttrs: " + nCount);
        return nCount >= 2;
    }

    /// <summary>CGuild::HasMemberWithSiegeAuthority (sub_5D1350 / sub_5D13C0).</summary>
    public bool HasMemberWithSiegeAuthority(byte byAuthority)
    {
        foreach (GuildMember member in Members.Values)
        {
            if (member.GetSiegeAuthority() == byAuthority)
                return true;
        }
        return false;
    }

    /// <summary>
    /// CGuild::IsCandidateOfMasterVote (sub_5D1120): the CharID is a candidate of the first
    /// candidate vote of kind 0.
    /// </summary>
    public bool IsCandidateOfMasterVote(uint dwCharID)
    {
        foreach (IGuildVote vote in Candidates)
        {
            if (vote.Kind == 0)
                return vote is Vote candidate && candidate.IsCandidate(dwCharID);
        }
        return false;
    }

    /// <summary>
    /// CGuild::IsInSiege (sub_5C5760): while a siege runs, the guild holds a fortress or has a
    /// request at one (<see cref="World.Siege.SiegeFortressManager.IsInSiege"/>).
    /// </summary>
    public static bool IsInSiege(Game game, GuildCommon guild) => game.Siege.IsInSiege(guild.GetID());

    /// <summary>CGuild::HasFortress (sub_5C5730): the guild holds a fortress (<see cref="World.Siege.SiegeFortressManager.HasFortress"/>).</summary>
    public static bool HasFortress(Game game, GuildCommon guild) => game.Siege.HasFortress(guild.GetID());
}
