using System.Numerics;
using System.Runtime.CompilerServices;

namespace JmxVsro.NavMesh.Geometry;

/// <summary>A point of the X-Z plane of the navigation mesh (C++ <c>Point2D</c>).</summary>
public record struct Point2(float X, float Z)
{
    public static Point2 From(Vector3 v) => new(v.X, v.Z);
}

/// <summary>A segment of the X-Z plane (C++ <c>Line2D</c>).</summary>
public record struct Segment2(Point2 P0, Point2 P1);

/// <summary>The result of <see cref="NavMath.IntersectLines"/> (C++ <c>Line2D_Intersect</c>).</summary>
public enum LineCross
{
    /// <summary>The lines are collinear (0).</summary>
    Collinear = 0,
    /// <summary>The lines cross outside both segments (1).</summary>
    None = 1,
    /// <summary>The crossing lies on both segments (2).</summary>
    Both = 2,
    /// <summary>The crossing lies on segment A only (3).</summary>
    OnA = 3,
    /// <summary>The crossing lies on segment B only (4).</summary>
    OnB = 4,
    /// <summary>The lines are parallel (5).</summary>
    Parallel = 5,
}

/// <summary>
/// The engine math the navigation mesh needs on top of <see cref="System.Numerics"/>
/// (C++ <c>EngineCommon\EngineMath</c>). The formulas keep the original's operation order so the
/// edge cases (NaN, on-edge points) fall the same way.
/// </summary>
public static class NavMath
{
    /// <summary>
    /// Scales the vector to length 1; a zero length gives the zero vector (<c>Vector3::Normalize</c>,
    /// 0x4328C0). <see cref="Vector3.Normalize(Vector3)"/> would give NaNs instead.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 NormalizeOrZero(Vector3 v)
    {
        float length = v.Length();
        return length > 0f ? v * (1f / length) : Vector3.Zero;
    }

    /// <summary>
    /// The angle between two vectors in radians, the cosine clamped to -1 .. 1; a zero vector gives
    /// 0 (<c>Vector3::Angle</c>, 0x545450).
    /// </summary>
    public static float Angle(Vector3 a, Vector3 b)
    {
        float cos = Vector3.Dot(a, b) / (a.Length() * b.Length());
        if (cos < -1f)
            return MathF.PI;
        if (!(cos < 1f))
            return 0f;
        return MathF.Acos(cos);
    }

    /// <summary>
    /// The plane through three points, normal (p2 - p1) x (p3 - p1) normalised
    /// (<c>Plane::FromPoints</c>, 0x537E10; the same normal as <see cref="NavTriangle"/>).
    /// </summary>
    public static Plane PlaneFromPoints(Vector3 p1, Vector3 p2, Vector3 p3)
    {
        Vector3 normal = NormalizeOrZero(Vector3.Cross(p2 - p1, p3 - p1));
        return new Plane(normal, -Vector3.Dot(normal, p1));
    }

    /// <summary>
    /// The point where the segment from <paramref name="start"/> to <paramref name="end"/> crosses
    /// the plane; false when both ends lie on the same side or one lies on it
    /// (<c>Plane_IntersectSegment</c>, 0x9BFB30).
    /// </summary>
    public static bool IntersectPlane(in Plane plane, Vector3 start, Vector3 end, out Vector3 hit)
    {
        float dStart = Plane.DotCoordinate(plane, start);
        float dEnd = Plane.DotCoordinate(plane, end);
        if (!((double)dEnd * dStart < 0.0))
        {
            hit = default;
            return false;
        }
        float absStart = MathF.Abs(dStart);
        float t = absStart / (MathF.Abs(dEnd) + absStart);
        hit = start + (end - start) * t;
        return true;
    }

    /// <summary>
    /// The crossing of the lines through two segments (<c>Line2D_Intersect</c>, 0x9BFCC0).
    /// <paramref name="hit"/> is the crossing (on line B); it is set unless the lines are
    /// parallel or collinear.
    /// </summary>
    public static LineCross IntersectLines(in Segment2 a, in Segment2 b, out Point2 hit)
    {
        float bz0 = b.P0.Z - a.P0.Z;
        float ax = a.P1.X - a.P0.X;
        float bx0 = b.P0.X - a.P0.X;
        float az = a.P1.Z - a.P0.Z;
        float bx = b.P1.X - b.P0.X;
        float bz = b.P1.Z - b.P0.Z;
        float num = ax * bz0 - az * bx0;
        float den = az * bx - ax * bz;
        if (den == 0f)
        {
            hit = default;
            return num == 0f ? LineCross.Collinear : LineCross.Parallel;
        }
        float t = num / den;
        float s = (bz0 * bx - bx0 * bz) / den;
        hit = new Point2(bx * t + b.P0.X, bz * t + b.P0.Z);

        // The tests in the original's order: a NaN t counts as inside, a NaN s as outside.
        bool sInside = s >= 0f && s <= 1f;
        if (!(t < 0f || t > 1f))
            return sInside ? LineCross.Both : LineCross.OnB;
        return sInside ? LineCross.OnA : LineCross.None;
    }

    /// <summary>
    /// The rotation about Y by <paramref name="angle"/> radians in the engine's convention
    /// (<c>Matrix44_RotationY</c>, 0x99ED10): row 0 is (cos, 0, sin), row 2 (-sin, 0, cos). This is
    /// the mirror of <see cref="Matrix4x4.CreateRotationY(float)"/>, which puts -sin in M13.
    /// </summary>
    public static Matrix4x4 RotationY(float angle)
    {
        float sin = (float)Math.Sin(angle);
        float cos = (float)Math.Cos(angle);
        return new Matrix4x4(
            cos, 0f, sin, 0f,
            0f, 1f, 0f, 0f,
            -sin, 0f, cos, 0f,
            0f, 0f, 0f, 1f);
    }

    /// <summary>The placement matrix of an object: <see cref="RotationY"/>, then the position.</summary>
    public static Matrix4x4 Placement(Vector3 position, float yaw)
    {
        Matrix4x4 world = RotationY(yaw);
        world.Translation = position;
        return world;
    }

    /// <summary>
    /// The inverse of an affine row matrix; the identity when column 3 is not 0 / 0 / 0 / 1 within
    /// 0.001 (<c>Matrix44_InverseAffine</c>, 0x99EAD0).
    /// </summary>
    public static Matrix4x4 InverseAffine(in Matrix4x4 m)
    {
        if (MathF.Abs(m.M44 - 1f) > 0.001f || MathF.Abs(m.M14) > 0.001f ||
            MathF.Abs(m.M24) > 0.001f || MathF.Abs(m.M34) > 0.001f)
            return Matrix4x4.Identity;
        return Matrix4x4.Invert(m, out Matrix4x4 inverse) ? inverse : Matrix4x4.Identity;
    }

    /// <summary>
    /// Every angle of the triangle in the X-Z plane is at least 30 degrees
    /// (<c>NavTriangle::HasMinAngles</c>, 0x9B6770).
    /// </summary>
    public static bool HasMinAngles(Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 cb = new(c.X - b.X, 0f, c.Z - b.Z);
        Vector3 ac = new(a.X - c.X, 0f, a.Z - c.Z);
        Vector3 ba = new(b.X - a.X, 0f, b.Z - a.Z);
        const float minAngle = MathF.PI / 6f;
        return !(Angle(ac, cb) < minAngle) && !(Angle(ba, ac) < minAngle) && !(Angle(cb, ba) < minAngle);
    }
}
