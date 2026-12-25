using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World;

/// <summary>
/// The regions of one game world on this server (CWorldMap, WorldMap.cpp): the regions of the world
/// this server's position runs, made and activated once at start-up, and the regions of every
/// climate (the climate times of the shard manager go to them).
/// </summary>
public sealed class WorldMap
{
    private readonly GameMap _map;
    private readonly SortedDictionary<ushort, Region> _regions = [];
    private readonly SortedDictionary<int, List<Region>> _climateRegions = [];

    internal WorldMap(GameMap map)
    {
        _map = map;
    }

    /// <summary>m_wWorldID.</summary>
    public ushort WorldID { get; private set; }
    /// <summary>m_wMaxCount: the layer count of the world (WorldMaxCount).</summary>
    public ushort MaxCount { get; private set; }
    /// <summary>m_wServerIndex: the AssocServer of the last region made.</summary>
    public ushort ServerIndex { get; private set; }
    /// <summary>+0C m_mapRegion: the regions by ID.</summary>
    public IReadOnlyDictionary<ushort, Region> Regions => _regions;
    /// <summary>m_mapClimate: the active field regions by climate ID.</summary>
    public IReadOnlyDictionary<int, List<Region>> ClimateRegions => _climateRegions;

    /// <summary>sub_411660: the region of an ID, null without one.</summary>
    public Region? FindRegion(ushort wRegionID) => _regions.GetValueOrDefault(wRegionID);

    /// <summary>
    /// CWorldMap::Create: the regions of the world, their climates, the activation; false when a
    /// region or the climates fail.
    /// </summary>
    public bool Create(ushort wWorldID, ushort wMaxCount)
    {
        WorldID = wWorldID;
        MaxCount = wMaxCount;
        Diagnostics.Log(LogFlags.Notify, $"Loading GameWorld WorldSet[{wWorldID}] Regions!!");
        if (!LoadRegions())
            return false;
        if (!AssignClimates())
        {
            Diagnostics.Log(LogFlags.Fatal, "Assign RefClimate failed!!!");
            return false;
        }
        if (_regions.Count != 0)
            Diagnostics.Log(LogFlags.Notify, $"Region Data count[ {_regions.Count} ] Loading is completed!!");
        else
            Diagnostics.Log(LogFlags.Fatal, "There is no assigned region!!! check out _RefRegion Table !!!");
        ActivateRegions();
        return true;
    }

    /// <summary>
    /// CWorldMap::LoadRegions: a region per server region of the world (a dungeon for an ID with
    /// bit 0x8000), the progress in tens of percent, then the simple dungeon data of the dungeons.
    /// </summary>
    private bool LoadRegions()
    {
        List<ushort> regionIDs = _map.GetServerRegionsOfWorld(WorldID);
        List<ushort> dungeonIDs = [];
        int nCount = regionIDs.Count;
        int nLastPercent = 0;
        int nProgress = 0;
        foreach (ushort wRegionID in regionIDs)
        {
            RefRegion? refRegion = _map.RefData.FindRegion(wRegionID);
            if (refRegion != null)
            {
                ushort wID = refRegion.RegionID;
                RegionKind kind = (wID & 0x8000) != 0 ? RegionKind.Object : RegionKind.Terrain;
                if (CreateRegion(refRegion, kind) == null)
                    return false;
                ServerIndex = unchecked((ushort)refRegion.AssocServer);
                if (kind == RegionKind.Object)
                    dungeonIDs.Add(wID);
                int nPercent = nProgress / nCount;
                if (nPercent != nLastPercent)
                {
                    nLastPercent = nPercent;
                    Diagnostics.Log(LogFlags.Notify, $"load real region : {10 * nPercent}%");
                }
            }
            nProgress += 10;
        }

        if (!_map.LoadSimpleDungeonData(dungeonIDs))
            return false;
        foreach (ushort wRegionID in dungeonIDs)
        {
            SimpleDungeonData? data = _map.FindSimpleDungeonData(wRegionID);
            if (data == null)
                Diagnostics.AssertFail("CWorldMap::LoadRegions: no simple dungeon data " + wRegionID);
            if (FindRegion(wRegionID) is not DungeonRegion region)
            {
                Diagnostics.AssertFail("CWorldMap::LoadRegions: no dungeon region " + wRegionID);
                continue;
            }
            if (data != null)
            {
                if (region.CellTable != null)
                    Diagnostics.AssertFail("CWorldMap::LoadRegions: cell table twice");
                region.CellTable = data;
            }
        }
        return true;
    }

