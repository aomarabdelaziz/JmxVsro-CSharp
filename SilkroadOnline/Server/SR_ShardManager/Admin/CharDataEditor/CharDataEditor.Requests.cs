using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The request readers of the character, guild, timed job, training camp and collection book
/// edits (CharDataEditor.cpp, the CDE_READER functions). Every reader returns false without a
/// result when a check fails; the checks that answer one (14 in game, 15 game servers running)
/// set it themselves. The "%d" of a DWORD and the "%I64d" of a QWORD print the signed value.
/// </summary>
public sealed partial class CharDataEditor
{
    /// <summary>0: position {name, WORD region, float x, y, z, WORD angle}, read after the checks; the statement gets the region signed, the texts unsigned.</summary>
    private bool ReadCharPosition(Msg msg, EditText text)
    {
        string name = msg.ReadString();
        if (!IsValidName(name) || !CheckNotInGame(name))
            return false;
        ushort wRegion = msg.ReadUInt16();
        float fX = msg.ReadSingle();
        float fY = msg.ReadSingle();
        float fZ = msg.ReadSingle();
        ushort wAngle = msg.ReadUInt16();
        string pos = $"{F(fX)}, {F(fY)}, {F(fZ)}, {wAngle}";
        text.SetQuery($"exec _ModifyCharPos '{name}', {(short)wRegion}, {pos}");
        text.SetDesc($"Modifying Char[{name}] Position To [{wRegion}, {pos}]");
        text.SetLog($"[{name}], {wRegion}, {pos}");
        return true;
    }

    /// <summary>
    /// 1: character rename {JID, DWORD, CharID, old name, new name}; BuildReply tells the
    /// GlobalManager. The statement selects the return value on success (not in the original
    /// (fix) of the C++: the original's "exec _RenameCharNameByID %d, '%s' " has no row).
    /// </summary>
    private bool ReadCharRename(Msg msg, EditText text)
    {
        Jid = msg.ReadUInt32();
        RenameParam = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        OldName = msg.ReadString();
        NewName = msg.ReadString();
        if (!IsValidName(OldName) || !IsValidName(NewName) || !CheckGameServersStopped())
            return false;
        text.SetQuery($"declare @r int exec @r = _RenameCharNameByID {(int)dwCharID}, '{NewName}' if @r = 1 select @r");
        text.SetDesc($"Modifying Character Name [Frm:{OldName} To: {NewName}]");
        text.SetLog($"[{OldName}] -> [{NewName}]");
        return true;
    }

    /// <summary>2: character deletion {name}.</summary>
    private bool ReadCharDelete(Msg msg, EditText text)
    {
        string name = msg.ReadString();
        if (!IsValidName(name) || !CheckGameServersStopped())
            return false;
        text.SetQuery($"exec _ForceDeleteCharacter '{name}' ");
        text.SetDesc($"Deleting Character [{name}]");
        text.SetLog($"[{name}]");
        return true;
    }

    /// <summary>
    /// 3: character stats {name, BYTE cur level, BYTE max level, WORD strength, WORD intellect,
    /// WORD stat points, DWORD skill points, QWORD gold, QWORD exp offset}.
    /// </summary>
    private bool ReadCharStat(Msg msg, EditText text)
    {
        string name = msg.ReadString();
        byte byCurLevel = msg.ReadByte();
        byte byMaxLevel = msg.ReadByte();
        ushort wStrength = msg.ReadUInt16();
        ushort wIntellect = msg.ReadUInt16();
        ushort wStatPoint = msg.ReadUInt16();
        uint dwSkillPoint = msg.ReadUInt32();
        ulong qwGold = msg.ReadUInt64();
        ulong qwExpOffset = msg.ReadUInt64();
        if (!IsValidName(name) || !CheckNotInGame(name))
            return false;
        string args = $"{byCurLevel}, {byMaxLevel}, {wStrength}, {wIntellect}, {wStatPoint}, {(int)dwSkillPoint}, {(long)qwGold}, {(long)qwExpOffset}";
        text.SetQuery($"exec _EditCharStat '{name}', {args}");
        text.SetDesc($"Modifying Character[{name}] Stat");
        text.SetLog($"[{name}], {args}");
        return true;
    }

