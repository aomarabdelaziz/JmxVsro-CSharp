using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// Slots 0x3D (_RefGame_World), 0x3E / 0x3F (_RefInstance_World_Region / _Start_Pos),
// 0x48 (_RefSiegeFortress), 0x5A (_RefShardContentConfig) and 0x5E (_RefGame_World_Config).
public sealed partial class ReferenceData
{
    private readonly SortedDictionary<uint, RefGameWorld> _gameWorlds = [];
    private readonly Dictionary<string, RefGameWorld> _gameWorldsByCodeName = new(StringComparer.Ordinal);
    private readonly List<RefInstanceWorldRegion> _instanceWorldRegions = [];
    private readonly List<RefInstanceWorldStartPos> _instanceWorldStartPositions = [];
    private readonly List<RefSiegeFortress> _siegeFortresses = [];
    private readonly Dictionary<string, List<RefGameWorldConfig>> _gameWorldConfigs = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, RefShardContentConfig> _shardContentConfigs = new(StringComparer.Ordinal);

    /// <summary>m_mapGameWorld (slot 0x3D): the game worlds by ID, in ID order (the shard manager walks them).</summary>
    public IReadOnlyDictionary<uint, RefGameWorld> GameWorlds => _gameWorlds;

    /// <summary>m_hashGameWorldByCodeName: the game worlds by WorldCodeName128 (case-sensitive).</summary>
    public IReadOnlyDictionary<string, RefGameWorld> GameWorldsByCodeName => _gameWorldsByCodeName;

    /// <summary>m_vecInstanceWorldRegion (slot 0x3E): the rows with a WorldID, in table order.</summary>
    public IReadOnlyList<RefInstanceWorldRegion> InstanceWorldRegions => _instanceWorldRegions;

    /// <summary>m_vecInstanceWorldStartPos (slot 0x3F): every row, in table order.</summary>
    public IReadOnlyList<RefInstanceWorldStartPos> InstanceWorldStartPositions => _instanceWorldStartPositions;

    /// <summary>m_vecSiegeFortress (slot 0x48): the fortresses in service, in table order.</summary>
    public IReadOnlyList<RefSiegeFortress> SiegeFortresses => _siegeFortresses;

    /// <summary>m_mapShardContentConfig (slot 0x5A, not registered by the shard manager): the rows by CodeName128.</summary>
    public IReadOnlyDictionary<string, RefShardContentConfig> ShardContentConfigs => _shardContentConfigs;

    /// <summary>CReferenceData::FindGameWorld (0x42dc30): null when unknown.</summary>
    public RefGameWorld? FindGameWorld(uint dwID) => _gameWorlds.GetValueOrDefault(dwID);

    /// <summary>CRefGameWorldMgr::FindByCodeName (0x41ae20): null when unknown.</summary>
    public RefGameWorld? FindGameWorldByCodeName(string strCodeName) => _gameWorldsByCodeName.GetValueOrDefault(strCodeName);

    /// <summary>
    /// m_mapGameWorldConfig (a multimap, slot 0x5E): the rows of a GroupCodeName128 in table order
    /// (lower_bound .. upper_bound), empty without one.
    /// </summary>
    public IReadOnlyList<RefGameWorldConfig> FindGameWorldConfigs(string strGroupCodeName) =>
        _gameWorldConfigs.TryGetValue(strGroupCodeName, out List<RefGameWorldConfig>? list) ? list : [];

    /// <summary>
    /// The value of a parameter of a world config group (the body of CReferenceData::GetParamString,
    /// SR_GameServer GItemExpendable.cpp; GetParamInt / GetParamFloat sub_4255F0 / sub_4252B0): the
    /// first row of the group whose ValueCodeName128 is <paramref name="name"/> and whose Type is
    /// <paramref name="type"/> (both case-sensitive); null when there is none.
    /// </summary>
    public string? FindGameWorldParam(string group, string name, string type)
    {
        foreach (RefGameWorldConfig config in FindGameWorldConfigs(group))
        {
            if (RefText.EqualsCase(config.ValueCodeName128, name) && RefText.EqualsCase(config.Type, type))
                return config.Value;
        }
        return null;
    }

    /// <summary>CReferenceData::GetParamString: the STRING parameter of the group, null without one.</summary>
    public string? GetGameWorldParamString(string name, string group) => FindGameWorldParam(group, name, "STRING");

    /// <summary>CReferenceData::GetParamInt (sub_4255F0): the INT32 parameter (atol) of the group, null without one.</summary>
    public int? GetGameWorldParamInt(string name, string group) =>
        FindGameWorldParam(group, name, "INT32") is { } value ? RefText.Atoi(value) : null;

    /// <summary>
    /// CReferenceData::GetShardContentConfigInt32 (0x65b810): appends the value (atol) of the
    /// _RefShardContentConfig row of the code name when its CodeDesc128 equals
    /// <paramref name="strDesc"/> and its Type is INT32; true when <paramref name="values"/> is not
    /// empty afterwards.
    /// </summary>
    public bool GetShardContentConfigInt32(string strCodeName, string strDesc, List<int> values)
    {
        if (_shardContentConfigs.TryGetValue(strCodeName, out RefShardContentConfig? config)
            && RefText.EqualsCase(config.CodeDesc128, strDesc)
            && RefText.EqualsCase(config.Type, "INT32"))
        {
            values.Add(RefText.Atoi(config.Value));
        }
        return values.Count != 0;
    }

