using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The linked storage of a storage item 3-2-3-1 (the magic cube) in the storage update job
/// (AQ_StorageUpdater::Init cases 39 .. 42, AsyncQuery_Storage.cpp:586-643, and
/// BuildMoveBetweenStorages, AsyncQuery_Storage.cpp:780).
/// </summary>
public sealed partial class StorageUpdateJob
{
    /// <summary>
    /// Cases 39 (0x27, into the linked storage) and 40 (0x28, out of it): the storage item of the
    /// inventory (operation 39 its target slot, 40 its source slot) must be a loaded storage item
    /// 3-2-3-1 and the update must have sub-updates; each sub-update is a move between the
    /// inventory and the linked storage (<see cref="BuildMoveBetweenStorages"/>) with the storage
    /// item's ID64.
    /// </summary>
    private bool BuildLinkedStorageMoves(ItemStorage inventory)
    {
        bool bPush = Update.Operation == StorageOp.PushToLinkedStorage;
        byte bySlot = bPush ? Update.Slot : Update.SrcSlot;
        if (inventory[bySlot] is not { IsLinkedStorageItem: true } holder)
            return false;
        if ((holder as StorageItem)?.Storage is not { } linked)
            return false;
        if (Update.Subs.Count == 0)
            return false;
        foreach (StorageUpdate sub in Update.Subs)
        {
            long nItemID = holder.ID64;
            bool bResult = bPush
                ? BuildMoveBetweenStorages(sub, inventory, linked, nItemID)
                : BuildMoveBetweenStorages(sub, linked, inventory, nItemID);
            if (!bResult)
                return false;
        }
        return true;
    }

    /// <summary>
    /// AQ_StorageUpdater::BuildMoveBetweenStorages (AsyncQuery_Storage.cpp:780): the JID and CharID
    /// of the sub-update's player (none: "AQ_StorageUpdater::Init() Failed - Line: 1466"), the dirty
    /// group 2 of both items cleared, a move type other than 0 logged (line 1575), no target item
    /// false; then "{?=CALL _STRG_MOVE_ITEM (op, JID, CharID, the storage item's ID64, from, to, the
    /// target's Data, 0)}".
    /// </summary>
    private bool BuildMoveBetweenStorages(StorageUpdate sub, ItemStorage from, ItemStorage to, long nItemID)
    {
        PlayerCharacter? pc = sub.PC;
        uint dwJID = pc?.JID ?? 0;
        uint dwCharID = pc?.CharID ?? 0;
        if (dwJID == 0 || dwCharID == 0)
        {
            LogInitFailed(1466);
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildMoveBetweenStorages: no player");
            return false;
        }
        InventoryItem? fromItem = from[sub.SrcSlot];
        InventoryItem? toItem = to[sub.Slot];
        int nToData = toItem?.Record.Data ?? 0;
        fromItem?.Record.ClearDirty(2);
        toItem?.Record.ClearDirty(2);
        if (sub.Move != StorageUpdate.MoveType.Move)
        {
            Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::Init() Failed! - Line: 1575");
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildMoveBetweenStorages: move type");
            return false;
        }
        if (toItem == null)
            return false;
        _queries.Add(Format($"{{?=CALL _STRG_MOVE_ITEM ({sub.Operation},{dwJID},{dwCharID},{nItemID},{sub.SrcSlot},{sub.Slot},{nToData},{0})}}"));
        return _queries.Count != 0;
    }

    /// <summary>
    /// Case 41 (0x29, an item of the linked storage deleted, DelItem_EXT kind 6): the storage item
    /// of the inventory slot Params[2] must be a storage item 3-2-3-1; the item of the source slot
    /// of its linked storage is deleted (<see cref="BuildDeleteItem"/>) with the storage item's ID64.
    /// </summary>
    /// <remarks>A storage item whose storage is not loaded (the original reads it unchecked) fails.</remarks>
    private bool BuildLinkedStorageDelete(PlayerCharacter player, ItemStorage inventory)
    {
        if (inventory[unchecked((int)Update.Params[2])] is not { IsLinkedStorageItem: true } holder)
            return false;
        if ((holder as StorageItem)?.Storage is not { } linked)
            return false;
        return BuildDeleteItem(player, linked, holder.ID64);
    }

    /// <summary>
    /// Case 42 (0x2A, the linked storage of a storage item made): the item of the target slot of
    /// the player's inventory becomes the job's item; it must be a 3-2-3 item with Data 0; then
    /// "{CALL _STRG_ADD_LINKED_STORAGE (?, CharID, slot )}" (the return value is the storage
    /// item's ID64, <see cref="SetItemDBID"/>).
    /// </summary>
    private bool BuildAddLinkedStorage(PlayerCharacter player)
    {
        _newItem = player.Inventory[Update.Slot];
        if (_newItem == null)
            return false;
        if (!RefTypeID.Is(_newItem.TypeID, 0, 3, 2, 3))
            return false;
        if (_newItem.Record.Data != 0)
            return false;
        _queries.Add(Format($"{{CALL _STRG_ADD_LINKED_STORAGE (?, {unchecked((int)player.CharID)}, {Update.Slot} )}}"));
        return true;
    }
}
