using System.Numerics;
using JmxVsro.NavMesh.Cells;
using JmxVsro.NavMesh.Geometry;
using JmxVsro.NavMesh.IO;
using JmxVsro.NavMesh.Loading;

namespace JmxVsro.NavMesh.Meshes;

/// <summary>
/// The navigation mesh of a dungeon (C++ <c>CRTNavMeshDungeon</c>, a "JMXVDOF 0101" file): blocks,
/// each an object mesh placed by its matrix, with a lookup grid of 200-unit cells, and a coarse
/// grid of 320 x 3200000 x 320 cells the game server uses as dungeon "cells" (its region parts).
/// </summary>
/// <remarks>
/// The game server reaches it through <c>GetRegionNav</c> (the C++ <c>IDungeon</c>); it uses the
/// block / cell counts, the neighbours, the cell positions, the entrances and
/// <see cref="FindCellIndex"/>. The move-normal bookkeeping of the original (<c>m_dwFlags</c> bit 0
/// of the region manager, <c>QueryMove</c>) is off in the server and is not ported.
/// </remarks>
public sealed class DungeonMesh : NavMeshBase
{
    /// <summary>The ID of the instance mesh ("no dungeon"; <c>DUNGEON_ID_NONE</c>).</summary>
    public const ushort NoDungeonId = 0x8001;

    private const float CellSizeXZ = 320f;
    private const float CellSizeY = 3200000f;

    private readonly Dictionary<uint, int[]> _lookup = [];   // SNavDungeonGrid: key -> block indexes
    private readonly List<uint> _cells = [];                  // cell index -> packed coordinate
    private readonly Dictionary<uint, int> _cellIndex = [];   // packed coordinate -> cell index
    private int _sizeX, _sizeY, _sizeZ;

    internal DungeonMesh(NavWorld world) : base(world, NavMeshKind.Dungeon) { }

    /// <summary>The region ID of the dungeon (bit 15 set; <c>m_wDungeonID</c>).</summary>
    public RegionId DungeonId { get; private set; } = new(0x8000);

    public DungeonBlock[] Blocks { get; private set; } = [];

    /// <summary>The box of the dungeon (<c>m_Box</c>): also the origin of both grids.</summary>
    public NavBox Box { get; private set; } = NavBox.Empty;

    public int BlockCount => Blocks.Length;

    /// <summary>The block count of the instance mesh, else the count of grid cells (IDungeon slot 1).</summary>
    public int CellCount => DungeonId.Value == NoDungeonId ? Blocks.Length : _cells.Count;

    /// <summary>
    /// Sets the dungeon ID (sub_998D60); the instance ID drops the cell grid.
    /// </summary>
    internal void SetDungeonId(ushort id)
    {
        DungeonId = new RegionId(id);
        if (id == NoDungeonId)
        {
            _cells.Clear();
            _cellIndex.Clear();
        }
    }

    // ------------------------------------------------------------------------------------------
    // Loading