    /// <summary>
    /// 4: guild {name, new name, BYTE level, DWORD gathered SP, DWORD last / current crest
    /// revision}: the same name edits the stats, another one renames the guild.
    /// </summary>
    private bool ReadGuild(Msg msg, EditText text)
    {
        string guild = msg.ReadString();
        string newName = msg.ReadString();
        byte byLevel = msg.ReadByte();
        uint dwGatheredSP = msg.ReadUInt32();
        uint dwLastCrestRev = msg.ReadUInt32();
        uint dwCurCrestRev = msg.ReadUInt32();
        if (!IsValidName(guild) || !IsValidName(newName) || !CheckGameServersStopped())
            return false;
        if (string.CompareOrdinal(newName, guild) == 0)
        {
            string args = $"{byLevel}, {(int)dwGatheredSP}, {(int)dwLastCrestRev}, {(int)dwCurCrestRev}";
            text.SetQuery($"exec _EditGuildStat '{guild}', {args}");
            text.SetDesc($"Modifying Guild[{guild}] Stat");
            text.SetLog($"[{guild}], {args}");
        }
        else
        {
            text.SetQuery($"exec _RenameGuildName '{guild}', '{newName}' ");
            text.SetDesc($"Modifying Guild Name [Frm:{guild} To: {newName}]");
            text.SetLog($"[{guild}] -> [{newName}]");
        }
        return true;
    }

    /// <summary>6: PK data {name, BYTE daily PK, WORD total PK, DWORD penalty points}.</summary>
    private bool ReadCharPK(Msg msg, EditText text)
    {
        string name = msg.ReadString();
        byte byDailyPK = msg.ReadByte();
        ushort wTotalPK = msg.ReadUInt16();
        uint dwPenaltyPoint = msg.ReadUInt32();
        if (!IsValidName(name) || !CheckNotInGame(name))
            return false;
        string args = $"{byDailyPK}, {wTotalPK}, {(int)dwPenaltyPoint}";
        text.SetQuery($"exec _EditCharPK '{name}', {args}");
        text.SetDesc($"Modifying Character[{name}] PK Data");
        text.SetLog($"[{name}], {args}");
        return true;
    }

    /// <summary>7: trade job {name, BYTE job type, BYTE level, DWORD exp, DWORD contribution, DWORD reward}.</summary>
    private bool ReadTrijob(Msg msg, EditText text)
    {
        string name = msg.ReadString();
        byte byJobType = msg.ReadByte();
        byte byLevel = msg.ReadByte();
        uint dwExp = msg.ReadUInt32();
        uint dwContribution = msg.ReadUInt32();
        uint dwReward = msg.ReadUInt32();
        if (!IsValidName(name) || !CheckNotInGame(name))
            return false;
        string args = $"{byJobType}, {byLevel}, {(int)dwExp}, {(int)dwContribution}, {(int)dwReward}";
        text.SetQuery($"exec _SMC_EDIT_TRIJOB '{name}', {args}");
        text.SetDesc($"Modifying Character[{name}] Trijob Data");
        text.SetLog($"[{name}], {args}");
        return true;
    }

    /// <summary>
    /// 12: timed job {BYTE operation (<see cref="ItemOp"/>), name}, operation 1 deletes {DWORD ID,
    /// BYTE category, DWORD job ID}. No in-game check. Only this description is formatted with
    /// 0x80 characters. Another operation fails (the original succeeds and runs the unwritten
    /// statement buffer).
    /// </summary>
    private bool ReadTimedJob(Msg msg, EditText text)
    {
        ItemOp = msg.ReadByte();
        string name = msg.ReadString();
        if (!IsValidName(name))
            return false;
        if (ItemOp != 1)
            return false;
        uint dwID = msg.ReadUInt32();
        byte byCategory = msg.ReadByte();
        uint dwJobID = msg.ReadUInt32();
        text.SetQuery($"exec _SMC_DEL_TimedJob '{name}', {(int)dwID}");
        text.SetDesc($"Delete Char TimedJob CharName[{name}] Category[{byCategory}] JobID[{(int)dwJobID}]", 0x80);
        text.SetLog($"[{name}]");
        return true;
    }

    /// <summary>13: guild member nickname {guild, character, nickname}.</summary>
    private bool ReadGuildNick(Msg msg, EditText text)
    {
        string guild = msg.ReadString();
        string charName = msg.ReadString();
        string nick = msg.ReadString();
        if (!IsValidName(guild) || !IsValidName(charName) || !IsValidName(nick) || !CheckGameServersStopped())
            return false;
        text.SetQuery($"EXEC _SMC_EDIT_GUILDNICK '{guild}', '{charName}', '{nick}'");
        text.SetDesc($"Update GuildMember Nickname(guild: {guild}, char: {charName}, nick: {nick})");
        text.SetLog($"[{charName}]");
        return true;
    }

