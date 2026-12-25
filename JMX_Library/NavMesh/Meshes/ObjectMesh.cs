using System.Numerics;
using JmxVsro.NavMesh.Cells;
using JmxVsro.NavMesh.Geometry;
using JmxVsro.NavMesh.IO;
using JmxVsro.NavMesh.Loading;
using JmxVsro.NavMesh.Zones;

namespace JmxVsro.NavMesh.Meshes;

/// <summary>
/// The navigation mesh of an object (C++ <c>CRTNavMeshObj</c>, a "JMXVBMS 0110" file): a building
/// or a dungeon block. Its triangle cells, outline / inner edges, a 100-unit grid of the outline
/// edges for the crossing search, and the events of edges and cells.
/// </summary>
/// <remarks>
/// The mesh builder of the original (<c>Simplify</c>, <c>CollapseEdges</c>, <c>Validate</c>,
/// <c>Save</c>, <c>SaveFile</c>, <c>IsEdgeUnique</c>) is not ported: the game server never turns it
/// on (<c>CMapLoader::m_by2088</c> stays 0).
/// </remarks>
public sealed class ObjectMesh : NavMeshBase
{
    private const float GridCellSize = 100f;

    private ObjEdge[][] _grid = [];
    private float _gridOriginX, _gridOriginZ;
    private int _gridWidth, _gridHeight;

    internal ObjectMesh(NavWorld world) : base(world, NavMeshKind.Object) { }

    public Vector3[] Positions { get; private set; } = [];

    /// <summary>The direction of every vertex (cos, -sin of the loader's 256-step table): the wall step.</summary>
    public Vector2[] Directions { get; private set; } = [];

    public NavCellTri[] Cells { get; private set; } = [];

    /// <summary>The outline edges (<c>m_avecEdge[0]</c>): the border of the mesh, the links.</summary>
    public ObjEdge[] OutlineEdges { get; private set; } = [];

    /// <summary>The inner edges (<c>m_avecEdge[1]</c>): between two cells.</summary>
    public ObjEdge[] InnerEdges { get; private set; } = [];

    /// <summary>The event names by index (<c>m_vecEventName</c>).</summary>
    public string[] EventNames { get; private set; } = [];

    /// <summary>The event entries by index (<c>m_vecEvent</c>).</summary>
    public NavObjectInfo[] Events { get; private set; } = [];

    /// <summary>
    /// A two-cell mesh with the single event "event": a pad the move tries on the terrain first
    /// (<c>m_by94</c>).
    /// </summary>
    public bool IsEventPad { get; private set; }

    /// <summary>The flags of the file header (<c>m_dwFlags98</c>); bit 3 opens marked edges.</summary>
    public uint FileFlags { get; private set; }

    // ------------------------------------------------------------------------------------------
    // Loading

    /// <summary>
    /// The mesh behind the file header (<c>CRTNavMeshObj::Load</c>, 0x9B36A0). Flags: bit 0 the edges
    /// carry an event byte, bit 1 the cells, bit 2 the event names follow. False on incomplete input
    /// or a bad index.
    /// </summary>
    internal bool Load(ref NavReader reader, MapLoader loader, uint flags)
    {
        FileFlags = flags;
        if (!reader.TryReadInt32(out int vertexCount) || vertexCount < 0 || vertexCount > reader.Remaining / 13)
            return false;
        var positions = new Vector3[vertexCount];
        var directions = new Vector2[vertexCount];
        for (int i = 0; i < vertexCount; i++)
        {
            if (!reader.TryReadVector3(out positions[i]) || !reader.TryReadByte(out byte direction))
                return false;
            directions[i] = loader.GetDirection(direction);
        }
        Positions = positions;
        Directions = directions;

        if (!reader.TryReadInt32(out int cellCount) || cellCount < 0 || cellCount > reader.Remaining / 8)
            return false;
        var cells = new NavCellTri[cellCount];
        for (int i = 0; i < cellCount; i++)
        {
            if (!reader.TryReadUInt16(out ushort v0) || !reader.TryReadUInt16(out ushort v1) ||
                !reader.TryReadUInt16(out ushort v2) || !reader.TryReadUInt16(out ushort cellFlags) ||
                v0 >= vertexCount || v1 >= vertexCount || v2 >= vertexCount)
                return false;
            var cell = new NavCellTri(this, i, positions[v0], positions[v1], positions[v2], cellFlags);
            if ((flags & 2) != 0)
            {
                if (!reader.TryReadByte(out byte cellEvent))
                    return false;
                cell.Event = cellEvent;
            }
            cells[i] = cell;
        }
        Cells = cells;

        if (!TryReadEdges(ref reader, flags, true, out ObjEdge[] outline) || !TryReadEdges(ref reader, flags, false, out ObjEdge[] inner))
            return false;
        OutlineEdges = outline;
        InnerEdges = inner;

        string[] names = [];
        if ((flags & 4) != 0)
        {
            if (!reader.TryReadInt32(out int eventCount) || eventCount < 0 || eventCount > reader.Remaining / 4)
                return false;
            names = new string[eventCount];
            for (int i = 0; i < eventCount; i++)
            {
                if (!reader.TryReadString(out names[i]))
                    return false;
            }
        }
        if (!TryReadGrid(ref reader))
            return false;

        // The event names register only once the whole mesh has loaded (they change the world's table).
        if ((flags & 4) != 0)
        {
            var events = new NavObjectInfo[names.Length];
            for (int i = 0; i < names.Length; i++)
                events[i] = World.RegisterObjectInfo(names[i], 0);
            Events = events;
            EventNames = names;
            if (names.Length == 1 && cellCount == 2 && events[0].Name is "event" or "EVENT")
                IsEventPad = true;
        }
        return true;
    }

