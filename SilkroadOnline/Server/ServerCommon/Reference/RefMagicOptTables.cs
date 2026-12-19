using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// The magic option tables (RefMagicOptTables, the object at CReferenceData+0x268): the groups and
/// levels of _RefMagicOpt (slot 7) and the assign tables of _RefMagicOptAssign (slot 8, the static
/// g_aMagOptEachLevelTable 0x89bc80 of the original, one per Race).
/// </summary>
/// <remarks>
/// TODO(slots 0x28..0x34, mode 2): m_mapDropGold, m_mapDropOptLevelSel, m_amapDropClassSel,
/// m_aDropClass (CRefInstanceGenerator::BuildDropGold / BuildDropOptLevelSel / BuildDropClassSel /
/// BuildDropClassTables, RefDataDrop.cpp) are not ported.
/// </remarks>
public sealed class RefMagicOptTables
{
    /// <summary>MAGOPT_EACH_LEVEL_TABLE_COUNT.</summary>
    public const int EachLevelTableCount = 4;

    // RefData_InitLevelBandMap (0x519b30): the first level of each of the 42 level bands.
    private static readonly int[] s_aLevelBand =
    [
        1, 3, 5, 8, 10, 13, 16, 18, 21, 24, 26, 29, 32, 35, 38, 42, 45, 48, 52, 56, 60, 64, 68, 72,
        76, 80, 85, 90, 94, 99, 104, 109, 114, 120, 127, 134, 141, 148, 156, 164, 173, 183,
    ];

    // The parameter codes of RefMagicOpt::IsKnownParamCode / BuildParamDesc, by descriptor.
    private static readonly uint[] s_adwSixValueCodes =
    [
        0x6275, 0x6572, 0x6573, 0x667A, 0x6870, 0x6872, 0x6D70, 0x7073, 0x7A62, 0x617065, 0x627269,
        0x637269, 0x696E74, 0x726570, 0x737472, 0x61737472, 0x61746861, 0x62726E61, 0x64757275,
        0x6576626C, 0x65766372, 0x68706D70, 0x696E746A, 0x6C75636B, 0x72616C73, 0x72637369,
        0x72646969, 0x72666569, 0x72736C69, 0x72737469, 0x736F6C69, 0x7374726A, 0x756D6475,
    ];

    private static readonly uint[] s_adwRangeCodes =
    [
        0x657261, 0x687061, 0x687261, 0x6D7061, 0x64617261, 0x64727561, 0x64757261, 0x68706E61,
        0x68707267, 0x696E7461, 0x696E7476, 0x6C756361, 0x6D646961, 0x6D706E61, 0x6D707267,
        0x72656973, 0x73747261, 0x73747276,
    ];

    private static readonly uint[] s_adwSingleValueCodes = [0x6E726570, 0x7265696E];

    // The AvailItemGroup names and the TypeIDs they stand for, in the order they are tested.
    private static readonly (string Name, ushort[] TypeIDs)[] s_aItemTypeName =
    [
        ("weapon", [812]),
        ("armor", [172, 300, 428, 1196, 1324, 1452]),
        ("accessory", [684, 1580]),
        ("sword", [4908, 15148]),
        ("blade", [6956]),
        ("spear", [9004]),
        ("tblade", [11052]),
        ("bow", [13100]),
        ("helm", [2348, 3372]),
        ("shoulderguard", [4396, 5420]),
        ("mail", [6444, 7468]),
        ("pants", [8492, 9516]),
        ("gauntlet", [10540, 11564]),
        ("boots", [12588, 13612]),
        ("shield", [2604, 4652]),
        ("earring", [2732, 3628]),
        ("necklace", [4780, 5676]),
        ("ring", [6828, 7724]),
        ("trader", [2988]),
        ("hunter", [7084]),
        ("thief", [5036]),
        ("event", [9900]),
        ("avatar", [1708]),
        ("avatar_helm", [3756]),
        ("avatar_mail", [5804]),
        ("avatar_mail_addon", [7852]),
        ("avatar_extra", [9900]),
        ("avatar_special_armlet", [3884]),
    ];

