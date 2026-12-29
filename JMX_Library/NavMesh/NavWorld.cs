using System.Numerics;
using JmxVsro.NavMesh.Cells;
using JmxVsro.NavMesh.IO;
using JmxVsro.NavMesh.Loading;
using JmxVsro.NavMesh.Meshes;
using JmxVsro.NavMesh.Zones;

namespace JmxVsro.NavMesh;

/// <summary>
/// The navigation world of a game server (C++ <c>CRegionManagerBody</c> behind
/// <c>g_pRegionManager</c>, with the map loader <c>g_MapLoader</c> it drives): the region meshes
/// loaded on demand, the event zones, and the place / move / line-of-sight queries of the game
/// objects. One instance per server, used from the world's owner thread only.
/// </summary>
/// <remarks>
/// The game server loads with "skip region info" and no flags, so regioninfo.txt (town and area
/// names), the move recording (flag 0) and the zone objects of the objectstring.ifo definitions are
/// not ported; neither are the slots the server never calls (<c>FindNearestHit</c> of the interface
/// excepted, kept for the skills: <see cref="FindNearestHit"/>).
/// </remarks>
public sealed class NavWorld
{
    /// <summary>
    /// The zone callback (<c>SetZoneCallback</c>): a game object entered (1) or left (0) a zone
    /// during a move. Its result is added to the move's result bits (Refused / Collided stop it).
    /// </summary>
    public delegate uint ZoneEventHandler(NavZone zone, int enter, object obj);

    /// <summary>
    /// The zone callback for a move without a game object (<see cref="NoObject"/>;
    /// <c>SetMemberCC</c>, the siege fortress manager).
    /// </summary>
    public delegate uint NoObjectZoneEventHandler(NavZone zone, int enter);

    /// <summary>The object of a query run for no game object (the original's <c>(CGObj*)-1</c>).</summary>
    public static readonly object NoObject = new();

    /// <summary>The float π / 2 widened to double (the object zone rotation).</summary>
    private const double HalfPi = 1.5707963705062866;

    /// <summary>The float π / 180 widened to double (EngineAngle::RadiansPerDegree).</summary>
    private const double RadiansPerDegree = (double)(float)(Math.PI / 180.0);

    private const int MaxUnusedRegionMeshes = 16;

    private readonly MeshCache<ushort, NavMeshBase> _regions;
    private readonly Dictionary<string, NavObjectInfo> _objectInfos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NavZone> _zones = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, NavZone> _zonesByKey = [];
    private readonly Dictionary<uint, NavZoneDef> _zoneDefs = [];
    private readonly List<NavZoneDef> _zoneDefOrder = [];
    private readonly NavMoveContext _move = new();
    private readonly Stack<NavMoveContext> _contexts = new();
    private uint _nextObjectId = 0xFFFF0000;

    public NavWorld()
    {
        _regions = new MeshCache<ushort, NavMeshBase>(LoadRegionMesh, UnloadRegionMesh, MaxUnusedRegionMeshes);
    }

    /// <summary>The loader of the navigation files; null before <see cref="Load(string)"/>.</summary>
    public MapLoader? Loader { get; private set; }

    /// <summary>The zone callback (<c>SetZoneCallback</c>).</summary>
    public ZoneEventHandler? ZoneCallback { get; set; }

    /// <summary>The zone callback for moves without an object (<c>SetMemberCC</c>).</summary>
    public NoObjectZoneEventHandler? NoObjectZoneCallback { get; set; }

    /// <summary>The terrain of the running query (<c>m_pCurTerrain</c>).</summary>
    internal TerrainMesh? CurrentTerrain { get; set; }

    /// <summary>The object instance of the running move (<c>m_pCurInst</c>).</summary>
    internal MeshInstance? CurrentInstance { get; set; }

    /// <summary>The game object of the running query (<c>m_pCurObj</c>): null, <see cref="NoObject"/> or the object.</summary>
    internal object? CurrentObject { get; private set; }