    private bool TryReadEdges(ref NavReader reader, uint flags, bool outline, out ObjEdge[] edges)
    {
        edges = [];
        if (!reader.TryReadInt32(out int count) || count < 0 || count > reader.Remaining / 9)
            return false;
        var result = new ObjEdge[count];
        for (int i = 0; i < count; i++)
        {
            if (!reader.TryReadUInt16(out ushort v0) || !reader.TryReadUInt16(out ushort v1) ||
                !reader.TryReadUInt16(out ushort c0) || !reader.TryReadUInt16(out ushort c1) ||
                !reader.TryReadByte(out byte kind) ||
                c0 >= Cells.Length || (c1 != 0xFFFF && c1 >= Cells.Length) ||
                v0 >= Positions.Length || v1 >= Positions.Length)
                return false;
            NavCellTri cellA = Cells[c0];
            NavCellTri? cellB = c1 != 0xFFFF ? Cells[c1] : null;
            var edge = new ObjEdge(this, v0, v1, cellA, cellB, kind) { Index = i, IsOutline = outline };
            cellA.AddSide(edge);
            cellB?.AddSide(edge);
            if ((flags & 1) != 0)
            {
                if (!reader.TryReadByte(out byte edgeEvent))
                    return false;
                edge.Event = edgeEvent;
            }
            result[i] = edge;
        }
        edges = result;
        return true;
    }

    /// <summary>The edge grid (<c>SNavObjGrid::Load</c>, 0x9B3270): cells of outline edge indexes.</summary>
    private bool TryReadGrid(ref NavReader reader)
    {
        if (!reader.TryReadSingle(out _gridOriginX) || !reader.TryReadSingle(out _gridOriginZ) ||
            !reader.TryReadInt32(out _gridWidth) || !reader.TryReadInt32(out _gridHeight) ||
            !reader.TryReadUInt32(out uint cellCount) || cellCount > (uint)reader.Remaining / 4)
            return false;
        var grid = new ObjEdge[cellCount][];
        for (int i = 0; i < grid.Length; i++)
        {
            if (!reader.TryReadUInt32(out uint count) || count > (uint)reader.Remaining / 2)
                return false;
            var entries = count == 0 ? [] : new ObjEdge[count];
            for (int j = 0; j < entries.Length; j++)
            {
                if (!reader.TryReadUInt16(out ushort index) || index >= OutlineEdges.Length)
                    return false;
                entries[j] = OutlineEdges[index];
            }
            grid[i] = entries;
        }
        _grid = grid;
        return true;
    }

    // ------------------------------------------------------------------------------------------
    // Queries

    /// <summary>The first cell holding x / z sets Y (slot 1, 0x9B4A90).</summary>
    public override bool FindHeight(ref Vector3 position)
    {
        foreach (NavCellTri cell in Cells)
        {
            if (cell.ProjectContains(ref position))
                return true;
        }
        return false;
    }

