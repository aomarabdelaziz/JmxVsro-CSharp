namespace JmxVsro.GameServer.Objects;

/// <summary>
/// CGObjIDAllocator (the factory +4; GObj.cpp): the game IDs of the objects. A new ID is the next
/// one after the last that is not in use (0 is skipped after 0xFFFFFFFF).
/// </summary>
public sealed class GameObjectIds
{
    private readonly HashSet<uint> _inUse = [];
    private uint _last;

    /// <summary>The IDs in use.</summary>
    public int Count => _inUse.Count;

    /// <summary>CGObjFactory::Create (0x489720): the last ID back to 0 (the IDs in use stay).</summary>
    public void Restart() => _last = 0;

    /// <summary>sub_489560: the next free ID, taken.</summary>
    public uint Allocate()
    {
        do
        {
            if (++_last == 0)
                _last = 1;
        }
        while (_inUse.Contains(_last));
        _inUse.Add(_last);
        return _last;
    }

    /// <summary>sub_484050 (CGObjFactory::ReleaseGameID): the ID is free again (an unknown one is ignored).</summary>
    public void Release(uint dwGameID) => _inUse.Remove(dwGameID);

    /// <summary>The ID is in use.</summary>
    public bool IsInUse(uint dwGameID) => _inUse.Contains(dwGameID);
}
