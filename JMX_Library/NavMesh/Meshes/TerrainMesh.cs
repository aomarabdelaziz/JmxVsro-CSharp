using System.Numerics;
using JmxVsro.NavMesh.Cells;
using JmxVsro.NavMesh.Geometry;
using JmxVsro.NavMesh.IO;
using JmxVsro.NavMesh.Loading;
using JmxVsro.NavMesh.Zones;

namespace JmxVsro.NavMesh.Meshes;

/// <summary>
/// The navigation mesh of a field region (C++ <c>CRTNavMeshTerrain</c>, a <c>navmesh\nv_XXXX.nvm</c>
/// file). A region is 1920 x 1920 units: 96 x 96 tiles of 20 units (each names its cell and carries
/// a value), a 97 x 97 height map and 6 x 6 blocks of 320 units with an optional floor height. The
/// objects placed in the region (<see cref="MeshInstance"/>) carry their own object meshes.
/// </summary>
public sealed class TerrainMesh : NavMeshBase
{
    public const int TileCount = 96;
    public const int HeightCount = 97;
    public const int BlockCount = 6;
    private const float TileSize = 20f;

    /// <summary>The clamp of a crossing that leaves the region over a global edge (flt_B462F0 / flt_B45DF8).</summary>
    private const float EdgeMax = 1919.99f;
    private const float EdgeMin = 0.01f;

    private readonly ushort[] _tileCells = new ushort[TileCount * TileCount];
    private readonly uint[] _tileValues = new uint[TileCount * TileCount];
    private readonly float[] _heights = new float[HeightCount * HeightCount];
    private readonly byte[] _blockFlags = new byte[BlockCount * BlockCount];
    private readonly float[] _blockHeights = new float[BlockCount * BlockCount];

    // The tile normals (GetTerrainNormal): computed once per tile, allocated on first use.
    private bool[]? _normalDone;
    private Vector3[]? _normals;

    internal TerrainMesh(NavWorld world, RegionId region) : base(world, NavMeshKind.Terrain)
    {
        Region = region;
    }

    /// <summary>The object instances of the region (<c>m_vecObject</c>).</summary>
    public MeshInstance[] Instances { get; private set; } = [];

    public NavCellQuad[] Cells { get; private set; } = [];

    public TerrainEdge[] GlobalEdges { get; private set; } = [];
    public TerrainEdge[] InternalEdges { get; private set; } = [];

    /// <summary>The DWORD after the cell count of the file (<c>m_dw12058</c>; not read by the server).</summary>
    public uint CellCountExtra { get; private set; }

    /// <summary>The instance a move skips: an event pad tried on the terrain first (<c>m_pSkipInst</c>).</summary>
    private MeshInstance? _skipInstance;

    // ------------------------------------------------------------------------------------------
    // Loading