    /// <summary>14: trade job nickname {name, nickname}; the nickname is checked with the name rule.</summary>
    private bool ReadTrijobNick(Msg msg, EditText text)
    {
        string name = msg.ReadString();
        string nick = msg.ReadString();
        if (!IsValidName(name) || !IsValidName(nick) || !CheckNotInGame(name))
            return false;
        text.SetQuery($"exec _SMC_EDIT_TRIJOBNICK '{name}', '{nick}'");
        text.SetDesc($"Modifying Character[{name}] Trijob Nickname");
        text.SetLog($"[{name}], {nick}");
        return true;
    }

    /// <summary>15: training camp {DWORD camp ID, BYTE rank, DWORD graduate count, DWORD evaluation point}.</summary>
    private bool ReadTrainingCamp(Msg msg, EditText text)
    {
        uint dwCampID = msg.ReadUInt32();
        byte byRank = msg.ReadByte();
        uint dwGraduateCount = msg.ReadUInt32();
        uint dwEvaluationPoint = msg.ReadUInt32();
        if (!CheckGameServersStopped())
            return false;
        text.SetQuery($"exec _SMC_EDIT_TRAINING_CAMP {(int)dwCampID}, {byRank}, {(int)dwGraduateCount}, {(int)dwEvaluationPoint}");
        text.SetDesc($"Update TrainingCamp Data(CampID: {(int)dwCampID})");
        text.SetLog($"[{(int)dwCampID}]");
        return true;
    }

    /// <summary>16: training camp deletion {DWORD camp ID}.</summary>
    private bool ReadTrainingCampDelete(Msg msg, EditText text)
    {
        uint dwCampID = msg.ReadUInt32();
        if (!CheckGameServersStopped())
            return false;
        text.SetQuery($"exec _SMC_DEL_TRAINING_CAMP {(int)dwCampID}");
        text.SetDesc($"Delete TrainingCamp(CampID: {(int)dwCampID})");
        text.SetLog($"[{(int)dwCampID}]");
        return true;
    }

    /// <summary>17: training camp member {DWORD camp ID, name, DWORD honor point}.</summary>
    private bool ReadTrainingCampMember(Msg msg, EditText text)
    {
        uint dwCampID = msg.ReadUInt32();
        string name = msg.ReadString();
        uint dwHonorPoint = msg.ReadUInt32();
        if (!IsValidName(name) || !CheckGameServersStopped())
            return false;
        text.SetQuery($"exec _SMC_EDIT_TRAINING_CAMP_MEMBER {(int)dwCampID}, '{name}', {dwHonorPoint}");
        text.SetDesc($"Update TrainingCamp Member Data(CampID: {(int)dwCampID}, Member: {name})");
        text.SetLog($"[{name}]");
        return true;
    }

    /// <summary>18: training camp member deletion {DWORD camp ID, name}.</summary>
    private bool ReadTrainingCampMemberDelete(Msg msg, EditText text)
    {
        uint dwCampID = msg.ReadUInt32();
        string name = msg.ReadString();
        if (!IsValidName(name) || !CheckGameServersStopped())
            return false;
        text.SetQuery($"exec _SMC_DEL_TRAINING_CAMP_MEMBER {(int)dwCampID}, '{name}'");
        text.SetDesc($"Delete TrainingCamp Member Data(CampID: {(int)dwCampID}, Member: {name})");
        text.SetLog($"[{name}]");
        return true;
    }

    /// <summary>20: collection book {BYTE action (1 register), name, DWORD theme ID, DWORD slot index}.</summary>
    private bool ReadCollectionBook(Msg msg, EditText text)
    {
        byte byAction = msg.ReadByte();
        string name = msg.ReadString();
        uint dwThemeID = msg.ReadUInt32();
        uint dwSlotIndex = msg.ReadUInt32();
        if (!IsValidName(name) || !CheckNotInGame(name))
            return false;
        text.SetQuery($"exec _SMC_UPDATE_COLLECTION_BOOK '{name}', {byAction}, {dwThemeID}, {dwSlotIndex}");
        text.SetDesc($"Modifying Character[{name}] CollectionBook [Action : {(byAction == 1 ? "Register" : "Unregister")}] " +
                     $"[ThemeID : {dwThemeID}] [SlotIndex : {dwSlotIndex}]");
        text.SetLog($"[{name}], {byAction}, {dwThemeID}, {dwSlotIndex}");
        return true;
    }
}
