using System.Numerics;
using JmxVsro.NavMesh.Cells;
using JmxVsro.NavMesh.Geometry;

namespace JmxVsro.NavMesh.Meshes;

/// <summary>
/// An edge of a terrain mesh (C++ <c>CRTNavEdgeInternal</c> / <c>CRTNavEdgeGlobal</c>): the border
/// between two cells of the region (internal) or between a cell of this region and one of the next
/// region (global).
/// </summary>
public sealed class TerrainEdge
{
    internal TerrainEdge(TerrainMesh mesh, bool isGlobal, EdgeLine line, byte flags, byte sideA, byte sideB,
                         ushort cellA, ushort cellB, RegionId regionA, RegionId regionB)
    {
        Mesh = mesh;
        IsGlobal = isGlobal;
        Line = line;
        Flags = flags;
        SideA = sideA;
        SideB = sideB;
        CellIndexA = cellA;
        CellIndexB = cellB;
        RegionA = regionA;
        RegionB = regionB;
    }

    /// <summary>The terrain mesh the edge was read with.</summary>
    public TerrainMesh Mesh { get; }

    /// <summary>A global edge (to the next region) rather than an internal one.</summary>
    public bool IsGlobal { get; }

    public EdgeLine Line { get; }

    /// <summary>The edge flags (<c>m_byFlag30</c>); bits 0 / 1 make it a border with one cell only.</summary>
    public byte Flags { get; }

    /// <summary>A border edge: one cell only, the move stops at it (<c>IsBorder</c>).</summary>
    public bool IsBorder => (Flags & 3) != 0;

    public byte SideA { get; }
    public byte SideB { get; }
    public ushort CellIndexA { get; }
    public ushort CellIndexB { get; }

    /// <summary>A global edge: the own region and the next region (<c>m_awAssocRgn</c>).</summary>
    public RegionId RegionA { get; }
    public RegionId RegionB { get; }

    public NavCellQuad? CellA { get; private set; }
    public NavCellQuad? CellB { get; private set; }

    /// <summary>The cell on the other side of <paramref name="cell"/> (<c>GetOtherCell</c>, 0x9C0A30).</summary>
    public NavCellQuad? GetOtherCell(NavCellQuad cell) => ReferenceEquals(CellA, cell) ? CellB : CellA;

    /// <summary>
    /// Links an internal edge to its cells (<c>CRTNavEdgeInternal::LinkCells</c>, 0x9C0A40): the
    /// first cell, and the second unless the edge is a border.
    /// </summary>
    internal void LinkInternal()
    {
        CellA = Mesh.Cells[CellIndexA];
        CellA.LinkEdge(this, SideA);
        if (!IsBorder)
        {
            CellB = Mesh.Cells[CellIndexB];
            CellB.LinkEdge(this, SideB);
        }
    }

    /// <summary>
    /// Links a global edge (<c>CRTNavEdgeGlobal::LinkCells</c>, 0x9C0B10): the first cell gets the
    /// edge; the second cell is taken from the next region's mesh when it is loaded (and the edge
    /// is not a border).
    /// </summary>
    internal void LinkGlobal(NavWorld world)
    {
        CellA = Mesh.Cells[CellIndexA];
        CellA.LinkEdge(this, SideA);
        CellB = null;
        if (!IsBorder && world.GetRegionMesh(RegionB) is TerrainMesh next && CellIndexB < next.Cells.Length)
            CellB = next.Cells[CellIndexB];
    }
}

/// <summary>
/// An edge of an object mesh (C++ <c>SNavBuildRecord3C</c>): two corners, the one or two cells it
/// borders, its kind and its event byte.
/// </summary>
/// <remarks>
/// Kind bits: 0x01 / 0x02 one-way, 0x04 passable, 0x08 a link to another instance or block, 0x10
/// skipped by the crossing search, 0x20 an exit, 0x80 marked (line of sight).
/// </remarks>
public sealed class ObjEdge
{
    internal ObjEdge(ObjectMesh mesh, int vertex0, int vertex1, NavCellTri cellA, NavCellTri? cellB, byte kind)
    {
        Mesh = mesh;
        Vertex0 = vertex0;
        Vertex1 = vertex1;
        CellA = cellA;
        CellB = cellB;
        Kind = kind;
        Line = new EdgeLine(mesh.Positions[vertex0], mesh.Positions[vertex1]);
    }

    public ObjectMesh Mesh { get; }

    /// <summary>The index in its edge array (<see cref="IsOutline"/> says which).</summary>
    public int Index { get; internal set; }

    /// <summary>An outline edge (<c>m_avecEdge[0]</c>) rather than an inner one.</summary>
    public bool IsOutline { get; internal set; }

    /// <summary>The corner indexes in the mesh's vertex arrays.</summary>
    public int Vertex0 { get; }
    public int Vertex1 { get; }

    public Vector3 Corner0 => Mesh.Positions[Vertex0];
    public Vector3 Corner1 => Mesh.Positions[Vertex1];

    public NavCellTri CellA { get; }
    public NavCellTri? CellB { get; }

    public byte Kind { get; }

    /// <summary>The event byte (<c>byUsed</c>): bits 6 / 7 the kind, bits 0 .. 5 the event index.</summary>
    public byte Event { get; internal set; }

    /// <summary>The X-Z line of the two corners (<c>GetLine</c>, 0x9C00C0).</summary>
    public EdgeLine Line { get; }

    /// <summary>The cell on the other side of <paramref name="cell"/> (<c>GetOtherCell</c>, 0x9C04B0).</summary>
    public NavCellTri? GetOtherCell(NavCellTri? cell) => ReferenceEquals(CellA, cell) ? CellB : CellA;

    /// <summary>
    /// The crossing moved 0.01 past the nearer corner along that corner's direction (the wall step of
    /// the moves; a tie or an unordered distance takes corner 1, as the server does).
    /// </summary>
    internal Point2 StepPastNearerCorner(Point2 crossing)
    {
        float dx0 = Corner0.X - crossing.X, dz0 = Corner0.Z - crossing.Z;
        float dx1 = Corner1.X - crossing.X, dz1 = Corner1.Z - crossing.Z;
        float dist0 = dz0 * dz0 + dx0 * dx0;
        float dist1 = dz1 * dz1 + dx1 * dx1;
        Vector2 direction = Mesh.Directions[dist1 > dist0 ? Vertex0 : Vertex1];
        return new Point2(crossing.X + direction.X * 0.01f, crossing.Z + 0.01f * direction.Y);
    }
}