    /// <summary>
    /// The region behind the 12-byte file header (<c>CRTNavMeshTerrain::Load</c>, sub_99F370): the
    /// object instances with their links, the cells, the global and internal edges (the internal
    /// ones linked here; the global ones by <see cref="NavWorld.VisitMeshes"/>), the tiles, the
    /// heights and the blocks. The tile values get the tile2d.ifo ID of their high word index.
    /// False on incomplete input, a missing object mesh or a bad index.
    /// </summary>
    internal bool Load(ref NavReader reader, MapLoader loader)
    {
        if (!reader.TryReadUInt16(out ushort objectCount))
            return false;
        var instances = new List<MeshInstance>(objectCount);
        Instances = [];
        try
        {
            for (int i = 0; i < objectCount; i++)
            {
                if (!NvmObjectEntry.TryRead(ref reader, out NvmObjectEntry entry))
                    return false;
                MeshInstance? instance = loader.LoadInstance(entry);
                if (instance is null)
                    return false;
                instance.Terrain = this;
                instances.Add(instance);
                if (instance.Mesh.Kind == NavMeshKind.Dungeon)
                {
                    instance.Block?.LoadMesh(loader);
                    if (instance.Block?.Mesh is null)
                        return false;
                }
                else
                {
                    instance.Mesh.LinkedMesh = this;
                }
                if (!reader.TryReadUInt16(out ushort linkCount))
                    return false;
                var links = linkCount == 0 ? [] : new InstanceLink[linkCount];
                for (int j = 0; j < links.Length; j++)
                {
                    if (!reader.TryReadUInt16(out ushort target) || !reader.TryReadUInt16(out ushort targetEdge) ||
                        !reader.TryReadUInt16(out ushort edge))
                        return false;
                    links[j] = new InstanceLink(target, targetEdge, edge);
                }
                instance.Links = links;
            }
        }
        finally
        {
            Instances = [.. instances];
        }

        if (!reader.TryReadInt32(out int cellCount) || cellCount < 0 || cellCount > reader.Remaining / 17 ||
            !reader.TryReadUInt32(out uint extra))
            return false;
        CellCountExtra = extra;
        var cells = new NavCellQuad[cellCount];
        for (int i = 0; i < cellCount; i++)
        {
            if (!reader.TryRead(out Point2 min) || !reader.TryRead(out Point2 max) || !reader.TryReadByte(out byte count))
                return false;
            var cellInstances = count == 0 ? [] : new MeshInstance[count];
            for (int j = 0; j < cellInstances.Length; j++)
            {
                if (!reader.TryReadUInt16(out ushort index) || index >= Instances.Length)
                    return false;
                cellInstances[j] = Instances[index];
            }
            cells[i] = new NavCellQuad(this, i, min, max, cellInstances);
        }
        Cells = cells;

        if (!TryReadEdges(ref reader, isGlobal: true, out TerrainEdge[] globalEdges) ||
            !TryReadEdges(ref reader, isGlobal: false, out TerrainEdge[] internalEdges))
            return false;
        GlobalEdges = globalEdges;
        InternalEdges = internalEdges;
        foreach (TerrainEdge edge in internalEdges)
            edge.LinkInternal();

        for (int i = 0; i < _tileCells.Length; i++)
        {
            if (!reader.TryReadUInt16(out _tileCells[i]) || !reader.Skip(2) || !reader.TryReadUInt32(out _tileValues[i]))
                return false;
        }
        if (!reader.TryReadArray<float>(_heights) || !reader.TryReadBytes(_blockFlags) ||
            !reader.TryReadArray<float>(_blockHeights))
            return false;

        // The high word of a tile value is the index of its tile2d.ifo entry; it becomes the ID.
        ReadOnlySpan<uint> tile2DIds = loader.Tile2DIds;
        for (int i = 0; i < _tileValues.Length; i++)
        {
            int index = (int)(_tileValues[i] >> 16);
            if (index >= tile2DIds.Length)
                return false;
            _tileValues[i] = (_tileValues[i] & 0xFFFF) | (tile2DIds[index] << 16);
        }
        // A cell index of a tile is checked once here instead of at every FindCell (.at in the original).
        foreach (ushort cell in _tileCells)
        {
            if (cell >= cellCount)
                return false;
        }
        return true;
    }

    /// <summary>
    /// The edges of one kind: the 16-byte line, flags, two sides, two cell words; a global edge then
    /// the two region words (<c>NavEdge::Read</c> / <c>NavEdgeGlobal::Read</c>).
    /// </summary>
    private bool TryReadEdges(ref NavReader reader, bool isGlobal, out TerrainEdge[] edges)
    {
        edges = [];
        int recordSize = isGlobal ? 27 : 23;
        if (!reader.TryReadInt32(out int count) || count < 0 || count > reader.Remaining / recordSize)
            return false;
        var result = new TerrainEdge[count];
        for (int i = 0; i < count; i++)
        {
            if (!reader.TryRead(out Segment2 segment) || !reader.TryReadByte(out byte flags) ||
                !reader.TryReadByte(out byte sideA) || !reader.TryReadByte(out byte sideB) ||
                !reader.TryReadUInt16(out ushort cellA) || !reader.TryReadUInt16(out ushort cellB))
                return false;
            ushort regionA = RegionId.None, regionB = RegionId.None;
            if (isGlobal && (!reader.TryReadUInt16(out regionA) || !reader.TryReadUInt16(out regionB)))
                return false;
            // A border edge has no second cell (0xFFFF, side 0xFF); a global edge's second cell lies in the next region.
            bool linksB = !isGlobal && (flags & 3) == 0;
            if (cellA >= Cells.Length || sideA > 3 || (linksB && (cellB >= Cells.Length || sideB > 3)))
                return false;
            result[i] = new TerrainEdge(this, isGlobal, new EdgeLine(segment), flags, sideA, sideB, cellA, cellB,
                                        new RegionId(regionA), new RegionId(regionB));
        }
        edges = result;
        return true;
    }

