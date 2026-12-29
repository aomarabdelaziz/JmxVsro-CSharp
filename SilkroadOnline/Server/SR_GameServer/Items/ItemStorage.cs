using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>The types of storage (CGStorage +m_nType; the operation class of each, CGStorageOP::GetByType).</summary>
public enum StorageType
{
    /// <summary>Not initialised.</summary>
    None = -1,
    /// <summary>The inventory of a player (CGPCInventoryOP).</summary>
    Inventory = 0,
    /// <summary>The inventory of a COS (CGCOSInventoryOP).</summary>
    CosInventory = 2,
    /// <summary>The chest of the account, kept by the storage NPCs (CGChestOP).</summary>
    Chest = 3,
    /// <summary>The guild chest the guild's lock member opens (GOBJ_STORAGE_GUILD_CHEST, type 4).</summary>
    GuildChest = 4,
    /// <summary>The avatar inventory of a player, 5 slots (CGAvatarInventoryOP).</summary>
    AvatarInventory = 5,
    /// <summary>The storage of a storage item, the magic cube (CGMagicCubeStorageOP).</summary>
    LinkedStorage = 6,
}

/// <summary>Who owns a storage, for its checks and log lines.</summary>
/// <param name="Name">The character name.</param>
/// <param name="ID64">The database ID of the owner (CGObj::GetID64: the CharID of a player).</param>
/// <param name="IsPlayer">The owner is a player (the slot checks apply).</param>
/// <param name="TypeID">The TypeID of the owner.</param>
public readonly record struct StorageOwner(string Name, long ID64, bool IsPlayer, ushort TypeID);

/// <summary>
/// A storage of items (CGStorage, GStorage.cpp, with the operations of CGStorageOP that the
/// loaded storages use): the slots of an inventory, avatar inventory or storage item.
/// </summary>
/// <remarks>
/// The original reaches the operations through a class per storage type; the port keeps the one
/// storage class and tests the type where the operations differ (the stack count of a storage
/// item). The slots are an array of the capacity.
/// </remarks>
public sealed partial class ItemStorage(StorageType type)
{
    private InventoryItem?[] _slots = [];
    private StorageOwner _owner;

    /// <summary>+m_nType.</summary>
    public StorageType Type { get; } = type;
    /// <summary>+m_nSize: the usable slots (the available size, at most the capacity).</summary>
    public int Size { get; private set; }
    /// <summary>+m_nCapacity.</summary>
    public int Capacity { get; private set; }

    /// <summary>The item of the slot, null when it is empty or out of range.</summary>
    public InventoryItem? this[int nSlot] => (uint)nSlot < (uint)_slots.Length ? _slots[nSlot] : null;