    private readonly uint[] _adw00 = new uint[36];
    private readonly SortedDictionary<int, int> _levelBand = [];
    private readonly List<RefMagicOptGroupByName> _groups = [];
    private readonly Dictionary<ushort, RefMagicOptLevel> _levels = [];
    private readonly SortedDictionary<uint, RefMagOptEachLevelSlots>[] _eachLevel = [[], [], [], []];

    /// <summary>RefMagicOptTables::ctor (0x50eb40): m_adw00 (the first 23 are 8) and the level bands.</summary>
    internal RefMagicOptTables()
    {
        for (int i = 0; i < 23; ++i)
            _adw00[i] = 8;
        for (int nBand = 0; nBand < s_aLevelBand.Length; ++nBand)
            _levelBand.Add(s_aLevelBand[nBand], nBand + 1);
    }

    /// <summary>m_adw00: 36 values, the first 23 are 8.</summary>
    public IReadOnlyList<uint> Adw00 => _adw00;
    /// <summary>m_mapLevelBand: the first level of each band -&gt; the band (1..42).</summary>
    public IReadOnlyDictionary<int, int> LevelBands => _levelBand;
    /// <summary>m_vecMagicOptGroup: the groups in the order of their first row.</summary>
    public IReadOnlyList<RefMagicOptGroupByName> Groups => _groups;
    /// <summary>m_mapMagicOptLevel: the levels by ID.</summary>
    public IReadOnlyDictionary<ushort, RefMagicOptLevel> Levels => _levels;
    /// <summary>g_aMagOptEachLevelTable: per Race (0..3), TID3 | TID4 &lt;&lt; 16 -&gt; the slots.</summary>
    public IReadOnlyList<IReadOnlyDictionary<uint, RefMagOptEachLevelSlots>> EachLevelTables => _eachLevel;

    /// <summary>RefMagicOpt::IsKnownParamCode (0x430670).</summary>
    public static bool IsKnownParamCode(uint dwCode) =>
        Array.IndexOf(s_adwSixValueCodes, dwCode) >= 0 || Array.IndexOf(s_adwRangeCodes, dwCode) >= 0
        || Array.IndexOf(s_adwSingleValueCodes, dwCode) >= 0;

    /// <summary>The key of an item in the assign tables: TID3 | TID4 &lt;&lt; 16 (RefObj_GetMagOptAssignKey).</summary>
    public static uint GetMagOptAssignKey(RefObjCommon obj)
    {
        ushort wTypeID = obj.TypeID;
        return (uint)((wTypeID >> 7) & 0xF) | ((uint)(wTypeID & 0xF800) << 5);
    }

    // -- slot 7 ---------------------------------------------------------------------------------

    /// <summary>A _RefMagicOpt row (RefMagicOpt, 484 bytes, the CRefMagicOpt record columns).</summary>
    private sealed class Row
    {
        public int Service;
        public short ID;
        public string MOptName128 = string.Empty;
        public string AttrType = string.Empty;
        public int MLevel;
        public float Prob;
        public int Weight;
        public readonly int[] Param = new int[16];
        public readonly int[] ExcFunc = new int[6];
        public readonly string[] AvailItemGroup = new string[10];
        public readonly int[] ReqClass = new int[10];

        public void Read(ref RefRowReader row)
        {
            Service = row.ReadInt32();
            ID = row.ReadInt16();
            MOptName128 = row.ReadString();
            AttrType = row.ReadString();
            MLevel = row.ReadInt32();
            Prob = row.ReadSingle();
            Weight = row.ReadInt32();
            for (int i = 0; i < Param.Length; ++i)
                Param[i] = row.ReadInt32();
            for (int i = 0; i < ExcFunc.Length; ++i)
                ExcFunc[i] = row.ReadInt32();
            for (int i = 0; i < 10; ++i)
            {
                AvailItemGroup[i] = row.ReadString();
                ReqClass[i] = row.ReadInt32();
            }
        }
    }

