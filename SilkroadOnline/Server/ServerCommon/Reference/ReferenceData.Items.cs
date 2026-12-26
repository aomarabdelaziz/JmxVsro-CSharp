using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The item tables of mode 2: slot 0x00 (_RefLevel), 0x09 (_RefMagicOptGroup), 0x0A
// (_RefSetItemGroup), 0x0F..0x11 (the item option level tables) and 0x5D (_RefObjCharExtraSkill).
public sealed partial class ReferenceData
{
    private readonly List<RefLevel> _levels = [];
    private readonly RefMultiMap<uint, RefMagicOptGroup> _magicOptGroups = new();
    private readonly Dictionary<uint, RefSetItemGroup> _setItemGroups = [];
    private readonly RefMultiMap<ulong, RefMagicOptByItemOptLevel> _magicOptByItemOptLevel = new();
    private readonly RefMultiMap<ulong, RefSkillByItemOptLevel> _skillByItemOptLevel = new();
    private readonly Dictionary<int, RefObjCharExtraSkill> _objCharExtraSkills = [];

    // FindRowInTable of slot 0x11 during the build: the first ability row by the ID its reader
    // stored (CRefAbilityByItemOptLevel +0x30); a row whose read failed stores nothing (0).
    private readonly Dictionary<uint, DBRecord> _abilityRowsByStoredID = [];

    /// <summary>m_vecLevel (slot 0x00): the rows in table order (index 0 is level 1 in the game's table).</summary>
    public IReadOnlyList<RefLevel> Levels => _levels;

    /// <summary>
    /// CReferenceData::GetLevelData (j_STL_vector_Xran_12 0x411130): the row of the level (index
    /// level - 1); null for a level below 1 or past the table.
    /// </summary>
    public RefLevel? GetLevelData(int nLevel)
    {
        int nIndex = nLevel - 1;
        return nIndex >= 0 && nIndex < _levels.Count ? _levels[nIndex] : null;
    }

    /// <summary>Tests: a level row.</summary>
    internal void AddLevel(RefLevel level) => _levels.Add(level);

    /// <summary>m_mapSetItemGroup (slot 0x0A): the set item groups in service by ID.</summary>
    public IReadOnlyDictionary<uint, RefSetItemGroup> SetItemGroups => _setItemGroups;

    /// <summary>m_mapObjCharExtraSkill (slot 0x5D): by RefObjID (the first row of an object wins).</summary>
    public IReadOnlyDictionary<int, RefObjCharExtraSkill> ObjCharExtraSkills => _objCharExtraSkills;

    /// <summary>CReferenceData::GetMagicOptGroup: the options of a magic option group key (empty when unknown).</summary>
    public IReadOnlyList<RefMagicOptGroup> FindMagicOptGroup(uint dwKey) => _magicOptGroups[dwKey];

    /// <summary>Whether slot 0x09 has the group key (GetMagicOptGroup's result).</summary>
    public bool HasMagicOptGroup(uint dwKey) => _magicOptGroups.ContainsKey(dwKey);

    /// <summary>
    /// CReferenceData::FindItemOptLevelRows134 (m_mapItemOptLevel134, slot 0x0F): the magic
    /// options an item gets at an option level (empty for none, a valid result).
    /// </summary>
    public IReadOnlyList<RefMagicOptByItemOptLevel> FindMagicOptsByItemOptLevel(uint dwRefItemID, byte byOptLevel) =>
        _magicOptByItemOptLevel[RefItemOptLevel.Key(dwRefItemID, byOptLevel)];

    /// <summary>
    /// CReferenceData::FindItemOptLevelRows128 (m_mapItemOptLevel128, slot 0x10): the skills an
    /// item gets at an option level (empty for none).
    /// </summary>
    public IReadOnlyList<RefSkillByItemOptLevel> FindSkillsByItemOptLevel(uint dwRefItemID, byte byOptLevel) =>
        _skillByItemOptLevel[RefItemOptLevel.Key(dwRefItemID, byOptLevel)];