    /// <summary>Links every global edge (<c>LinkEdges(0)</c>, from <see cref="NavWorld.VisitMeshes"/>).</summary>
    internal void LinkGlobalEdges()
    {
        foreach (TerrainEdge edge in GlobalEdges)
            edge.LinkGlobal(World);
    }

    /// <summary>Every cell drops its links of global edges (<c>RemoveNonInternalCellEdges</c>, sub_99F320).</summary>
    internal void RemoveNonInternalCellEdges()
    {
        foreach (NavCellQuad cell in Cells)
            cell.RemoveNonInternalEdges();
    }

    /// <summary>
    /// Gives the object instances back to the loader (<c>ResetForPool(0)</c>, sub_99F130): an object
    /// mesh linked to this region is unlinked first.
    /// </summary>
    internal void Release(MapLoader loader)
    {
        foreach (MeshInstance instance in Instances)
        {
            if (ReferenceEquals(instance.Mesh.LinkedMesh, this))
                instance.Mesh.LinkedMesh = null;
            loader.ReleaseInstance(instance);
        }
        Instances = [];
        Cells = [];
        GlobalEdges = [];
        InternalEdges = [];
    }

    // ------------------------------------------------------------------------------------------
    // Queries

    /// <summary>
    /// The height of the triangle pair of the tile at x / z into Y (the diagonal flips per tile like
    /// a checkerboard); a block with flag bit 1 raises it to the block height (slot 1, 0x9A1150).
    /// Always true.
    /// </summary>
    public override bool FindHeight(ref Vector3 position)
    {
        int x = (int)(position.X / 20.0);
        int z = (int)(position.Z / 20.0);
        int index = x + HeightCount * z;
        float u = (float)((position.X - x * 20.0) / 20.0);
        float v = (float)((position.Z - z * 20.0) / 20.0);
        float h00 = _heights[index];
        float h01 = _heights[index + HeightCount];
        float h11 = _heights[index + HeightCount + 1];
        float h10 = _heights[index + 1];
        double du = u, dv = v;
        double a, b;
        if (x % 2 == z % 2)
        {
            if (dv < du)
            {
                a = (1.0 - du) * (h00 - h10);
                b = dv * (h11 - h10) + h10;
            }
            else
            {
                b = dv * (h01 - h00) + h00;
                a = du * (h11 - h01);
            }
        }
        else if (1.0 - dv < du)
        {
            a = (1.0 - du) * (h01 - h11) + h10;
            b = dv * (h11 - h10);
        }
        else
        {
            a = (1.0 - du) * (h00 - h10);
            b = dv * (h01 - h00) + h10;
        }
        position.Y = (float)(a + b);
        int block = BlockCount * (z / 16) + x / 16;
        if ((uint)block < (uint)_blockFlags.Length && (_blockFlags[block] & 2) != 0 && _blockHeights[block] > position.Y)
            position.Y = _blockHeights[block];
        return true;
    }

    /// <summary>
    /// The value of the tile at x / z (sub_99F820): bit 0 blocked; the high word the tile2d.ifo ID.
    /// </summary>
    /// <remarks>The original reads past the tiles for a position outside the region; this gives 0.</remarks>
    public uint GetTileValue(Vector3 position)
    {
        int index = (int)(position.X / 20.0) + TileCount * (int)(position.Z / 20.0);
        return (uint)index < (uint)_tileValues.Length ? _tileValues[index] : 0;
    }

    /// <summary>
    /// The cell of the tile when x and z lie in 0 .. 1920, with Y set by <see cref="FindHeight"/>
    /// (sub_99FF00); null outside.
    /// </summary>
    public NavCellQuad? FindCell(ref Vector3 position)
    {
        if (!(0.0 <= position.X) || !(position.X < RegionId.Size) || !(0.0 <= position.Z) || !(position.Z < RegionId.Size))
            return null;
        int index = (int)(position.X / TileSize) + (int)(position.Z / TileSize) * TileCount;
        ushort cell = _tileCells[index];
        FindHeight(ref position);
        return Cells[cell];
    }

    /// <summary>The object instance of the ID (sub_99FBB0), null without one.</summary>
    public MeshInstance? FindObject(uint id)
    {
        foreach (MeshInstance instance in Instances)
        {
            if (instance.Id == id)
                return instance;
        }
        return null;
    }