    /// <summary>Where the last move crossed a marked edge (<c>g_vNavObjEdgeHit</c>, region space).</summary>
    public Vector3 EdgeHit { get; internal set; }

    public int LoadedRegionCount => _regions.Count;

    public IReadOnlyDictionary<string, NavZone> Zones => _zones;

    // ------------------------------------------------------------------------------------------
    // Loading

    /// <summary>
    /// The navigation data under <paramref name="dataRoot"/> (the server's <c>data</c> folder;
    /// <c>Load(0, path, 1, 0)</c>): the map loader's tables, then the event zone definitions
    /// (optional, as in the original).
    /// </summary>
    public bool Load(string dataRoot) => Load(new NavFileSystem(dataRoot));

    public bool Load(NavFileSystem files)
    {
        Loader = new MapLoader(this, files);
        if (!Loader.Initialize())
            return false;
        LoadEventZones(files);
        return true;
    }

    /// <summary>
    /// navmesh\objectstring.ifo: the zone definitions by ID (the server keeps the definitions only).
    /// False when the file is missing or inconsistent (nothing is kept then). An ID that comes again
    /// replaces the earlier row (as std::map does in the original).
    /// </summary>
    private bool LoadEventZones(NavFileSystem files)
    {
        using NavFile? file = files.Open(@"navmesh\objectstring.ifo");
        if (file is null || file.Length <= 12)
            return false;
        var lines = new NavTextLines(file.Data[12..]);
        int expected = lines.TryNext(out NavTextLine countLine) ? countLine.ReadCount() : -1;
        var pending = new List<(uint Id, NavZoneDef Def)>();
        Span<uint> values = stackalloc uint[8];
        while (lines.TryNext(out NavTextLine line))
        {
            if (line.Scan("xxddxxxx", values) != 8 ||
                !line.TryReadQuoted(out string name) || name.Length == 0)
                return false;
            var region = RegionId.Field((byte)values[2], (byte)values[3]);
            var position = new Vector3(BitConverter.UInt32BitsToSingle(values[4]), BitConverter.UInt32BitsToSingle(values[5]),
                                       BitConverter.UInt32BitsToSingle(values[6]));
            pending.Add((values[0], new NavZoneDef(NavText.AsciiLower(name), values[1], region, position,
                                                   BitConverter.UInt32BitsToSingle(values[7]))));
        }
        if (expected < 0 || pending.Count != expected)
            return false;
        foreach ((uint id, NavZoneDef def) in pending)
        {
            if (_zoneDefs.TryGetValue(id, out NavZoneDef? replaced))
                _zoneDefOrder[_zoneDefOrder.FindIndex(d => ReferenceEquals(d, replaced))] = def;
            else
                _zoneDefOrder.Add(def);
            _zoneDefs[id] = def;
        }
        return true;
    }

    /// <summary>Releases every region, the zones and the loader's tables (<c>Clear</c>).</summary>
    public void Clear()
    {
        _regions.Clear();
        _objectInfos.Clear();
        _zones.Clear();
        _zonesByKey.Clear();
        Loader?.Clear();
    }

    /// <summary>
    /// Links the global edges of every loaded region to the regions loaded now (<c>VisitMeshes</c>):
    /// every cell drops its old global edges, then every region links its global edges again.
    /// </summary>
    public void VisitMeshes()
    {
        foreach (NavMeshBase mesh in _regions.InKeyOrder())
            (mesh as TerrainMesh)?.RemoveNonInternalCellEdges();
        foreach (NavMeshBase mesh in _regions.InKeyOrder())
            (mesh as TerrainMesh)?.LinkGlobalEdges();
    }

    /// <summary>One more user of the region's mesh, loaded when it is not (<c>LoadRegion</c>).</summary>
    public bool LoadRegion(RegionId region, bool visit)
    {
        NavMeshBase? mesh = _regions.Acquire(region.Value);
        if (visit)
            VisitMeshes();
        return mesh is not null;
    }

