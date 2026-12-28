using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

// The insert of an item the database already created (GStorageOP.cpp:
// CGStorageOP::InsertItemWithCreatedItemInDataBase, CGStorage::InsertItemWithCreatedItemInDataBase).
public sealed partial class ItemStorage
{
    /// <summary>
    /// CGStorageOP::InsertItemWithCreatedItemInDataBase (GStorageOP.cpp:651; the storage call
    /// passes no options: OptLevel 0, no magic parameters): an occupied slot fails; a new item
    /// record of the reference (an unknown one asserts) gets the data (a stack of TypeID 3-3 within
    /// its max stack, else a durability that is valid for the reference and a slot valid for the
    /// option level 0), becomes an item (<see cref="InventoryItem.Create"/>) in the slot and takes
    /// the database's ID64 and serial. False on any failure.
    /// </summary>
    /// <remarks>
    /// The original's first argument (the owner's world position, CGObjFactory::CreateItem) is not
    /// used by the port's item factory.
    /// </remarks>
    public bool InsertItemWithCreatedItemInDataBase(ReferenceData refData, JmxVsro.BSLib.DB.DBTable? itemTable, long nID64, long nSerial, int nRefItemID, byte bySlot, int nData)
    {
        if (this[bySlot] != null)
            return false;
        InstanceItem record = ItemRecords.Create(itemTable);
        record.RefItemID = nRefItemID;
        record.ResolveRefObj(refData);
        if (record.RefObj is not RefObjItem refItem)
        {
            Diagnostics.AssertFail("CGStorageOP::InsertItemWithCreatedItemInDataBase: item " + nRefItemID);
            return false;
        }
        if (RefTypeID.Is(refItem.TypeID, 0, 3, 3))
        {
            if (!refItem.IsWithinMaxStack(unchecked((ushort)nData)))
                return false;
            record.Data = nData;
        }
        else
        {
            if (!refItem.IsValidSlotForItem(0) || !refItem.IsValidDurability(unchecked((uint)nData)))
                return false;
            record.OptLevel = 0;
            record.Data = nData;
            record.MagParamNum = 0;
        }
        if (InventoryItem.Create(record, refData) is not { } item)
            return false;
        SetItem(bySlot, item);
        record.ID64 = nID64;
        record.Serial64 = nSerial;
        return true;
    }
}