    /// <summary>
    /// The normal of the terrain triangle of the tile at x / z (sub_99F860; computed once per tile
    /// from the height map; the second triangle when the fraction of z is below the fraction of x);
    /// up on a block with flag bit 1 whose height equals Y.
    /// </summary>
    public Vector3 GetTerrainNormal(Vector3 position)
    {
        _normalDone ??= new bool[TileCount * TileCount];
        _normals ??= new Vector3[TileCount * TileCount * 2];
        int x = (int)(position.X / 20.0);
        int z = (int)(position.Z / 20.0);
        int block = x / 16 + BlockCount * (z / 16);
        if ((uint)block < (uint)_blockFlags.Length && (_blockFlags[block] & 2) != 0 && _blockHeights[block] == position.Y)
            return Vector3.UnitY;

        int tile = x + TileCount * z;
        float fracX = (float)((position.X - x * 20.0) / 20.0);
        float fracZ = (float)((position.Z - z * 20.0) / 20.0);
        bool second = fracZ < (double)fracX;
        if (_normalDone[tile])
            return _normals[tile * 2 + (second ? 1 : 0)];

        _normalDone[tile] = true;
        int height = x + HeightCount * z;
        float h00 = _heights[height];
        float h01 = _heights[height + HeightCount];
        float h11 = _heights[height + HeightCount + 1];
        float h10 = _heights[height + 1];
        const float dx = 20f, zero = 0f, dz = -20f;

        float a = h11 - h01, b = h00 - h01;
        var n0 = new Vector3((float)(dz * a - b * 0.0), (float)(0.0 * zero - dz * dx), dx * b - zero * a);
        float c = h00 - h10, d = h11 - h10;
        var n1 = new Vector3(dx * c - d * zero, (float)(zero * 0.0 - dx * dz), (float)(dz * d - 0.0 * c));
        _normals[tile * 2] = NavMath.NormalizeOrZero(n0);
        _normals[tile * 2 + 1] = NavMath.NormalizeOrZero(n1);
        return _normals[tile * 2 + (second ? 1 : 0)];
    }

    /// <summary>
    /// The object hit nearest to <paramref name="from"/> on the segment (region space), nearer than
    /// <paramref name="distance"/> (<c>FindNearestObjectHit</c>, sub_9A1310).
    /// </summary>
    public bool FindNearestObjectHit(Vector3 to, Vector3 from, ref NavPlace result, ref float distance)
    {
        bool found = false;
        foreach (MeshInstance instance in Instances)
        {
            ObjectMesh? mesh = instance.CellMesh;
            if (mesh is null)
                continue;
            NavCellTri? cell = mesh.FindNearestHit(instance.ToLocal(from), instance.ToLocal(to), out Vector3 hit);
            if (cell is null)
                continue;
            Vector3 world = instance.ToParent(hit);
            float hitDistance = Vector3.Distance(from, world);
            if (hitDistance < distance)
            {
                distance = hitDistance;
                result.Position = world;
                result.Cell = cell;
                found = true;
            }
        }
        return found;
    }

    // ------------------------------------------------------------------------------------------
    // The cell of a place

    /// <summary>
    /// The cell of the tile, or the cell of an object instance over it nearer in height; Y the height
    /// found. A blocked tile (value bit 0) gives no cell (slot 3, 0x99FD90).
    /// </summary>
    /// <remarks>
    /// As in the original, every instance's search starts from the height the previous hit left in
    /// the place.
    /// </remarks>
    public override void ResolveCell(ref NavPlace place)
    {
        World.CurrentTerrain = this;
        float originalY = place.Position.Y;
        Vector3 saved = place.Position;
        NavCellQuad? cell = FindCell(ref saved);
        place.Cell = cell;
        place.Placement = null;
        if (cell is null)
            return;
        float bestDy = saved.Y - originalY;
        foreach (MeshInstance instance in cell.Instances)
        {
            NavCellTri? hit = instance.FindCell(ref place.Position);
            if (hit is null)
                continue;
            float dy = place.Position.Y - originalY;
            if (MathF.Abs(dy) < MathF.Abs(bestDy))
            {
                bestDy = dy;
                place.Cell = hit;
                place.Placement = instance;
            }
        }
        if (place.Placement is null)
            place.Position = saved;
        place.Position.Y = bestDy + originalY;
        if (place.Placement is null && (GetTileValue(place.Position) & 1) != 0)
            place.Cell = null;
    }