    /// <summary>A cell holds x / z of the position (0x9B4C50).</summary>
    public bool ContainsPoint(Vector3 position)
    {
        foreach (NavCellTri cell in Cells)
        {
            Vector3 probe = position;
            if (cell.ProjectContains(ref probe))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The cell holding x / z whose height is nearest to Y; the position goes onto it and the cell's
    /// event is dispatched (0x9B4B00). Null when no cell holds it.
    /// </summary>
    public NavCellTri? FindCell(ref Vector3 position)
    {
        float best = -1f;
        NavCellTri? bestCell = null;
        Vector3 bestPosition = position;
        foreach (NavCellTri cell in Cells)
        {
            Vector3 probe = position;
            if (!cell.ProjectContains(ref probe))
                continue;
            float distance = MathF.Abs(probe.Y - position.Y);
            if (distance < best || best < 0f)
            {
                best = distance;
                bestCell = cell;
                bestPosition = probe;
            }
        }
        position = bestPosition;
        if (bestCell is not null && (bestCell.Event & 0xC0) != 0)
            DispatchEvent(bestCell.Event, -1, bestCell.Index);
        return bestCell;
    }

    /// <summary>
    /// The cell whose triangle the segment crosses nearest to <paramref name="from"/>
    /// (0x9B5D10); null when none.
    /// </summary>
    public NavCellTri? FindNearestHit(Vector3 from, Vector3 to, out Vector3 hit)
    {
        float best = RegionId.FarDistance;
        NavCellTri? bestCell = null;
        hit = default;
        foreach (NavCellTri cell in Cells)
        {
            if (!cell.Triangle.IntersectSegment(from, to, out Vector3 point))
                continue;
            float distance = Vector3.Distance(point, from);
            if (distance < best)
            {
                best = distance;
                hit = point;
                bestCell = cell;
            }
        }
        return bestCell;
    }

    /// <summary>
    /// The cell of the outline edge with the position pulled onto it: where the line from the cell
    /// centre to the position crosses a side, stepped towards the centre; Y on the triangle
    /// (<c>EnterByEdge</c>, 0x9B5800).
    /// </summary>
    public NavCellTri EnterByEdge(int edgeIndex, ref Vector3 position)
    {
        NavCellTri cell = OutlineEdges[edgeIndex].GetOtherCell(null)!;
        var line = new Segment2(new Point2(cell.CenterX, cell.CenterZ), Point2.From(position));
        for (int i = 0; i < 3; i++)
        {
            ObjEdge? side = cell.GetSide(i);
            if (side is not null && NavMath.IntersectLines(side.Line.Segment, line, out Point2 crossing) == LineCross.Both)
            {
                Point2 stepped = cell.StepToCenter(crossing);
                position.X = stepped.X;
                position.Z = stepped.Z;
                break;
            }
        }
        cell.ProjectContains(ref position);
        return cell;
    }

    /// <summary>The box of the vertices, through <paramref name="world"/> (0x9B5C10).</summary>
    public NavBox GetBoundingBox(in Matrix4x4 world)
    {
        NavBox box = NavBox.Empty;
        foreach (Vector3 position in Positions)
            box.Extend(Vector3.Transform(position, world));
        return box;
    }

    // ------------------------------------------------------------------------------------------
    // Events

    /// <summary>
    /// The event of an edge or cell byte: kind bit 0 with a &lt; b dispatches an enter, kind bit 1
    /// with a &gt; b a leave (<c>DispatchEdgeEvent</c>, 0x9B4CD0).
    /// </summary>
    private NavMoveResult DispatchEvent(byte eventByte, int a, int b)
    {
        NavObjectInfo info = Events[eventByte & 0x3F];
        int kind = eventByte >> 6;
        if ((kind & 1) != 0 && a < b)
            return World.DispatchZoneEvent(info, enter: true);
        if ((kind & 2) != 0 && a > b)
            return World.DispatchZoneEvent(info, enter: false);
        return NavMoveResult.None;
    }

    private const NavMoveResult StopMask = NavMoveResult.Refused | NavMoveResult.Collided;

    private void MarkEdgeHit(NavCellTri cell, Point2 crossing, ref NavMoveResult flags)
    {
        flags |= NavMoveResult.MarkedEdge;
        if ((FileFlags & 8) != 0)
            flags |= NavMoveResult.MarkedEdgeOpen;
        Vector3 hit = new(crossing.X, 0f, crossing.Z);
        cell.SetHeight(ref hit);
        World.EdgeHit = hit;
    }

    // ------------------------------------------------------------------------------------------
    // Moves

    /// <summary>
    /// The move of a place (slot 2, 0x9B5A80): a place on one of this mesh's cells moves across the
    /// cells; a place coming from another mesh searches the edge it crossed from the end back to
    /// the start.
    /// </summary>
    internal override NavMoveResult ResolveMove(int mode, int flags, ref NavPlace current, ref NavPlace next, NavMoveContext context)
    {
        NavMoveResult result = NavMoveResult.None;
        NavCell? startCell = current.Cell;
        next.Cell = startCell;
        if (startCell is NavCellTri cell && ReferenceEquals(cell.Mesh, this))
        {
            Point2 from = Point2.From(current.Position);
            Point2 to = Point2.From(next.Position);
            int side = cell.Triangle.ClassifyXZ(from);
            if (side == 0)
            {
                from = cell.StepToCenter(from);
            }
            else if (side == -1)
            {
                var line = new Segment2(from, new Point2(cell.CenterX, cell.CenterZ));
                for (int i = 0; i < 3; i++)
                {
                    ObjEdge? edge = cell.GetSide(i);
                    if (edge is not null && NavMath.IntersectLines(edge.Line.Segment, line, out Point2 crossing) == LineCross.Both)
                    {
                        from = cell.StepToCenter(crossing);
                        break;
                    }
                }
            }
            NavCellTri? reached = MoveAcrossCells(cell, from, ref to, ref result, flags, context, null);
            next.Position.X = to.X;
            next.Position.Z = to.Z;
            reached?.SetHeight(ref next.Position);
            next.Cell = reached;
            return result;
        }

        Vector3 end = current.Position;
        NavCellTri? entered = FindEdgeCross(next.Position, startCell as NavCellTri, ref end, ref result, flags);
        if ((result & (NavMoveResult.Collided | NavMoveResult.OnObject)) != 0)
        {
            next.Position.X = end.X;
            next.Position.Z = end.Z;
            if (entered is null)
            {
                next.Position.Y = end.Y;
                next.Cell = current.Cell;
                return result;
            }
            if (ReferenceEquals(entered.Mesh, this))
            {
                entered.SetHeight(ref next.Position);
                next.Cell = entered;
                return result;
            }
        }
        next.Cell = entered ?? (NavCell?)null;
        if (entered is null && startCell is not NavCellTri)
            next.Cell = startCell;
        return result;
    }

    /// <summary>
    /// The move from <paramref name="from"/> to <paramref name="to"/> over the cell sides, starting
    /// in <paramref name="cell"/> (<c>MoveAcrossCells</c>, 0x9B5380; recursive). The cell where the
    /// move ends; null for a wall (<paramref name="to"/> then lies 0.01 past the nearer corner).
    /// </summary>
    private NavCellTri? MoveAcrossCells(NavCellTri cell, Point2 from, ref Point2 to, ref NavMoveResult flags,
                                        int mode, NavMoveContext context, ObjEdge? cameOver)
    {
        while (true)
        {
            var line = new Segment2(from, to);
            ObjEdge? edge = null;
            Point2 crossing = default;
            for (int i = 0; i < 3; i++)
            {
                ObjEdge? side = cell.GetSide(i);
                if (side is not null && !ReferenceEquals(side, cameOver) &&
                    NavMath.IntersectLines(side.Line.Segment, line, out crossing) == LineCross.Both)
                {
                    edge = side;
                    break;
                }
            }
            if (edge is null)
                return cell;

            context.HitEdge = edge;
            if (context.Limit == 0)
            {
                flags |= NavMoveResult.OutOfCrossings;
                return cell;
            }
            context.Limit--;

            NavCellTri? other = edge.GetOtherCell(cell);
            if ((edge.Event & 0xC0) != 0)
            {
                NavMoveResult eventResult = DispatchEvent(edge.Event, cell.Index, other?.Index ?? -1);
                if ((eventResult & StopMask) != 0)
                {
                    to = cell.StepToCenter(crossing);
                    flags |= eventResult;
                    return cell;
                }
            }
            byte cellEvent = cell.Event;
            if ((cellEvent & 0xC0) != 0 && (other is null || (other.Event & 0xC0) == 0 || ((cellEvent ^ other.Event) & 0x3F) != 0))
            {
                NavMoveResult eventResult = DispatchEvent(cellEvent, cell.Index, -1);
                if ((eventResult & StopMask) != 0)
                {
                    flags |= eventResult;
                    return cell;
                }
            }

            byte kind = edge.Kind;
            if ((kind & 0x80) != 0)
                MarkEdgeHit(cell, crossing, ref flags);
            if ((kind & 0x20) != 0)
                flags |= NavMoveResult.CrossedExit;

            if ((kind & 4) != 0)
            {
                // A passable edge: the other cell's event, then on into it (unless one-way against the move).
                byte otherEvent = other!.Event;
                if ((otherEvent & 0xC0) != 0 && ((cell.Event & 0xC0) == 0 || ((otherEvent ^ cell.Event) & 0x3F) != 0))
                {
                    NavMoveResult eventResult = DispatchEvent(otherEvent, -1, other.Index);
                    if ((eventResult & StopMask) != 0)
                    {
                        to = cell.StepToCenter(crossing);
                        flags |= eventResult;
                        return cell;
                    }
                }
                if ((kind & 2) != 0 && ReferenceEquals(edge.CellA, cell))
                    flags |= NavMoveResult.Collided;
                if ((flags & NavMoveResult.Collided) == 0 && (kind & 1) != 0 && ReferenceEquals(edge.CellB, cell))
                    flags |= NavMoveResult.Collided;
                if ((flags & NavMoveResult.Collided) != 0)
                {
                    to = cell.StepToCenter(crossing);
                    return cell;
                }
                from = other.StepToCenter(crossing);
                cell = other;
                cameOver = edge;
                continue;
            }

            if ((kind & 8) != 0)
            {
                flags |= NavMoveResult.CrossedLink;
                context.LinkEdge = edge.IsOutline ? edge.Index : -1;
            }
            if (mode != 0 && (kind & 0x12) != 0)
            {
                flags |= NavMoveResult.Collided;
                to = cell.StepToCenter(crossing);
                return cell;
            }

            // A wall.
            flags |= NavMoveResult.Wall;
            to = edge.StepPastNearerCorner(crossing);
            return null;
        }
    }

    /// <summary>
    /// The outline edge between <paramref name="from"/> and <paramref name="to"/> that the segment
    /// crosses nearest to <paramref name="to"/>, found through the edge grid (<c>FindEdgeCross</c>,
    /// 0x9B4D30; edges of kind 0x10 are skipped). Without one: <paramref name="cell"/>. With one:
    /// its events, its marks, then a one-way edge in mode 1 moves <paramref name="to"/> past the
    /// nearer corner (Collided); otherwise <paramref name="to"/> becomes the crossing stepped into
    /// the edge's cell (OnObject), which is returned.
    /// </summary>
    private NavCellTri? FindEdgeCross(Vector3 from, NavCellTri? cell, ref Vector3 to, ref NavMoveResult flags, int mode)
    {
        int minX = ClampGridIndex((int)(((double)to.X - _gridOriginX) / GridCellSize), _gridWidth);
        int minZ = ClampGridIndex((int)(((double)to.Z - _gridOriginZ) / GridCellSize), _gridHeight);
        int maxX = ClampGridIndex((int)(((double)from.X - _gridOriginX) / GridCellSize), _gridWidth);
        int maxZ = ClampGridIndex((int)(((double)from.Z - _gridOriginZ) / GridCellSize), _gridHeight);
        if (minX > maxX) (minX, maxX) = (maxX, minX);
        if (minZ > maxZ) (minZ, maxZ) = (maxZ, minZ);

        ObjEdge? best = null;
        float bestDistance = 0f;
        Point2 bestCrossing = default;
        var segment = new Segment2(Point2.From(to), Point2.From(from));
        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                if (x < 0 || z < 0 || x >= _gridWidth || z >= _gridHeight)
                    continue;
                int index = x + z * _gridWidth;
                if ((uint)index >= (uint)_grid.Length)
                    continue;
                foreach (ObjEdge edge in _grid[index])
                {
                    if ((edge.Kind & 0x10) != 0)
                        continue;
                    if (NavMath.IntersectLines(edge.Line.Segment, segment, out Point2 crossing) != LineCross.Both)
                        continue;
                    float dx = to.X - crossing.X, dz = to.Z - crossing.Z;
                    float distance = dz * dz + dx * dx;
                    if (best is null || bestDistance > distance)
                    {
                        bestDistance = distance;
                        best = edge;
                        bestCrossing = crossing;
                    }
                }
            }
        }
        if (best is null)
            return cell;

        NavCellTri cellA = best.CellA;
        if ((best.Event & 0xC0) != 0)
        {
            NavMoveResult eventResult = DispatchEvent(best.Event, -1, cellA.Index);
            if ((eventResult & StopMask) != 0)
            {
                flags |= eventResult;
                return null;
            }
        }
        if ((best.Kind & 0x80) != 0)
            MarkEdgeHit(cellA, bestCrossing, ref flags);
        if ((best.Kind & 0x20) != 0)
            flags |= NavMoveResult.CrossedExit;
        if ((best.Kind & 1) != 0 && mode == 1)
        {
            Point2 past = best.StepPastNearerCorner(bestCrossing);
            to.X = past.X;
            to.Z = past.Z;
            flags |= NavMoveResult.Collided;
            return cell;
        }
        if ((cellA.Event & 0xC0) != 0)
        {
            NavMoveResult eventResult = DispatchEvent(cellA.Event, -1, cellA.Index);
            if ((eventResult & StopMask) != 0)
            {
                flags |= eventResult;
                return null;
            }
        }
        flags |= NavMoveResult.OnObject;
        Point2 stepped = cellA.StepToCenter(bestCrossing);
        to.X = stepped.X;
        to.Z = stepped.Z;
        return cellA;
    }

