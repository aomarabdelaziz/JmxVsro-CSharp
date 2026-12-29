using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Timing;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Zones;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World;

/// <summary>
/// The map of the game server (CMap, WorldLayerObjContainer.cpp; CGame + 0x4C): the navigation mesh
/// of the regions this server runs (the region manager, g_pRegionManager), a world map per game
/// world, the simple dungeon data of the dungeons (g_mapMapData) and the event zone objects.
/// </summary>
/// <remarks>
/// The original writes the zone object into the reference event zone (dwDC) and the "OBJECT"
/// zones into their reference region; here the map keeps both (<see cref="EventZoneObjects"/>,
/// <see cref="RegionEventZones"/>) and the reference data stays read-only.
/// </remarks>
public sealed class GameMap
{
    private readonly SortedDictionary<ushort, WorldMap> _worldMaps = [];
    private readonly SortedDictionary<ushort, SimpleDungeonData> _dungeonData = [];
    private readonly SortedDictionary<uint, NavZone> _eventZoneObjects = [];
    private readonly Dictionary<ushort, List<RefEventZone>> _regionEventZones = [];
    private ushort[] _weatherRound = [];
    private string _dataRoot = string.Empty;
    private int _weatherNext;

    /// <summary>0x3027: the game time to the players of a region (WORD day, BYTE hour, BYTE minute).</summary>
    public const ushort MsgGameTime = 0x3027;

    /// <summary>
    /// The map of the reference data and game worlds; <paramref name="selfServerIndex"/> is this
    /// server's position, <paramref name="agentLink"/> the sessions the players' messages go out on
    /// (the net engine's when null).
    /// </summary>
    public GameMap(ReferenceData refData, GameWorldManager worlds, Func<byte> selfServerIndex, IAgentLink? agentLink = null)
    {
        RefData = refData;
        Worlds = worlds;
        _selfServerIndex = selfServerIndex;
        Multicast = new AgentMulticast(agentLink ?? new NetEngineAgentLink());
    }

    /// <summary>The agent multicast of the message blocks (0xCD7E18).</summary>
    public AgentMulticast Multicast { get; private set; }

    /// <summary>The block messages go out on another link (tests record them).</summary>
    internal void UseAgentLink(IAgentLink link) => Multicast = new AgentMulticast(link);
    /// <summary>The spawn data buffer of the message blocks (0xC66A00).</summary>
    public SpawnWriter SpawnWriter { get; } = new();

    private readonly Func<byte> _selfServerIndex;

    /// <summary>The reference data.</summary>
    public ReferenceData RefData { get; }
    /// <summary>The game worlds (g_pGameWorldMgr).</summary>
    public GameWorldManager Worlds { get; }
    /// <summary>g_pRegionManager: the navigation mesh.</summary>
    public NavWorld Navigation { get; } = new();
    /// <summary>g_wGameServerIndex: the position of this server.</summary>
    public ushort SelfServerIndex => _selfServerIndex();
    /// <summary>m_mapWorld: the world maps by world ID.</summary>
    public IReadOnlyDictionary<ushort, WorldMap> WorldMaps => _worldMaps;
    /// <summary>g_mapMapData: the simple dungeon data by region.</summary>
    public IReadOnlyDictionary<ushort, SimpleDungeonData> DungeonData => _dungeonData;
    /// <summary>The zone object of every reference event zone (RefTeleportLinkedEvent::dwDC), by zone ID.</summary>
    public IReadOnlyDictionary<uint, NavZone> EventZoneObjects => _eventZoneObjects;
    /// <summary>The "OBJECT" event zones of a reference region (RefRegionRow::AddEventZone).</summary>
    public IReadOnlyDictionary<ushort, List<RefEventZone>> RegionEventZones => _regionEventZones;