    /// <summary>
    /// GameReferenceData_GetConfigInt (SR_GameServer sub_51CEC0 / sub_51CF70, CReferenceData::FindConfig):
    /// the value (atol) of the _RefShardContentConfig row of the code name. False without the row
    /// (asserted twice) or for a type other than INT32 (asserted).
    /// </summary>
    public bool TryGetConfigInt(string strCodeName, out int nValue)
    {
        nValue = 0;
        if (!_shardContentConfigs.TryGetValue(strCodeName, out RefShardContentConfig? config))
        {
            ServerCommonDiagnostics.AssertFail("GameReferenceData_GetConfigInt: no row " + strCodeName);
            ServerCommonDiagnostics.AssertFail("GameReferenceData_GetConfigInt: no row " + strCodeName);
            return false;
        }
        if (!RefText.EqualsCase(config.Type, "INT32"))
        {
            ServerCommonDiagnostics.AssertFail("GameReferenceData_GetConfigInt: type " + config.Type);
            return false;
        }
        nValue = RefText.Atoi(config.Value);
        return true;
    }

    /// <summary>Adds a _RefShardContentConfig row (tests).</summary>
    internal void AddShardContentConfig(RefShardContentConfig config) => _shardContentConfigs[config.CodeName128] = config;

    /// <summary>Adds a _RefGame_World_Config row to its group (tests).</summary>
    internal void AddGameWorldConfig(RefGameWorldConfig config)
    {
        if (!_gameWorldConfigs.TryGetValue(config.GroupCodeName128, out List<RefGameWorldConfig>? list))
            _gameWorldConfigs.Add(config.GroupCodeName128, list = []);
        list.Add(config);
    }

    /// <summary>Adds a game world by ID and code name (tests).</summary>
    internal void AddGameWorld(RefGameWorld world)
    {
        _gameWorlds[unchecked((uint)world.ID)] = world;
        _gameWorldsByCodeName.TryAdd(world.WorldCodeName128, world);
    }

    /// <summary>
    /// RefData_BuildRefGameWorld (0x4cf880, slot 0x3D): the game worlds by ID (out of the ID 0 rows,
    /// a duplicate fails), then the code name index in ID order (the first of a name wins).
    /// </summary>
    private bool BuildGameWorld(RefTableEntry table)
    {
        bool bResult = BuildLoaded(table, record =>
        {
            RefGameWorld world = new();
            RefRowReader row = new(record);
            uint dwKey = unchecked((uint)world.Read(ref row));
            return InsertUnique(_gameWorlds, world, dwKey);
        });
        if (bResult)
        {
            foreach (RefGameWorld world in _gameWorlds.Values)
                _gameWorldsByCodeName.TryAdd(world.WorldCodeName128, world);
        }
        return bResult;
    }

    /// <summary>RefData_BuildRefInstanceWorldRegion (0x4cf8f0): a copy of every row with a WorldID.</summary>
    private bool BuildInstanceWorldRegion(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefRowReader row = new(record);
            RefInstanceWorldRegion item = new()
            {
                WorldID = row.ReadInt32(),
                RegionID = row.ReadInt16(),
            };
            if (item.WorldID != 0)
                _instanceWorldRegions.Add(item);
        }
        return true;
    }

    /// <summary>RefData_BuildRefInstanceWorldStartPos (0x4cf990): a copy of every row.</summary>
    private bool BuildInstanceWorldStartPos(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefRowReader row = new(record);
            _instanceWorldStartPositions.Add(new RefInstanceWorldStartPos
            {
                WorldID = row.ReadInt32(),
                RegionID = row.ReadInt16(),
                PosX = row.ReadInt32(),
                PosY = row.ReadInt32(),
                PosZ = row.ReadInt32(),
                Param = row.ReadInt32(),
            });
        }
        return true;
    }

    /// <summary>LoadSiegeVector&lt;CRefSiegeFortress&gt; (CRefInstanceGenerator::LoadSiegeFortress 0x4a4980): the rows in service are appended.</summary>
    private bool LoadSiegeFortress(DBRecord record)
    {
        RefSiegeFortress fortress = new();
        RefRowReader row = new(record);
        if (fortress.Read(ref row) != 0)
            _siegeFortresses.Add(fortress);
        return true;
    }

    /// <summary>
    /// BuildKeyed&lt;RefGameWorldConfig&gt; (slot 0x5E): the rows in service (ID not 0) by
    /// GroupCodeName128; a multimap keeps every row.
    /// </summary>
    private bool BuildGameWorldConfig(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefGameWorldConfig config = new();
            RefRowReader row = new(record);
            if (config.Read(ref row) == 0)
                continue;
            if (!_gameWorldConfigs.TryGetValue(config.GroupCodeName128, out List<RefGameWorldConfig>? list))
            {
                list = [];
                _gameWorldConfigs.Add(config.GroupCodeName128, list);
            }
            list.Add(config);
        }
        return true;
    }

    /// <summary>
    /// BuildKeyed&lt;RefShardContentConfig&gt; (slot 0x5A): the rows in service by CodeName128; a code
    /// name that is already there keeps the first row.
    /// </summary>
    private bool BuildShardContentConfig(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefShardContentConfig config = new();
            RefRowReader row = new(record);
            if (config.Read(ref row) == 0)
                continue;
            _shardContentConfigs.TryAdd(config.CodeName128, config);
        }
        return true;
    }
}