    /// <summary>RefMagicOptGroupByName::LoadFromRow (0x42f620).</summary>
    private static void LoadFromRow(RefMagicOptGroupByName group, Row row)
    {
        group.MOptName128 = row.MOptName128;
        group.ParamCode = (uint)row.Param[0];
        group.NoPlus = !row.AttrType.Contains('+', StringComparison.Ordinal);
        group.HasAt = row.AttrType.Contains('@', StringComparison.Ordinal);
        for (int i = 0; i < 6; ++i)
        {
            uint dwExcFunc = (uint)row.ExcFunc[i];
            if (dwExcFunc == 0)
                break;
            if (!IsKnownParamCode(dwExcFunc))
                ServerCommonDiagnostics.AssertFail("RefMagicOptGroupByName::LoadFromRow ExcFunc " + dwExcFunc);
            group.ExcFuncList.Add(dwExcFunc);
        }
        group.Param10 = (uint)row.Param[9];
    }

    /// <summary>
    /// RefMagicOpt::BuildParamDesc (0x42e590): an unknown parameter code asserts and leaves the
    /// descriptor and the items empty.
    /// </summary>
    private static void BuildParamDesc(Row row, RefMagicOptLevel level, ReferenceData data)
    {
        level.ID = (ushort)row.ID;
        level.MLevel = (uint)row.MLevel;
        level.Prob = unchecked((uint)(long)(row.Prob * 1000000.0));
        level.Weight = (uint)row.Weight;
        level.Desc = null;
        uint dwCode = (uint)row.Param[0];
        RefMagicOptFunc desc;
        if (Array.IndexOf(s_adwSixValueCodes, dwCode) >= 0)
            desc = new RefMagicOptSixValues();
        else if (Array.IndexOf(s_adwRangeCodes, dwCode) >= 0)
            desc = new RefMagicOptSingleRange();
        else if (Array.IndexOf(s_adwSingleValueCodes, dwCode) >= 0)
            desc = new RefMagicOptSingleValue();
        else
        {
            ServerCommonDiagnostics.AssertFail("RefMagicOpt::BuildParamDesc unknown code " + dwCode);
            return;
        }
        level.Desc = desc;
        desc.Init(row.Param);
        for (int i = 0; i < 10; ++i)
        {
            string strGroup = row.AvailItemGroup[i];
            if (strGroup.Length == 0)
                break;
            if (RefText.EqualsNoCase(strGroup, RefText.Unused))
                break;
            ParseAvailItemType(strGroup, level.AvailItemList, data);
        }
    }