    /// <summary>One user less of the region's mesh (<c>ReleaseRegion</c>).</summary>
    public void ReleaseRegion(RegionId region, bool visit)
    {
        _regions.Release(region.Value);
        if (visit)
            VisitMeshes();
    }

    /// <summary>Activates every loaded region mesh (<c>ActivateMeshes(0)</c>): the object instances' zones.</summary>
    public void ActivateMeshes()
    {
        foreach (NavMeshBase mesh in _regions.InKeyOrder())
            mesh.Activate();
    }

    /// <summary>The loaded mesh of a region (<c>GetRegionMesh</c>), or null.</summary>
    public NavMeshBase? GetRegionMesh(RegionId region) => _regions.Find(region.Value);

    /// <summary>The loaded dungeon of a dungeon region (<c>GetRegionNav</c>, the IDungeon part), or null.</summary>
    public DungeonMesh? GetDungeon(RegionId region) => _regions.Find(region.Value) as DungeonMesh;

    private NavMeshBase? LoadRegionMesh(ushort region)
    {
        if (Loader is null)
            return null;
        var id = new RegionId(region);
        return id.IsDungeon ? Loader.AcquireDungeonMesh(id) : Loader.LoadTerrainMesh(id);
    }

    private void UnloadRegionMesh(NavMeshBase mesh)
    {
        if (Loader is null)
            return;
        if (mesh is TerrainMesh terrain)
            terrain.Release(Loader);
        else if (mesh is DungeonMesh dungeon)
            Loader.ReleaseDungeonMesh(dungeon);
    }

    // ------------------------------------------------------------------------------------------
    // Places and moves

    /// <summary>The offset from one field region to another (<c>GetRegionOffset</c>).</summary>
    public static Vector3 GetRegionOffset(RegionId from, RegionId to) =>
        new((float)((to.X - from.X) * (double)RegionId.Size), 0f, (float)(RegionId.Size * (double)(to.Z - from.Z)));

    /// <summary>A field place moved into 0 .. 1920 by whole regions (<c>NormalizePlace</c>).</summary>
    public static void NormalizePlace(ref NavPlace place)
    {
        if (place.Region.IsDungeon)
            return;
        RegionId.Normalize(ref place.Position, ref place.Region);
    }

    /// <summary>
    /// The cell of the place (<c>ResolveCell</c>): a field place first steps one region per axis into
    /// range; a dungeon place without a cell retries at ±1 offsets. True with a cell.
    /// </summary>
    public bool ResolveCell(ref NavPlace place, object? obj = null)
    {
        CurrentObject = obj;
        if (!place.Region.IsDungeon)
        {
            byte x = place.Region.X, z = place.Region.Z;
            if (place.Position.X < 0f) { x--; place.Position.X = (float)(place.Position.X + RegionId.Size); }
            if (place.Position.Z < 0f) { z--; place.Position.Z = (float)(place.Position.Z + RegionId.Size); }
            if (place.Position.X >= RegionId.Size) { x++; place.Position.X = (float)(place.Position.X - RegionId.Size); }
            if (place.Position.Z >= RegionId.Size) { z++; place.Position.Z = (float)(place.Position.Z - RegionId.Size); }
            place.Region = RegionId.Field(x, z);
        }
        NavMeshBase? mesh = _regions.Find(place.Region.Value);
        if (mesh is null)
            return false;
        mesh.ResolveCell(ref place);
        if (place.Cell is null && place.Region.IsDungeon)
        {
            place.Position.X = (float)(place.Position.X + 1.0);
            place.Position.Z = (float)(place.Position.Z + 1.0);
            mesh.ResolveCell(ref place);
            if (place.Cell is null)
            {
                place.Position.X = (float)(place.Position.X - 2.0);
                mesh.ResolveCell(ref place);
                if (place.Cell is null)
                {
                    place.Position.Z = (float)(place.Position.Z - 2.0);
                    mesh.ResolveCell(ref place);
                    if (place.Cell is null)
                    {
                        place.Position.X = (float)(place.Position.X - 2.0);
                        mesh.ResolveCell(ref place);
                    }
                }
            }
        }
        return place.Cell is not null;
    }