    /// <summary>
    /// BuildCopyVector&lt;CRefLevel&gt; (RefData_BuildRefLevel 0x4ceff0): a copy of every row; a row
    /// without Lvl asserts and is kept.
    /// </summary>
    private bool BuildLevel(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefLevel level = new();
            RefRowReader row = new(record);
            level.Read(ref row);
            if (level.Lvl == 0)
                ServerCommonDiagnostics.AssertFail("RefLevel Lvl 0");
            _levels.Add(level);
        }
        return true;
    }

    /// <summary>LoadMagicOptGroup (0x4a5c30): a row the reader rejects is dropped; the others join the rows of their group key.</summary>
    private bool LoadMagicOptGroup(DBRecord record)
    {
        RefMagicOptGroup group = new();
        RefRowReader row = new(record);
        uint dwKey = group.Read(ref row, this);
        if (dwKey != 0)
            _magicOptGroups.Add(dwKey, group);
        return true;
    }

    /// <summary>AddRowUniqueStream&lt;RefSetItemGroup&gt;: ID 0 is dropped, a duplicate ID fails the build.</summary>
    private bool LoadSetItemGroup(DBRecord record)
    {
        RefSetItemGroup group = new();
        RefRowReader row = new(record);
        uint dwKey = group.Read(ref row, this);
        return InsertUnique(_setItemGroups, group, dwKey);
    }

    /// <summary>
    /// BuildKeyed&lt;RefObjCharExtraSkill&gt; (slot 0x5D): the rows whose Service is not 0, by
    /// RefObjID; a RefObjID that is already there keeps the first row.
    /// </summary>
    private bool BuildObjCharExtraSkill(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefObjCharExtraSkill skills = new();
            RefRowReader row = new(record);
            if (skills.Read(ref row) != 0)
                _objCharExtraSkills.TryAdd(skills.RefObjID, skills);
        }
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildItemOptLevel (slot 0x11; slots 0x0F / 0x10 build nothing
    /// themselves) → CReferenceData::LoadByItemOptLevelTables (0x4ad6b0): the ability rows check
    /// their keys (a duplicate fails), then the magic option rows (slot 0x0F) and the skill rows
    /// (slot 0x10) find their ability row by its ID and go into their maps. An empty table or a
    /// row that fails stops the build.
    /// </summary>
    /// <remarks>
    /// The original also puts the keys 0 and ~0 into both maps (empty sentinels); the lookups are
    /// exact, so they are not kept.
    /// </remarks>
    private bool BuildItemOptLevel()
    {
        IReadOnlyList<RefTableEntry?>? tables = _tables;
        if (tables == null)
            return false;
        RefTableEntry? ability = tables[(int)RefTableSlot.AbilityByItemOptLevel];
        RefTableEntry? magicOpt = tables[(int)RefTableSlot.MagicOptByItemOptLevel];
        RefTableEntry? skill = tables[(int)RefTableSlot.SkillByItemOptLevel];
        if (ability == null || ability.Rows.Count == 0)
            return false;

        HashSet<ulong> abilityKeys = [];
        foreach (DBRecord record in ability.Rows)
        {
            RefItemOptLevel row = new();
            RefRowReader reader = new(record);
            ulong qwKey = row.ReadAbility(ref reader, this);
            _abilityRowsByStoredID.TryAdd(qwKey != 0 ? row.ID : 0, record);
            if (qwKey == 0)
                continue;
            if (!abilityKeys.Add(qwKey))
            {
                ServerCommonDiagnostics.AssertFail("RefAbilityByItemOptLevel duplicate key");
                ServerCommonDiagnostics.AssertFail("RefData_BuildRefItemOptLevelTables");
                return false;
            }
        }

        if (magicOpt == null || magicOpt.Rows.Count == 0)
            return false;
        foreach (DBRecord record in magicOpt.Rows)
        {
            if (!LoadItemOptLevelRow(record, new RefMagicOptByItemOptLevel(), _magicOptByItemOptLevel))
                return false;
        }

        if (skill == null || skill.Rows.Count == 0)
            return false;
        foreach (DBRecord record in skill.Rows)
        {
            if (!LoadItemOptLevelRow(record, new RefSkillByItemOptLevel(), _skillByItemOptLevel))
                return false;
        }
        return true;
    }

    // RefData_CreateByItemOptLevelRecord (0x4a5e70), slots 0x0F / 0x10: the AbilityID column,
    // the ability row of that ID (none fails the build), then the row; a row whose key is 0
    // asserts and is dropped.
    private bool LoadItemOptLevelRow<T>(DBRecord record, T entry, RefMultiMap<ulong, T> map) where T : RefItemOptLevel
    {
        RefRowReader row = new(record);
        uint dwAbilityID = row.ReadUInt32();
        DBRecord? abilityRecord = FindRowInTable((int)RefTableSlot.AbilityByItemOptLevel, dwAbilityID);
        if (abilityRecord == null)
        {
            ServerCommonDiagnostics.AssertFail("RefData_CreateByItemOptLevelRecord ability " + dwAbilityID);
            ServerCommonDiagnostics.AssertFail("RefData_BuildRefItemOptLevelTables");
            return false;
        }
        RefRowReader abilityRow = new(abilityRecord);
        ulong qwKey = entry switch
        {
            RefMagicOptByItemOptLevel magicOpt => magicOpt.Read(ref row, ref abilityRow, this),
            RefSkillByItemOptLevel skill => skill.Read(ref row, ref abilityRow, this),
            _ => 0,
        };
        if (qwKey == 0)
        {
            ServerCommonDiagnostics.AssertFail("RefData_CreateByItemOptLevelRecord key 0");
            return true;
        }
        map.Add(qwKey, entry);
        return true;
    }
}
