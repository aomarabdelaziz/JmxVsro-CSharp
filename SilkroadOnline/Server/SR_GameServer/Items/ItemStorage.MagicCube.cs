using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The operations of the magic cube (the linked storage of a storage item 3-2-3-1, storage type 6,
/// CGMagicCubeStorageOP, GMagicCubeStorageOP.cpp): stacks of one item kind filled from slot 0 on;
/// items are pushed onto and popped from the last stack, each as a sub-update of the storage
/// update.
/// </summary>
/// <remarks>
/// Where the original stores an item address in a parameter of the update (m_adwParam[1] / [2]),
/// the port keeps the object in <see cref="StorageUpdate.ParamItem"/> /
/// <see cref="StorageUpdate.ParamObject"/>; a number there is kept in <see cref="StorageUpdate.Params"/>
/// and, for the item log, boxed in the object field.
/// </remarks>
public sealed partial class ItemStorage
{
    /// <summary>
    /// CGMagicCubeStorageOP::GetLatestAvailableSlot (vf41, 0x4BC0C0): the last slot of the filled
    /// run from slot 0 (also 0 for an empty cube); 0xFF (asserted) when an item follows a gap.
    /// </summary>
    public byte GetLatestAvailableSlot()
    {
        int nCount = Size;
        if (nCount < 0)
            return 0xFF;
        int nSlot = 0;
        while (nSlot < nCount && _slots[nSlot] != null)
            ++nSlot;
        for (int i = nSlot; i < nCount; ++i)
        {
            if (_slots[i] != null)
            {
                Diagnostics.AssertFail("CGMagicCubeStorageOP::GetLatestAvailableSlot: gap");
                return 0xFF;
            }
        }
        return nSlot == 0 ? (byte)0 : (byte)(nSlot - 1);
    }

    /// <summary>
    /// CGMagicCubeStorageOP::CanPushItem (vf40, 0x4BC4F0): the empty slots (FindTotalEmptySlot, a
    /// BYTE) times MaxStack, plus the Data of a last stack below MaxStack (the original adds the
    /// count, not the room), hold the count of the item.
    /// </summary>
    public bool CanPushItem(InventoryItem item)
    {
        int nMaxStack = item.MaxStack;
        uint dwRoom = (uint)(byte)CountEmptySlot(0, -1) * unchecked((uint)nMaxStack);
        InventoryItem? last = this[GetLatestAvailableSlot()];
        if (last != null && unchecked((uint)last.Record.Data) < unchecked((uint)nMaxStack))
            dwRoom += unchecked((uint)last.Record.Data);
        return dwRoom >= unchecked((uint)item.Record.Data);
    }

    /// <summary>
    /// CGMagicCubeStorageOP::PushItem (vf38, 0x4BC150): the item of the update's source slot of
    /// <paramref name="source"/> (its count becomes the update's count, the item its parameter 1)
    /// goes into the slot after the last stack when that stack is full, else onto the last slot,
    /// which must then be empty. The sub-update (the slots, the storage item of the update's target
    /// slot as its item, the cube count before and after) goes into the update. False (asserted)
    /// when the slot is taken or past the end.
    /// </summary>
    public bool PushItem(StorageUpdate update, ItemStorage source)
    {
        InventoryItem? item = source[update.SrcSlot];
        if (item == null)
        {
            // The original reads the item unchecked.
            Diagnostics.AssertFail("CGMagicCubeStorageOP::PushItem: no item");
            return false;
        }
        if (unchecked((uint)item.Record.Data) >= 0x7FFF)
            Diagnostics.AssertFail("CGMagicCubeStorageOP::PushItem: count");
        update.Count = unchecked((ushort)item.Record.Data);
        update.ParamItem = item;
        byte bySlot = GetLatestAvailableSlot();
        if (bySlot == 0xFF)
            return false;
        int nSlot = bySlot;
        InventoryItem? last = this[nSlot];
        if (last != null && last.Record.Data == last.MaxStack)
        {
            ++bySlot;
            nSlot = bySlot;
            last = this[nSlot];
        }
        int nBefore = CountStackedItems(bInDB: true);
        int nAfter = nBefore + (short)update.Count;
        StorageUpdate sub = new()
        {
            Operation = update.Operation,
            PC = update.PC,
            PC2 = update.PC2,
            SrcSlot = update.SrcSlot,
            Slot = bySlot,
            ParamItem = source[update.Slot],
            ParamObject = (uint)nBefore,
        };
        sub.Params[2] = unchecked((uint)nBefore);
        sub.Params[3] = unchecked((uint)nAfter);
        if (last == null && nSlot < Size)
        {
            sub.Move = StorageUpdate.MoveType.Move;
            source.PopItem(sub.SrcSlot);
            SetItem(sub.Slot, item);
            update.Subs.Add(sub);
            return true;
        }
        Diagnostics.AssertFail("CGMagicCubeStorageOP::PushItem: slot taken");
        return false;
    }

    /// <summary>
    /// CGMagicCubeStorageOP::PopItemByUpdate (vf02, 0x4BC370): only a full last stack is popped.
    /// The sub-update (the update's target slot, the last slot as its source, the storage item of
    /// the update's parameter 2 as its item, the cube count before and after the update's count)
    /// goes into the update first; null for an empty cube or a last stack that is not full.
    /// </summary>
    public InventoryItem? PopItemByUpdate(StorageUpdate update)
    {
        byte byLast = GetLatestAvailableSlot();
        if (byLast == 0xFF)
            return null;
        InventoryItem? item = this[byLast];
        if (item == null)
            return null;
        int nRoom = item.MaxStack - item.Record.Data;
        int nBefore = CountStackedItems(bInDB: true);
        StorageUpdate sub = new()
        {
            Operation = update.Operation,
            PC = update.PC,
            PC2 = update.PC2,
            ParamItem = update.ParamObject,
            ParamObject = (uint)nBefore,
        };
        sub.Params[2] = unchecked((uint)nBefore);
        sub.Params[3] = unchecked((uint)(nBefore - (short)update.Count));
        if (nRoom != 0)
            return null;
        sub.Slot = update.Slot;
        sub.Move = StorageUpdate.MoveType.Move;
        sub.SrcSlot = byLast;
        update.Subs.Add(sub);
        return PopItem(sub.SrcSlot);
    }
}
