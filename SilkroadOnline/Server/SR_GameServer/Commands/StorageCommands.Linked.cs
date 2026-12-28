using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

// The storage operations of the linked storage of a storage item 3-2-3-1, the magic cube
// (GObjPC_StorageManipulator.cpp:1788-1872).
public static partial class StorageCommands
{
    /// <summary>The storage item has no loaded linked storage.</summary>
    public const ushort ErrorNoLinkedStorage = 0x188B;
    /// <summary>The linked storage has no room for the item (CanPushItem).</summary>
    public const ushort ErrorLinkedStorageFull = 0x188A;
    /// <summary>More than the storage item's stack is asked out of it.</summary>
    public const ushort ErrorLinkedStorageCount = 0x188C;
    /// <summary>The storage item already has its linked storage (Data 0xFF).</summary>
    public const ushort ErrorLinkedStorageMade = 0x188D;

    /// <summary>
    /// CGObjPC::StorageOp_PushToLinkedStorage (0x526F20; operation 0x27): an expendable of the
    /// source slot into the linked storage of the storage item 3-2-3-1 of the target slot (no
    /// item: 0x1809; not a storage item: 2). An item that does not match the storage item
    /// (IsMatchingExpendable) between two inventory slots is a plain inventory move (operation 0),
    /// otherwise asserted (2). No linked storage 0x188B; a slot past the inventory size logs "Cook
    /// up slot data!" (asserted, 3); an item without database ID 3; no room 0x188A; then the push
    /// (<see cref="ItemStorage.PushItem"/>): 1, else 2.
    /// </summary>
    public static ushort PushToLinkedStorage(Game game, PlayerCharacter player, StorageUpdate update)
    {
        ItemStorage inventory = player.Inventory;
        InventoryItem? item = inventory[update.SrcSlot];
        InventoryItem? holder = inventory[update.Slot];
        if (item == null || holder == null)
            return StorageError.NoItem;
        if (!holder.IsLinkedStorageItem)
            return 2;
        if ((holder as StorageItem)?.IsMatchingExpendable(item) != true)
        {
            byte bySrc = update.SrcSlot;
            if (bySrc >= FirstInventorySlot && bySrc < EndInventorySlot)
            {
                byte byDst = update.Slot;
                if (byDst >= FirstInventorySlot && byDst < EndInventorySlot)
                {
                    update.Operation = StorageOp.InventoryMove;
                    return inventory.MoveItemInside(update, game.Services.RefData);
                }
            }
            Diagnostics.AssertFail("CGObjPC::StorageOp_PushToLinkedStorage: slots");
            return 2;
        }
        if ((holder as StorageItem)?.Storage is not { } linked)
            return ErrorNoLinkedStorage;
        int nSize = inventory.Size;
        if (update.SrcSlot >= nSize || update.Slot >= nSize)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Cook up slot data! [JID:{unchecked((int)player.JID)}][CharID:{unchecked((int)player.CharID)}]");
            Diagnostics.AssertFail("CGObjPC::StorageOp_PushToLinkedStorage: slot data");
            return StorageError.NotInDB;
        }
        if (!item.HasID64)
            return StorageError.NotInDB;
        if (!linked.CanPushItem(item))
            return ErrorLinkedStorageFull;
        return linked.PushItem(update, inventory) ? StorageError.Ok : (ushort)2;
    }

    /// <summary>
    /// CGObjPC::StorageOp_PopFromLinkedStorage (0x527090; operation 0x28): the full last stack of
    /// the linked storage of the storage item 3-2-3-1 of the source slot (no item: 0x1809; not a
    /// storage item: 2; its stack count below the update's count: 0x188C) into the first empty
    /// inventory slot (none: 0x1807; no linked storage: 0x188B). Parameter 2 is the storage item,
    /// parameter 1 the new inventory item and Params[3] its RefObjID; a failed pop or slot 2.
    /// </summary>
    /// <remarks>The stack count of a storage item (CGItem::GetStockCount) is 1: it is no expendable.</remarks>
    public static ushort PopFromLinkedStorage(Game game, PlayerCharacter player, StorageUpdate update)
    {
        ItemStorage inventory = player.Inventory;
        InventoryItem? holder = inventory[update.SrcSlot];
        if (holder == null)
            return StorageError.NoItem;
        if (!holder.IsLinkedStorageItem)
            return 2;
        int nStock = holder.IsExpendable ? holder.Record.Data : 1;
        if (nStock < (short)update.Count)
            return ErrorLinkedStorageCount;
        update.Slot = inventory.FindFirstEmptySlot(FirstInventorySlot);
        if (update.Slot == 0xFF)
            return StorageError.Full;
        if ((holder as StorageItem)?.Storage is not { } linked)
            return ErrorNoLinkedStorage;
        update.ParamObject = holder;
        InventoryItem? item = linked.PopItemByUpdate(update);
        if (item == null || !inventory.SetItem(update.Slot, item))
            return 2;
        update.ParamItem = item;
        update.Params[3] = unchecked((uint)item.Record.RefItemID);
        return StorageError.Ok;
    }

    /// <summary>
    /// CGObjPC::StorageOp_CheckItemData (0x527180; operation 0x2A): the inventory item of the
    /// target slot must be a 3-2-3 item whose Data is not 0xFF (else 0x188D); no such item 2. The
    /// job then makes its linked storage (_STRG_ADD_LINKED_STORAGE).
    /// </summary>
    public static ushort CheckItemData(Game game, PlayerCharacter player, StorageUpdate update)
    {
        InventoryItem? item = player.Inventory[update.Slot];
        if (item != null && RefTypeID.Is(item.TypeID, 0, 3, 2, 3))
            return item.Record.Data != 0xFF ? StorageError.Ok : ErrorLinkedStorageMade;
        return 2;
    }
}