    /// <summary>
    /// CMap::Initialize: the region manager loads the tables of the data folder
    /// (<paramref name="dataRoot"/>, the Data folder next to the exe), the world maps load their
    /// regions, the meshes are linked and activated, then a zone object per reference event zone
    /// ("GATE" zones are gates, "OBJECT" zones join their region). False when the tables or a
    /// world map fail.
    /// </summary>
    public bool Initialize(string dataRoot)
    {
        if (dataRoot.Length == 0)
            Diagnostics.AssertFail("CMap::Initialize: no path");
        _dataRoot = dataRoot;
        Navigation.ZoneCallback = OnEventZoneObject;
        if (!Navigation.Load(dataRoot) || !CreateWorldMaps())
            return false;
        Navigation.VisitMeshes();
        if (Worlds.FindWorld(1) == null)
            Diagnostics.AssertFail("CMap::Initialize: no world 1");
        if (FindWorldMap(1) is not { } world1)
            Diagnostics.AssertFail("CMap::Initialize: no world map 1");
        else
            _weatherRound = [.. world1.Regions.Keys];
        _weatherNext = 0;
        Diagnostics.Log(LogFlags.Notify, "Creating Map is completed!!");
        Navigation.ActivateMeshes();

        foreach ((uint dwZoneID, RefEventZone refZone) in RefData.EventZones)
        {
            NavZone zone = Navigation.CreateZoneObject(dwZoneID, refZone.CodeName128, 1);
            _eventZoneObjects[dwZoneID] = zone;
            if (string.Equals(refZone.Kind, "GATE", StringComparison.OrdinalIgnoreCase))
                zone.IsGate = true;
            if (string.Equals(refZone.Kind, "OBJECT", StringComparison.OrdinalIgnoreCase)
                && RefData.FindRegion(zone.Region.Value) is { } refRegion)
            {
                if (!_regionEventZones.TryGetValue(refRegion.RegionID, out List<RefEventZone>? list))
                {
                    list = [];
                    _regionEventZones.Add(refRegion.RegionID, list);
                }
                list.Add(refZone);
            }
        }
        return true;
    }

    /// <summary>
    /// The handler of <see cref="OnEventZoneObject"/> (CGame::ApplyRef0D0); the game sets it (the map
    /// holds no game). Null: nothing happens (0).
    /// </summary>
    public Func<NavZone, int, object, uint>? EventZoneHandler { get; set; }

    /// <summary>
    /// CMap::OnEventZoneObject (WorldLayerObjContainer.cpp): an object entered (1) or left (0) an
    /// event zone during its move: CGame::ApplyRef0D0 with the zone's ID (+4) and the flag
    /// (<see cref="EventZoneHandler"/>); its result goes to the move's result bits.
    /// </summary>
    private uint OnEventZoneObject(NavZone zone, int nEnter, object obj) => EventZoneHandler?.Invoke(zone, nEnter, obj) ?? 0;

