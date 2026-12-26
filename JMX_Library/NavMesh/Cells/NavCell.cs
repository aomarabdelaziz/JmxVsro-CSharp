using System.Numerics;
using JmxVsro.NavMesh.Geometry;
using JmxVsro.NavMesh.Meshes;

namespace JmxVsro.NavMesh.Cells;

/// <summary>
/// A cell of a navigation mesh (C++ <c>CRTNavCell</c>): a terrain quad (<see cref="NavCellQuad"/>)
/// or a triangle of an object / dungeon block mesh (<see cref="NavCellTri"/>).
/// </summary>
public abstract class NavCell
{
    protected NavCell(NavMeshBase mesh, int index)
    {
        Mesh = mesh;
        Index = index;
    }

    /// <summary>The mesh that holds the cell (<c>m_dw04</c>).</summary>
    public NavMeshBase Mesh { get; }

    /// <summary>The index of the cell in its mesh (<c>m_dw08</c>, slot 0).</summary>
    public int Index { get; }

    /// <summary>
    /// True for a terrain cell, false for a triangle of an object mesh (slot 2: the base and the
    /// quad answer 1, the triangle 0). The line-of-sight test reads it.
    /// </summary>
    public virtual bool IsTerrain => true;

    /// <summary>The shape code of slot 7: 0 base, 1 triangle, 2 quad.</summary>
    public abstract byte ShapeCode { get; }

    /// <summary>The slope: 1 flat .. 0 vertical (slot 1).</summary>
    public virtual float Slope => 1f;

    /// <summary>The tile value under the position (slot 3; 0 off the terrain).</summary>
    public virtual uint GetTileValue(Vector3 position) => 0;

    /// <summary>The surface normal at the place, or null (slot 4).</summary>
    public virtual Vector3? GetWorldNormal(in NavPlace place) => null;

    /// <summary>
    /// The dungeon cell of a dungeon place (slot 6): the owner dungeon's
    /// <see cref="DungeonMesh.FindCellIndex"/> for a block cell; 0xFFFFFFFF otherwise.
    /// </summary>
    public virtual uint GetDungeonCellIndex(in NavPlace place) => uint.MaxValue;
}

/// <summary>
/// A cell of a terrain mesh (C++ <c>CRTNavCellQuad</c>): an axis-aligned rectangle of the region,
/// the object instances lying over it and the edges of its four sides.
/// </summary>
public sealed class NavCellQuad : NavCell
{
    private EdgeRef[] _edges = [];
    private int _edgeCount;

    internal NavCellQuad(TerrainMesh mesh, int index, Point2 min, Point2 max, MeshInstance[] instances)
        : base(mesh, index)
    {
        Min = min;
        Max = max;
        CenterX = (min.X + max.X) * 0.5f;
        CenterZ = 0.5f * (max.Z + min.Z);
        Instances = instances;
    }

    public override byte ShapeCode => 2;

    public TerrainMesh Terrain => (TerrainMesh)Mesh;

    /// <summary>The lower corner (x0, z0).</summary>
    public Point2 Min { get; }

    /// <summary>The upper corner (x1, z1); the rectangle holds x0 &lt;= x &lt; x1.</summary>
    public Point2 Max { get; }

    public float CenterX { get; }
    public float CenterZ { get; }

    /// <summary>The object instances lying over the cell.</summary>
    public MeshInstance[] Instances { get; }

    /// <summary>
    /// The number of edge links the cell received (<c>m_dwEdgeCount</c>). As in the original it is
    /// not lowered when <see cref="RemoveNonInternalEdges"/> drops links; <see cref="CrossEdge"/>
    /// compares against it.
    /// </summary>
    public int EdgeLinkCount { get; private set; }

    public override uint GetTileValue(Vector3 position) => Terrain.GetTileValue(position);

    public override Vector3? GetWorldNormal(in NavPlace place) => Terrain.GetTerrainNormal(place.Position);

    internal void LinkEdge(TerrainEdge edge, byte side)
    {
        if (_edgeCount == _edges.Length)
            Array.Resize(ref _edges, Math.Max(4, _edges.Length * 2));
        _edges[_edgeCount++] = new EdgeRef(edge, side);
        EdgeLinkCount++;
    }

    /// <summary>
    /// Drops the links of the edges that are not internal (<c>CRTNavCellQuad::RemoveNonInternalEdges</c>,
    /// 0x9C1350); the counter stays.
    /// </summary>
    internal void RemoveNonInternalEdges()
    {
        int kept = 0;
        for (int i = 0; i < _edgeCount; i++)
        {
            if (!_edges[i].Edge.IsGlobal)
                _edges[kept++] = _edges[i];
        }
        Array.Clear(_edges, kept, _edgeCount - kept);
        _edgeCount = kept;
    }

    /// <summary>Both ends of the segment lie in the rectangle (<c>ContainsLine</c>, 0x9C1460).</summary>
    public bool Contains(in Segment2 segment) => Contains(segment.P0) && Contains(segment.P1);

    /// <summary>The point lies in the rectangle (<c>ContainsPoint</c>, 0x9C14B0).</summary>
    public bool Contains(Point2 point) =>
        Min.X <= point.X && point.X < Max.X && Min.Z <= point.Z && point.Z < Max.Z;

