using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>The character information, quests, skills and collection book (targets 1, 5, 6, 21).</summary>
public sealed partial class CharDataSelectorQuery
{
    /// <summary>The _CHAR clause of the information: "WHERE CharName16 = 'name'" (the name passed the injection check).</summary>
    public static string BuildCharByNameClause(string name) => $"WHERE CharName16 = '{name}'";

    /// <summary>The clause of the rows of a character: "WHERE CharID = id".</summary>
    public static string BuildCharIDClause(int nCharID) => $"WHERE CharID = {nCharID}";

    /// <summary>The clause of the collection book: the character, " AND ThemeID = theme" for a theme other than 0.</summary>
    public static string BuildCollectionBookClause(int nCharID, uint dwThemeID) =>
        dwThemeID != 0 ? BuildCharIDClause(nCharID) + $" AND ThemeID = {dwThemeID}" : BuildCharIDClause(nCharID);

    /// <summary>
    /// AQ_CharDataSelector_WriteCharInfo (0x468c10): the _CHAR columns of the information page:
    /// {BYTE Deleted, object code name, nickname, BYTE CurLevel, BYTE MaxLevel, QWORD ExpOffset,
    /// SExpOffset, WORD Strength, WORD Intellect, QWORD RemainGold, RemainSkillPoint, WORD
    /// RemainStatPoint, BYTE RemainHwanCount, HP, MP, region name, WORD LatestRegion, PosX, PosY,
    /// PosZ, BYTE DailyPK, WORD TotalPK, PKPenaltyPoint, last logout text}.
    /// </summary>
    public static void WriteCharInfo(MassiveMsg msg, InstancePC pc, ReferenceData refData)
    {
        string obj = refData.GetObjectCodeName(pc.RefObjID);
        string region = refData.GetRegionName((ushort)pc.LatestRegion);
        string logout = FormatTimestamp(pc.LastLogout);

        msg.WriteByte(pc.Deleted);
        AdminQueryText.WriteText(msg, obj);
        AdminQueryText.WriteText(msg, pc.NickName16);
        msg.WriteByte(pc.CurLevel);
        msg.WriteByte(pc.MaxLevel);
        WriteInt64(msg, pc.ExpOffset);
        msg.WriteInt32(pc.SExpOffset);
        msg.WriteUInt16((ushort)pc.Strength);
        msg.WriteUInt16((ushort)pc.Intellect);
        WriteInt64(msg, pc.RemainGold);
        msg.WriteInt32(pc.RemainSkillPoint);
        msg.WriteUInt16((ushort)pc.RemainStatPoint);
        msg.WriteByte(pc.RemainHwanCount);
        msg.WriteInt32(pc.HP);
        msg.WriteInt32(pc.MP);
        AdminQueryText.WriteText(msg, region);
        msg.WriteUInt16((ushort)pc.LatestRegion);
        WriteSingle(msg, pc.PosX);
        WriteSingle(msg, pc.PosY);
        WriteSingle(msg, pc.PosZ);
        msg.WriteByte(pc.DailyPK);
        msg.WriteUInt16((ushort)pc.TotalPK);
        msg.WriteInt32(pc.PKPenaltyPoint);
        AdminQueryText.WriteText(msg, logout);
    }

    /// <summary>The trijob part of the information: {BYTE JobType, BYTE Level, Exp, Contribution, Reward}.</summary>
    public static void WriteTrijob(MassiveMsg msg, InstanceCharTrijob trijob)
    {
        msg.WriteByte(trijob.JobType);
        msg.WriteByte(trijob.Level);
        msg.WriteInt32(trijob.Exp);
        msg.WriteInt32(trijob.Contribution);
        msg.WriteInt32(trijob.Reward);
    }

    /// <summary>
    /// QueryCharInfo (0x469c50, target 1): the _CHAR row of the name (connection 4, NOLOCK) as
    /// {1, target, <see cref="WriteCharInfo"/>, "", guild name}, then its _CharTrijob row
    /// (connection 1) as <see cref="WriteTrijob"/>; no row gives result 7. The records go back to
    /// their tables on every return (the original frees them only when a select fails).
    /// </summary>
    private bool QueryCharInfo()
    {
        DBTable? charTable = Table(ShardTableSlot.PC);
        if (charTable == null)
            return false;
        List<InstancePC> chars = [];
        if (charTable.SelectWhere(BuildCharByNameClause(Name), DBLoaders.Connection, chars, 1) == 0 || chars.Count == 0)
        {
            Result = AdminQueryResults.NoRow;
            charTable.FreeRecords(chars);
            return false;
        }
        if (chars.Count != 1)
            Diagnostics.AssertFail("AQ_CharDataSelector::QueryCharInfo: more than one character");

        InstancePC pc = chars[0];
        WriteOkHead();
        WriteCharInfo(Response!, pc, Services.RefData);

        // An empty text, then the guild name.
        Response!.WriteString(string.Empty);
        string guildName = string.Empty;
        if (pc.GuildID != 0)
            Services.Guilds.FindGuild((uint)pc.GuildID)?.GetName(ref guildName);
        Response.WriteString(guildName);

        DBTable? trijobTable = Table(ShardTableSlot.CharTrijob);
        if (trijobTable == null)
        {
            charTable.FreeRecords(chars);
            return false;
        }
        List<InstanceCharTrijob> trijobs = [];
        if (trijobTable.SelectWhere(BuildCharIDClause(pc.CharID), 1, trijobs, 0) == 0 || trijobs.Count == 0)
        {
            Result = AdminQueryResults.NoRow;
            trijobTable.FreeRecords(trijobs);
            charTable.FreeRecords(chars);
            return false;
        }
        if (trijobs.Count != 1)
            Diagnostics.AssertFail("AQ_CharDataSelector::QueryCharInfo: more than one trijob row");
        WriteTrijob(Response, trijobs[0]);
        trijobTable.FreeRecords(trijobs);
        charTable.FreeRecords(chars);
        return true;
    }

