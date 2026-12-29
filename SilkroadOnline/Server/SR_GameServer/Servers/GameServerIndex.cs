namespace JmxVsro.GameServer.Servers;

/// <summary>
/// The positions of the game servers of the farm (g_mapShardGameServerIndex, CGame::CollectGameServerIDs
/// 0x412360): every SR_GameServer body by ID, numbered from 1 in ID order. The reference regions
/// name their game server by this position (AssocServer).
/// </summary>
/// <remarks>The original takes every game server body of the certification, of every shard.</remarks>
public sealed class GameServerIndex
{
    private ushort[] _bodies = [];

    /// <summary>The body IDs by position (position 1 first).</summary>
    public IReadOnlyList<ushort> Bodies => _bodies;

    /// <summary>sub_412360: the bodies whose module is SR_GameServer (case ignored), in ID order.</summary>
    public void Collect(IEnumerable<(ushort Id, string? Module)> bodies)
    {
        SortedSet<ushort> ids = [];
        foreach ((ushort id, string? module) in bodies)
        {
            if (string.Equals(module, "SR_GameServer", StringComparison.OrdinalIgnoreCase))
                ids.Add(id);
        }
        _bodies = [.. ids];
    }

    /// <summary>The bodies of the certification (<see cref="Collect(IEnumerable{ValueTuple{ushort, string}})"/>).</summary>
    public void CollectFromArchitecture()
    {
        List<(ushort, string?)> bodies = [];
        if (ServerArch.Bodies is { } list)
        {
            foreach (ServerBody body in list)
                bodies.Add((body.Id, body.Module?.Name));
        }
        Collect(bodies);
    }

    /// <summary>sub_412530: the position of the body; 0xFF (asserted) for a body that is not a game server.</summary>
    public byte GetIndex(ushort wBodyID)
    {
        int nPos = Array.BinarySearch(_bodies, wBodyID);
        if (nPos < 0)
        {
            Util.Diagnostics.AssertFail("GameServerIndex.GetIndex " + wBodyID);
            return 0xFF;
        }
        return (byte)(nPos + 1);
    }

    /// <summary>sub_412590: the body of the position; 0 when there is none.</summary>
    public ushort GetBodyID(byte byIndex) =>
        byIndex >= 1 && byIndex <= _bodies.Length ? _bodies[byIndex - 1] : (ushort)0;
}
