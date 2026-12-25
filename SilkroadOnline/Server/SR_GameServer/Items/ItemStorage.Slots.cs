using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The slot operations of a storage (CGStorageOP, GStorageOP.cpp) and the move inside one storage
/// (CGStorage::MoveItemInside, GParamKeeper.cpp). Every slot index is checked against the usable
/// size (m_nSize) as in the original.
/// </summary>
public sealed partial class ItemStorage
{
    /// <summary>
    /// CLogBuilder::LogStorageUpdate for the updates of this storage that the original logs while
    /// it applies them (a removed stack, a full merged stack). Null: nothing is logged.
    /// </summary>
    public Action<StorageUpdate>? UpdateLogger { get; set; }

    private bool InRange(int nSlot) => nSlot >= 0 && nSlot < Size;

    /// <summary>CGStorageOP::SetItem (vf01, 0x4B9BE0): the item into an empty usable slot.</summary>
    public bool SetItem(int nSlot, InventoryItem? item)
    {
        if (item == null || !InRange(nSlot) || _slots[nSlot] != null)
            return false;
        _slots[nSlot] = item;
        return true;
    }

    /// <summary>CGStorageOP::PopItem (vf03, 0x4B9B50): takes the item out of its slot.</summary>
    public InventoryItem? PopItem(int nSlot)
    {
        if (!InRange(nSlot))
            return null;
        InventoryItem? item = _slots[nSlot];
        _slots[nSlot] = null;
        return item;
    }

    /// <summary>CGStorageOP::MoveItem (vf04, 0x4B9AC0): an item to an empty slot.</summary>
    public bool MoveItem(int nFrom, int nTo)
    {
        if (!InRange(nFrom) || !InRange(nTo) || _slots[nFrom] == null || _slots[nTo] != null)
            return false;
        _slots[nTo] = PopItem(nFrom);
        return true;
    }

    /// <summary>
    /// CGStorageOP::SplitItemTo (vf06, 0x4B9C60): <paramref name="nCount"/> of an expendable stack
    /// go to a new item (no ID64) in the empty slot <paramref name="nTo"/>. A count of the whole
    /// stack or more is asserted.
    /// </summary>
    public InventoryItem? SplitItemTo(int nFrom, int nTo, int nCount, ReferenceData refData)
    {
        if (!InRange(nFrom) || !InRange(nTo))
            return null;
        InventoryItem? item = _slots[nFrom];
        if (item == null || _slots[nTo] != null || !item.IsExpendable)
            return null;
        if (nCount >= item.StockCount)
        {
            Diagnostics.AssertFail("CGStorageOP::SplitItemTo: count");
            return null;
        }
        InventoryItem? split = item.SplitStack(nCount, refData);
        if (split == null)
            return null;
        split.Record.ID64 = 0;
        _slots[nTo] = split;
        return split;
    }

    /// <summary>CGStorageOP::SwapItem (vf07, 0x4B9DB0): two items change slots.</summary>
    public bool SwapItem(int nSlot1, int nSlot2)
    {
        if (!InRange(nSlot1) || !InRange(nSlot2))
            return false;
        InventoryItem? item1 = _slots[nSlot1], item2 = _slots[nSlot2];
        if (item1 == null || item2 == null)
            return false;
        _slots[nSlot1] = item2;
        _slots[nSlot2] = item1;
        return true;
    }

    /// <summary>
    /// CGStorage::CheckType (GStorage.cpp:234): the updates logged with their item: operations
    /// 0, 1 and 0x10 except a split, and operations 9 and 0x14.
    /// </summary>
    public static bool CheckType(byte byOperation, byte byMoveType) => byOperation switch
    {
        0 or 1 or 16 => byMoveType != StorageUpdate.MoveType.Split,
        9 or 20 => true,
        _ => false,
    };

    /// <summary>
    /// CGStorageOP::RemoveItemByUpdate (vf08, 0x4B9E40): the item of the update's source
    /// (<paramref name="nIndex"/> 0) or target slot (1) is removed; for a player's storage and an
    /// update of <see cref="CheckType"/> the update is logged first with the item's serial.
    /// </summary>
    public void RemoveItemByUpdate(StorageUpdate update, int nIndex)
    {
        int nSlot = nIndex == 0 ? update.SrcSlot : update.Slot;
        if (_owner.IsPlayer && CheckType(update.Operation, update.Move))
        {
            update.ItemSerial = InRange(nSlot) ? _slots[nSlot]?.Record.Serial64 ?? 0 : 0;
            UpdateLogger?.Invoke(update);
        }
        RemoveItem(nSlot);
    }

