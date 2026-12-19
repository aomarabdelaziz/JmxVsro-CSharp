namespace OpenVSRO.ShardManager.Servers;

/// <summary>
/// The game server bodies by their 1-based position (g_mapGameServerIndex, unk_89A020): the
/// AssocServer of a region is that position.
/// </summary>
public sealed class GameServerIndex
{
    // body ID -> 1-based position, in ID order
    private readonly SortedDictionary<ushort, int> _index = [];

    /// <summary>The body IDs in position order.</summary>
    public IEnumerable<ushort> BodyIds => _index.Keys;

    /// <summary>The number of game servers.</summary>
    public int Count => _index.Count;

    /// <summary>
    /// CMainProcess_CollectGameServerIDs (0x40c030): every body whose module is
    /// "SR_GameServer" (ignoring the case), numbered from 1 in ID order.
    /// </summary>
    public void Collect(IEnumerable<(ushort BodyId, string ModuleName)> bodies)
    {
        _index.Clear();
        SortedSet<ushort> ids = [];
        foreach ((ushort id, string module) in bodies)
        {
            if (string.Equals(module, "SR_GameServer", StringComparison.OrdinalIgnoreCase))
                ids.Add(id);
        }
        int nIndex = 1;
        foreach (ushort id in ids)
            _index.Add(id, nIndex++);
    }

    /// <summary>CMainProcess_GetGameServerIDByIndex (0x40c200): the ID at position <paramref name="byIndex"/>, 0xFFFF if none.</summary>
    public ushort GetIdByIndex(byte byIndex)
    {
        byte n = 1;
        foreach (ushort id in _index.Keys)
        {
            if (n == byIndex)
                return id;
            ++n;
        }
        return 0xFFFF;
    }
}
