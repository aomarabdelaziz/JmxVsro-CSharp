using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

/// <summary>_RefLevel (slot 0x00, CRefLevel): the experience and costs of a character level.</summary>
public sealed class RefLevel
{
    public byte Lvl { get; internal set; }
    public long Exp_C { get; internal set; }
    public int Exp_M { get; internal set; }
    public int Cost_M { get; internal set; }
    public int Cost_ST { get; internal set; }
    public int GUST_Mob_Exp { get; internal set; }
    public int JobExp_Trader { get; internal set; }
    public int JobExp_Robber { get; internal set; }
    public int JobExp_Hunter { get; internal set; }

    internal void Read(ref RefRowReader row)
    {
        Lvl = row.ReadByte();
        Exp_C = row.ReadInt64();
        Exp_M = row.ReadInt32();
        Cost_M = row.ReadInt32();
        Cost_ST = row.ReadInt32();
        GUST_Mob_Exp = row.ReadInt32();
        JobExp_Trader = row.ReadInt32();
        JobExp_Robber = row.ReadInt32();
        JobExp_Hunter = row.ReadInt32();
    }
}

/// <summary>
/// _RefMagicOptGroup (slot 0x09, RefMagicOptGroup, ReferenceData.h): one option of a magic
/// option group: Type 1 / 2 a magic option, 3 a skill.
/// </summary>
public sealed class RefMagicOptGroup
{
    public byte Type { get; internal set; }
    public string CodeName { get; internal set; } = string.Empty;
    /// <summary>The magic option (a WORD) or the skill.</summary>
    public uint MagicOptID { get; internal set; }
    public byte MLevel { get; internal set; }
    /// <summary>0 or a value of the option's range.</summary>
    public uint CustomValue { get; internal set; }
    public uint Dw30 { get; internal set; }
    public string Str34 { get; internal set; } = string.Empty;
    public uint Dw50 { get; internal set; }
    public string Str54 { get; internal set; } = string.Empty;

    /// <summary>
    /// CRefRow::Read(RefMagicOptGroup) (ReferenceData.cpp): every column, then the checks: the
    /// group key, 0 for a row out of service, a skill that is unknown, a type out of 1..3, a magic
    /// option without level entry or a custom value out of its range (message boxes).
    /// </summary>
    internal uint Read(ref RefRowReader row, ReferenceData data)
    {
        byte bService = row.ReadByte();
        uint dwKey = row.ReadUInt32();
        Type = row.ReadByte();
        CodeName = row.ReadString();
        MagicOptID = row.ReadUInt32();
        MLevel = row.ReadByte();
        CustomValue = row.ReadUInt32();
        Dw30 = row.ReadUInt32();
        Str34 = row.ReadString();
        Dw50 = row.ReadUInt32();
        Str54 = row.ReadString();
        if (bService == 0)
            return 0;
        if (Type == 3)
        {
            if (data.FindSkill(MagicOptID) == null)
            {
                ServerCommonDiagnostics.MessageBox($"Ooops! Can't find bound skill [{(int)MagicOptID}]");
                return 0;
            }
            return dwKey;
        }
        if (Type is 0 or > 3)
        {
            ServerCommonDiagnostics.MessageBox($"can`t find MagicType[{Type}] extractor!!! [MagicOptID:{(int)MagicOptID}]");
            return 0;
        }
        RefMagicOptLevel? level = data.MagicOpt.FindMagicOptLevelEntry((ushort)MagicOptID);
        if (level == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find MagicOptGroup[{CodeName}]:MagicOptLevel[{MLevel}] from MagOptEachLevel at RefMagicOptByItemOptLevel");
            return 0;
        }
        if (CustomValue != 0 && (level.Group == null || !level.Group.IsValueInRange(CustomValue, level.MLevel)))
        {
            ServerCommonDiagnostics.MessageBox($"CustomValue(RefMagicOptID[{(int)MagicOptID}]) is error data out of range to MagicoptionValue : value[{(int)CustomValue}]");
            ServerCommonDiagnostics.AssertFail("RefMagicOptGroup CustomValue");
            return 0;
        }
        return dwKey;
    }
}