    /// <summary>
    /// CGStorageOP::RemoveItem (vf09, 0x4B9EF0): the item leaves its slot. The original also
    /// removes the item object from the game (CGame::RemoveObject); the port's items are not
    /// game objects, so dropping the reference is all.
    /// </summary>
    public void RemoveItem(int nSlot)
    {
        if (InRange(nSlot))
            PopItem(nSlot);
    }

    /// <summary>
    /// CGStorageOP::FindFirstEmptySlot (vf10, 0x4B9F20): the first empty slot from
    /// <paramref name="nFirst"/>, 0xFF when there is none. An inventory asserts a start below
    /// slot 13 (the equipment), an avatar inventory a negative one.
    /// </summary>
    public byte FindFirstEmptySlot(int nFirst)
    {
        if (Type == StorageType.Inventory && nFirst < Objects.PlayerCharacter.FirstBagSlot)
            Diagnostics.AssertFail("CGStorageOP::FindFirstEmptySlot: equipment slot");
        else if (Type == StorageType.AvatarInventory && nFirst < 0)
            Diagnostics.AssertFail("CGStorageOP::FindFirstEmptySlot: negative slot");
        if (nFirst > Size)
            return 0xFF;
        for (int i = Math.Max(nFirst, 0); i < Size; ++i)
        {
            if (_slots[i] == null)
                return (byte)i;
        }
        return 0xFF;
    }

    /// <summary>
    /// CGStorageOP::CountCanBeMerged (GStorageOP.cpp:375): how many of <paramref name="item"/> the
    /// stack of the slot takes (0 for an empty slot or an item not in the database).
    /// </summary>
    public int CountCanBeMerged(int nSlot, InventoryItem item)
    {
        if (!InRange(nSlot))
            return 0;
        InventoryItem? dest = _slots[nSlot];
        if (dest == null || !dest.HasID64)
            return 0;
        return dest.GetMergeCount(item) ?? 0;
    }

    /// <summary>
    /// CGStorage::MoveItemInside (GParamKeeper.cpp:32): the move of an update inside this storage,
    /// deciding its move type: to an empty slot a move (a non-expendable or the whole stack) or a
    /// split (an inventory only); onto an item a merge when the stacks merge, else a swap. A merge
    /// that empties the source removes it (Params[0] 0), else Params[0] is 1 unless the source is
    /// gold of type 1; a full target stack is logged.
    /// </summary>
    /// <returns><see cref="StorageError.Ok"/> or the error.</returns>
    public ushort MoveItemInside(StorageUpdate update, ReferenceData refData)
    {
        int nFrom = update.SrcSlot, nTo = update.Slot;
        if (nFrom == nTo || !InRange(nFrom) || !InRange(nTo))
            return StorageError.BadSlot;
        InventoryItem? from = _slots[nFrom];
        if (from == null)
            return StorageError.NoItem;
        int nCount = (short)update.Count;
        if (nCount <= 0)
            return StorageError.BadCount;
        if (!from.HasID64)
            return StorageError.NotInDB;

        InventoryItem? to = _slots[nTo];
        if (to == null)
        {
            if (!from.IsExpendable || nCount == from.StockCount)
            {
                update.Move = StorageUpdate.MoveType.Move;
                MoveItem(nFrom, nTo);
                return StorageError.Ok;
            }
            if (nCount >= from.StockCount)
                return StorageError.CountTooBig;
            if (Type != StorageType.Inventory)
                return StorageError.InvalidOp;
            update.Move = StorageUpdate.MoveType.Split;
            return SplitItemTo(nFrom, nTo, nCount, refData) != null ? StorageError.Ok : StorageError.Dead;
        }

        if (!to.HasID64)
            return StorageError.NotInDB;
        int nMerge = CountCanBeMerged(nTo, from);
        if (nMerge <= 0)
        {
            update.Move = StorageUpdate.MoveType.Swap;
            SwapItem(nFrom, nTo);
            return StorageError.Ok;
        }
        if (!from.IsExpendable || !to.IsExpendable)
        {
            Diagnostics.AssertFail("CGStorage::MoveItemInside: merge of a non-expendable");
            return StorageError.Dead;
        }
        update.Move = StorageUpdate.MoveType.Merge;
        update.Count = (ushort)nMerge;
        from.StockCount = unchecked((ushort)(from.StockCount - nMerge));
        to.StockCount = unchecked((ushort)(to.StockCount + nMerge));
        if (from.StockCount == 0)
        {
            RemoveItemByUpdate(update, 0);
            update.Params[0] = 0;
            return StorageError.Ok;
        }
        update.Params[0] = from.IsGoldType1 ? 0u : 1u;
        if (to.IsFullStack)
            UpdateLogger?.Invoke(update);
        return StorageError.Ok;
    }
}