    /// <summary>
    /// The CLAMP() of a grid index (lines 720 .. 724). An empty dimension logs a fatal line in the
    /// original and gives 0.
    /// </summary>
    private static int ClampGridIndex(int value, int count)
    {
        if (count - 1 < 0)
            return 0;
        if (value < 0)
            return 0;
        return value >= count - 1 ? count - 1 : value;
    }

    /// <summary>
    /// The point projected onto the nearest edge it lies beside (the foot of the perpendicular, Y
    /// from the edge's cell), else the nearest corner (<c>ProjectOnEdges</c>, 0x9B5E40). False and
    /// zero without edges.
    /// </summary>
    public static bool ProjectOnEdges(Vector3 point, ReadOnlySpan<ObjEdge> edges, out Vector3 result)
    {
        result = Vector3.Zero;
        if (edges.IsEmpty)
            return false;
        float px = point.X, pz = point.Z;
        int bestIndex = -1;
        float best = 0f;
        for (int i = 0; i < edges.Length; i++)
        {
            Vector3 c0 = edges[i].Corner0, c1 = edges[i].Corner1;
            float dx = c1.X - c0.X, dz = c1.Z - c0.Z;
            float ax = px - c0.X, az = pz - c0.Z;
            float bx = px - c1.X, bz = pz - c1.Z;
            if (!(0.0 < az * dz + ax * dx))
                continue;
            if (!(0.0 < bz * -dz + bx * -dx))
                continue;
            float distanceSq;
            if (dx == 0f)
            {
                distanceSq = ax * ax;
            }
            else
            {
                float slope = (float)(((double)c1.Z - c0.Z) / ((double)c1.X - c0.X));
                float offset = (float)((double)slope * px - pz + c0.Z - (double)c0.X * slope);
                distanceSq = (float)((double)offset * offset / ((double)slope * slope + 1.0));
            }
            if (best > distanceSq || bestIndex < 0)
            {
                bestIndex = i;
                best = distanceSq;
            }
        }
        if (bestIndex < 0)
        {
            float nearest = -1f;
            foreach (ObjEdge edge in edges)
            {
                foreach (Vector3 corner in (ReadOnlySpan<Vector3>)[edge.Corner0, edge.Corner1])
                {
                    float vx = corner.X - px, vz = corner.Z - pz;
                    float distanceSq = vz * vz + vx * vx;
                    if (distanceSq < nearest || nearest < 0f)
                    {
                        nearest = distanceSq;
                        result = corner;
                    }
                }
            }
            return true;
        }
        ObjEdge bestEdge = edges[bestIndex];
        Vector3 start = bestEdge.Corner0;
        Point2 direction = EdgeLine.Normalize(new Point2(bestEdge.Corner1.X - start.X, bestEdge.Corner1.Z - start.Z));
        float hx = px - start.X, hz = pz - start.Z;
        float along = MathF.Sqrt(hz * hz + hx * hx - best);
        result.X = direction.X * along + start.X;
        result.Z = along * direction.Z + start.Z;
        bestEdge.GetOtherCell(null)!.SetHeight(ref result);
        return true;
    }

    /// <summary>Not used: an object mesh has no cell of its own to resolve (slot 3 is empty).</summary>
    public override void ResolveCell(ref NavPlace place) { }
}
