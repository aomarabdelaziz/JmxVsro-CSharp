using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

// The stack lookups of the item makers (CGStorageOP::FindItemHasSameRefObj GStorageOP.cpp:282,
// CGStorage::FindStackSlotByCodeName GParamKeeper.cpp:111).
public sealed partial class ItemStorage
{
    /// <summary>CGStorage::GetFirstItemSlot (GStorage.h:214): 13 for a player's inventory, 0 for any other storage.</summary>
    public int FirstItemSlot => Type == StorageType.Inventory ? 13 : 0;

    /// <summary>
    /// CGStorageOP::FindItemHasSameRefObj (GStorageOP.cpp:282): the first item of the range
    /// <paramref name="nFirst"/> .. <paramref name="nEnd"/> (exclusive) with the reference object
    /// (<paramref name="bInDB"/>: only an item with an ID64); null (slot 0xFF) for none or a range
    /// outside the storage.
    /// </summary>
    public InventoryItem? FindItemHasSameRefObj(bool bInDB, int nFirst, int nEnd, RefObjCommon? refObj, out byte bySlot)
    {
        bySlot = 0xFF;
        if (refObj == null)
            return null;
        if (nFirst < 0 || nEnd > Size || nFirst > nEnd)
            return null;
        for (int i = nFirst; i < nEnd; ++i)
        {
            InventoryItem? item = this[i];
            if (item == null)
                continue;
            if (bInDB && item.Record.ID64 == 0)
                continue;
            if (ReferenceEquals(item.Record.RefObj, refObj))
            {
                bySlot = (byte)i;
                return item;
            }
        }
        return null;
    }

    /// <summary>
    /// CGStorage::FindStackSlotByCodeName (GParamKeeper.cpp:111): the slot of the first stack (an
    /// item in the database) of the code name's item that takes <paramref name="nCount"/> more
    /// within its MaxStack, searched from <see cref="FirstItemSlot"/>; 0xFF for none, an unknown
    /// code name or an object that is no item (or a cash item).
    /// </summary>
    public byte FindStackSlotByCodeName(ReferenceData refData, string codeName, int nCount)
    {
        int nLast = Size;
        int nFirst = FirstItemSlot;
        if (!refData.ObjectsByCodeName.TryGetValue(codeName, out RefObjCommon? refObj))
            return 0xFF;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0xC)
            return 0xFF;
        for (int n = nFirst; n < nLast; ++n)
        {
            InventoryItem? item = FindItemHasSameRefObj(true, nFirst, nLast, refObj, out byte bySlot);
            if (item == null)
                return 0xFF;
            if (item.Record.RefObj == null)
                Util.Diagnostics.AssertFail("CGStorage::FindStackSlotByCodeName: no reference");
            int nMaxStack = item.MaxStack;
            if (GetStockCount(item) + nCount <= nMaxStack)
                return bySlot;
            nFirst = bySlot + 1;
        }
        return 0xFF;
    }

    // CGItem::GetStockCount (slot 314): the Data of an expendable, 1 for any other item.
    private static int GetStockCount(InventoryItem item) => item.IsExpendable ? item.Record.Data : 1;
}
