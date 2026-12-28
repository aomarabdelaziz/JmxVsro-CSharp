namespace JmxVsro.GameServer.Items;

/// <summary>The storage operations of the exchange and the stalls (CGStorageOP).</summary>
public sealed partial class ItemStorage
{
    // CGStorageOP::FindItemSlot / FindItemByDBID: an inventory starts after the equipment (13);
    // the COS inventory, the chest and the guild chest (types 2-4) start at slot 0; the other
    // storages (avatar inventory, linked storage) have no first slot.
    private int FirstSearchSlot => Type switch
    {
        StorageType.Inventory => Objects.PlayerCharacter.FirstBagSlot,
        StorageType.CosInventory or StorageType.Chest or StorageType.GuildChest => 0,
        _ => -1,
    };

    /// <summary>
    /// CGStorageOP::FindItemSlot (vf15, 0x4BA000): the slot of the item from the first slot of
    /// the storage, 0xFF when it is not there. Storages without a first slot answer 0, as the
    /// original does.
    /// </summary>
    public byte FindItemSlot(InventoryItem? item)
    {
        int nFirst = FirstSearchSlot;
        if (nFirst < 0)
            return 0;
        if (nFirst > Size)
            return 0xFF;
        for (int i = nFirst; i < Size; ++i)
        {
            if (_slots[i] == item)
                return (byte)i;
        }
        return 0xFF;
    }

    /// <summary>
    /// CGStorageOP::FindItemByDBID (vf18, 0x4BA420): the item of the ID64 from the first slot of
    /// the storage, null when it is not there.
    /// </summary>
    public InventoryItem? FindItemByDBID(long nID64)
    {
        int nFirst = FirstSearchSlot;
        if (nFirst < 0 || nFirst > Size)
            return null;
        for (int i = nFirst; i < Size; ++i)
        {
            InventoryItem? item = _slots[i];
            if (item != null && item.ID64 == nID64)
                return item;
        }
        return null;
    }

    /// <summary>
    /// CGStorageOP::ProtectItemsFromPenaltyDrop (vf35, 0x4BAB10): every item of a loaded storage
    /// gets the lock <paramref name="nProtect"/>.
    /// </summary>
    public void ProtectItemsFromPenaltyDrop(int nProtect)
    {
        if (!HasOwner)
            return;
        for (int i = 0; i < Size; ++i)
        {
            if (_slots[i] is { } item)
                item.ItemLock = nProtect;
        }
    }
}