    /// <summary>
    /// The dungeon file (sub_998DE0): the header, the box, the blocks, the lookup grid, the linked
    /// blocks, then the cell grid over the box (a cell is listed when the box of a block's mesh in
    /// dungeon space overlaps it). False for a bad header or incomplete data.
    /// </summary>
    internal bool Load(ReadOnlySpan<byte> data, MapLoader loader)
    {
        var reader = new NavReader(data);
        Span<byte> signature = stackalloc byte[12];
        Span<uint> header = stackalloc uint[8];
        if (data.Length < 0x2C || !reader.TryReadBytes(signature) || !reader.TryReadArray(header) ||
            !signature[4..12].SequenceEqual("DOF 0101"u8))
            return false;
        DungeonId = new RegionId(0x8000);
        if (header[7] == uint.MaxValue || !reader.Seek(header[7]) || !reader.TryRead(out NavBox box) ||
            header[0] == uint.MaxValue || !reader.Seek(header[0]) || !reader.TryReadUInt32(out uint blockCount) ||
            blockCount > (uint)reader.Remaining / 8)
            return false;
        Box = box;

        var blocks = new List<DungeonBlock>((int)blockCount);
        try
        {
            for (int index = 0; index < blockCount; index++)
            {
                var block = new DungeonBlock(this, index);
                blocks.Add(block);
                if (!block.Load(ref reader))
                    return false;
            }
        }
        finally
        {
            Blocks = [.. blocks];
        }

        if (header[2] != 0)
        {
            if (header[2] == uint.MaxValue || !reader.Seek(header[2]) || !reader.Skip(12) ||
                !reader.TryReadInt32(out int lookupCount))
                return false;
            for (int i = 0; i < lookupCount; i++)
            {
                if (!reader.TryReadUInt32(out uint key) || !TryReadIndexes(ref reader, false, out int[] indexes))
                    return false;
                _lookup.TryAdd(key, indexes); // hash_map::insert keeps the first
            }
        }

        if (header[1] != 0)
        {
            if (header[1] == uint.MaxValue || !reader.Seek(header[1]) || !reader.TryReadInt32(out int count) ||
                count != Blocks.Length)
                return false;
            foreach (DungeonBlock block in Blocks)
            {
                if (!TryReadIndexes(ref reader, false, out int[] linked))
                    return false;
                block.LinkedBlocks = linked;
            }
        }

        // The cell grid over the box.
        float dx = Box.Max.X - Box.Min.X;
        float dy = Box.Max.Y - Box.Min.Y;
        float dz = Box.Max.Z - Box.Min.Z;
        _sizeX = 1 - (int)(dx / -320.0);
        _sizeY = 1 - (int)(dy / -3200000.0);
        _sizeZ = 1 - (int)(dz / -320.0);
        if ((long)_sizeY * _sizeZ * _sizeX > int.MaxValue || _sizeX <= 0 || _sizeY <= 0 || _sizeZ <= 0)
            return false; // assert 591 in the original

        var boxes = new NavBox[Blocks.Length];
        for (int i = 0; i < Blocks.Length; i++)
        {
            DungeonBlock block = Blocks[i];
            block.LoadMesh(loader);
            if (block.Mesh is null)
            {
                for (int j = 0; j < i; j++)
                {
                    if (ReferenceEquals(Blocks[j].Mesh?.LinkedMesh, this))
                        Blocks[j].Mesh!.LinkedMesh = null;
                }
                return false;
            }
            boxes[i] = block.Mesh.GetBoundingBox(block.World);
        }
        for (int z = 0; z < _sizeZ; z++)
        {
            for (int y = 0; y < _sizeY; y++)
            {
                double offsetY = y * 3200000.0;
                double offsetZ = z * 320.0;
                for (int x = 0; x < _sizeX; x++)
                {
                    var min = new Vector3((float)(x * 320.0 + Box.Min.X), (float)(Box.Min.Y + offsetY), (float)(Box.Min.Z + offsetZ));
                    var max = new Vector3((float)(min.X + 320.0), (float)(min.Y + 3200000.0), (float)(min.Z + 320.0));
                    foreach (NavBox blockBox in boxes)
                    {
                        if (blockBox.Max.X < min.X || blockBox.Max.Y < min.Y || blockBox.Max.Z < min.Z ||
                            blockBox.Min.X > max.X || blockBox.Min.Y > max.Y || blockBox.Min.Z > max.Z)
                            continue;
                        uint key = (uint)(z + _sizeZ * (y + x * _sizeY));
                        _cellIndex[key] = _cells.Count;
                        _cells.Add(key);
                        break;
                    }
                }
            }
        }
        return true;
    }

    /// <summary>A DWORD count, then the DWORD indexes (<c>ReadDofIndices</c>); a signed count below 0 is empty.</summary>
    internal static bool TryReadIndexes(ref NavReader reader, bool signedCount, out int[] indexes)
    {
        indexes = [];
        if (!reader.TryReadUInt32(out uint count))
            return false;
        if (signedCount && (int)count < 0)
            count = 0;
        if (count > (uint)reader.Remaining / 4)
            return false;
        var result = new int[count];
        for (int i = 0; i < result.Length; i++)
        {
            reader.TryReadInt32(out result[i]);
        }
        indexes = result;
        return true;
    }

