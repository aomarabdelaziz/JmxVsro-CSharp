using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>The guild and the training camp (targets 8 and 12).</summary>
public sealed partial class CharDataSelectorQuery
{
    /// <summary>The clause of an allied guild: "WHERE ID = id".</summary>
    public static string BuildGuildByIDClause(int nGuildID) => $"WHERE ID = {nGuildID}";

    /// <summary>
    /// AQ_CharDataSelector_WriteGuildInfo (0x46b130) reading the allied guilds from _GUILD
    /// (connection 4, NOLOCK; the result of the select is not checked).
    /// </summary>
    public static void WriteGuildInfo(DBLoaders.GuildData data, MassiveMsg msg, DBTable guildTable) =>
        WriteGuildInfo(data, msg,
            (nAllyID, allies) => guildTable.SelectWhere(BuildGuildByIDClause(nAllyID), DBLoaders.Connection, allies, 1),
            guildTable.FreeRecords);

    /// <summary>
    /// AQ_CharDataSelector_WriteGuildInfo (0x46b130): the guild {ID, name, BYTE Lvl, GatheredSP,
    /// foundation text, comment title, comment, fortress ID (0 none), CurCrestRev, LastCrestRev,
    /// BYTE MercenaryAttr}; DWORD members and per member {name, BYTE CharLevel, GP_Donation, join
    /// text, BYTE MemberClass, Permission, nickname}; with an alliance DWORD allies and per other
    /// guild of the alliance {name, BYTE Lvl, foundation text, GatheredSP}, read one by one with
    /// <paramref name="selectAlly"/> (nothing at all without an alliance).
    /// </summary>
    public static void WriteGuildInfo(DBLoaders.GuildData data, MassiveMsg msg, Action<int, List<InstanceGuild>> selectAlly,
                                      Action<List<InstanceGuild>> freeAllies)
    {
        int nGuildID = 0;
        if (data.Guilds.Count != 0)
        {
            InstanceGuild guild = data.Guilds[0];
            nGuildID = guild.ID;
            msg.WriteInt32(nGuildID);
            AdminQueryText.WriteText(msg, guild.Name);
            msg.WriteByte(guild.Lvl);
            msg.WriteInt32(guild.GatheredSP);
            AdminQueryText.WriteText(msg, FormatTimestamp(guild.FoundationDate));
            AdminQueryText.WriteText(msg, guild.MasterCommentTitle);
            AdminQueryText.WriteText(msg, guild.MasterComment);
            // The siege fortress of the guild, 0 for none.
            msg.WriteInt32(data.Fortresses.Count != 0 ? data.Fortresses[0].FortressID : 0);
            msg.WriteInt32(guild.CurCrestRev);
            msg.WriteInt32(guild.LastCrestRev);
            msg.WriteByte(guild.MercenaryAttr);
        }

        msg.WriteUInt32((uint)data.Members.Count);
        foreach (InstanceGuildMember member in data.Members)
        {
            AdminQueryText.WriteText(msg, member.CharName);
            msg.WriteByte(member.CharLevel);
            msg.WriteInt32(member.GP_Donation);
            AdminQueryText.WriteText(msg, FormatTimestamp(member.JoinDate));
            msg.WriteByte(member.MemberClass);
            msg.WriteInt32(member.Permission);
            msg.WriteString(member.Nickname);
        }

        if (data.Alliances.Count == 0)
            return;
        // The other guilds of the alliance, read one by one from _Guild.
        InstanceAlliedClan alliance = data.Alliances[0];
        uint dwAllies = 0;
        for (int i = 0; i < InstanceAlliedClan.AllyCount; ++i)
        {
            int nAlly = alliance.GetAlly(i);
            if (nAlly != 0 && nAlly != nGuildID)
                ++dwAllies;
        }
        msg.WriteUInt32(dwAllies);
        List<InstanceGuild> allies = [];
        for (int i = 0; i < InstanceAlliedClan.AllyCount; ++i)
        {
            int nAlly = alliance.GetAlly(i);
            if (nAlly == 0 || nAlly == nGuildID)
                continue;
            selectAlly(nAlly, allies);
            foreach (InstanceGuild ally in allies)
            {
                AdminQueryText.WriteText(msg, ally.Name);
                msg.WriteByte(ally.Lvl);
                AdminQueryText.WriteText(msg, FormatTimestamp(ally.FoundationDate));
                msg.WriteInt32(ally.GatheredSP);
            }
            freeAllies(allies);
        }
    }

