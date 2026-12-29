namespace JmxVsro.GameServer.Items;

/// <summary>The errors of the chest operations (GObjPC_StorageManipulator.cpp).</summary>
public static class ChestError
{
    /// <summary>The chest is not loaded, or the NPC has no chest (3).</summary>
    public const ushort NotLoaded = 3;
    /// <summary>The gold is not enough (0x180F).</summary>
    public const ushort NotEnoughGold = 0x180F;
    /// <summary>The item may not be kept in the chest (0x1843).</summary>
    public const ushort CannotStore = 0x1843;
    /// <summary>The COS of a summoner item is out (0x18B2).</summary>
    public const ushort CosOut = 0x18B2;
}

public sealed partial class ItemStorage
{
    /// <summary>
    /// CGStorage::MoveItemTo (GObjPC_StorageManipulator.cpp:275, sub_523F70): the item of the
    /// update's source slot goes to the target slot of <paramref name="to"/>. A slot out of the
    /// sizes answers 3, an empty source 0x1809, an item not in the database 3, a summoner whose COS
    /// is out 0x18B2. A taken target slot becomes the first empty slot of the target (from 0 for
    /// a chest or a guild chest, else 13; 0 for an avatar inventory), 0x1807 without one.
    /// </summary>
    public ushort MoveItemTo(StorageUpdate update, ItemStorage to)
    {
        if (update.SrcSlot >= Size || update.Slot >= to.Size)
            return StorageError.NotInDB;
        InventoryItem? item = this[update.SrcSlot];
        if (item == null)
            return StorageError.NoItem;
        if (!item.HasID64)
            return StorageError.NotInDB;
        if (item.IsContainerSummoner && item.IsSummonerCosOut)
            return ChestError.CosOut;
        if (to[update.Slot] != null)
        {
            int nType = (int)to.Type;
            int nFirst = nType is 3 or 4 ? 0 : 13;
            update.Slot = to.FindFirstEmptySlot(nType != 5 ? nFirst : 0);
            if (update.Slot == StorageOp.None)
                return StorageError.Full;
            to.SetItem(update.Slot, PopItem(update.SrcSlot));
            return StorageError.Ok;
        }
        PopItem(update.SrcSlot);
        to.SetItem(update.Slot, item);
        return StorageError.Ok;
    }
}
