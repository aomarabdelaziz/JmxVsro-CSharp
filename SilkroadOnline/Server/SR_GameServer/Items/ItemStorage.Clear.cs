namespace JmxVsro.GameServer.Items;

public sealed partial class ItemStorage
{
    /// <summary>
    /// CGStorage::Clear (GStorage.cpp:104): the items go, the owner, the size and the capacity are
    /// reset, so the storage may be loaded again.
    /// </summary>
    /// <remarks>
    /// The original also resets the type to -1 and removes each item object from the game; the
    /// port's type is fixed (<see cref="HasOwner"/> tests the owner) and its items are no game objects.
    /// </remarks>
    public void Clear()
    {
        _slots = [];
        _owner = default;
        Capacity = 0;
        Size = 0;
    }
}
