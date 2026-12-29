using System.Numerics;

namespace JmxVsro.NavMesh.Meshes;

/// <summary>The kind of a navigation mesh (C++ <c>CRTNavMesh::m_nType</c>).</summary>
public enum NavMeshKind
{
    Terrain = 1,
    Object = 2,
    Dungeon = 3,
}

/// <summary>
/// A navigation mesh (C++ <c>CRTNavMesh</c>): the terrain of a field region, the mesh of an object
/// (a building, a dungeon block) or a dungeon of blocks.
/// </summary>
public abstract class NavMeshBase
{
    protected NavMeshBase(NavWorld world, NavMeshKind kind)
    {
        World = world;
        Kind = kind;
    }

    /// <summary>The navigation world the mesh belongs to (the C++ global region manager).</summary>
    public NavWorld World { get; }

    public NavMeshKind Kind { get; }

    /// <summary>
    /// The mesh that resolves the moves of a place on one of this mesh's cells (<c>m_pLinkedMesh</c>):
    /// the terrain under an object mesh, the dungeon of a block mesh.
    /// </summary>
    public NavMeshBase? LinkedMesh { get; internal set; }

    /// <summary>The region of a terrain mesh (<c>m_w08</c>); <see cref="RegionId.None"/> otherwise.</summary>
    public RegionId Region { get; internal set; } = RegionId.None;

    /// <summary>The key of the object mesh cache the mesh was loaded under (<c>m_pstrName</c>).</summary>
    public string? CacheKey { get; internal set; }

    /// <summary>The height of the mesh at x / z into Y (slot 1).</summary>
    public abstract bool FindHeight(ref Vector3 position);

    /// <summary>The move of <paramref name="current"/> to <paramref name="next"/> inside this mesh (slot 2).</summary>
    internal abstract NavMoveResult ResolveMove(int mode, int flags, ref NavPlace current, ref NavPlace next, NavMoveContext context);

    /// <summary>The cell (and placement) of the place (slot 3).</summary>
    public abstract void ResolveCell(ref NavPlace place);

    /// <summary>Called for every loaded region mesh by <see cref="NavWorld.ActivateMeshes"/> (slot 4).</summary>
    internal virtual void Activate() { }
}

/// <summary>
/// The placement of a mesh in its parent space: an object instance in a region
/// (<see cref="MeshInstance"/>) or a block in a dungeon (<see cref="DungeonBlock"/>).
/// </summary>
public abstract class NavPlacement
{
    /// <summary>Mesh space to parent space (rotation about Y, then the position).</summary>
    public Matrix4x4 World { get; protected set; } = Matrix4x4.Identity;

    /// <summary>Parent space to mesh space.</summary>
    public Matrix4x4 InverseWorld { get; protected set; } = Matrix4x4.Identity;

    protected void SetPlacement(Vector3 position, float yaw)
    {
        Matrix4x4 world = Geometry.NavMath.Placement(position, yaw);
        World = world;
        InverseWorld = Geometry.NavMath.InverseAffine(world);
    }

    public Vector3 ToLocal(Vector3 position) => Vector3.Transform(position, InverseWorld);
    public Vector3 ToParent(Vector3 position) => Vector3.Transform(position, World);
}

/// <summary>A link of an object instance (6 bytes of the .nvm entry): where its outline edge leads.</summary>
/// <param name="TargetInstance">The index of the linked instance in the region (0xFFFF none).</param>
/// <param name="TargetEdge">The outline edge of the linked instance.</param>
/// <param name="Edge">The outline edge of this instance.</param>
public readonly record struct InstanceLink(ushort TargetInstance, ushort TargetEdge, ushort Edge);

/// <summary>
/// An object placed in a field region (C++ <c>SNavMeshInst</c>): its .nvm entry, its placement, its
/// links and its mesh (an object mesh, or a dungeon whose entrance block it shows).
/// </summary>
public sealed class MeshInstance : NavPlacement
{
    internal MeshInstance(in NvmObjectEntry entry, NavMeshBase mesh)
    {
        ObjectIndex = entry.ObjectIndex;
        Position = entry.Position;
        Yaw = entry.Yaw;
        Id = entry.Id;
        Mesh = mesh;
        SetPlacement(entry.Position, entry.Yaw);
    }

    /// <summary>The index of the object in navmesh\object.ifo.</summary>
    public uint ObjectIndex { get; }

    /// <summary>The position in the region.</summary>
    public Vector3 Position { get; }

    /// <summary>The rotation about Y (radians).</summary>
    public float Yaw { get; }

    /// <summary>The instance ID: the region in the high word, the ID inside it in the low word.</summary>
    public uint Id { get; }

    public NavMeshBase Mesh { get; }

    /// <summary>The entrance block of a dungeon instance.</summary>
    public DungeonBlock? Block { get; internal set; }

    /// <summary>The terrain mesh holding the instance.</summary>
    public TerrainMesh? Terrain { get; internal set; }

    public InstanceLink[] Links { get; internal set; } = [];

    /// <summary>The object mesh that holds the cells: the mesh itself, or the block's mesh of a dungeon.</summary>
    public ObjectMesh? CellMesh => Mesh as ObjectMesh ?? Block?.Mesh;

    /// <summary>
    /// The position (region space) lies on the object mesh; null for a dungeon instance
    /// (<c>SNavMeshInst::ContainsPoint</c>, 0x99FCF0; the original's -1).
    /// </summary>
    public bool? ContainsPoint(Vector3 position)
    {
        Vector3 local = ToLocal(position);
        return Mesh is ObjectMesh mesh ? mesh.ContainsPoint(local) : null;
    }

    /// <summary>
    /// The cell of the object mesh under the position, the nearest in height; Y becomes the height
    /// found (<c>SNavMeshInst::FindCell</c>, 0x99FC30). Null for a dungeon instance.
    /// </summary>
    public Cells.NavCellTri? FindCell(ref Vector3 position)
    {
        if (Mesh is not ObjectMesh mesh)
            return null;
        Vector3 local = ToLocal(position);
        Cells.NavCellTri? cell = mesh.FindCell(ref local);
        if (cell is null)
            return null;
        position.Y = ToParent(local).Y;
        return cell;
    }
}

/// <summary>An object entry of a region's .nvm file (30 bytes, <c>SNvmObjEntry</c>).</summary>
internal readonly record struct NvmObjectEntry(uint ObjectIndex, Vector3 Position, ushort Flags, float Yaw, ushort LocalId, ushort RegionWord)
{
    public const int Size = 0x1E;

    public uint Id => (uint)(LocalId | (RegionWord << 16));

    public static bool TryRead(ref IO.NavReader reader, out NvmObjectEntry entry)
    {
        entry = default;
        if (!reader.TryReadUInt32(out uint index) || !reader.TryReadVector3(out Vector3 position) ||
            !reader.TryReadUInt16(out ushort flags) || !reader.TryReadSingle(out float yaw) ||
            !reader.TryReadUInt16(out ushort localId) || !reader.Skip(4) || !reader.TryReadUInt16(out ushort regionWord))
            return false;
        entry = new NvmObjectEntry(index, position, flags, yaw, localId, regionWord);
        return true;
    }
}
