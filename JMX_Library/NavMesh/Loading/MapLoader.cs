using System.Buffers.Binary;
using System.Numerics;
using JmxVsro.NavMesh.Geometry;
using JmxVsro.NavMesh.IO;
using JmxVsro.NavMesh.Meshes;

namespace JmxVsro.NavMesh.Loading;

/// <summary>A field entrance of a dungeon (C++ <c>SDungeonEnterPos</c>): the objext.ifo object placed in the field.</summary>
public sealed record DungeonEntrance(RegionId Region, float Angle, Vector3 Position, Matrix4x4 World, Matrix4x4 InverseWorld);

/// <summary>A dungeon of dungeon\dungeoninfo.txt (C++ <c>SDungeonInfo</c>).</summary>
public sealed class DungeonInfo
{
    internal DungeonInfo(RegionId id, string dofName)
    {
        Id = id;
        DofName = dofName;
    }

    /// <summary>The region ID of the dungeon (bit 15 set).</summary>
    public RegionId Id { get; }

    /// <summary>The lower-cased .dof name (the key of the object mesh cache).</summary>
    public string DofName { get; }

    /// <summary>The entrances by name (the second name of their objext.ifo entry).</summary>
    public Dictionary<string, DungeonEntrance> Entrances { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The loader of the navigation files (C++ <c>CMapLoader</c>): the tables of navmesh\ (mapinfo.mfo,
/// object.ifo, objext.ifo, tile2d.ifo) and dungeon\dungeoninfo.txt, the region meshes, the object
/// instances and the cache of object / dungeon meshes by name.
/// </summary>
/// <remarks>
/// Not ported: the resource-mesh simplifier (<c>m_by2088</c>, never on in the server), the list of
/// missing resource files and the event object markers (client tools only).
/// </remarks>
public sealed class MapLoader
{
    private const int MaxUnusedObjectMeshes = 1024;

    private readonly NavWorld _world;
    private readonly NavFileSystem _files;
    private readonly Vector2[] _directions = new Vector2[256];
    private readonly byte[] _regionBits = new byte[0x2000];
    private readonly List<(string Name, uint Id)> _objects = [];
    private readonly Dictionary<uint, (string Name1, string Name2)> _objectExt = [];
    private readonly List<uint> _tile2DIds = [];
    private readonly Dictionary<ushort, DungeonInfo> _dungeons = [];
    private readonly Dictionary<string, DungeonInfo> _dungeonsByName = new(StringComparer.Ordinal);
    private readonly MeshCache<string, NavMeshBase> _meshCache;
    private uint[] _tile2DIdArray = [];
    private short _mapWidth, _mapHeight;

    internal MapLoader(NavWorld world, NavFileSystem files)
    {
        _world = world;
        _files = files;
        _meshCache = new MeshCache<string, NavMeshBase>(LoadObjectMesh, UnloadObjectMesh, MaxUnusedObjectMeshes, StringComparer.Ordinal);
    }

    public NavFileSystem Files => _files;

    /// <summary>The tile2d.ifo IDs by index.</summary>
    public ReadOnlySpan<uint> Tile2DIds => _tile2DIdArray;

    public int ObjectCount => _objects.Count;
    public int CachedMeshCount => _meshCache.Count;

    // ------------------------------------------------------------------------------------------
    // Initialize

    /// <summary>
    /// The direction table, mapinfo.mfo and the tables (<c>Initialize</c> / <c>LoadTables</c>); on
    /// failure everything is cleared.
    /// </summary>
    internal bool Initialize()
    {
        Clear();
        for (int i = 0; i < 256; i++)
        {
            float angle = (float)(i * 0.024543600156903267);
            _directions[i] = new Vector2((float)Math.Cos(angle), (float)-Math.Sin(angle));
        }
        bool loaded = LoadMapInfo() && LoadObjectInfo() && LoadObjectExtInfo() && LoadTile2D() && LoadDungeonInfo();
        if (!loaded)
            Clear();
        return loaded;
    }

    /// <summary>Unloads the unused meshes and empties the tables (<c>Clear</c>).</summary>
    internal void Clear()
    {
        _meshCache.FlushUnused();
        _dungeons.Clear();
        _dungeonsByName.Clear();
        _objects.Clear();
        _objectExt.Clear();
        _tile2DIds.Clear();
        _tile2DIdArray = [];
        _mapWidth = _mapHeight = 0;
        Array.Clear(_regionBits);
    }

    private bool LoadMapInfo()
    {
        using NavFile? file = _files.Open(@"navmesh\mapinfo.mfo");
        if (file is null)
            return false;
        NavReader reader = file.CreateReader();
        return reader.Skip(12) && reader.TryRead(out _mapWidth) && reader.TryRead(out _mapHeight) && reader.Skip(8) &&
               reader.TryReadBytes(_regionBits);
    }

    /// <summary>The lines after the 12-byte header of an .ifo file; the first gives the count.</summary>
    private static bool TryOpenIfo(NavFile? file, out NavTextLines lines, out int expected)
    {
        lines = default;
        expected = -1;
        if (file is null || file.Length <= 12)
            return false;
        lines = new NavTextLines(file.Data[12..]);
        expected = lines.TryNext(out NavTextLine countLine) ? countLine.ReadCount() : -1;
        return expected >= 0;
    }

    private bool LoadObjectInfo()
    {
        using NavFile? file = _files.Open(@"navmesh\object.ifo");
        if (!TryOpenIfo(file, out NavTextLines lines, out int expected))
            return false;
        Span<uint> values = stackalloc uint[2];
        while (lines.TryNext(out NavTextLine line))
        {
            if (line.Scan("ux", values) != 2 || values[0] != _objects.Count ||
                !line.TryReadQuoted(out string name) || name.Length == 0)
                return false;
            _objects.Add((name, values[1]));
        }
        return expected == _objects.Count;
    }

    private bool LoadObjectExtInfo()
    {
        using NavFile? file = _files.Open(@"navmesh\objext.ifo");
        if (!TryOpenIfo(file, out NavTextLines lines, out int expected))
            return false;
        Span<uint> values = stackalloc uint[1];
        while (lines.TryNext(out NavTextLine line))
        {
            if (line.Scan("x", values) != 1 || !line.TryReadQuoted(out string name1) || !line.TryReadQuoted(out string name2))
                return false;
            _objectExt[values[0]] = (name1, name2);
        }
        return expected == _objectExt.Count;
    }

    private bool LoadTile2D()
    {
        using NavFile? file = _files.Open(@"navmesh\tile2d.ifo");
        if (!TryOpenIfo(file, out NavTextLines lines, out int expected))
            return false;
        Span<uint> values = stackalloc uint[2];
        while (lines.TryNext(out NavTextLine line))
        {
            if (line.Scan("ux", values) != 2 || values[0] != _tile2DIds.Count ||
                !line.TryReadQuoted(out string first) || first.Length == 0 ||
                !line.TryReadQuoted(out string second) || second.Length == 0)
                return false;
            _tile2DIds.Add(values[1]);
        }
        _tile2DIdArray = [.. _tile2DIds];
        return expected == _tile2DIds.Count;
    }

    /// <summary>
    /// dungeon\dungeoninfo.txt (no header): per enabled line the region number and the quoted .dof
    /// name; then the entrances, the objext.ifo objects with a second name, placed by their .nvm entry.
    /// </summary>
    private bool LoadDungeonInfo()
    {
        using (NavFile? file = _files.Open(@"dungeon\dungeoninfo.txt"))
        {
            if (file is null)
                return false;
            var lines = new NavTextLines(file.Data);
            while (lines.TryNext(out NavTextLine line))
            {
                if ((byte)line.ReadInt() == 0)
                    continue;
                uint number = (uint)line.ReadInt();
                ushort id = (ushort)(number | 0x8000);
                line.SkipPast((byte)'"');
                string name = line.ReadToken((byte)'"');
                if (name.Length == 0 || number >= 0x8000 || _dungeons.ContainsKey(id))
                    return false;
                var info = new DungeonInfo(new RegionId(id), NavText.AsciiLower(name));
                _dungeons[id] = info;
                _dungeonsByName[info.DofName] = info; // assert 217 on a duplicate name
            }
        }

        uint[] keys = [.. _objectExt.Keys];
        Array.Sort(keys);
        foreach (uint id in keys)
        {
            string entranceName = _objectExt[id].Name2;
            if (entranceName.Length == 0 || !TryFindNvmObject(id, out NvmObjectEntry entry))
                continue;
            if (entry.ObjectIndex >= _objects.Count)
                return false;
            if (!_dungeonsByName.TryGetValue(_objects[(int)entry.ObjectIndex].Name, out DungeonInfo? info))
                return false;
            Matrix4x4 world = NavMath.Placement(entry.Position, entry.Yaw);
            info.Entrances[entranceName] = new DungeonEntrance(new RegionId((ushort)(id >> 16)), entry.Yaw, entry.Position,
                                                               world, NavMath.InverseAffine(world)); // assert 250 on a duplicate
        }
        return true;
    }

    /// <summary>The .nvm entry of an objext.ifo ID (the region in the high word; <c>FindNvmObject</c>).</summary>
    private bool TryFindNvmObject(uint id, out NvmObjectEntry entry)
    {
        entry = default;
        using NavFile? file = _files.Open(TerrainFileName((ushort)(id >> 16)));
        if (file is null)
            return false;
        NavReader reader = file.CreateReader();
        if (!reader.Skip(12) || !reader.TryReadUInt16(out ushort count))
            return false;
        for (int i = 0; i < count; i++)
        {
            if (!NvmObjectEntry.TryRead(ref reader, out entry))
                return false;
            if (entry.LocalId == (ushort)id)
                return true;
            if (!reader.TryReadUInt16(out ushort links) || !reader.Skip(6 * links))
                return false;
        }
        return false;
    }

    private static string TerrainFileName(ushort region) => $@"navmesh\nv_{region:x4}.nvm";

    // ------------------------------------------------------------------------------------------
    // Queries

    /// <summary>The direction of a vertex byte: (cos, -sin) of index · 2π / 256.</summary>
    public Vector2 GetDirection(byte index) => _directions[index];

    /// <summary>A field region inside the map whose bit in mapinfo.mfo is set (<c>IsRegionEnabled</c>).</summary>
    public bool IsRegionEnabled(RegionId region)
    {
        if (region.IsDungeon || (short)region.X >= _mapWidth || region.Z >= _mapHeight)
            return false;
        int index = (region.Z << 8) + region.X;
        return (_regionBits[index >> 3] & (byte)(0x80 >> (index & 7))) != 0;
    }

    public DungeonInfo? GetDungeonInfo(RegionId id) => _dungeons.GetValueOrDefault(id.Value);

    public DungeonInfo? GetDungeonInfo(string dofName) => _dungeonsByName.GetValueOrDefault(dofName);

    public IEnumerable<DungeonInfo> Dungeons => _dungeons.Values;

    // ------------------------------------------------------------------------------------------
    // Region meshes and instances

    /// <summary>The terrain mesh of an enabled field region (<c>LoadTerrainMesh</c>), null on failure.</summary>
    internal TerrainMesh? LoadTerrainMesh(RegionId region)
    {
        if (!IsRegionEnabled(region))
            return null;
        using NavFile? file = _files.Open(TerrainFileName(region));
        if (file is null)
            return null;
        NavReader reader = file.CreateReader();
        if (!reader.Skip(12))
            return null;
        var mesh = new TerrainMesh(_world, region);
        if (!mesh.Load(ref reader, this))
        {
            mesh.Release(this);
            return null;
        }
        return mesh;
    }

    /// <summary>
    /// The instance of a .nvm entry with its mesh from the cache (<c>LoadInstance</c>): a dungeon
    /// object shows the block of its objext.ifo entrance name. Null on a bad entry or a missing mesh.
    /// </summary>
    internal MeshInstance? LoadInstance(in NvmObjectEntry entry)
    {
        if (entry.ObjectIndex >= _objects.Count)
            return null;
        string name = _objects[(int)entry.ObjectIndex].Name;
        if (name.Length == 0)
            return null;
        bool dungeon = name[^1] == 'f';
        DungeonInfo? dungeonInfo = null;
        string? entrance = null;
        if (dungeon)
        {
            if (!_dungeonsByName.TryGetValue(name, out dungeonInfo) || !_objectExt.TryGetValue(entry.Id, out var ext))
                return null;
            entrance = ext.Name2;
        }
        NavMeshBase? mesh = _meshCache.Acquire(name);
        if (mesh is null)
            return null; // "Load Fail(NavMesh Obj)" message box in the original
        mesh.CacheKey = name;
        var instance = new MeshInstance(entry, mesh);
        if (dungeon)
        {
            var dungeonMesh = (DungeonMesh)mesh;
            dungeonMesh.SetDungeonId(dungeonInfo!.Id.Value);
            instance.Block = dungeonMesh.FindEntranceBlock(entrance!);
            if (instance.Block is null)
            {
                ReleaseInstance(instance);
                return null;
            }
        }
        return instance;
    }

    internal void ReleaseInstance(MeshInstance instance)
    {
        if (instance.Mesh.CacheKey is { } key)
            _meshCache.Release(key);
    }

    // ------------------------------------------------------------------------------------------
    // The object mesh cache

    /// <summary>An object mesh by name from the cache (another kind is not an object mesh: null).</summary>
    internal ObjectMesh? AcquireObjectMesh(string name)
    {
        NavMeshBase? mesh = _meshCache.Acquire(name);
        if (mesh is ObjectMesh objectMesh)
        {
            mesh.CacheKey ??= name;
            return objectMesh;
        }
        if (mesh is not null)
            _meshCache.Release(name);
        return null;
    }

    internal void ReleaseObjectMesh(string name) => _meshCache.Release(name);

    /// <summary>
    /// The dungeon mesh of a dungeon region (sub_9AA1F0 / sub_9AA260): its ID set, every block mesh
    /// loaded and the link edges of the blocks matched. Null on failure.
    /// </summary>
    internal DungeonMesh? AcquireDungeonMesh(RegionId id)
    {
        if (!_dungeons.TryGetValue(id.Value, out DungeonInfo? info))
            return null;
        if (_meshCache.Acquire(info.DofName) is not DungeonMesh mesh)
            return null;
        mesh.CacheKey = info.DofName;
        mesh.SetDungeonId(id.Value);
        foreach (DungeonBlock block in mesh.Blocks)
        {
            block.LoadMesh(this);
            if (block.Mesh is null)
            {
                _meshCache.Release(info.DofName);
                return null;
            }
        }
        mesh.LinkAllBlockEdges(this);
        return mesh;
    }

    internal void ReleaseDungeonMesh(DungeonMesh mesh)
    {
        if (mesh.CacheKey is { } key)
            _meshCache.Release(key);
    }

    /// <summary>Unloads the unused object meshes (<c>FlushUnusedMeshes</c>).</summary>
    internal void FlushUnusedMeshes() => _meshCache.FlushUnused();

    /// <summary>The load callback of the cache (sub_9AA540): by the last letter of the name.</summary>
    private NavMeshBase? LoadObjectMesh(string name) => name.Length == 0 ? null : name[^1] switch
    {
        'd' => LoadCompoundMesh(name),
        'f' => LoadDungeonMesh(name),
        'r' => LoadResourceMesh(name),
        's' => LoadBmsMesh(name),
        _ => null, // assert 1325
    };

    private void UnloadObjectMesh(NavMeshBase mesh)
    {
        switch (mesh)
        {
            case DungeonMesh dungeon: dungeon.Release(this); break;
            case TerrainMesh terrain: terrain.Release(this); break;
        }
    }

    /// <summary>A compound ("JMXVCPD 0101"): the resource named at header offset 0.</summary>
    private NavMeshBase? LoadCompoundMesh(string name)
    {
        string? resource = ReadNameAtHeaderOffset(name, headerDwords: 7, index: 0);
        return resource is null ? null : LoadResourceMesh(resource);
    }

    /// <summary>A resource ("JMXVRES 0109"): the mesh named at header offset 7.</summary>
    private NavMeshBase? LoadResourceMesh(string name)
    {
        string? meshName = ReadNameAtHeaderOffset(name, headerDwords: 13, index: 7);
        return meshName is null ? null : LoadBmsMesh(meshName);
    }

    private string? ReadNameAtHeaderOffset(string name, int headerDwords, int index)
    {
        using NavFile? file = _files.Open(name);
        if (file is null)
            return null;
        NavReader reader = file.CreateReader();
        Span<uint> header = stackalloc uint[headerDwords];
        if (!reader.Skip(12) || !reader.TryReadArray(header))
            return null;
        uint offset = header[index];
        if (offset == 0 || offset == uint.MaxValue || !reader.Seek(offset) ||
            !reader.TryReadString(out string result) || result.Length == 0)
            return null;
        return result;
    }

    private DungeonMesh? LoadDungeonMesh(string name)
    {
        using NavFile? file = _files.Open(name);
        if (file is null)
            return null;
        var mesh = new DungeonMesh(_world) { CacheKey = name };
        if (!mesh.Load(file.Data, this))
        {
            mesh.Release(this);
            return null;
        }
        return mesh;
    }

    /// <summary>An object mesh ("JMXVBMS 0110"): a 0x3C-byte header, the mesh at its keep size (+0x28).</summary>
    private ObjectMesh? LoadBmsMesh(string name)
    {
        using NavFile? file = _files.Open(name);
        if (file is null || file.Length < 0x3C)
            return null;
        ReadOnlySpan<byte> data = file.Data;
        uint keepSize = BinaryPrimitives.ReadUInt32LittleEndian(data[0x28..]);
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(data[0x38..]);
        NavReader reader = file.CreateReader();
        if (keepSize == 0 || keepSize == uint.MaxValue || !reader.Seek(keepSize))
            return null;
        var mesh = new ObjectMesh(_world);
        return mesh.Load(ref reader, this, flags) ? mesh : null;
    }
}
