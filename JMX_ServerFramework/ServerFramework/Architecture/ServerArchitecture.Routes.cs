namespace OpenVSRO.ServerFramework;

// The route table (ServerBody_BuildRouteTable): for every other body the cord this server sends
// through to reach it.
public sealed partial class ServerArchitecture
{
    private readonly Dictionary<ushort, ServerCord> _routes = [];

    /// <summary>The cord to send through to reach the body (ServerBody_Find); null without a path.</summary>
    public ServerCord? FindRoute(ushort wBodyId) => _routes.GetValueOrDefault(wBodyId);

    /// <summary>
    /// A body with a cord to this server is reached through that cord; any other through the
    /// first hop of the first path a depth-first search over the cords finds.
    /// </summary>
    private void BuildRouteTable()
    {
        HashSet<ushort> visited = [];
        foreach (ServerBody target in Bodies)
        {
            if (target == Self)
                continue;

            ServerCord? direct = CordsOf(Self.Id).FirstOrDefault(cord => PeerOf(cord, Self) == target);
            if (direct != null)
            {
                _routes.TryAdd(target.Id, direct);
                continue;
            }

            visited.Clear();
            visited.Add(Self.Id);
            ServerCord? hop = FindFirstHop(Self, target.Id, 0, visited);
            if (hop != null && FindCord(hop.Id) is { } cord)
                _routes.TryAdd(target.Id, cord);
        }
    }

    /// <summary>
    /// Depth-first search from the body (not back over <paramref name="dwSkipCordId"/>) to the
    /// target; returns the cord leaving <paramref name="from"/> on the path found, null without one.
    /// </summary>
    private ServerCord? FindFirstHop(ServerBody from, ushort wTargetId, uint dwSkipCordId, HashSet<ushort> visited)
    {
        foreach (ServerCord cord in CordsOf(from.Id))
        {
            if (cord.Id == dwSkipCordId)
                continue;
            ServerBody? peer = PeerOf(cord, from);
            if (peer == null)
                continue;
            if (peer.Id == wTargetId)
                return cord;
            if (visited.Add(peer.Id) && FindFirstHop(peer, wTargetId, cord.Id, visited) != null)
                return cord;
        }
        return null;
    }
}