    /// <summary>
    /// CMap::CreateWorldMaps: a world map per game world (fewer than 2 worlds asserts and fails;
    /// a world map that fails is logged "Create Game World Map Failed!!!").
    /// </summary>
    private bool CreateWorldMaps()
    {
        if (Worlds.Worlds.Count < 2)
        {
            Diagnostics.AssertFail("CMap::CreateWorldMaps: fewer than 2 worlds");
            return false;
        }
        foreach (GameWorld world in Worlds.Worlds.Values)
        {
            WorldMap map = new(this);
            world.WorldMap = map;
            _worldMaps[world.ID] = map;
            if (!map.Create(world.ID, unchecked((ushort)world.Ref.WorldMaxCount)))
            {
                Diagnostics.Log(LogFlags.Fatal, $"Create Game World Map Failed!!! GAMEWORLDID[{world.ID}]");
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// CMap::OnShardMsg (0x3809): every world map reads the climate times from the same start
    /// (<see cref="WorldMap.OnClimateTimes"/>); the read position is left after the last one.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        int nReadPos = msg.ReadPos;
        foreach (WorldMap map in _worldMaps.Values)
        {
            msg.ReadPos = nReadPos;
            map.OnClimateTimes(msg);
        }
    }

    /// <summary>CMap::FindWorldMap: the world map of a world, null without one.</summary>
    public WorldMap? FindWorldMap(ushort wWorldID) => _worldMaps.GetValueOrDefault(wWorldID);

    /// <summary>CMap::FindRegion: the region of the world map of the world, null without one.</summary>
    public Region? FindRegion(ushort wWorldID, ushort wRegionID) => FindWorldMap(wWorldID)?.FindRegion(wRegionID);

    /// <summary>
    /// CMap::GetServerRegionsOfWorld (0x530F40): the reference regions of this server's position
    /// (CReferenceData::GetServerRegions, in region ID order) that are regions of the world in
    /// _RefInstance_World_Region.
    /// </summary>
    public List<ushort> GetServerRegionsOfWorld(ushort wWorldID)
    {
        ushort wServerIndex = SelfServerIndex;
        if (wServerIndex == 0)
            Diagnostics.AssertFail("CMap::GetServerRegionsOfWorld: no server position");
        HashSet<ushort> worldRegions = [];
        foreach (RefInstanceWorldRegion row in RefData.InstanceWorldRegions)
        {
            if (row.WorldID == wWorldID)
                worldRegions.Add(unchecked((ushort)row.RegionID));
        }
        List<ushort> result = [];
        foreach (uint dwID in RefData.Regions.Keys.Order())
        {
            RefRegion region = RefData.Regions[dwID];
            if (region.AssocServer == wServerIndex && worldRegions.Contains(region.RegionID))
                result.Add(region.RegionID);
        }
        return result;
    }

    /// <summary>The data folder of <see cref="Initialize"/> (its navmesh folder holds the AI navigation data).</summary>
    public string DataRoot => _dataRoot;

    /// <summary>The simple dungeon data of a region, null without one.</summary>
    public SimpleDungeonData? FindSimpleDungeonData(ushort wRegionID) => _dungeonData.GetValueOrDefault(wRegionID);

    /// <summary>
    /// CAINavDataManager::LoadSimpleDungeonData: navmesh\AINavData_&lt;region&gt;.DAT for every
    /// dungeon region not loaded yet. False at the first file that is missing or invalid (an
    /// invalid file empties all the data, as in the original).
    /// </summary>
    /// <remarks>
    /// The original reads DATA\navmesh of the working folder; the port reads the navmesh folder of
    /// the data folder the navigation mesh came from (the same folder when the server runs from
    /// its own folder).
    /// </remarks>
    public bool LoadSimpleDungeonData(IEnumerable<ushort> regionIDs)
    {
        string dir = Path.Combine(_dataRoot, "navmesh");
        foreach (ushort wRegionID in regionIDs)
        {
            if (_dungeonData.ContainsKey(wRegionID))
                continue;
            string fileName = SimpleDungeonData.FileName(wRegionID);
            string path = Path.Combine(dir, fileName);
            if (!File.Exists(path))
            {
                Diagnostics.Log(2, $"Failed!! to Load SimpleDungeonData file [{fileName}]!");
                return false;
            }
            SimpleDungeonData? data;
            using (FileStream stream = File.OpenRead(path))
                data = SimpleDungeonData.Read(stream, fileName);
            if (data == null)
            {
                _dungeonData.Clear();
                return false;
            }
            Diagnostics.Log(LogFlags.Notify, $"SimpleDungeonData Data [{fileName}] Loaded");
            if (!_dungeonData.TryAdd(data.RegionID, data))
                Diagnostics.AssertFail("LoadSimpleDungeonData: region twice " + data.RegionID);
        }
        return true;
    }

    /// <summary>sub_4116C0 (CGame::CountActiveRegions): the active regions of world 1.</summary>
    public int CountActiveRegions()
    {
        if (Worlds.FindWorld(1)?.WorldMap is not { } map)
        {
            Diagnostics.AssertFail("CountActiveRegions: no world map 1");
            return 0;
        }
        int nCount = 0;
        foreach (Region region in map.Regions.Values)
        {
            if (region.IsActive)
                ++nCount;
        }
        return nCount;
    }

    /// <summary>
    /// CMap::OnTimeChanged (sub_530D60): the game time to the players of layer 1 in the regions of
    /// world 1 (0x3027). Forced (after a time command): every region at once. Otherwise (the weather
    /// timer) the next region in turn, when it is an active field region. Returns the region of the
    /// turn (null when forced, without a turn or without regions, "NO Loaded Region!!!!").
    /// </summary>
    public Region? OnTimeChanged(GameTime time, bool bForced = false)
    {
        if (FindWorldMap(1) is not { } map || map.Regions.Count == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "NO Loaded Region!!!!");
            return null;
        }
        if (bForced)
        {
            Msg all = new(MsgGameTime);
            time.Write(all);
            foreach (Region each in map.Regions.Values)
                each.SendToLayer(1, all);
            return null;
        }
        if (_weatherNext >= _weatherRound.Length)
            _weatherNext = 0;
        Region? turn = null;
        if (_weatherNext < _weatherRound.Length && map.FindRegion(_weatherRound[_weatherNext]) is { } region
            && region.IsActive && region.Kind <= RegionKind.ProxyTerrain)
        {
            turn = region;
        }
        ++_weatherNext;
        if (turn != null)
        {
            Msg msg = new(MsgGameTime);
            time.Write(msg);
            turn.SendToLayer(1, msg);
        }
        return turn;
    }

    /// <summary>
    /// CMap::CollectCells (sub_531180): the blocks of the world around the place within the radius
    /// (clamped to 1 .. 320), from the region of the place when it may be entered and is active.
    /// </summary>
    public void CollectBlocks(ushort wWorldID, in NavPlace place, float fRadius, List<MessageBlock> result)
    {
        result.Clear();
        if (fRadius >= 1.0f)
        {
            if (fRadius >= 320.0f)
                fRadius = 320.0f;
        }
        else
        {
            fRadius = 1.0f;
        }
        if (FindRegion(wWorldID, place.Region.Value) is { CanEnterFlag: true, IsActive: true } region)
            region.CollectBlocks(wWorldID, place, fRadius, result);
    }

    /// <summary>
    /// CMap::SetGameServerOnline: the regions of world 1 whose <see cref="Region.ServerIndex"/>
    /// equals the body ID may (not) be entered; the count changed. (The original compares the
    /// position the region was made with to a body ID, so only a body whose ID equals this
    /// server's position matches; kept as it is.)
    /// </summary>
    public int SetGameServerOnline(ushort wBodyID, bool bOnline)
    {
        if (Worlds.FindWorld(1)?.WorldMap is not { } map)
        {
            Diagnostics.AssertFail("CMap::SetGameServerOnline: no world map 1");
            return 0;
        }
        int nCount = 0;
        foreach (Region region in map.Regions.Values)
        {
            if (region.ServerIndex == wBodyID)
            {
                region.CanEnterFlag = bOnline;
                ++nCount;
            }
        }
        return nCount;
    }

    /// <summary>CMap::Clear: the world maps (their regions release their meshes), the dungeon data, the region manager.</summary>
    public void Clear()
    {
        foreach ((ushort wWorldID, WorldMap map) in _worldMaps)
        {
            map.Release();
            if (Worlds.FindWorld(wWorldID) is { } world)
                world.WorldMap = null;
            else
                Diagnostics.AssertFail("CMap::Clear: no world " + wWorldID);
        }
        _worldMaps.Clear();
        _dungeonData.Clear();
        _eventZoneObjects.Clear();
        _regionEventZones.Clear();
        Navigation.Clear();
    }
}