    /// <summary>
    /// The move of <paramref name="current"/> towards <paramref name="next"/> (<c>ResolveMove</c>):
    /// at most 7 mesh steps (a step that ends on an object or a wall goes on from where it ended while
    /// the target is 5 or more units away); a refused move, or a field end outside the region or
    /// without a cell, gives <see cref="NavMoveResult.Refused"/>. <paramref name="next"/> is the place
    /// reached.
    /// </summary>
    /// <param name="mode">Bit 0: a player or COS (the instance hit tests).</param>
    /// <param name="flags">The flags handed to the meshes (1 for the line-of-sight test).</param>
    /// <param name="limit">The edge crossings allowed, null for no limit.</param>
    /// <param name="obj">The game object moving (zone events), <see cref="NoObject"/> or null.</param>
    public NavMoveResult ResolveMove(int mode, int flags, ref NavPlace current, ref NavPlace next, int? limit = null, object? obj = null)
    {
        if (current.Region == next.Region && next.Position == current.Position)
        {
            next = current;
            return NavMoveResult.None;
        }
        CurrentObject = obj;
        _move.Reset(limit ?? int.MaxValue);
        NavPlace from = current;
        if (next.Region != from.Region)
        {
            int dx = next.Region.X - current.Region.X;
            int dz = next.Region.Z - current.Region.Z;
            next.Position.X = (float)(dx * (double)RegionId.Size + next.Position.X);
            next.Position.Z = (float)(dz * (double)RegionId.Size + next.Position.Z);
            next.Region = current.Region;
        }
        if (_move.Limit > 10)
        {
            if ((double)next.Position.X - current.Position.X > RegionId.Size)
                return NavMoveResult.Refused;
            if ((double)next.Position.Z - current.Position.Z > RegionId.Size)
                return NavMoveResult.Refused;
        }
        NavPlace target = next;
        int step = 0;
        NavMoveResult result;
        while (true)
        {
            if (from.Cell is null)
                return NavMoveResult.Refused; // a crash in the original
            NavMeshBase mesh = from.Cell.Mesh;
            NavMeshBase? linked = mesh.LinkedMesh;
            step++;
            next.Cell = from.Cell;
            next.Placement = from.Placement;
            if (linked is not null)
            {
                if (!from.Region.IsDungeon)
                    linked = (from.Placement as MeshInstance)?.Terrain;
                if (linked is null)
                    return NavMoveResult.Refused;
                result = linked.ResolveMove(mode, flags, ref from, ref next, _move);
            }
            else
            {
                result = mesh.ResolveMove(mode, flags, ref from, ref next, _move);
            }
            if ((result & (NavMoveResult.Refused | NavMoveResult.Collided)) != 0)
                break;
            if ((result & (NavMoveResult.OnObject | NavMoveResult.Wall)) == 0)
                break;
            float ddx = target.Position.X - from.Position.X;
            float ddy = target.Position.Y - from.Position.Y;
            float ddz = target.Position.Z - from.Position.Z;
            if (ddy * ddy + ddx * ddx + ddz * ddz < 25.0)
                break;
            // The place reached is the start of the next step towards the target.
            from = next;
            next = target;
            if (next.Region != from.Region)
            {
                int dz = next.Region.Z - from.Region.Z;
                next.Position.X = (float)((next.Region.X - from.Region.X) * (double)RegionId.Size + next.Position.X);
                next.Position.Z = (float)(RegionId.Size * (double)dz + next.Position.Z);
                next.Region = from.Region;
            }
            if (step > 6)
                return NavMoveResult.Refused;
        }
        if ((result & NavMoveResult.Refused) == 0 && !next.Region.IsDungeon)
        {
            if (next.Position.X < RegionId.Size && next.Position.Z < RegionId.Size && next.Position.X >= 0f && next.Position.Z >= 0f)
                return next.Cell is null ? NavMoveResult.Refused : result;
            return NavMoveResult.Refused;
        }
        return result;
    }