    // ------------------------------------------------------------------------------------------
    // Event areas (zones of the object instances)

    /// <summary>
    /// The event areas of the instance's object mesh by event index (<c>CollectEventAreas</c>,
    /// sub_9A15C0): every cell with an event kind adds to the area of its index. The name "event"
    /// makes the area the instance position without edges; otherwise the first cell sets the centre
    /// (its centroid) and its sides, each further cell averages the centre with its centroid and
    /// toggles its sides (shared sides cancel out, the border stays).
    /// </summary>
    internal static NavEventArea?[] CollectEventAreas(MeshInstance instance, ObjectMesh mesh)
    {
        var areas = new NavEventArea?[64];
        foreach (NavCellTri cell in mesh.Cells)
        {
            byte eventByte = cell.Event;
            if (eventByte >> 6 == 0)
                continue;
            int index = eventByte & 0x3F;
            if ((uint)index >= (uint)mesh.EventNames.Length)
                continue; // .at() throws in the original
            string name = mesh.EventNames[index];
            if (name is "event" or "EVENT")
            {
                areas[index] = new NavEventArea(instance.Position);
                continue;
            }

            NavTriangle triangle = cell.Triangle;
            Vector3 center = new(
                (float)((triangle.V0.X + triangle.V1.X + triangle.V2.X) / 3.0),
                (float)((triangle.V0.Y + triangle.V1.Y + triangle.V2.Y) / 3.0),
                (float)((triangle.V0.Z + triangle.V1.Z + triangle.V2.Z) / 3.0));
            NavEventArea? area = areas[index];
            if (area is null)
            {
                area = new NavEventArea(center);
                for (int i = 0; i < 3; i++)
                    area.AddEdge(cell.GetSide(i));
                areas[index] = area;
            }
            else
            {
                area.Center = new Vector3(
                    (float)((area.Center.X + center.X) * 0.5),
                    (float)((area.Center.Y + center.Y) * 0.5),
                    (float)(0.5 * (area.Center.Z + center.Z)));
                for (int i = 0; i < 3; i++)
                    area.ToggleEdge(cell.GetSide(i));
            }
        }
        return areas;
    }

    /// <summary>
    /// Every object instance's event areas become zones of the world
    /// (<see cref="NavWorld.RegisterInstanceZone"/>; slot 4, 0x9A1BF0).
    /// </summary>
    internal override void Activate()
    {
        foreach (MeshInstance instance in Instances)
        {
            if (instance.Mesh is not ObjectMesh mesh)
                continue;
            NavEventArea?[] areas = CollectEventAreas(instance, mesh);
            for (int index = 0; index < areas.Length; index++)
            {
                NavEventArea? area = areas[index];
                if (area is null || index >= mesh.Events.Length)
                    continue;
                area.SortEdges();
                World.RegisterInstanceZone(this, instance, mesh.Events[index], area);
            }
        }
    }

    // ------------------------------------------------------------------------------------------
    // Moves