    /// <summary>
    /// CGStorage::Init (0x4B7A10): the size, the items of the records into their slots (the slot
    /// list, or the record order without one), each with its binding options and rent info.
    /// Expendables with no stack get 1, with too big a stack the maximum (both logged). A player
    /// with more rows than slots, or an item past the capacity, fails (logged).
    /// </summary>
    /// <param name="nAvailable">The available size.</param>
    /// <param name="nCapacity">The capacity.</param>
    /// <param name="items">The item records; the items taken leave the list.</param>
    /// <param name="slots">The slot of each record (PCDATA_ITEM_ENTRY), null for the record order; emptied after.</param>
    /// <param name="options">The binding options of the items (taken by their items), or null.</param>
    /// <param name="rentInfos">The rent infos of the items (taken by their items), or null.</param>
    /// <param name="refData">The reference data of the items.</param>
    /// <param name="owner">The owner.</param>
    public bool Load(int nAvailable, int nCapacity, List<InstanceItem> items, List<byte>? slots,
                     List<InstanceBindingOptionWithItem>? options, List<InstanceRentItemInfo>? rentInfos,
                     ReferenceData refData, StorageOwner owner)
    {
        if (Size != 0 || Capacity != 0)
            Diagnostics.AssertFail("CGStorage::Init: initialised twice");
        _owner = owner;
        Capacity = nCapacity;
        Size = Math.Min(nAvailable, nCapacity);
        if (nCapacity == 0 || Size == 0)
            return true;

        if (owner.IsPlayer && items.Count > Size)
        {
            int nUsed = slots is { Count: > 0 } ? slots.Count : -1;
            Diagnostics.Log(LogFlags.FatalToFile,
                $"OBJDBID[{owner.ID64}] (Item RowCnt:{items.Count} / Available size:{Size} / Used Slot size:{nUsed})");
            Diagnostics.AssertFail("CGStorage::Init: more rows than slots");
            Size = 0;
            return false;
        }
        if (slots != null && slots.Count != items.Count)
        {
            Diagnostics.AssertFail("CGStorage::Init: slots and items differ");
            Diagnostics.Log(LogFlags.FatalToFile,
                $"Invalid Inventory Information! OBJDBID[{unchecked((int)owner.ID64)}] Slot[{slots.Count}] Item[{items.Count}]");
        }

        _slots = new InventoryItem?[Capacity];
        int nIndex = 0;
        while (items.Count > 0)
        {
            int nSlot = slots != null ? slots[nIndex] : nIndex;
            if (owner.IsPlayer && Capacity <= nSlot)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"[{owner.Name}] have items over their Inventory Size");
                return false;
            }
            InventoryItem? item = InventoryItem.Create(items[0], refData);
            if (item == null)
                return false;
            if (options != null)
                item.TakeBindingOptions(options);
            FixStack(item, nSlot);
            if (!AttachRentInfo(rentInfos, item))
                return false;
            items.RemoveAt(0);
            if (nSlot >= _slots.Length)
            {
                // The original's vector::at throws here (a storage that is not a player's).
                Diagnostics.AssertFail("CGStorage::Init: slot past the capacity");
                return false;
            }
            _slots[nSlot] = item;
            ++nIndex;
        }
        slots?.Clear();
        return true;
    }

    // The stack check of CGStorage::Init for the expendables that are not gold.
    private void FixStack(InventoryItem item, int nSlot)
    {
        if (!item.IsExpendable || item.IsGold)
            return;
        string codeName = item.Record.RefObj?.CodeName128 ?? string.Empty;
        if (item.StockCount == 0)
        {
            Diagnostics.Log(LogFlags.Fatal,
                $"Stockable Item count is 0!! [StorageType: {(int)Type}, Slot: {nSlot}, CodeName: {codeName}]");
            item.StockCount = 1;
        }
        else if (item.StockCount > item.MaxStack)
        {
            Diagnostics.Log(LogFlags.Fatal,
                $"Stoackable Item count is exceeded maximum count! [StorageType: {(int)Type}, Slot: {nSlot}, Count: {item.StockCount}, CodeName: {codeName}]");
            item.StockCount = unchecked((ushort)item.MaxStack);
        }
    }

    /// <summary>
    /// CGStorage::AttachRentInfo (sub_4B7930): the first rent info of the item's ID64 goes to the item
    /// and leaves the list. False (asserted) when the item already has one.
    /// </summary>
    private static bool AttachRentInfo(List<InstanceRentItemInfo>? rentInfos, InventoryItem item)
    {
        if (rentInfos == null)
            return true;
        long nID64 = item.ID64;
        for (int i = 0; i < rentInfos.Count; ++i)
        {
            if (rentInfos[i].nItemDBID != nID64)
                continue;
            if (item.Record.AttachRentInfo(rentInfos[i]) == 0)
            {
                Diagnostics.AssertFail("CGStorage::AttachRentInfo: refused");
                return false;
            }
            rentInfos.RemoveAt(i);
            return true;
        }
        return true;
    }

    /// <summary>CGStorageOP::CountItem (0x4BA4D0): the occupied slots of [first, end) (-1: the size).</summary>
    public int CountItems(int nFirst = 0, int nEnd = -1)
    {
        if (nEnd == -1)
            nEnd = Size;
        if (nFirst < 0 || nEnd > Size)
            return 0;
        int nTotal = 0;
        for (int i = nFirst; i < nEnd; ++i)
        {
            if (_slots[i] != null)
                ++nTotal;
        }
        return nTotal;
    }

    /// <summary>
    /// CGMagicCubeStorageOP::CountItemsHasSameRefObj (0x4BC570, the slot of a storage item): the
    /// stack counts of every item (with <paramref name="bInDB"/> only those with a database ID).
    /// </summary>
    public int CountStackedItems(bool bInDB)
    {
        int nSum = 0;
        for (int i = 0; i < Size; ++i)
        {
            InventoryItem? item = _slots[i];
            if (item != null && (!bInDB || item.ID64 != 0))
                nSum += item.StockCount;
        }
        return nSum;
    }

    /// <summary>
    /// CGStorage::AttachLinkedStorages (0x4B9AE0; the inventory from slot 13): the storage items
    /// from <paramref name="nFirst"/> on load the linked storage of their ID64, when the data has one
    /// (it then leaves the map). False when a load fails.
    /// </summary>
    public bool AttachLinkedStorages(Dictionary<long, Login.LinkedStorageData> linked, int nFirst,
                                     ReferenceData refData, StorageOwner owner)
    {
        if (Size < nFirst)
        {
            Diagnostics.AssertFail("CGStorage::AttachLinkedStorages: too small");
            return false;
        }
        for (int i = nFirst; i < Size; ++i)
        {
            if (_slots[i] is not StorageItem item || !RefTypeID.Is(item.TypeID, 0, 3, 2, 3, 1))
                continue;
            if (!linked.TryGetValue(item.ID64, out Login.LinkedStorageData? data))
                continue;
            if (!item.LoadStorage(data, refData, owner))
                return false;
            linked.Remove(item.ID64);
        }
        return true;
    }

    /// <summary>
    /// CGStorage::CollectUpdateQueries (0x40 of the save): for each item of the usable slots with a
    /// database ID, the dirty groups 0 and 1 are dropped and the UPDATE of group 2 is added when
    /// it changed. A storage without owner (not loaded) adds nothing.
    /// </summary>
    public void CollectUpdateQueries(List<string> queries)
    {
        if (Type == StorageType.None || _owner.Name is null)
            return;
        for (int i = 0; i < Size && i < _slots.Length; ++i)
        {
            if (_slots[i] is not { } item)
                continue;
            InstanceItem record = item.Record;
            if (record.ID64 == 0)
                continue;
            record.ClearDirty(0);
            record.ClearDirty(1);
            record.BuildUpdate(out string sql, 2);
            if (sql.Length != 0)
                queries.Add(sql);
        }
    }

    /// <summary>Every item of the storage with its slot, in slot order.</summary>
    public IEnumerable<(int Slot, InventoryItem Item)> Items()
    {
        for (int i = 0; i < _slots.Length; ++i)
        {
            if (_slots[i] is { } item)
                yield return (i, item);
        }
    }

    /// <summary>
    /// CGStorageOP::WriteToStream (0x4BA6E0): the size; when there is one, the item count and the
    /// items. Mode 1 (the owner's data) writes every slot with its index; mode 2 (the spawn data)
    /// only the equipment: the first 9 slots of an inventory, the 5 of an avatar inventory (other
    /// types are logged and write no items).
    /// </summary>
    public void Write(ByteStream stream, int nMode)
    {
        int nWritten;
        int nItems;
        if (nMode == 1)
        {
            nWritten = Size;
            nItems = CountItems();
        }
        else if (Type == StorageType.Inventory)
        {
            nWritten = 9;
            nItems = CountItems(0, 9);
        }
        else if (Type == StorageType.AvatarInventory)
        {
            nWritten = 5;
            nItems = CountItems(0, 5);
        }
        else
        {
            Diagnostics.AssertFail("CGStorageOP::WriteToStream: storage type");
            Diagnostics.AssertFail("CGStorageOP::WriteToStream: storage type");
            Diagnostics.Log(LogFlags.FatalToFile, $"Invalid Storage Type Operation!!! StorageType[{(int)Type}] OwnerType[{(_owner.TypeID >> 2) & 7}/{(_owner.TypeID >> 5) & 3}/{(_owner.TypeID >> 7) & 0xF}/{_owner.TypeID >> 11}]");
            nWritten = 0;
            nItems = 0;
        }
        if (Size < nItems)
            Diagnostics.AssertFail("CGStorageOP::WriteToStream: more items than slots");
        stream.WriteByte(unchecked((byte)Size));
        if (Size == 0)
            return;
        stream.WriteByte(unchecked((byte)nItems));
        if (nItems == 0)
            return;
        for (int i = 0; i < nWritten && i < _slots.Length; ++i)
        {
            InventoryItem? item = _slots[i];
            if (item == null)
                continue;
            if (nMode == 1)
                stream.WriteByte((byte)i);
            item.Write(stream, nMode);
        }
    }

    /// <summary>
    /// CGStorageOP::WriteRangeToStream (vf30, 0x4BA880; CGStorage::WriteRangeToPCData): the count of the
    /// items in the slots <paramref name="nFirst"/> .. <paramref name="nEnd"/>, then each item (mode
    /// 1 with its slot).
    /// </summary>
    public void WriteRange(ByteStream stream, int nFirst, int nEnd, int nMode)
    {
        int nItems = CountItems(nFirst, nEnd);
        stream.WriteByte(unchecked((byte)nItems));
        if ((byte)nItems == 0)
            return;
        for (int i = nFirst; i < nEnd && i < _slots.Length; ++i)
        {
            InventoryItem? item = _slots[i];
            if (item == null)
                continue;
            if (nMode == 1)
                stream.WriteByte((byte)i);
            item.Write(stream, nMode);
        }
    }
}