    /// <summary>
    /// RefMagicOpt::ParseAvailItemType (0x42ec20): an AvailItemGroup name to items; any other name
    /// is an object code name (asserts when there is no such object, appended anyway). Slot 7 is
    /// built before the objects (slot 0xB), so such a name finds no object at start-up.
    /// </summary>
    private static void ParseAvailItemType(string strName, List<RefMagicOptAvailItem> items, ReferenceData data)
    {
        foreach ((string Name, ushort[] TypeIDs) entry in s_aItemTypeName)
        {
            if (!RefText.EqualsNoCase(entry.Name, strName))
                continue;
            foreach (ushort wTypeID in entry.TypeIDs)
                items.Add(new RefMagicOptAvailItem(RefMagicOptAvailItem.KindTypeID, wTypeID, null, 0));
            return;
        }
        RefObjCommon? obj = data.FindRefObjByCodeName(strName);
        items.Add(new RefMagicOptAvailItem(RefMagicOptAvailItem.KindObject, 0, obj, 0));
        if (obj == null)
            ServerCommonDiagnostics.AssertFail("RefMagicOpt::ParseAvailItemType unknown object " + strName);
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildMagicOptTable (0x51a780, slot 7): the rows in service, one level
    /// per row, grouped by MOptName128. A second row of an ID asserts; it stays in its group, the
    /// map keeps the first.
    /// </summary>
    internal void BuildMagicOptTable(List<DBRecord> rows, ReferenceData data)
    {
        foreach (DBRecord record in rows)
        {
            Row row = new();
            RefRowReader reader = new(record);
            row.Read(ref reader);
            if (row.Service == 0)
                continue;
            RefMagicOptGroupByName? group = FindMagicOptByCodeName(row.MOptName128);
            if (group == null)
            {
                group = new RefMagicOptGroupByName();
                LoadFromRow(group, row);
                _groups.Add(group);
            }
            RefMagicOptLevel level = new();
            BuildParamDesc(row, level, data);
            if (level.Group != null)
                ServerCommonDiagnostics.AssertFail("BuildMagicOptTable pGroup");
            level.Group = group;
            group.LevelList.Add(level);
            if (_levels.ContainsKey(level.ID))
                ServerCommonDiagnostics.AssertFail("BuildMagicOptTable duplicate ID " + level.ID);
            _levels.TryAdd(level.ID, level);
            if (_levels.Count >= 0xFFFF)
                ServerCommonDiagnostics.AssertFail("BuildMagicOptTable too many levels");
        }
    }

    // -- slot 8 ---------------------------------------------------------------------------------

    /// <summary>
    /// CRefInstanceGenerator::BuildMagicOptAssignTables (0x51aa70, slot 8; not registered by the
    /// shard manager): the rows in service into the table of their Race (4 or more asserts and is
    /// skipped), the groups of AvailMOpt1..25 up to the first empty / "xxx" name.
    /// </summary>
    internal void BuildMagicOptAssignTables(List<DBRecord> rows)
    {
        foreach (DBRecord record in rows)
        {
            RefRowReader row = new(record);
            int nService = row.ReadInt32();
            byte btRace = row.ReadByte();
            byte btTID3 = row.ReadByte();
            byte btTID4 = row.ReadByte();
            if (nService == 0)
                continue;
            if (btRace >= EachLevelTableCount)
            {
                ServerCommonDiagnostics.AssertFail("BuildMagicOptAssignTables Race " + btRace);
                continue;
            }
            SortedDictionary<uint, RefMagOptEachLevelSlots> table = _eachLevel[btRace];
            if (btTID3 == 0 || btTID3 >= 0x10)
                ServerCommonDiagnostics.AssertFail("BuildMagicOptAssignTables TID3 " + btTID3);
            if (btTID4 == 0 || btTID4 >= 0x20)
                ServerCommonDiagnostics.AssertFail("BuildMagicOptAssignTables TID4 " + btTID4);
            uint dwKey = btTID3 | ((uint)btTID4 << 16);
            // MagOptEachLevelTable_GetOrInsert (0x51c9a0): a key already there asserts.
            if (table.ContainsKey(dwKey))
                ServerCommonDiagnostics.AssertFail("MagOptEachLevelTable_GetOrInsert duplicate " + dwKey);
            if (!table.TryGetValue(dwKey, out RefMagOptEachLevelSlots? slots))
            {
                slots = new RefMagOptEachLevelSlots();
                table.Add(dwKey, slots);
            }
            for (int i = 0; i < 25; ++i)
            {
                string strName = row.ReadString();
                if (strName.Length == 0)
                    break;
                if (RefText.EqualsNoCase(strName, RefText.Unused))
                    break;
                RefMagicOptGroupByName? group = FindMagicOptByCodeName(strName);
                if (group == null)
                {
                    ServerCommonDiagnostics.AssertFail("BuildMagicOptAssignTables unknown " + strName);
                    continue;
                }
                slots.AddUnique(group);
            }
        }
    }

    // -- lookups --------------------------------------------------------------------------------

    /// <summary>CRefInstanceGenerator::FindMagicOptByCodeName (0x51a930): case insensitive (an empty name asserts).</summary>
    public RefMagicOptGroupByName? FindMagicOptByCodeName(string strName)
    {
        if (strName.Length == 0)
            ServerCommonDiagnostics.AssertFail("FindMagicOptByCodeName empty");
        foreach (RefMagicOptGroupByName group in _groups)
        {
            if (RefText.EqualsNoCase(group.MOptName128, strName))
                return group;
        }
        return null;
    }

    /// <summary>CRefInstanceGenerator::FindMagicOptById (0x51a9c0): by the parameter code.</summary>
    public RefMagicOptGroupByName? FindMagicOptById(uint dwParamCode)
    {
        foreach (RefMagicOptGroupByName group in _groups)
        {
            if (group.ParamCode == dwParamCode)
                return group;
        }
        return null;
    }

    /// <summary>CRefInstanceGenerator::FindMagicOptLevelEntry (0x51aa10).</summary>
    public RefMagicOptLevel? FindMagicOptLevelEntry(ushort wID) => _levels.GetValueOrDefault(wID);

    /// <summary>RefData_FindMagicOption (0x46fa50): the descriptor of a magic option (null for an unknown one) and its MLevel.</summary>
    public RefMagicOptFunc? FindMagicOption(ushort wID, out uint dwMLevel)
    {
        dwMLevel = 0;
        if (!_levels.TryGetValue(wID, out RefMagicOptLevel? level))
            return null;
        dwMLevel = level.MLevel;
        return level.Desc;
    }

    /// <summary>RefData_GetMagicOptAssignForItem (0x51acc0): null for an object that is no equipment.</summary>
    public RefMagOptEachLevelSlots? GetMagicOptAssignForItem(RefObjCommon obj)
    {
        if (!obj.IsEquipItem)
            return null;
        if (obj.Country >= EachLevelTableCount)
        {
            ServerCommonDiagnostics.AssertFail("GetMagicOptAssignForItem Country " + obj.Country);
            return null;
        }
        return _eachLevel[obj.Country].GetValueOrDefault(GetMagOptAssignKey(obj));
    }

    /// <summary>
    /// RefData_FindAssignedMagicOptEntry (0x51aba0): searches the first slot of the item's assign
    /// entry for a group with a level of this ID.
    /// </summary>
    public bool FindAssignedMagicOptEntry(ushort wID, RefObjCommon? obj, out RefMagicOptGroupByName? group,
                                          out RefMagicOptLevel? level, out uint dwIndex)
    {
        group = null;
        level = null;
        dwIndex = 0;
        if (obj == null || obj.Country >= EachLevelTableCount)
        {
            ServerCommonDiagnostics.AssertFail("FindAssignedMagicOptEntry");
            return false;
        }
        if (!_eachLevel[obj.Country].TryGetValue(GetMagOptAssignKey(obj), out RefMagOptEachLevelSlots? slots))
            return false;
        List<RefMagicOptGroupByName> list = slots.GroupLists[0];
        for (int i = 0; i < list.Count; ++i)
        {
            RefMagicOptLevel? found = list[i].FindLevelEntryById(wID);
            if (found != null)
            {
                group = list[i];
                level = found;
                dwIndex = (uint)i;
                return true;
            }
        }
        return false;
    }

    /// <summary>RefData_IsMagicOptEntryAllowed (0x51ad30): an object that is no equipment allows only 0.</summary>
    public bool IsMagicOptEntryAllowed(RefObjCommon? obj, ushort wID)
    {
        if (obj == null)
        {
            ServerCommonDiagnostics.AssertFail("RefData_IsMagicOptEntryAllowed null");
            return false;
        }
        if (!obj.IsEquipItem)
            return wID == 0;
        if (GetMagicOptAssignForItem(obj) == null)
            return false;
        return FindAssignedMagicOptEntry(wID, obj, out _, out _, out _);
    }
}