    /// <summary>
    /// The move inside an instance's object mesh, in its space (<c>MoveInInstance</c>, sub_9A0030).
    /// A failed move restores both positions (with <paramref name="restore"/> for an object mesh); a
    /// move over a linked outline edge enters the linked instance; a place that leaves the region
    /// takes the next region's mesh and the same instance there; a place off the object meshes takes
    /// the terrain cell (a blocked tile refuses).
    /// </summary>
    internal NavMoveResult MoveInInstance(ref NavPlace current, MeshInstance instance, int mode, bool restore,
                                          int flags, ref NavPlace next, NavMoveContext context)
    {
        Vector3 currentSaved = current.Position;
        Vector3 nextSaved = next.Position;
        current.Position = instance.ToLocal(currentSaved);
        next.Position = instance.ToLocal(nextSaved);
        World.CurrentInstance = instance;

        NavMoveResult result;
        if (instance.Mesh is DungeonMesh dungeon)
        {
            // A dungeon instance: its block's object mesh resolves the move; a failed move always restores.
            ObjectMesh? blockMesh = instance.Block?.Mesh;
            result = blockMesh is null ? NavMoveResult.None : blockMesh.ResolveMove(mode, flags, ref current, ref next, context);
            if (result == NavMoveResult.None)
            {
                current.Position = currentSaved;
                next.Position = nextSaved;
                return NavMoveResult.None;
            }
            if ((result & NavMoveResult.CrossedExit) == 0)
            {
                next.Position = instance.ToParent(next.Position);
                next.Placement = null;
                return NavMoveResult.Refused;
            }
            next.Region = dungeon.DungeonId;
            next.Position = instance.Block!.ToParent(next.Position);
            next.Placement = instance.Block;
            return result;
        }

        result = instance.Mesh.ResolveMove(mode, flags, ref current, ref next, context);
        if ((result & NavMoveResult.MarkedEdge) != 0)
            World.EdgeHit = instance.ToParent(World.EdgeHit);
        if (result == NavMoveResult.None && restore)
        {
            current.Position = currentSaved;
            next.Position = nextSaved;
            return NavMoveResult.None;
        }
        // The current place stays in the instance's space from here on (as in the original).
        if ((result & NavMoveResult.OnObject) != 0)
            next.Placement = instance;
        next.Position = instance.ToParent(next.Position);

        if ((result & NavMoveResult.CrossedLink) != 0)
        {
            // Over the outline edge context.LinkEdge: its link names the instance and edge where the move goes on.
            int edge = context.LinkEdge;
            if (edge is < 0 or >= 0xFFFF)
                return NavMoveResult.Refused;
            InstanceLink found = default;
            bool linked = false;
            foreach (InstanceLink candidate in instance.Links)
            {
                if (candidate.Edge == edge)
                {
                    found = candidate;
                    linked = true;
                    break;
                }
            }
            if (!linked)
                return NavMoveResult.Refused;
            if (found.TargetInstance == 0xFFFF || found.TargetInstance >= Instances.Length)
                return NavMoveResult.Refused;
            MeshInstance target = Instances[found.TargetInstance];
            Vector3 local = target.ToLocal(next.Position);
            if (target.Mesh is ObjectMesh targetMesh && found.TargetEdge < targetMesh.OutlineEdges.Length)
                next.Cell = targetMesh.EnterByEdge(found.TargetEdge, ref local);
            // A dungeon target asserts in the original (line 507) and keeps the cell.
            next.Position = target.ToParent(local);
            next.Placement = target;
            instance = target;
        }

        TerrainMesh terrain = this;
        bool onTerrain = false;
        if (RegionId.StepOnce(ref next.Position, ref next.Region))
        {
            // The place left the region: the next region's mesh, and the same instance (by its ID) there.
            if (World.GetRegionMesh(next.Region) is not TerrainMesh nextTerrain)
                return NavMoveResult.Refused;
            terrain = nextTerrain;
            if (next.Cell is null)
            {
                onTerrain = true;
            }
            else
            {
                MeshInstance? other = terrain.FindObject(instance.Id);
                if (other is null)
                    return NavMoveResult.Refused;
                Vector3 before = next.Position;
                NavCellTri? otherCell = other.FindCell(ref next.Position);
                next.Cell = otherCell;
                if (otherCell is null)
                    return other.ContainsPoint(next.Position) != false ? NavMoveResult.Refused : NavMoveResult.OffMesh;
                if ((before - next.Position).LengthSquared() > 1f)
                    return NavMoveResult.Refused;
                next.Placement = other;
            }
        }
        if (!onTerrain && next.Cell is { IsTerrain: false })
            return result;
        if ((terrain.GetTileValue(next.Position) & 1) != 0)
            return NavMoveResult.Refused;
        terrain.FindHeight(ref next.Position);
        next.Cell = terrain.FindCell(ref next.Position);
        next.Placement = null;
        return result;
    }

    /// <summary>
    /// The move <paramref name="from"/> → <paramref name="to"/> hits one of the instances over the
    /// cell of <paramref name="from"/> (<paramref name="skip"/> excepted; sub_9A05A0).
    /// </summary>
    internal bool HitsCellInstance(in NavPlace to, in NavPlace from, int mode, MeshInstance? skip)
    {
        if (from.Cell is not NavCellQuad cell)
            return false;
        NavMoveContext context = World.RentContext(int.MaxValue);
        try
        {
            foreach (MeshInstance instance in cell.Instances)
            {
                if (ReferenceEquals(instance, skip))
                    continue;
                NavPlace fromCopy = from;
                NavPlace toCopy = to;
                if (MoveInInstance(ref fromCopy, instance, mode, true, 1, ref toCopy, context) != NavMoveResult.None)
                    return true;
            }
            return false;
        }
        finally
        {
            World.ReturnContext(context);
        }
    }