    /// <summary>
    /// The line of sight from <paramref name="from"/> to <paramref name="to"/> (<c>CanSee</c>): the
    /// move with flags 1, carried over linked edges up to 6 times; a marked edge blocks unless it is
    /// open or one end stands on an object mesh. <paramref name="from"/> ends at the last link.
    /// </summary>
    public bool CanSee(ref NavPlace from, in NavPlace to)
    {
        if (from.Cell is null || to.Cell is null)
            return false;
        NavPlace destination = to;
        NavMoveResult result;
        int step = 0;
        do
        {
            result = ResolveMove(0, 1, ref from, ref destination);
            if ((result & NavMoveResult.Refused) != 0 || (result & NavMoveResult.CrossedLink) == 0)
                break;
            from = destination;
            destination = to;
        } while (++step < 6);
        if ((result & NavMoveResult.MarkedEdge) == 0)
            return (result & (NavMoveResult.Refused | NavMoveResult.Collided)) == 0;
        return (result & NavMoveResult.MarkedEdgeOpen) != 0 || from.Cell is not { IsTerrain: true } || to.Cell is not { IsTerrain: true };
    }

    /// <summary>
    /// The object cell hit by the segment nearest to <paramref name="from"/>, around the place (the
    /// nine regions of a field place, the block and its list 114 in a dungeon; <c>FindNearestHit</c>).
    /// </summary>
    public bool FindNearestHit(in NavPlace place, Vector3 from, Vector3 to, ref NavPlace result, ref float distance)
    {
        if (place.Region.IsDungeon)
        {
            if (place.Placement is not DungeonBlock block)
                return false;
            result.Region = place.Region;
            return FindNearestBlockHit(block, true, from, to, ref result, ref distance);
        }
        bool found = false;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                var region = RegionId.Field((byte)(place.Region.X + dx), (byte)(place.Region.Z + dz));
                if (GetRegionMesh(region) is not TerrainMesh mesh)
                    continue;
                float offsetX = dx * RegionId.Size, offsetZ = RegionId.Size * dz;
                var localFrom = new Vector3(from.X - offsetX, from.Y, from.Z - offsetZ);
                var localTo = new Vector3(to.X - offsetX, to.Y, to.Z - offsetZ);
                if (mesh.FindNearestObjectHit(localTo, localFrom, ref result, ref distance))
                {
                    found = true;
                    result.Position.X += offsetX;
                    result.Position.Z += offsetZ;
                    result.Region = place.Region;
                }
            }
        }
        return found;
    }

    private static bool FindNearestBlockHit(DungeonBlock block, bool linked, Vector3 from, Vector3 to, ref NavPlace result, ref float distance)
    {
        bool found = false;
        if (block.Mesh?.FindNearestHit(block.ToLocal(from), block.ToLocal(to), out Vector3 hit) is { } cell)
        {
            Vector3 world = block.ToParent(hit);
            float hitDistance = Vector3.Distance(from, world);
            if (hitDistance < distance)
            {
                distance = hitDistance;
                result.Position = world;
                result.Cell = cell;
                found = true;
            }
        }
        if (linked)
        {
            foreach (int index in block.List114)
            {
                if ((uint)index < (uint)block.Owner.Blocks.Length &&
                    FindNearestBlockHit(block.Owner.Blocks[index], false, from, to, ref result, ref distance))
                    found = true;
            }
        }
        return found;
    }

    // ------------------------------------------------------------------------------------------
    // Zones

    /// <summary>
    /// The zone of a code name, made on first use with the position of the first definition of that
    /// name (<c>CreateZoneObject</c>); the flag and zone ID are set every time.
    /// </summary>
    public NavZone CreateZoneObject(uint zoneId, string codeName, uint flag)
    {
        if (!_zones.TryGetValue(codeName, out NavZone? zone))
        {
            zone = new NavZone();
            _zones[codeName] = zone;
            foreach (NavZoneDef def in _zoneDefOrder)
            {
                if (def.Name == codeName)
                {
                    zone.Region = def.Region;
                    zone.Position = def.Position;
                    zone.Radius = def.Radius;
                    break;
                }
            }
        }
        zone.Flag = flag;
        zone.ZoneId = zoneId;
        return zone;
    }

    /// <summary>Sets the flag of the zone of a key (<c>SetObjectValue</c>).</summary>
    public bool SetObjectValue(uint key, uint value)
    {
        if (!_zonesByKey.TryGetValue(key, out NavZone? zone))
            return false;
        zone.Flag = value;
        return true;
    }

    /// <summary>The zone nearest to the place (<c>FindNearestZoneObject</c>).</summary>
    public NavZone? FindNearestZoneObject(in NavPlace place)
    {
        float nearest = RegionId.FarDistance;
        NavZone? found = null;
        foreach (NavZone zone in _zones.Values)
        {
            int dx = zone.Region.X - place.Region.X;
            int dz = zone.Region.Z - place.Region.Z;
            float fx = (float)(dx * (double)RegionId.Size + ((double)zone.Position.X - place.Position.X));
            float fy = zone.Position.Y - place.Position.Y;
            float fz = (float)(dz * (double)RegionId.Size + ((double)zone.Position.Z - place.Position.Z));
            float distance = MathF.Sqrt((float)((double)fy * fy + (double)fx * fx + (double)fz * fz));
            if (distance < (double)nearest)
            {
                nearest = distance;
                found = zone;
            }
        }
        return found;
    }

    /// <summary>
    /// The place moved onto the border of an object zone (<c>Slot28</c>): the nearest point of its
    /// border edges (the instance mesh's outline without), in the instance's region.
    /// </summary>
    public bool ProjectOntoZoneBorder(in NavPlace place, out NavPlace result, NavZone zone)
    {
        result = place;
        MeshInstance? instance = zone.Instance;
        if (instance?.Terrain is null)
            return false;
        RegionId region = instance.Terrain.Region;
        result.Region = region;
        result.Position.X = (float)((place.Region.X - region.X) * (double)RegionId.Size + result.Position.X);
        result.Position.Z = (float)(RegionId.Size * (double)(place.Region.Z - region.Z) + result.Position.Z);
        Vector3 local = instance.ToLocal(result.Position);
        ReadOnlySpan<ObjEdge> edges = zone.BorderEdges ?? (instance.Mesh as ObjectMesh)?.OutlineEdges ?? [];
        ObjectMesh.ProjectOnEdges(local, edges, out Vector3 projected);
        result.Position = instance.ToParent(projected);
        return true;
    }

    /// <summary>
    /// The shared entry of an event name (<c>RegisterObjectInfo</c>): a new name with a rotation suffix
    /// gets the next ID from 0xFFFF0000 and is lower-cased.
    /// </summary>
    internal NavObjectInfo RegisterObjectInfo(string name, uint value)
    {
        if (_objectInfos.TryGetValue(name, out NavObjectInfo? info))
        {
            info.Value = value;
            return info;
        }
        string key = name;
        int degrees = CutRotationSuffix(ref key);
        if (degrees < 0)
        {
            info = new NavObjectInfo(key, 0, 0f, value);
        }
        else
        {
            key = NavText.AsciiLower(key);
            info = new NavObjectInfo(key, _nextObjectId++, (float)(degrees * RadiansPerDegree), value);
        }
        _objectInfos[key] = info;
        return info;
    }

    /// <summary>
    /// Cuts a "_r&lt;digits&gt;" suffix off the name; the degrees, or -1 without the suffix
    /// (<c>CutRotationSuffix</c>; "_r" without digits gives 0, as in the original).
    /// </summary>
    public static int CutRotationSuffix(ref string name)
    {
        int pos = name.Length;
        int value = 0, scale = 1;
        int index = pos - 1;
        char ch;
        while (true)
        {
            if (pos <= 0)
                return -1;
            ch = name[index--];
            if (!char.IsAsciiDigit(ch))
                break;
            value += scale * (ch - '0');
            scale *= 10;
            pos--;
        }
        if (ch != 'r' || pos < 2 || name[index] != '_')
            return -1;
        name = name[..(pos - 2)];
        return value;
    }

    /// <summary>
    /// The zone event of an object mesh event (<c>DispatchZoneEvent</c>): the zone of the event's
    /// key (its ID, else the instance's ID) or of its name goes to the zone callback with the moving
    /// object. The callback's result bits.
    /// </summary>
    internal NavMoveResult DispatchZoneEvent(NavObjectInfo info, bool enter)
    {
        object? obj = CurrentObject;
        if (obj is null || ZoneCallback is null)
            return NavMoveResult.None;
        int enterValue = enter ? 1 : 0;
        bool rotated = false;
        uint key;
        if (info.Id >> 16 == 0xFFFF)
        {
            key = uint.MaxValue;
            rotated = true;
        }
        else if (info.Id != 0)
        {
            key = info.Id;
        }
        else
        {
            key = CurrentInstance is { } instance ? instance.Id : 0x80000000;
        }
        if (!rotated && _zonesByKey.TryGetValue(key, out NavZone? keyed))
        {
            if (ReferenceEquals(obj, NoObject))
                return NoObjectZoneCallback is null ? NavMoveResult.None : (NavMoveResult)NoObjectZoneCallback(keyed, enterValue);
            return (NavMoveResult)ZoneCallback(keyed, enterValue, obj);
        }
        if (!_zones.TryGetValue(info.Name, out NavZone? zone))
            return NavMoveResult.None;
        zone.Name ??= info.Name;
        return (NavMoveResult)ZoneCallback(zone, enterValue, obj);
    }

    /// <summary>
    /// The zone of an instance's event area (<c>RegisterInstanceZone</c>): a rotated event name makes
    /// a zone at the area's centre with its border edges; the "event" pad takes the definition named by
    /// the instance ID and stands at the instance position.
    /// </summary>
    internal void RegisterInstanceZone(TerrainMesh terrain, MeshInstance instance, NavObjectInfo info, NavEventArea area)
    {
        uint key = instance.Id;
        string name;
        if (info.Id != 0)
        {
            key = info.Id;
            name = info.Name;
        }
        else
        {
            if (info.Name is not ("event" or "EVENT") || !_zoneDefs.TryGetValue(key, out NavZoneDef? def))
                return;
            name = def.Name;
        }
        if (!_zones.TryGetValue(name, out NavZone? zone))
            zone = new NavZone();
        zone.Name = name;
        zone.IsObjectZone = true;
        if (info.Id != 0)
        {
            var place = new NavPlace(terrain.Region, instance.ToParent(area.Center));
            NormalizePlace(ref place);
            zone.Region = place.Region;
            zone.Position = place.Position;
            if (area.Edges.Count != 0)
            {
                var edges = new List<ObjEdge>(area.Edges.Count);
                foreach (ObjEdge? edge in area.Edges)
                {
                    if (edge is not null)
                        edges.Add(edge); // a missing side crashes the original
                }
                zone.BorderEdges = [.. edges];
            }
        }
        else
        {
            zone.Region = terrain.Region;
            zone.Position = instance.Position;
        }
        zone.Radius = (float)(instance.Yaw - HalfPi + info.Yaw);
        zone.Instance = instance;
        _zones[name] = zone;
        _zonesByKey[key] = zone;
    }

    // ------------------------------------------------------------------------------------------
    // Move contexts

    /// <summary>A fresh move context (the local contexts of the original's helpers).</summary>
    internal NavMoveContext RentContext(int limit)
    {
        NavMoveContext context = _contexts.Count > 0 ? _contexts.Pop() : new NavMoveContext();
        context.Reset(limit);
        return context;
    }

    internal void ReturnContext(NavMoveContext context) => _contexts.Push(context);
}
