using System.Numerics;
using JmxVsro.NavMesh.Cells;
using JmxVsro.NavMesh.Meshes;

namespace JmxVsro.NavMesh;

/// <summary>
/// The place of an object on the navigation mesh (C++ <c>NavPlace</c>, <c>GOBJ_PLACE</c> of every
/// game object): the cell it stands on, the object instance (field) or dungeon block it stands in,
/// and its position in its region.
/// </summary>
public struct NavPlace
{
    /// <summary>The cell (null when none): a terrain quad or a triangle of an object mesh.</summary>
    public NavCell? Cell;

    /// <summary>
    /// The object instance of a field place standing on an object mesh, or the dungeon block of a
    /// dungeon place; null on bare terrain.
    /// </summary>
    public NavPlacement? Placement;

    /// <summary>The region of the position.</summary>
    public RegionId Region;

    /// <summary>The position in the region (a dungeon: in the dungeon).</summary>
    public Vector3 Position;

    public NavPlace(RegionId region, Vector3 position)
    {
        Cell = null;
        Placement = null;
        Region = region;
        Position = position;
    }

    /// <summary>The position and region are the same (cells are not compared).</summary>
    public readonly bool SamePosition(in NavPlace other) => Region == other.Region && Position == other.Position;

    public override readonly string ToString() => $"{Region} ({Position.X:0.##}, {Position.Y:0.##}, {Position.Z:0.##})";
}

/// <summary>
/// The result bits of a move (<c>CRegionManagerBody::ResolveMove</c> and the mesh moves). The game
/// server tests them as bit masks, so they keep the original values.
/// </summary>
[Flags]
public enum NavMoveResult : uint
{
    None = 0,
    /// <summary>The move stopped short (a one-way or event edge, the circle of a dungeon block).</summary>
    Collided = 0x1,
    /// <summary>The move crossed an outline edge into a linked instance / block (edge kind 8).</summary>
    CrossedLink = 0x2,
    /// <summary>The move ended on an object mesh.</summary>
    OnObject = 0x4,
    /// <summary>The move crossed an exit edge (edge kind 0x20: a dungeon entrance).</summary>
    CrossedExit = 0x8,
    /// <summary>The move ran into a wall of an object mesh.</summary>
    Wall = 0x10,
    /// <summary>The move ran out of edge crossings (the limit of the move).</summary>
    OutOfCrossings = 0x20,
    /// <summary>The move crossed a marked edge (edge kind 0x80; the see-through test of CanSee).</summary>
    MarkedEdge = 0x80,
    /// <summary>The marked edge belongs to a mesh with flag 8.</summary>
    MarkedEdgeOpen = 0x100,
    /// <summary>The next region's mesh is not loaded (a terrain move over a global edge).</summary>
    NoNextMesh = 0xFFFF,
    /// <summary>The move is refused.</summary>
    Refused = 0x10000000,
    /// <summary>The place left the object meshes it was on (a region change of an instance move).</summary>
    OffMesh = 0x20000000,
}

/// <summary>The working state of one move (C++ <c>SNavMoveContext</c>, the parts the server uses).</summary>
internal sealed class NavMoveContext
{
    /// <summary>The index of the outline edge with kind 8 the move crossed (<c>dw00</c>).</summary>
    public int LinkEdge;

    /// <summary>The edge crossings left (<c>nLimit</c>); each object mesh crossing takes one.</summary>
    public int Limit;

    /// <summary>The object mesh edge the move crossed last (<c>pHitEdge</c>).</summary>
    public ObjEdge? HitEdge;

    public void Reset(int limit)
    {
        LinkEdge = 0;
        Limit = limit;
        HitEdge = null;
    }

    public NavMoveContext Clone() => new() { LinkEdge = LinkEdge, Limit = Limit, HitEdge = HitEdge };
}