    /// <summary>
    /// The move over the cells of the region (slot 2, 0x9A0710). A pass: the instances over the cell
    /// of <paramref name="current"/> try the move; the hit whose end lies nearest wins. Then the end
    /// inside the cell takes the cell; else the segment against the cell's sides: none — the end
    /// moves short of the start; the next cell; a border edge — the end stops in the cell; an
    /// internal edge — the start moves into the next cell and the pass starts again; a global edge
    /// — the next region's mesh resolves the rest.
    /// </summary>
    internal override NavMoveResult ResolveMove(int mode, int flags, ref NavPlace current, ref NavPlace next, NavMoveContext context)
    {
        World.CurrentTerrain = this;
        NavMoveResult best = NavMoveResult.None;
        if (current.Placement is null)
        {
            while (true)
            {
                NavPlace start = current;
                NavPlace end = next;
                best = NavMoveResult.None;
                float bestDistance = 0f;
                if (start.Cell is not NavCellQuad startCell)
                    return NavMoveResult.Refused; // a null cell crashes the original
                foreach (MeshInstance instance in startCell.Instances)
                {
                    if (ReferenceEquals(_skipInstance, instance))
                        continue;
                    NavPlace currentTry = start;
                    NavPlace nextTry = end;
                    NavMoveResult result = MoveInInstance(ref currentTry, instance, mode, true, flags, ref nextTry, context);
                    if (result is NavMoveResult.None or NavMoveResult.OffMesh)
                        continue;
                    float dx = start.Position.X - nextTry.Position.X;
                    float dy = start.Position.Y - nextTry.Position.Y;
                    float dz = start.Position.Z - nextTry.Position.Z;
                    float distance = dx * dx + dy * dy + dz * dz;
                    if (best != NavMoveResult.None && !(distance < bestDistance))
                        continue;
                    bestDistance = distance;
                    next = nextTry;
                    best = result;
                    current = currentTry;
                }
                if (best != NavMoveResult.None)
                {
                    if ((best & NavMoveResult.Refused) != 0 || (best & NavMoveResult.Collided) == 0 || (mode & 1) == 0)
                        return best;
                    if (HitsCellInstance(next, start, mode, null))
                        return NavMoveResult.Refused;
                    current = start;
                }

                next.Placement = null;
                var cell = (NavCellQuad)current.Cell!;
                if (cell.Min.X <= next.Position.X && cell.Max.X > next.Position.X &&
                    cell.Min.Z <= next.Position.Z && cell.Max.Z > next.Position.Z)
                {
                    next.Cell = cell;
                    FindHeight(ref next.Position);
                    return best;
                }

                var line = new Segment2(Point2.From(current.Position), Point2.From(next.Position));
                int cross = cell.CrossEdge(line, out NavCellQuad? nextCell, out TerrainEdge? edge, out Point2 crossing);
                if (cross == 0)
                {
                    Point2 stepped = cell.StepTowardCenter(Point2.From(current.Position));
                    next.Position.X = stepped.X;
                    next.Position.Z = stepped.Z;
                    FindHeight(ref next.Position);
                    next.Cell = current.Cell;
                    return best;
                }
                if (cross == 1)
                {
                    next.Cell = cell; // CrossEdge leaves the caller's cell when it answers 1
                    return best;
                }

                if (context.Limit == 0)
                    return NavMoveResult.OutOfCrossings;
                context.Limit--;
                if (edge!.IsBorder)
                {
                    // A border edge: the end stays in the cell, short of the edge.
                    Point2 stepped = cell.StepTowardCenter(crossing);
                    next.Position.X = stepped.X;
                    next.Position.Z = stepped.Z;
                    next.Cell = current.Cell;
                    if (HitsCellInstance(next, current, mode, null))
                        next.Position = current.Position;
                    else
                        FindHeight(ref next.Position);
                    return NavMoveResult.Collided;
                }
                if (edge.IsGlobal)
                    return CrossGlobalEdge(mode, flags, ref current, ref next, context, nextCell, crossing);

                // An internal edge: the start moves into the next cell and the pass starts again.
                if (nextCell is null)
                    return NavMoveResult.Refused;
                Point2 entered = nextCell.StepTowardCenter(crossing);
                current.Position.X = entered.X;
                current.Position.Z = entered.Z;
                if ((mode & 1) != 0 && HitsCellInstance(current, start, mode, _skipInstance))
                    return NavMoveResult.Refused;
                current.Cell = nextCell;
                if (current.Placement is not null)
                    break;
            }
        }

        // The current place lies on an object instance.
        var placed = (MeshInstance)current.Placement!;
        if (placed.Mesh is not ObjectMesh { IsEventPad: true })
            return MoveInInstance(ref current, placed, mode, false, flags, ref next, context);

        // An event pad: the move is first tried on the terrain under it (the pad skipped, a copy of
        // the context); a refused or colliding move stops here.
        NavPlace from = current;
        NavPlace to = next;
        from.Cell = FindCell(ref from.Position);
        from.Placement = null;
        if (from.Cell is null)
            return NavMoveResult.Refused; // a null cell crashes the original
        NavMoveContext copy = context.Clone();
        _skipInstance = placed;
        NavMoveResult terrainResult;
        try
        {
            terrainResult = ResolveMove(mode, flags, ref from, ref to, copy);
        }
        finally
        {
            _skipInstance = null;
        }
        if ((terrainResult & (NavMoveResult.Refused | NavMoveResult.Collided)) != 0)
            return NavMoveResult.Refused;
        return MoveInInstance(ref current, placed, mode, false, flags, ref next, context);
    }