    /// <summary>
    /// QueryQuests (0x46be50, target 5): the _CHARQUEST rows of the character (connection 4,
    /// NOLOCK) as {1, target, WORD count, rows (<see cref="WriteQuestRow"/>)}; no character gives
    /// result 6, no row result 7.
    /// </summary>
    private bool QueryQuests()
    {
        DBTable? table = Table(ShardTableSlot.Quest);
        if (table == null)
            return false;
        int nCharID = DBLoaders.GetCharIDByName(Services.Db, Name);
        if (nCharID == 0)
        {
            Result = AdminQueryResults.NoChar;
            return false;
        }
        List<InstanceQuest> quests = [];
        if (table.SelectWhere(BuildCharIDClause(nCharID), DBLoaders.Connection, quests, 1) == 0 || quests.Count == 0)
        {
            Result = AdminQueryResults.NoRow;
            table.FreeRecords(quests);
            return false;
        }
        WriteOkHead();
        Response!.WriteUInt16((ushort)quests.Count);
        foreach (InstanceQuest quest in quests)
            WriteQuestRow(Response, quest);
        table.FreeRecords(quests);
        return true;
    }

    /// <summary>A quest row: {QuestID, BYTE Status, WORD AchievementCount, start text, end text}.</summary>
    public static void WriteQuestRow(MassiveMsg msg, InstanceQuest quest)
    {
        msg.WriteInt32(quest.QuestID);
        msg.WriteByte(quest.Status);
        msg.WriteUInt16((ushort)quest.AchievementCount);
        msg.WriteString(FormatTimestamp(quest.StartTime));
        msg.WriteString(FormatTimestamp(quest.EndTime));
    }

    /// <summary>
    /// AQ_CharDataSelector_WriteSkills (0x46a430): per skill {SkillID, BYTE Basic_Level of the
    /// reference skill}, per mastery {ID of the reference mastery, BYTE level}; an unknown
    /// reference writes 0 (the original reads through NULL).
    /// </summary>
    public static void WriteSkills(MassiveMsg msg, IReadOnlyList<InstanceSkill> skills, IReadOnlyList<InstanceSkillMastery> masteries,
                                   ReferenceData refData)
    {
        foreach (InstanceSkill skill in skills)
        {
            byte byLevel = refData.FindSkill((uint)skill.SkillID)?.BasicLevel ?? 0;
            msg.WriteInt32(skill.SkillID);
            msg.WriteByte(byLevel);
        }
        foreach (InstanceSkillMastery mastery in masteries)
        {
            msg.WriteInt32(refData.FindSkillMastery((uint)mastery.MasteryID)?.ID ?? 0);
            msg.WriteByte(mastery.Level);
        }
    }

    /// <summary>
    /// QuerySkills (0x46a5c0, target 6): <see cref="DBLoaders.LoadCharSkills"/> of the character
    /// as {1, target, WORD skills, BYTE masteries, <see cref="WriteSkills"/>}.
    /// </summary>
    private bool QuerySkills()
    {
        int nCharID = DBLoaders.GetCharIDByName(Services.Db, Name);
        List<InstanceSkill> skills = [];
        List<InstanceSkillMastery> masteries = [];
        Result = DBLoaders.LoadCharSkills(Services.Db, nCharID, skills, masteries);
        if (Result != AdminQueryResults.Ok)
            return false;
        WriteOkHead();
        Response!.WriteUInt16((ushort)skills.Count).WriteByte((byte)masteries.Count);
        WriteSkills(Response, skills, masteries, Services.RefData);
        Table(ShardTableSlot.Skill)?.FreeRecords(skills);
        Table(ShardTableSlot.SkillMastery)?.FreeRecords(masteries);
        return true;
    }

    /// <summary>
    /// QueryCollectionBook (0x46d0a0, target 21): the _CharCollectionBook rows of the character
    /// (and theme; connection 4, NOLOCK) as {1, target, DWORD count, rows
    /// (<see cref="WriteCollectionBookRow"/>)}; no character gives result 6, a failed select
    /// result 7.
    /// </summary>
    private bool QueryCollectionBook()
    {
        DBTable? table = Table(ShardTableSlot.CollectionBook);
        if (table == null)
            return false;
        int nCharID = DBLoaders.GetCharIDByName(Services.Db, Name);
        if (nCharID == 0)
        {
            Result = AdminQueryResults.NoChar;
            return false;
        }
        List<InstanceCollectionBook> rows = [];
        if (table.SelectWhere(BuildCollectionBookClause(nCharID, ThemeID), DBLoaders.Connection, rows, 1) == 0)
        {
            Result = AdminQueryResults.NoRow;
            table.FreeRecords(rows);
            return false;
        }
        WriteOkHead();
        Response!.WriteUInt32((uint)rows.Count);
        foreach (InstanceCollectionBook row in rows)
            WriteCollectionBookRow(Response, row);
        table.FreeRecords(rows);
        return true;
    }

    /// <summary>A collection book row: {ThemeID, SlotIndex, RegDate text}.</summary>
    public static void WriteCollectionBookRow(MassiveMsg msg, InstanceCollectionBook row)
    {
        msg.WriteInt32(row.ThemeID);
        msg.WriteInt32(row.SlotIndex);
        AdminQueryText.WriteText(msg, FormatTimestamp(row.RegDate));
    }
}
