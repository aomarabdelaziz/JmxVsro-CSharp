using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The monster AI tables (slots 0x38..0x3B). The maps keep the key order of the original's
// std::map: the spawn code walks hives and nests in that order.
public sealed partial class ReferenceData
{
    private readonly SortedDictionary<uint, RefHive> _hives = [];
    private readonly RefMultiMap<uint, RefAISkill> _aiSkills = new();
    private readonly SortedDictionary<uint, RefTactics> _tactics = [];
    private readonly SortedDictionary<uint, RefNest> _nests = [];

    /// <summary>m_mapHive (slot 0x38): by HiveID.</summary>
    public IReadOnlyDictionary<uint, RefHive> Hives => _hives;
    /// <summary>m_mmapAISkill (slot 0x39): by TacticsID.</summary>
    public RefMultiMap<uint, RefAISkill> AISkills => _aiSkills;
    /// <summary>m_mapTactics (slot 0x3A): by TacticsID.</summary>
    public IReadOnlyDictionary<uint, RefTactics> Tactics => _tactics;
    /// <summary>m_mapNest (slot 0x3B): by NestID.</summary>
    public IReadOnlyDictionary<uint, RefNest> Nests => _nests;

    /// <summary>Tests: a hive row (its nests come with <see cref="AddNest"/>).</summary>
    internal void AddHive(RefHive hive) => _hives[hive.HiveID] = hive;

    /// <summary>Tests: a tactics row.</summary>
    internal void AddTactics(RefTactics tactics) => _tactics[tactics.TacticsID] = tactics;

    /// <summary>Tests: a nest row, appended to its hive as LoadNest does.</summary>
    internal void AddNest(RefNest nest)
    {
        _nests[nest.NestID] = nest;
        _hives[nest.HiveID].AddNest(nest.NestID);
    }

    /// <summary>RefData_BuildRefHive (0x4cf4f0): unique HiveIDs (0 dropped, a duplicate fails).</summary>
    private bool BuildHive(RefTableEntry table) =>
        BuildUnique(table, _hives, static (RefHive r, ref RefRowReader row) => unchecked((int)r.Read(ref row)));

    /// <summary>BuildKeyed&lt;RefAISkill&gt; (slot 0x39): every row with a TacticsID.</summary>
    private bool BuildAISkill(RefTableEntry table) =>
        BuildKeyed(table, _aiSkills, static (RefAISkill r, ref RefRowReader row) => r.Read(ref row), static r => r.TacticsID);

    /// <summary>RefData_BuildRefTactics (0x4cf480): unique TacticsIDs; a tactics with an unknown AI skill fails the build.</summary>
    private bool BuildTactics(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefTactics tactics = new();
            RefRowReader row = new(record);
            if (!AddUnique(_tactics, tactics, tactics.Read(ref row, this)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::LoadNest (0x4a9e80): unique NestIDs, then each nest's ID is appended
    /// to its hive in NestID order. A nest of an unknown hive asserts and is skipped (the original
    /// appends through the null hive).
    /// </summary>
    private bool LoadNest(RefTableEntry table)
    {
        if (!BuildUnique(table, _nests, static (RefNest r, ref RefRowReader row) => unchecked((int)r.Read(ref row))))
            return false;
        foreach (RefNest nest in _nests.Values)
        {
            if (!_hives.TryGetValue(nest.HiveID, out RefHive? hive))
            {
                ServerCommonDiagnostics.AssertFail("LoadNest hive " + nest.HiveID);
                continue;
            }
            hive.AddNest(nest.NestID);
        }
        return true;
    }

    /// <summary>
    /// RefQuest_BuildUnique (RefData_BuildRef&lt;Table&gt;, RefDataQuest.cpp): false for an empty table;
    /// a row with key 0 is dropped; a duplicate key asserts and stops the build.
    /// </summary>
    private static bool BuildUnique<T>(RefTableEntry table, IDictionary<uint, T> map, RowRead<T> read) where T : new()
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            T value = new();
            RefRowReader row = new(record);
            if (!AddUnique(map, value, unchecked((uint)read(value, ref row))))
                return false;
        }
        return true;
    }

    // RefQuest_AddRowUnique: key 0 drops the row; a key that is there fails (two asserts: the row's and the build's).
    private static bool AddUnique<T>(IDictionary<uint, T> map, T value, uint dwKey)
    {
        if (dwKey == 0)
            return true;
        if (!map.TryAdd(dwKey, value))
        {
            ServerCommonDiagnostics.AssertFail("RefQuest_AddRowUnique duplicate " + dwKey);
            ServerCommonDiagnostics.AssertFail("RefQuest_BuildUnique");
            return false;
        }
        return true;
    }
}