    /// <summary>Gives the block meshes back to the loader's cache (the destructor, sub_998C00).</summary>
    internal void Release(MapLoader loader)
    {
        foreach (DungeonBlock block in Blocks)
            block.ReleaseMesh(loader);
        Blocks = [];
    }

    // ------------------------------------------------------------------------------------------
    // IDungeon

    /// <summary>The entrance block named <paramref name="name"/> (flag bit 0), or null (sub_999A20).</summary>
    public DungeonBlock? FindEntranceBlock(string name)
    {
        foreach (DungeonBlock block in Blocks)
        {
            if (block.IsEntrance && block.Name == name)
                return block;
        }
        return null;
    }

    /// <summary>
    /// The neighbours of a cell (IDungeon slot 5): the linked blocks of a block of the instance
    /// mesh; the listed cells of the 26 around a grid cell, in x, y, z order.
    /// </summary>
    public void GetNeighbors(int cell, List<int> result)
    {
        result.Clear();
        if (DungeonId.Value == NoDungeonId)
        {
            result.AddRange(Blocks[cell].LinkedBlocks);
            return;
        }
        uint packed = _cells[cell];
        uint layer = (uint)_sizeY * (uint)_sizeZ;
        int x = (int)(packed / layer);
        int y = (int)(packed % layer / (uint)_sizeZ);
        int z0 = (int)(packed % layer % (uint)_sizeZ) - 1;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int z = z0;
                for (int dz = -1; dz <= 1; dz++, z++)
                {
                    if (dx == 0 && dy == 0 && dz == 0)
                        continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || z < 0 || nx >= _sizeX || ny >= _sizeY || z >= _sizeZ)
                        continue;
                    uint key = (uint)(z + _sizeZ * (ny + nx * _sizeY));
                    if (_cellIndex.TryGetValue(key, out int index))
                        result.Add(index);
                }
            }
        }
    }

    /// <summary>The position of a block of the instance mesh, else the centre of the grid cell (IDungeon slot 7).</summary>
    public Vector3 GetCellPosition(int cell)
    {
        if (DungeonId.Value == NoDungeonId)
            return Blocks[cell].Position;
        uint packed = _cells[cell];
        uint sizeZ = (uint)_sizeZ;
        uint layer = sizeZ * (uint)_sizeY;
        float x = (float)((int)(packed / layer) * 320.0 + 160.0);
        double y = (int)(packed % layer / sizeZ);
        int z = (int)(packed % layer % sizeZ);
        return new Vector3(Box.Min.X + x, Box.Min.Y + (float)(y * 3200000.0 + 1600000.0), Box.Min.Z + (float)(320.0 * z + 160.0));
    }

    /// <summary>IDungeon slot 8: always 0 in the server.</summary>
    public int GetCellKind(int cell) => 0;

    /// <summary>
    /// The field entrance of an entrance block (IDungeon slot 9, 0x99A3A0): the dungeoninfo.txt
    /// entry of the block's name; null for another block.
    /// </summary>
    public DungeonEntrance? GetBlockEntrance(int block)
    {
        DungeonBlock found = Blocks[block];
        if (!found.IsEntrance)
            return null;
        DungeonInfo? info = World.Loader?.GetDungeonInfo(DungeonId);
        return info is not null && info.Entrances.TryGetValue(found.Name, out DungeonEntrance? entrance) ? entrance : null;
    }

    /// <summary>
    /// The cell index of a dungeon place (sub_99A520): the block index in the instance mesh; else
    /// the listed cell of the offset from the box minimum, 0 when none.
    /// </summary>
    public uint FindCellIndex(in NavPlace place)
    {
        if (DungeonId.Value == NoDungeonId)
            return place.Placement is DungeonBlock block ? (uint)block.Index : uint.MaxValue;
        float fx = place.Position.X - Box.Min.X;
        float fy = place.Position.Y - Box.Min.Y;
        float fz = place.Position.Z - Box.Min.Z;
        int x = (int)(fx / 320.0);
        int y = (int)(fy / -3200000.0);
        int z = (int)(fz / 320.0);
        uint key = (uint)(z - _sizeZ * (y - _sizeY * x));
        return _cellIndex.TryGetValue(key, out int index) ? (uint)index : 0;
    }

    /// <summary>The blocks of the lookup cell of the position (sub_99E220), null below the box or without one.</summary>
    private int[]? FindLookupCell(Vector3 position)
    {
        Vector3 offset = position - Box.Min;
        if (offset.X < 0.0 || offset.Y < 0.0 || offset.Z < 0.0)
            return null;
        uint y = (uint)(long)(offset.Y / 200.0);
        uint z = (uint)(long)(offset.Z / 200.0);
        uint x = (uint)(long)(offset.X / 200.0);
        uint key = x | ((z | (y << 10)) << 10);
        return _lookup.TryGetValue(key, out int[]? blocks) ? blocks : null;
    }

    /// <summary>
    /// Matches every link edge (kind 8) of the block's mesh with the link edges of the blocks of its
    /// list 104, in world space, once per block (sub_9996E0): edge index → (block, edge).
    /// </summary>
    /// <summary>The link edges of every block (<c>AcquireDungeonMesh</c> with init).</summary>
    internal void LinkAllBlockEdges(MapLoader loader)
    {
        foreach (DungeonBlock block in Blocks)
        {
            if (block.Mesh is not null)
                LinkBlockEdges(block, loader);
        }
    }

    private Dictionary<int, (int Block, int Edge)> LinkBlockEdges(DungeonBlock block, MapLoader? loader)
    {
        if (block.EdgeLinks is not null)
            return block.EdgeLinks;
        var links = new Dictionary<int, (int, int)>();
        block.EdgeLinks = links;
        ObjEdge[] edges = block.Mesh!.OutlineEdges;
        for (int e = 0; e < edges.Length; e++)
        {
            ObjEdge edge = edges[e];
            if ((edge.Kind & 8) == 0)
                continue;
            foreach (int otherIndex in block.List104)
            {
                DungeonBlock other = Blocks[otherIndex];
                if (loader is not null)
                    other.LoadMesh(loader);
                if (other.Mesh is null)
                    continue;
                ObjEdge[] otherEdges = other.Mesh.OutlineEdges;
                int match = -1;
                for (int o = 0; o < otherEdges.Length; o++)
                {
                    if ((otherEdges[o].Kind & 8) != 0 && IsSameEdgeInWorld(edge, block.World, otherEdges[o], other.World))
                    {
                        match = o;
                        break;
                    }
                }
                if (match >= 0)
                {
                    links[e] = (otherIndex, (ushort)match);
                    break;
                }
            }
        }
        return links;
    }

    private static bool IsSameEdgeInWorld(ObjEdge edge, in Matrix4x4 world, ObjEdge other, in Matrix4x4 otherWorld)
    {
        Vector3 a0 = Vector3.Transform(edge.Corner0, world), a1 = Vector3.Transform(edge.Corner1, world);
        Vector3 b0 = Vector3.Transform(other.Corner0, otherWorld), b1 = Vector3.Transform(other.Corner1, otherWorld);
        return IsSameEdge(a0, a1, b0, b1);
    }

    /// <summary>
    /// Two edges are the same within 5 units per corner, in either direction (<c>CRTNavMesh::IsSameEdge</c>).
    /// </summary>
    internal static bool IsSameEdge(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
    {
        if (Distance(a0, b0) >= 5.0)
        {
            if (Distance(a0, b1) >= 5.0)
                return false;
            return Distance(a1, b0) < 5.0;
        }
        return Distance(a1, b1) < 5.0;

        static float Distance(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    // ------------------------------------------------------------------------------------------
    // CRTNavMesh slots

    /// <summary>Slot 1: a dungeon has no height of its own (0).</summary>
    public override bool FindHeight(ref Vector3 position) => false;

    /// <summary>
    /// The cell and block of the place from the blocks of its lookup cell: the cell nearest in height
    /// (slot 3, sub_999AA0).
    /// </summary>
    public override void ResolveCell(ref NavPlace place)
    {
        int[]? blocks = FindLookupCell(place.Position);
        if (blocks is null)
            return;
        float best = RegionId.FarDistance;
        Vector3 position = place.Position;
        foreach (int index in blocks)
        {
            if ((uint)index >= (uint)Blocks.Length)
                continue; // .at() throws in the original
            DungeonBlock block = Blocks[index];
            if (World.Loader is { } loader)
                block.LoadMesh(loader);
            if (block.Mesh is null)
                continue;
            Vector3 local = block.ToLocal(position);
            NavCellTri? cell = block.Mesh.FindCell(ref local);
            if (cell is null)
                continue;
            Vector3 world = block.ToParent(local);
            float distance = MathF.Abs(world.Y - position.Y);
            if (best > distance)
            {
                best = distance;
                place.Position = world;
                place.Cell = cell;
                place.Placement = block;
            }
        }
    }

    /// <summary>
    /// The move in the space of the current place's block (slot 2, sub_999CF0): its object mesh moves
    /// the place, the block's circles clip it; a crossed link edge leads into the linked block, an exit
    /// edge out through the block's entrance into the field. Refused when that fails.
    /// </summary>
    internal override NavMoveResult ResolveMove(int mode, int flags, ref NavPlace current, ref NavPlace next, NavMoveContext context)
    {
        World.CurrentInstance = null;
        if (current.Placement is not DungeonBlock block || block.Mesh is null)
            return NavMoveResult.Refused; // a crash in the original
        NavPlace local = current;
        local.Position = block.ToLocal(current.Position);
        next.Position = block.ToLocal(next.Position);
        next.Placement = current.Placement;

        NavMoveResult result = block.Mesh.ResolveMove(mode, flags, ref local, ref next, context);
        if ((result & NavMoveResult.Refused) != 0)
            return result;
        int clip = block.ClipMove(local.Position, ref next.Position);
        if (clip == ClipRefused)
            return NavMoveResult.Refused;
        if (clip == 1)
            result = block.Mesh.ResolveMove(mode, flags, ref local, ref next, context) | NavMoveResult.Collided;
        next.Position = block.ToParent(next.Position);

        if ((result & NavMoveResult.CrossedLink) != 0)
        {
            Dictionary<int, (int Block, int Edge)> links = LinkBlockEdges(block, World.Loader);
            if (links.TryGetValue(context.LinkEdge, out (int Block, int Edge) link))
            {
                DungeonBlock other = Blocks[link.Block];
                Vector3 otherLocal = other.ToLocal(next.Position);
                next.Cell = other.Mesh!.EnterByEdge(link.Edge, ref otherLocal);
                next.Placement = other;
                next.Position = other.ToParent(otherLocal);
                return result;
            }
        }
        else
        {
            if ((result & NavMoveResult.CrossedExit) == 0)
                return result;
            DungeonEntrance? entrance = GetBlockEntrance(block.Index);
            if (entrance is not null)
            {
                next.Position = block.ToLocal(next.Position);
                next.Position = Vector3.Transform(next.Position, entrance.World);
                next.Region = entrance.Region;
                next.Placement = null;
                if (World.ResolveCell(ref next))
                    return result;
            }
        }
        return NavMoveResult.Refused;
    }

    internal const int ClipRefused = 0x10000000;
}

/// <summary>
/// A block of a dungeon (C++ <c>_SDunBlock</c>): an object mesh placed in the dungeon, its circles
/// (round obstacles), its block lists and its entrance name.
/// </summary>
public sealed class DungeonBlock : NavPlacement
{
    private Circle[] _circles = [];

    internal DungeonBlock(DungeonMesh owner, int index)
    {
        Owner = owner;
        Index = index;
    }

    public DungeonMesh Owner { get; }

    /// <summary>The index in <see cref="DungeonMesh.Blocks"/>.</summary>
    public int Index { get; }

    /// <summary>The object mesh name (the key of the loader's cache).</summary>
    public string MeshName { get; private set; } = "";

    /// <summary>The entrance name (with flag bit 0).</summary>
    public string Name { get; private set; } = "";

    public uint Flags { get; private set; }
    public bool IsEntrance => (Flags & 1) != 0;

    public Vector3 Position { get; private set; }
    public float Yaw { get; private set; }
    public NavBox Box { get; private set; }

    /// <summary>The object mesh (loaded on demand from the cache).</summary>
    public ObjectMesh? Mesh { get; private set; }

    public int[] List104 { get; private set; } = [];
    public int[] List114 { get; private set; } = [];
    public int[] LinkedBlocks { get; internal set; } = [];

    /// <summary>The link edges matched with the neighbour blocks (<c>m_pMapE8</c>), built on first use.</summary>
    internal Dictionary<int, (int Block, int Edge)>? EdgeLinks { get; set; }

    /// <summary>
    /// The block record (sub_997780): names, position, rotation, flags, box, the skipped parts, the
    /// lists 104 / 114, the objects (flag 2 makes a circle), the skipped records; then the placement
    /// and the circles moved into block space.
    /// </summary>
    internal bool Load(ref NavReader reader)
    {
        if (!reader.TryReadString(out string meshName) || meshName.Length == 0 || !reader.TryReadString(out string name) ||
            !reader.Skip(4) || !reader.TryReadVector3(out Vector3 position) || !reader.TryReadSingle(out float yaw) ||
            !reader.TryReadUInt32(out uint flags) || !reader.TryRead(out NavBox box) || !reader.Skip(20))
            return false;
        MeshName = meshName;
        Name = name;
        Position = position;
        Yaw = yaw;
        Flags = flags;
        Box = box;
        if (!reader.TryReadByte(out byte has) || (has != 0 && !reader.Skip(16)) ||
            !reader.TryReadByte(out has) || (has != 0 && !reader.Skip(28)) ||
            !SkipSized(ref reader) || !reader.Skip(8) ||
            !DungeonMesh.TryReadIndexes(ref reader, true, out int[] list104) ||
            !DungeonMesh.TryReadIndexes(ref reader, true, out int[] list114))
            return false;
        List104 = list104;
        List114 = list114;

        if (!reader.TryReadUInt32(out uint objectCount) || !reader.TryReadUInt32(out uint circleCount) ||
            circleCount > objectCount || circleCount > (uint)reader.Remaining)
            return false;
        var circles = new Circle[circleCount];
        uint current = 0;
        for (uint i = 0; i < objectCount; i++)
        {
            if (!SkipSized(ref reader) || !SkipSized(ref reader) || !reader.TryReadVector3(out Vector3 center) ||
                !reader.Skip(24) || !reader.TryReadUInt32(out uint objectFlags) || !reader.Skip(4) ||
                !reader.TryReadSingle(out float radiusSq) || ((objectFlags & 4) != 0 && !reader.Skip(4)))
                return false;
            if ((objectFlags & 2) != 0)
            {
                if (current >= circleCount)
                    return false;
                circles[current++] = new Circle(center, radiusSq);
            }
        }
        if (current != circleCount || !reader.TryReadUInt32(out uint skipCount))
            return false;
        for (uint i = 0; i < skipCount; i++)
        {
            if (!SkipSized(ref reader) || !reader.Skip(60))
                return false;
        }

        SetPlacement(position, yaw);
        for (int i = 0; i < circles.Length; i++)
            circles[i] = circles[i] with { Center = ToLocal(circles[i].Center) };
        _circles = circles;
        return true;
    }

    private static bool SkipSized(ref NavReader reader) =>
        reader.TryReadInt32(out int size) && size >= 0 && reader.Skip(size);

    /// <summary>The object mesh from the loader's cache, once (sub_997FE0); linked to the dungeon.</summary>
    internal void LoadMesh(MapLoader loader)
    {
        if (Mesh is not null)
            return;
        Mesh = loader.AcquireObjectMesh(MeshName);
        if (Mesh is not null)
            Mesh.LinkedMesh = Owner;
    }

    internal void ReleaseMesh(MapLoader loader)
    {
        if (Mesh is null)
            return;
        loader.ReleaseObjectMesh(MeshName);
        Mesh = null;
    }

    /// <summary>
    /// The move against the circles, in their order (sub_998440): 0 none is hit;
    /// <see cref="DungeonMesh.ClipRefused"/> the start lies in a circle and the move goes towards its
    /// centre; 1 the end (x / z) moves to the crossing nearer the start.
    /// </summary>
    internal int ClipMove(Vector3 start, ref Vector3 end)
    {
        float endX = end.X, endZ = end.Z;
        double ddx = endX - start.X;
        float dx = (float)ddx;
        float dz = endZ - start.Z;
        foreach (Circle circle in _circles)
        {
            float sx = circle.Center.X - start.X, sz = circle.Center.Z - start.Z;
            float startSq = sz * sz + sx * sx;
            float ex = circle.Center.X - endX, ez = circle.Center.Z - endZ;
            float endSq = ez * ez + ex * ex;
            float moveSq = dz * dz + dx * dx;
            double far = endSq < startSq ? startSq : endSq;
            if (!((double)circle.RadiusSq + moveSq >= far))
                continue;

            bool vertical = dx == 0.0;
            float slope = 0f, intercept = 0f;
            if (!vertical)
            {
                slope = (endZ - start.Z) / dx;
                intercept = start.Z - start.X * slope;
            }
            if (!IntersectLineCircle(vertical, slope, intercept, start.X, circle, out Point2 hit1, out Point2 hit2))
                continue;

            if (circle.RadiusSq > (double)startSq)
            {
                // The start lies in the circle: only a move towards the centre is refused.
                float ox = start.X - circle.Center.X, oz = start.Z - circle.Center.Z;
                if (oz * dz + ox * dx < 0.0)
                    return DungeonMesh.ClipRefused;
                continue;
            }
            float h1x = start.X - hit1.X, h1z = start.Z - hit1.Z;
            float hit1Sq = h1z * h1z + h1x * h1x;
            float h2x = start.X - hit2.X, h2z = start.Z - hit2.Z;
            float hit2Sq = h2z * h2z + h2x * h2x;
            if (!(hit1Sq < moveSq || hit2Sq < moveSq))
                continue;
            Point2 nearer = !(hit1Sq < hit2Sq) ? hit2 : hit1;
            end.X = nearer.X;
            end.Z = nearer.Z;
            return 1;
        }
        return 0;
    }

    /// <summary>The crossings of the line with the circle (sub_998360); hit1 the larger root.</summary>
    private static bool IntersectLineCircle(bool vertical, float slope, float intercept, float lineX, Circle circle,
                                            out Point2 hit1, out Point2 hit2)
    {
        float cx = circle.Center.X, cz = circle.Center.Z, radiusSq = circle.RadiusSq;
        hit1 = hit2 = default;
        if (vertical)
        {
            float ddx = lineX - cx;
            float zSq = radiusSq - ddx * ddx;
            if (zSq < 0f)
                return false;
            float ddz = MathF.Sqrt(zSq);
            hit1 = new Point2(lineX, cz + ddz);
            hit2 = new Point2(lineX, cz - ddz);
            return true;
        }
        float offset = intercept - cz;
        float a = slope * slope + 1f;
        double dOffset = offset;
        double halfB = slope * offset - cx;
        float b = (float)(halfB + halfB);
        float c = (float)(dOffset * dOffset + cx * cx - radiusSq);
        float disc = (float)(b * b - c * (a * 4.0));
        if (disc < 0.0)
            return false;
        float root = MathF.Sqrt(disc);
        double twoA = a + a;
        float x1 = (float)((root - b) / twoA);
        float x2 = (float)((-b - root) / twoA);
        hit1 = new Point2(x1, slope * x1 + intercept);
        hit2 = new Point2(x2, slope * x2 + intercept);
        return true;
    }

    /// <summary>A round obstacle (<c>SDunCircle</c>): the centre (block space) and the square of the radius.</summary>
    private readonly record struct Circle(Vector3 Center, float RadiusSq);
}