    /// <summary>The global-edge branch of <see cref="ResolveMove"/>: the next region's mesh resolves the rest.</summary>
    private NavMoveResult CrossGlobalEdge(int mode, int flags, ref NavPlace current, ref NavPlace next,
                                          NavMoveContext context, NavCellQuad? nextCell, Point2 crossing)
    {
        current.Position.X = crossing.X;
        current.Position.Z = crossing.Z;
        if (nextCell is null)
            return NavMoveResult.Refused;
        RegionId nextRegion = nextCell.Mesh.Region;
        RegionId currentRegion = current.Cell!.Mesh.Region;
        float offsetX = (float)((nextRegion.X - currentRegion.X) * (double)RegionId.Size);
        float offsetZ = (float)(RegionId.Size * (double)(nextRegion.Z - currentRegion.Z));
        if (MathF.Abs(offsetX) > 1f)
            crossing.X = ClampGlobalCross(crossing.X);
        if (MathF.Abs(offsetZ) > 1f)
            crossing.Z = ClampGlobalCross(crossing.Z);
        NavPlace target = next;
        Point2 stepped = nextCell.StepTowardCenter(crossing);
        next.Position.X = stepped.X;
        next.Position.Z = stepped.Z;
        next.Cell = nextCell;
        next.Region = nextRegion;
        if (nextRegion != target.Region)
            ShiftToRegion(ref target, nextRegion);
        if (World.GetRegionMesh(nextRegion) is not TerrainMesh nextMesh)
            return NavMoveResult.NoNextMesh;
        if ((mode & 1) != 0)
        {
            NavPlace from = current;
            from.Cell = nextCell;
            if (from.Region != next.Region)
                ShiftToRegion(ref from, next.Region);
            if (nextMesh.HitsCellInstance(next, from, mode, null))
                return NavMoveResult.Refused;
        }
        NavMoveResult result = nextMesh.ResolveMove(mode, flags, ref next, ref target, context);
        next = target;
        return result;
    }

    /// <summary>One coordinate of a global crossing: at or past the far side 0, at or below 0.01 the far side.</summary>
    private static float ClampGlobalCross(float value)
    {
        if (value < (double)EdgeMax)
            return value <= EdgeMin ? EdgeMax : value;
        return 0f;
    }

    /// <summary>x / z move by whole regions from the place's region to <paramref name="region"/>, which it takes.</summary>
    private static void ShiftToRegion(ref NavPlace place, RegionId region)
    {
        int dx = place.Region.X - region.X;
        int dz = place.Region.Z - region.Z;
        place.Region = region;
        place.Position.X = (float)(dx * (double)RegionId.Size + place.Position.X);
        place.Position.Z = (float)(RegionId.Size * dz + place.Position.Z);
    }
}