/// <summary>_RefSetItemGroup (slot 0x0A, RefSetItemGroup): the magic option groups a set item gives by the set bits.</summary>
public sealed class RefSetItemGroup
{
    private readonly SortedDictionary<uint, uint> _magicOptGroups = [];

    public uint ID { get; internal set; }
    /// <summary>Bit n: MagicOptGroupID n is set.</summary>
    public uint SetMagicMask { get; internal set; }
    /// <summary>mapMagicOptGroup: mask bit → magic option group key.</summary>
    public IReadOnlyDictionary<uint, uint> MagicOptGroups => _magicOptGroups;

    /// <summary>
    /// RefSetItemGroup::GetMagicOptGroup (ReferenceData.cpp): the group of the highest set bit
    /// of <paramref name="dwMask"/> that has one, walking the mask down; 0 for none.
    /// </summary>
    public uint GetMagicOptGroup(uint dwMask)
    {
        while (dwMask != 0)
        {
            if (_magicOptGroups.TryGetValue(dwMask, out uint dwGroup))
                return dwGroup;
            dwMask >>= 1;
        }
        return 0;
    }

    /// <summary>
    /// CRefRow::Read(RefSetItemGroup) (RefDataMisc.cpp): Service, ID, four names, a skipped byte
    /// and SetMagicMask; for a row in service the ten MagicOptGroupID columns. A set bit without
    /// group or a group that is not in slot 0x09 fails the row (message box, assert). The ID, 0
    /// for a row out of service or that fails.
    /// </summary>
    internal uint Read(ref RefRowReader row, ReferenceData data)
    {
        byte btService = row.ReadByte();
        ID = row.ReadUInt32();
        row.Skip(4);   // the four names
        row.Skip();    // a byte
        SetMagicMask = row.ReadUInt32();
        if (btService == 0)
            return 0;

        uint dwBit = 1;
        for (int i = 0; i < 10; i++, dwBit <<= 1)
        {
            uint dwGroupID = row.ReadUInt32();
            if ((dwBit & SetMagicMask) != 0 && dwGroupID == 0)
            {
                ServerCommonDiagnostics.MessageBox($"Error data found : SetMagicMask[{dwBit & SetMagicMask}] is turn on. but, MagicGroupID is NULL");
                ServerCommonDiagnostics.AssertFail("RefSetItemGroup mask");
                return 0;
            }
            if (dwGroupID == 0)
                continue;
            if (!data.HasMagicOptGroup(dwGroupID))
            {
                ServerCommonDiagnostics.MessageBox($"Error data found : RefMagicOptGroup data is not exist. MagicOptGroupID[{dwGroupID}] is invalid value");
                ServerCommonDiagnostics.AssertFail("RefSetItemGroup group");
                return 0;
            }
            _magicOptGroups.TryAdd(dwBit, dwGroupID);
        }
        return ID;
    }
}

/// <summary>
/// _RefAbilityByItemOptLevel (slot 0x11, RefAbilityByItemOptLevel): the base of the item option
/// level rows; its key in the maps is RefItemID (high DWORD) | OptLevel (low DWORD).
/// </summary>
public class RefItemOptLevel
{
    public uint ID { get; internal set; }
    public uint RefItemID { get; internal set; }
    public byte OptLevel { get; internal set; }

    /// <summary>The map key of an item and option level.</summary>
    public static ulong Key(uint dwRefItemID, byte byOptLevel) => ((ulong)dwRefItemID << 32) | byOptLevel;