    /// <summary>The point moved towards the centre by at most 0.2 (<c>StepTowardCenter</c>, 0x9C1050).</summary>
    public Point2 StepTowardCenter(Point2 point) => EdgeLine.StepTowardCenter(point, CenterX, CenterZ);

    /// <summary>
    /// The segment against the edges of the four sides, side by side (<c>CrossEdge</c>, slot 9): an
    /// edge it crosses gives the cell on the other side, the edge, the crossing and 2. Otherwise 1
    /// when the segment lies in the rectangle for every edge link, else 0.
    /// </summary>
    public int CrossEdge(in Segment2 segment, out NavCellQuad? nextCell, out TerrainEdge? crossed, out Point2 crossing)
    {
        nextCell = null;
        crossed = null;
        crossing = default;
        int inside = 0;
        for (int side = 0; side < 4; side++)
        {
            for (int i = 0; i < _edgeCount; i++)
            {
                if (_edges[i].Side != side)
                    continue;
                TerrainEdge edge = _edges[i].Edge;
                int sign1 = edge.Line.Classify(segment.P1, 0f) == 2 ? 1 : -1;
                int sign0 = edge.Line.Classify(segment.P0, 0f) == 2 ? 1 : -1;
                if (sign0 * sign1 >= 0)
                {
                    if (Contains(segment))
                        inside++;
                    continue;
                }
                LineCross cross = NavMath.IntersectLines(edge.Line.Segment, segment, out crossing);
                if (cross is LineCross.Both or LineCross.OnA)
                {
                    nextCell = edge.GetOtherCell(this);
                    crossed = edge;
                    return 2;
                }
            }
        }
        return inside == EdgeLinkCount ? 1 : 0;
    }

    private readonly record struct EdgeRef(TerrainEdge Edge, byte Side);
}

/// <summary>
/// A triangle cell of an object or dungeon block mesh (C++ <c>CRTNavCellTri</c>). Its sides are the
/// mesh edges that border it; its event byte names an event of the mesh.
/// </summary>
public sealed class NavCellTri : NavCell
{
    private ObjEdge? _side0, _side1, _side2;
    private int _sideCount;

    internal NavCellTri(ObjectMesh mesh, int index, Vector3 v0, Vector3 v1, Vector3 v2, ushort flags)
        : base(mesh, index)
    {
        Triangle = new NavTriangle(v0, v1, v2);
        CenterX = (float)(((double)v0.X + v1.X + v2.X) / 3.0);
        CenterZ = (float)(((double)v0.Z + v1.Z + v2.Z) / 3.0);
        Flags = flags;
        float slope = (float)(1.0 - MathF.Acos(Triangle.Plane.Normal.Y) / 1.57);
        Slope = slope < 0f ? 0f : !(1f > slope) ? 1f : slope;
    }

    public override bool IsTerrain => false;
    public override byte ShapeCode => 1;

    public override uint GetDungeonCellIndex(in NavPlace place) =>
        place.Placement is DungeonBlock block ? block.Owner.FindCellIndex(place) : uint.MaxValue;
    public override float Slope { get; }

    public ObjectMesh ObjectMesh => (ObjectMesh)Mesh;

    /// <summary>The triangle of the three corners (mesh space), with its normal and plane.</summary>
    public NavTriangle Triangle { get; }

    public float CenterX { get; }
    public float CenterZ { get; }

    /// <summary>The cell flags of the file (<c>m_w20</c>).</summary>
    public ushort Flags { get; }

    /// <summary>The event byte (<c>m_by8B</c>): bits 6 / 7 the kind, bits 0 .. 5 the event index.</summary>
    public byte Event { get; internal set; }

    public int SideCount => _sideCount;

    /// <summary>The side edge of the index (0 .. 2), null when the cell has fewer sides.</summary>
    public ObjEdge? GetSide(int index) => index switch { 0 => _side0, 1 => _side1, 2 => _side2, _ => null };

    /// <summary>Adds a bordering edge, at most three (<c>AddSide</c>, 0x9C0300).</summary>
    internal void AddSide(ObjEdge edge)
    {
        switch (_sideCount)
        {
            case 0: _side0 = edge; break;
            case 1: _side1 = edge; break;
            case 2: _side2 = edge; break;
            default: return;
        }
        _sideCount++;
    }

    /// <summary>
    /// The triangle normal turned into world space by the placement of the place (slot 4).
    /// </summary>
    public override Vector3? GetWorldNormal(in NavPlace place) =>
        place.Placement is null ? Triangle.Normal : Vector3.TransformNormal(Triangle.Normal, place.Placement.World);

    /// <summary>The point moved towards the centre by at most 0.2 (<c>StepToCenter</c>, 0x9C0270).</summary>
    public Point2 StepToCenter(Point2 point) => EdgeLine.StepTowardCenter(point, CenterX, CenterZ);

    /// <summary>The height of x / z on the plane of the cell (<c>CalcHeight</c>, 0x9C0350).</summary>
    public void SetHeight(ref Vector3 position) => position.Y = Triangle.HeightAt(position.X, position.Z);

    /// <summary>The height of the position on the triangle and whether it lies inside (<c>ProjectContains</c>).</summary>
    public bool ProjectContains(ref Vector3 position) => Triangle.ProjectContains(ref position);
}
