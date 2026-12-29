using System.Numerics;

namespace JmxVsro.NavMesh.Geometry;

/// <summary>
/// A segment of the X-Z plane with its unit normal (C++ <c>NavEdgeLine</c>): the line of a terrain
/// edge or of an object mesh edge. The normal is the direction turned clockwise: (x, z) becomes
/// (z, -x).
/// </summary>
public readonly struct EdgeLine
{
    public readonly Segment2 Segment;
    public readonly Point2 Normal;

    public EdgeLine(Segment2 segment)
    {
        Segment = segment;
        Point2 direction = Normalize(new Point2(segment.P1.X - segment.P0.X, segment.P1.Z - segment.P0.Z));
        Normal = new Point2(direction.Z, -direction.X);
    }

    public EdgeLine(Vector3 a, Vector3 b) : this(new Segment2(Point2.From(a), Point2.From(b))) { }

    /// <summary>
    /// The side of a point: 2 when its distance along the normal from P0 is above
    /// <paramref name="epsilon"/>, 1 when below -epsilon, else 0 (<c>NavEdgeLine::Classify</c>,
    /// 0x9A76D0).
    /// </summary>
    public int Classify(Point2 point, float epsilon)
    {
        float distance = (float)((double)Normal.Z * (point.Z - Segment.P0.Z) + (double)Normal.X * (point.X - Segment.P0.X));
        if (epsilon < distance)
            return 2;
        return -epsilon > distance ? 1 : 0;
    }

    /// <summary>The vector scaled to length 1; zero stays zero (<c>NavEdgeLine::Normalize</c>, 0x9A77A0).</summary>
    public static Point2 Normalize(Point2 v)
    {
        float length = Length(v);
        float inverse = length > 0f ? (float)(1.0 / length) : 0f;
        return new Point2(v.X * inverse, inverse * v.Z);
    }

    private static float Length(Point2 v) => MathF.Sqrt((float)((double)v.Z * v.Z + (double)v.X * v.X));

    /// <summary>The step of a crossing towards the centre of a cell: at most 0.2 units.</summary>
    private const double CenterStep = 0.19999998807907104;

    /// <summary>
    /// Moves the point towards (<paramref name="centerX"/>, <paramref name="centerZ"/>) by at most
    /// 0.2 units (<c>NavEdgeLine::StepTowardCenter</c>, both cell shapes).
    /// </summary>
    public static Point2 StepTowardCenter(Point2 point, float centerX, float centerZ)
    {
        Point2 direction = new(centerX - point.X, centerZ - point.Z);
        if (Length(direction) > CenterStep)
        {
            direction = Normalize(direction);
            direction = new Point2((float)(direction.X * CenterStep), (float)(direction.Z * CenterStep));
        }
        return new Point2(point.X + direction.X, point.Z + direction.Z);
    }
}

/// <summary>
/// A triangle of a navigation mesh with its normal and plane (C++ <c>NavTriangle</c>). The normal is
/// (v1 - v0) x (v2 - v0) normalised, as <c>ComputePlane</c> (sub_9BF7D0) computes it (its header
/// comment names the operands the other way round).
/// </summary>
public readonly struct NavTriangle
{
    public readonly Vector3 V0, V1, V2;
    public readonly Vector3 Normal;
    public readonly Plane Plane;

    public NavTriangle(Vector3 v0, Vector3 v1, Vector3 v2)
    {
        V0 = v0;
        V1 = v1;
        V2 = v2;
        Normal = NavMath.NormalizeOrZero(Vector3.Cross(v1 - v0, v2 - v0));
        Plane = new Plane(Normal, -Vector3.Dot(Normal, v0));
    }

    /// <summary>The height of x / z on the plane (0 for a vertical plane).</summary>
    public float HeightAt(float x, float z) =>
        Plane.Normal.Y == 0f ? 0f : -((Plane.Normal.Z * z + Plane.Normal.X * x + Plane.D) / Plane.Normal.Y);

    /// <summary>
    /// Sets the height of the position on the plane, then tells whether it lies inside the triangle
    /// (on the inner side of every edge; a NaN passes) (<c>NavTriangle::ProjectContains</c>, 0x9C0620).
    /// </summary>
    public bool ProjectContains(ref Vector3 position)
    {
        position.Y = HeightAt(position.X, position.Z);
        return !(EdgeSide(V0, V1, position) < 0f) && !(EdgeSide(V1, V2, position) < 0f) && !(EdgeSide(V2, V0, position) < 0f);
    }

    /// <summary>
    /// The segment from <paramref name="start"/> to <paramref name="end"/> crosses the triangle;
    /// <paramref name="hit"/> is the crossing (<c>NavTriangle::IntersectSegment</c>, 0x9BF8F0).
    /// </summary>
    public bool IntersectSegment(Vector3 start, Vector3 end, out Vector3 hit)
    {
        if (!NavMath.IntersectPlane(Plane, start, end, out hit))
            return false;
        return !(EdgeSide(V0, V1, hit) < 0f) && !(EdgeSide(V1, V2, hit) < 0f) && !(EdgeSide(V2, V0, hit) < 0f);
    }

    /// <summary>
    /// The side of a point in the X-Z plane: -1 outside, 1 strictly inside, 0 on an edge
    /// (<c>CRTNavCellTri::ClassifyPointXZ</c>, 0x9B58D0).
    /// </summary>
    public int ClassifyXZ(Point2 point)
    {
        float s0 = SideXZ(V0, V1, point);
        if (s0 < 0f) return -1;
        float s1 = SideXZ(V1, V2, point);
        if (s1 < 0f) return -1;
        float s2 = SideXZ(V2, V0, point);
        if (s2 < 0f) return -1;
        return s0 != 0f && s1 != 0f && s2 != 0f ? 1 : 0;
    }

    private static float SideXZ(Vector3 from, Vector3 to, Point2 point)
    {
        float normalX = to.Z - from.Z;
        float normalZ = -(to.X - from.X);
        return (point.Z - from.Z) * normalZ + (point.X - from.X) * normalX;
    }

    private float EdgeSide(Vector3 from, Vector3 to, Vector3 point) =>
        Vector3.Dot(point - from, Vector3.Cross(Normal, to - from));
}

/// <summary>An axis-aligned box (C++ <c>NavBox</c>); <see cref="Empty"/> grows with <see cref="Extend"/>.</summary>
public record struct NavBox(Vector3 Min, Vector3 Max)
{
    /// <summary>The empty box (min 1e38, max -1e38; <c>NavBox::Reset</c>).</summary>
    public static NavBox Empty => new(new Vector3(RegionId.FarDistance), new Vector3(-RegionId.FarDistance));

    public void Extend(Vector3 point)
    {
        Min = Vector3.Min(Min, point);
        Max = Vector3.Max(Max, point);
    }

    /// <summary>The boxes overlap (only an ordered separation on an axis keeps them apart).</summary>
    public readonly bool Overlaps(in NavBox other) =>
        !(other.Max.X < Min.X || other.Max.Y < Min.Y || other.Max.Z < Min.Z ||
          other.Min.X > Max.X || other.Min.Y > Max.Y || other.Min.Z > Max.Z);
}