    /// <summary>
    /// RefAbilityByItemOptLevel::Read (0x498160): Service, ID, RefItemID, OptLevel; 0 for a row out
    /// of service or of an unknown item (message box, assert).
    /// </summary>
    internal ulong ReadAbility(ref RefRowReader row, ReferenceData data)
    {
        byte bService = row.ReadByte();
        ID = row.ReadUInt32();
        RefItemID = row.ReadUInt32();
        OptLevel = row.ReadByte();
        if (bService == 0)
            return 0;
        if (data.FindRefObj(unchecked((int)RefItemID)) == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can't find Item({(int)RefItemID}) within _RefObjCommon Table");
            ServerCommonDiagnostics.AssertFail("RefAbilityByItemOptLevel item");
            return 0;
        }
        return Key(RefItemID, OptLevel);
    }
}

/// <summary>_RefSkillByItemOptLevel (slot 0x10, RefSkillByItemOptLevel): a skill an item gets at an option level.</summary>
public sealed class RefSkillByItemOptLevel : RefItemOptLevel
{
    public ushort SkillID { get; internal set; }

    /// <summary>0x498280: the ability columns, then the skill; 0 for an unknown or a passive skill (message box, assert).</summary>
    internal ulong Read(ref RefRowReader row, ref RefRowReader ability, ReferenceData data)
    {
        ulong qwKey = ReadAbility(ref ability, data);
        SkillID = row.ReadUInt16();
        RefSkill? skill = data.FindSkill(SkillID);
        if (skill == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can't find skill({SkillID}) within _RefSkill Table");
            ServerCommonDiagnostics.AssertFail("RefSkillByItemOptLevel skill");
            return 0;
        }
        if (skill.Param.Count > 0 && skill.Param[0] == 4)
        {
            ServerCommonDiagnostics.MessageBox("Can`t attach passive skill on _RefAbilityByItemOptLevel Table!");
            ServerCommonDiagnostics.AssertFail("RefSkillByItemOptLevel passive");
            return 0;
        }
        return qwKey;
    }
}

/// <summary>_RefMagicOptByItemOptLevel (slot 0x0F, RefMagicOptByItemOptLevel): a magic option an item gets at an option level.</summary>
public sealed class RefMagicOptByItemOptLevel : RefItemOptLevel
{
    public ushort MagicOptID { get; internal set; }
    public uint Value { get; internal set; }

    /// <summary>
    /// 0x498370: the ability columns, then the magic option and its value (two more columns
    /// skipped); 0 for an unknown item or magic option, or a value out of the range of the
    /// option's level (message box).
    /// </summary>
    internal ulong Read(ref RefRowReader row, ref RefRowReader ability, ReferenceData data)
    {
        ulong qwKey = ReadAbility(ref ability, data);
        MagicOptID = row.ReadUInt16();
        Value = row.ReadUInt32();
        row.Skip(2);
        RefObjCommon? obj = data.FindRefObj(unchecked((int)RefItemID));
        if (obj == null)
            return 0;
        RefMagicOptLevel? level = data.MagicOpt.FindMagicOptLevelEntry(MagicOptID);
        if (level == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {MagicOptID} from MagOptEachLevel at RefMagicOptByItemOptLevel");
            return 0;
        }
        if (level.Group == null || !level.Group.IsValueInRange(Value, level.MLevel))
        {
            ServerCommonDiagnostics.MessageBox($"({obj.CodeName128}) error data out of range to MagicoptionValue");
            ServerCommonDiagnostics.AssertFail("RefMagicOptByItemOptLevel value");
            return 0;
        }
        return qwKey;
    }
}

/// <summary>_RefObjCharExtraSkill (slot 0x5D, RefObjCharExtraSkill): up to 20 more skills of a character object.</summary>
public sealed class RefObjCharExtraSkill
{
    private readonly int[] _skillIDs = new int[20];

    public int RefObjID { get; internal set; }
    public IReadOnlyList<int> SkillIDs => _skillIDs;

    /// <summary>CRefRow::Read(RefObjCharExtraSkill): the row whatever its Service; Service is the result.</summary>
    internal int Read(ref RefRowReader row)
    {
        int nService = row.ReadInt32();
        RefObjID = row.ReadInt32();
        for (int i = 0; i < _skillIDs.Length; i++)
            _skillIDs[i] = row.ReadInt32();
        return nService;
    }
}