    /// <summary>
    /// CWorldMap::CreateRegion: the navigation mesh of a region of a returnable world is loaded
    /// ("REGIONMGR failed to load", null), then the region of the kind is made and initialised.
    /// </summary>
    private Region? CreateRegion(RefRegion refRegion, RegionKind kind)
    {
        ushort wRegionID = refRegion.RegionID;
        ushort wServerIndex = _map.SelfServerIndex;
        if (_map.Worlds.CanReturnTo(WorldID) && kind != RegionKind.ProxyTerrain
            && !_map.Navigation.LoadRegion(new RegionId(wRegionID), false))
        {
            Diagnostics.Log(LogFlags.Fatal, $"REGIONMGR failed to load {wRegionID}(x:{wRegionID & 0xFF}, z:{wRegionID >> 8}) region");
            return null;
        }
        Region region = kind switch
        {
            RegionKind.Terrain => new TerrainRegion(wServerIndex),
            RegionKind.ProxyTerrain => new ProxyTerrainRegion(wServerIndex),
            _ => new DungeonRegion(wServerIndex),
        };
        if (!region.Initialize(refRegion, _map, MaxCount))
            return null;
        _regions[wRegionID] = region;
        return region;
    }

    /// <summary>
    /// CWorldMap::AssignClimates: every active field region joins the list of its climate; a
    /// region without a climate asserts and fails ("Region has no assigned RefClimate!").
    /// </summary>
    private bool AssignClimates()
    {
        foreach (Region region in _regions.Values)
        {
            if (region.Kind > RegionKind.ProxyTerrain || !region.IsActive)
                continue;
            int nClimateID;
            if (region.Ref?.Climate is { } climate)
            {
                nClimateID = climate.ID;
            }
            else
            {
                Diagnostics.AssertFail("CWorldMap::AssignClimates: no climate");
                Diagnostics.Log(LogFlags.Fatal, "RegionInformation is invalid!!!");
                nClimateID = 0;
            }
            if (nClimateID == 0)
            {
                Diagnostics.AssertFail("CWorldMap::AssignClimates: climate 0");
                Diagnostics.Log(LogFlags.Fatal, $"Region has no assigned RefClimate! REGIONID[{region.RegionID}]");
                return false;
            }
            if (!_climateRegions.TryGetValue(nClimateID, out List<Region>? list))
            {
                list = [];
                _climateRegions.Add(nClimateID, list);
            }
            list.Add(region);
        }
        return true;
    }

    /// <summary>
    /// CWorldMap::ActivateRegions: the field regions first, then the dungeons, in layer 1 of the
    /// world, then the difference lists of the blocks of every region.
    /// </summary>
    private void ActivateRegions()
    {
        if (WorldID == 0xFFFF)
            Diagnostics.AssertFail("CWorldMap::ActivateRegions: no world");
        foreach (Region region in _regions.Values)
        {
            if (region.Kind <= RegionKind.ProxyTerrain)
                region.Activate(_map, WorldID, 1);
        }
        foreach (Region region in _regions.Values)
        {
            if (region.Kind == RegionKind.Object)
                region.Activate(_map, WorldID, 1);
        }
        foreach (Region region in _regions.Values)
            region.BuildBlockDiffs();
    }

    /// <summary>
    /// CWorldMap::OnShardMsg: BYTE count, then (DWORD climate, WORD time) for each; the regions of
    /// a known climate take the time. The count read is returned.
    /// </summary>
    public int OnClimateTimes(Msg msg)
    {
        int nCount = msg.ReadByte();
        for (int i = 0; i < nCount; ++i)
        {
            int nClimateID = msg.ReadInt32();
            ushort wTime = msg.ReadUInt16();
            if (!_climateRegions.TryGetValue(nClimateID, out List<Region>? regions))
                continue;
            foreach (Region region in regions)
            {
                if (region.Kind > RegionKind.ProxyTerrain || !region.IsActive)
                    Diagnostics.AssertFail("CWorldMap::OnShardMsg: region kind");
                region.SetTime(wTime);
            }
        }
        return nCount;
    }

    /// <summary>
    /// CWorldMap::Release: every active region of a returnable world releases its navigation mesh.
    /// (The original releases those of world 1 only and leaves the fortresses loaded; fixed as in
    /// the C++ rewrite, GS-4010.)
    /// </summary>
    public void Release()
    {
        bool bReturnable = _map.Worlds.FindWorld(WorldID)?.IsReturnable == true;
        foreach (Region region in _regions.Values)
        {
            if (bReturnable && region.IsActive && region.Ref != null)
                _map.Navigation.ReleaseRegion(new RegionId(region.Ref.RegionID), false);
        }
        _regions.Clear();
        _climateRegions.Clear();
    }
}
