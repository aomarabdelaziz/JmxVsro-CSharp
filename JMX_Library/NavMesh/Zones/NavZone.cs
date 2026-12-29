using System.Numerics;
using JmxVsro.NavMesh.Meshes;

namespace JmxVsro.NavMesh.Zones;

/// <summary>
/// An event name of an object mesh (C++ <c>SNavCallBack2</c>), shared by every mesh that names it
/// (<see cref="NavWorld.RegisterObjectInfo"/>). A name with a rotation suffix "_r&lt;degrees&gt;" gets
/// an ID from 0xFFFF0000 upwards and the rotation.
/// </summary>
public sealed class NavObjectInfo
{
    internal NavObjectInfo(string name, uint id, float yaw, uint value)
    {
        Name = name;
        Id = id;
        Yaw = yaw;
        Value = value;
    }

    /// <summary>The name without its rotation suffix (lower case when it had one).</summary>
    public string Name { get; }

    /// <summary>0 without a rotation suffix, else from 0xFFFF0000 upwards.</summary>
    public uint Id { get; }

    /// <summary>The rotation of the suffix (radians).</summary>
    public float Yaw { get; }

    public uint Value { get; internal set; }
}

/// <summary>An event zone definition of navmesh\objectstring.ifo (C++ <c>SNavEventZoneDef</c>).</summary>
public sealed record NavZoneDef(string Name, uint Value, RegionId Region, Vector3 Position, float Radius);

/// <summary>
/// An event zone (C++ <c>SNavCallBack</c>): a zone the game server created by code name
/// (<see cref="NavWorld.CreateZoneObject"/>), or the zone of an object instance's event area
/// (<see cref="NavWorld.RegisterInstanceZone"/>). The zone callback receives it.
/// </summary>
public sealed class NavZone
{
    /// <summary>The flag set by <see cref="NavWorld.CreateZoneObject"/> (<c>m_dwFlag</c>).</summary>
    public uint Flag { get; internal set; }

    /// <summary>The zone ID of the game server (<c>m_dwZoneID</c>).</summary>
    public uint ZoneId { get; internal set; }

    /// <summary>
    /// The name the zone stands for (<c>m_pZoneDef</c>'s first member): the definition's name or,
    /// for an object zone, the event name; null without one.
    /// </summary>
    public string? Name { get; internal set; }

    /// <summary>The objectstring.ifo definition (only when zone objects are made from the definitions).</summary>
    public NavZoneDef? Definition { get; internal set; }

    /// <summary>The region of the position; <see cref="RegionId.None"/> without a position.</summary>
    public RegionId Region { get; internal set; } = RegionId.None;

    public Vector3 Position { get; internal set; }

    /// <summary>The radius; for an object zone the rotation (radians) instead.</summary>
    public float Radius { get; internal set; }

    /// <summary>The zone of an object instance (<c>m_byObject</c>).</summary>
    public bool IsObjectZone { get; internal set; }

    /// <summary>The instance of an object zone.</summary>
    public MeshInstance? Instance { get; internal set; }

    /// <summary>The border edges of an object zone's area (<c>m_pVec28</c>), null without.</summary>
    public ObjEdge[]? BorderEdges { get; internal set; }

    /// <summary>A "GATE" zone (<c>m_dwGate</c>, set by the game server).</summary>
    public bool IsGate { get; set; }

    public override string ToString() => $"{Name ?? "?"} #{ZoneId} {Region}";
}

/// <summary>
/// An event area of an object instance (C++ <c>SNavEventArea</c>): the centre and the edges bordering
/// it (sides shared by two cells of the area cancel out).
/// </summary>
public sealed class NavEventArea
{
    private readonly List<ObjEdge?> _edges = [];

    public NavEventArea(Vector3 center) => Center = center;

    public Vector3 Center { get; internal set; }

    /// <summary>The border edges; a null entry stands for a missing side of a cell (as in the original).</summary>
    public IReadOnlyList<ObjEdge?> Edges => _edges;

    internal void AddEdge(ObjEdge? edge)
    {
        if (!_edges.Contains(edge))
            _edges.Add(edge);
    }

    internal void ToggleEdge(ObjEdge? edge)
    {
        if (!_edges.Remove(edge))
            _edges.Add(edge);
    }

    /// <summary>
    /// Puts the edges in the order of the original's pointer set: none first, then the outline
    /// edges, then the inner edges, each by index.
    /// </summary>
    internal void SortEdges() => _edges.Sort(static (a, b) => Key(a).CompareTo(Key(b)));

    private static long Key(ObjEdge? edge) =>
        edge is null ? -1 : (edge.IsOutline ? 0L : 1L << 32) + edge.Index;
}