    /// <summary>
    /// QueryGuild (0x46b830, target 8): <see cref="DBLoaders.LoadGuildData"/> of the name as {1,
    /// target, <see cref="WriteGuildInfo(DBLoaders.GuildData, MassiveMsg, DBTable)"/>}. The records
    /// go back to their tables (the original keeps them).
    /// </summary>
    private bool QueryGuild()
    {
        DBLoaders.GuildData data = new();
        Result = DBLoaders.LoadGuildData(Services.Db, Name, data);
        DBTable? guildTable = Table(ShardTableSlot.Guild);
        if (Result == AdminQueryResults.Ok && guildTable == null)
            Result = AdminQueryResults.Failed;
        if (Result != AdminQueryResults.Ok || guildTable == null)
        {
            data.Free(Services.Db);
            return false;
        }
        WriteOkHead();
        WriteGuildInfo(data, Response!, guildTable);
        data.Free(Services.Db);
        return true;
    }

    /// <summary>
    /// AQ_CharDataSelector_WriteTrainingCampInfo (0x46a7f0): the camp {ID, creation text, BYTE
    /// Rank, GraduateCount, EvaluationPoint, evaluation text, comment title, comment}; DWORD
    /// members and per member {name, join text, BYTE MemberClass, BYTE joined, current and max
    /// level, HonorPoint}; DWORD buffs and per buff {recipient name, donor name, start text,
    /// RemainBuffPoint, BYTE BuffType} (an ID 0 or a member who left gives an empty name, the row
    /// is still written). Nothing without a camp.
    /// </summary>
    public static void WriteTrainingCampInfo(DBLoaders.TrainingCampData data, MassiveMsg msg)
    {
        if (data.Camps.Count == 0)
            return;
        InstanceTrainingCamp camp = data.Camps[0];
        msg.WriteInt32(camp.ID);
        AdminQueryText.WriteText(msg, FormatTimestamp(camp.CreationDate));
        msg.WriteByte(camp.Rank);
        msg.WriteInt32(camp.GraduateCount);
        msg.WriteInt32(camp.EvaluationPoint);
        AdminQueryText.WriteText(msg, FormatTimestamp(camp.LatestEvaluationDate));
        AdminQueryText.WriteText(msg, camp.CommentTitle);
        AdminQueryText.WriteText(msg, camp.Comment);

        // The member names by character ID, for the buffs (the first of an ID wins).
        msg.WriteUInt32((uint)data.Members.Count);
        Dictionary<uint, string> names = [];
        foreach (InstanceTrainingCampMember member in data.Members)
        {
            AdminQueryText.WriteText(msg, member.CharName);
            AdminQueryText.WriteText(msg, FormatTimestamp(member.JoinDate));
            msg.WriteByte(member.MemberClass);
            msg.WriteByte(member.CharJoinedLevel);
            msg.WriteByte(member.CharCurLevel);
            msg.WriteByte(member.CharMaxLevel);
            msg.WriteInt32(member.HonorPoint);
            names.TryAdd((uint)member.CharID, member.CharName);
        }

        msg.WriteUInt32((uint)data.Buffs.Count);
        foreach (InstanceTrainingCampBuffStatus buff in data.Buffs)
        {
            // Membership may change before the buff expires. Keep both name fields
            // and the advertised row count even when either member is gone.
            string recipient = buff.RecipientCharID != 0 && names.TryGetValue((uint)buff.RecipientCharID, out string? r) ? r : string.Empty;
            string donor = buff.DonorCharID != 0 && names.TryGetValue((uint)buff.DonorCharID, out string? d) ? d : string.Empty;
            AdminQueryText.WriteText(msg, recipient);
            AdminQueryText.WriteText(msg, donor);
            AdminQueryText.WriteText(msg, FormatTimestamp(buff.StartingTime));
            msg.WriteInt32(buff.RemainBuffPoint);
            msg.WriteByte(buff.BuffType);
        }
    }

    /// <summary>
    /// QueryTrainingCamp (0x46ba20, target 12): <see cref="DBLoaders.LoadCharTrainingCamp"/> of
    /// the name as {1, target, <see cref="WriteTrainingCampInfo"/>}. The records go back to their
    /// tables (the original keeps them).
    /// </summary>
    private bool QueryTrainingCamp()
    {
        DBLoaders.TrainingCampData data = new();
        Result = DBLoaders.LoadCharTrainingCamp(Services.Db, Name, data);
        if (Result != AdminQueryResults.Ok)
        {
            data.Free(Services.Db);
            return false;
        }
        WriteOkHead();
        WriteTrainingCampInfo(data, Response!);
        data.Free(Services.Db);
        return true;
    }
}
