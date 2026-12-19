using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>The item lists, the item detail and rent info and the pets (targets 2, 3, 4, 7, 9, 10, 11, 14, 16, 18, 20).</summary>
public sealed partial class CharDataSelectorQuery
{
    /// <summary>
    /// AQ_CharDataSelector_WriteItemList (0x469010): per item {BYTE slot, RefItemID, QWORD ID64,
    /// QWORD Serial64, Data, description (<see cref="FormatItemDescription(InstanceItem, ReferenceData)"/>)};
    /// the slot and item lists run in parallel (a different size asserts; the shorter one ends it).
    /// </summary>
    public static void WriteItemList(IReadOnlyList<InstanceItem> items, MassiveMsg msg, IReadOnlyList<InstanceSlot> slots, ReferenceData refData)
    {
        if (slots.Count != items.Count)
            Diagnostics.AssertFail("AQ_CharDataSelector_WriteItemList: slot and item counts differ");
        int nCount = Math.Min(slots.Count, items.Count);
        for (int i = 0; i < nCount; ++i)
        {
            InstanceItem item = items[i];
            string desc = FormatItemDescription(item, refData);
            msg.WriteByte(slots[i].GetSlot());
            msg.WriteInt32(item.RefItemID);
            WriteInt64(msg, item.ID64);
            WriteInt64(msg, item.Serial64);
            msg.WriteInt32(item.Data);
            AdminQueryText.WriteText(msg, desc);
        }
    }

    /// <summary>The item owner of a target (null for a target that is no item list).</summary>
    public static DBLoaders.ItemOwner? GetItemOwner(byte byTarget) => byTarget switch
    {
        2 => DBLoaders.ItemOwner.Equipped,
        3 => DBLoaders.ItemOwner.Inventory,
        4 => DBLoaders.ItemOwner.COS,
        7 => DBLoaders.ItemOwner.Chest,
        11 => DBLoaders.ItemOwner.GuildChest,
        14 => DBLoaders.ItemOwner.Avatar,
        16 => DBLoaders.ItemOwner.LinkedStorage,
        _ => null,
    };

    /// <summary>
    /// QueryItems (0x46a010, targets 2, 3, 4, 7, 11, 14, 16): the owner ID of the name (the
    /// account / guild ID of the request without a name for 7 / 11, the item serial for 16; 0
    /// gives result 4), <see cref="DBLoaders.SelectItems"/> and the answer {1, target, [QWORD
    /// gold for 7 / 11], BYTE count, <see cref="WriteItemList"/>}. A failed load or more than 255
    /// items frees what was loaded (the latter gives result 2).
    /// </summary>
    private bool QueryItems()
    {
        if (GetItemOwner(QueryTarget) is not { } owner)
        {
            Result = AdminQueryResults.UnknownItemTarget;
            Log.Printf(LogFlags.Warning, $"Unknown QueryTarget is Request! [{QueryTarget}]");
            return false;
        }
        ShardDb db = Services.Db;
        int nOwnerID = QueryTarget switch
        {
            2 or 3 or 14 => DBLoaders.GetCharIDByName(db, Name),
            4 => DBLoaders.GetEngagedCOSID(db, Name),
            7 => Name.Length != 0 ? DBLoaders.GetJIDByCharName(db, Name) : (int)TargetID,
            11 => Name.Length != 0 ? DBLoaders.GetGuildIDByName(db, Name) : (int)TargetID,
            _ => 0,
        };
        DBTable? slotTable = db.GetTable(DBLoaders.GetSlotTable(owner)!.Value);

        List<InstanceSlot> slots = [];
        List<InstanceItem> items = [];
        byte byResult;
        if (QueryTarget == 16)
        {
            if (ItemSerial == 0)
            {
                Result = AdminQueryResults.NotFound;
                return false;
            }
            byResult = DBLoaders.SelectItems(db, (long)ItemSerial, owner, slots, items);
        }
        else
        {
            if (nOwnerID == 0)
            {
                Result = AdminQueryResults.NotFound;
                return false;
            }
            byResult = DBLoaders.SelectItems(db, (uint)nOwnerID, owner, slots, items);
        }
        Result = byResult;
        // The item query can fail after slots were loaded. Never wrap the wire count.
        if (byResult != AdminQueryResults.Ok || items.Count > 0xFF)
        {
            if (slots.Count != 0)
                slotTable?.FreeRecords(slots);
            if (items.Count != 0)
                Table(ShardTableSlot.Item)?.FreeRecords(items);
            if (byResult == AdminQueryResults.Ok)
                Result = AdminQueryResults.Failed;
            return false;
        }

        WriteOkHead();
        if (QueryTarget == 7)
        {
            DBLoaders.GetUserGold(db, nOwnerID, out long gold);
            WriteInt64(Response!, gold);
        }
        else if (QueryTarget == 11)
        {
            DBLoaders.GetGuildGold(db, nOwnerID, out long gold);
            WriteInt64(Response!, gold);
        }
        Response!.WriteByte((byte)items.Count);
        WriteItemList(items, Response, slots, Services.RefData);
        slotTable?.FreeRecords(slots);
        Table(ShardTableSlot.Item)?.FreeRecords(items);
        return true;
    }

    /// <summary>
    /// AQ_CharDataSelector_WriteItemDetailRows (0x46cc40): per _BindingOptionWithItem row {BYTE
    /// bOptType, BYTE nSlot, nOptID, BYTE nOptLvl, nOptValue, nParam1, nParam2}.
    /// </summary>
    public static void WriteItemDetailRows(MassiveMsg msg, IReadOnlyList<InstanceBindingOptionWithItem> rows)
    {
        foreach (InstanceBindingOptionWithItem row in rows)
        {
            msg.WriteByte(row.bOptType);
            msg.WriteByte(row.nSlot);
            msg.WriteInt32(row.nOptID);
            msg.WriteByte(row.nOptLvl);
            msg.WriteInt32(row.nOptValue);
            msg.WriteInt32(row.nParam1);
            msg.WriteInt32(row.nParam2);
        }
    }

    /// <summary>
    /// QueryItemDetail (0x46cce0, target 18): the binding options of the item serial
    /// (<see cref="DBLoaders.LoadByItemDBID"/>) as {1, target, WORD count, <see cref="WriteItemDetailRows"/>}.
    /// </summary>
    private bool QueryItemDetail()
    {
        List<InstanceBindingOptionWithItem> rows = [];
        Result = DBLoaders.LoadByItemDBID(Services.Db, (long)ItemSerial, rows);
        if (Result != AdminQueryResults.Ok)
            return false;
        WriteOkHead();
        Response!.WriteUInt16((ushort)rows.Count);
        WriteItemDetailRows(Response, rows);
        Table(ShardTableSlot.BindingOptionWithItem)?.FreeRecords(rows);
        return true;
    }

    /// <summary>
    /// AQ_CharDataSelector::LoadByItemDBID (0x46cfa0): the _RentItemInfo rows (table 0x34) of the
    /// item serial: 2 for serial 0, 7 when the select fails (list freed), 1 otherwise.
    /// </summary>
    private byte LoadRentItemInfo(List<InstanceRentItemInfo> list) =>
        DBLoaders.LoadItemDBIDRows(Services.Db, ShardTableSlot.RentItemInfo, (long)ItemSerial, list);

    /// <summary>
    /// The rent info of target 20: the first row {nRentType, WORD nCanDelete, WORD nCanRecharge,
    /// PeriodBeginTime, PeriodEndTime, MeterRateTime (16 bytes each)}, a DWORD 0 without one.
    /// </summary>
    public static void WriteRentItemInfo(MassiveMsg msg, IReadOnlyList<InstanceRentItemInfo> rows)
    {
        if (rows.Count == 0)
        {
            msg.WriteUInt32(0);
            return;
        }
        InstanceRentItemInfo row = rows[0];
        msg.WriteInt32(row.nRentType);
        msg.WriteUInt16((ushort)row.nCanDelete);
        msg.WriteUInt16((ushort)row.nCanRecharge);
        AdminQueryText.WriteTimestamp(msg, row.PeriodBeginTime);
        AdminQueryText.WriteTimestamp(msg, row.PeriodEndTime);
        AdminQueryText.WriteTimestamp(msg, row.MeterRateTime);
    }

    /// <summary>
    /// QueryItemExtra (0x46ce40, target 20): the rent info of the item serial as {1, target,
    /// <see cref="WriteRentItemInfo"/>}. The records go back to their table after the answer
    /// (the original keeps them).
    /// </summary>
    private bool QueryItemExtra()
    {
        List<InstanceRentItemInfo> rows = [];
        Result = LoadRentItemInfo(rows);
        if (Result != AdminQueryResults.Ok)
            return false;
        WriteOkHead();
        WriteRentItemInfo(Response!, rows);
        Table(ShardTableSlot.RentItemInfo)?.FreeRecords(rows);
        return true;
    }

    // ---------------------------------------------------------------------------------------
    // Pets (targets 9 and 10)

    /// <summary>The slot statement of target 10: the _INVCOS slots of the pet.</summary>
    public static string BuildPetSlotSql(int nCOSID) =>
        $"SELECT SLOT FROM _INVCOS WHERE COSID={nCOSID} AND ItemID<>0 AND ItemID IS NOT NULL " + "ORDER BY Slot ASC";

    /// <summary>The item statement of target 10: the items of the pet's inventory.</summary>
    public static string BuildPetItemSql(int nCOSID) =>
        "SELECT IT.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 " +
        $"\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.COSID={nCOSID} AND INV.ItemID IS NOT NULL " +
        "AND INV.ItemID<>0 ORDER BY INV.Slot ASC";

    /// <summary>The latest pet statement of target 9.</summary>
    public static string BuildLatestPetSql(int nCharID) =>
        $"SELECT TOP 1 * FROM _CHARCOS WHERE OWNERCHARID = {nCharID} ORDER BY ID DESC";

    /// <summary>The inventory item statement of target 9.</summary>
    public static string BuildPetInventoryItemSql(int nCharID) =>
        "SELECT IT.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 " +
        $"\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.CharID={nCharID} AND INV.ItemID<>0 ORDER BY " +
        "INV.Slot ASC";

    /// <summary>The storage item statement of target 9.</summary>
    public static string BuildPetChestItemSql(int nJID) =>
        "SELECT IT.* FROM _Chest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 " +
        $"\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE C.UserJID={nJID} AND C.ItemID IS NOT NULL AND " +
        "C.ItemID<>0 ORDER BY C.Slot ASC";

    /// <summary>The pet summon items (item 3/2/1) that carry a COS ID in Data.</summary>
    public static bool IsPetSummonItem(RefObjCommon obj) => RefTypeID.Is(obj.TypeID, 0, 3, 2, 1);

    /// <summary>The clause of a pet row: "WHERE ID = id".</summary>
    public static string BuildPetByIDClause(int nCOSID) => $"WHERE ID = {nCOSID}";

    /// <summary>
    /// AQ_CharDataSelector::LoadPetItem (0x46c930): appends the _CHARCOS row (connection 4) of
    /// every pet summon item of <paramref name="items"/> to <paramref name="cos"/>; the number
    /// added in <paramref name="wCount"/>. False (the pet list freed) when a select fails or a row
    /// is missing; the caller frees the rest.
    /// </summary>
    private bool LoadPetItem(List<InstanceItem> items, List<InstanceCOS> cos, out ushort wCount)
    {
        wCount = 0;
        int nOldCount = cos.Count;
        DBTable? cosTable = Table(ShardTableSlot.COS);
        if (cosTable == null)
        {
            // The caller frees the pet list (the original frees it here through the NULL table).
            Diagnostics.AssertFail("AQ_CharDataSelector::LoadPetItem: no table");
            return false;
        }
        List<InstanceCOS> row = [];
        foreach (InstanceItem item in items)
        {
            item.ResolveRefObj(Services.RefData);
            RefObjCommon? obj = item.RefObj;
            if (obj == null)
            {
                // The original reads the TypeID through NULL.
                Diagnostics.AssertFail("AQ_CharDataSelector::LoadPetItem: no reference object");
                continue;
            }
            if (!IsPetSummonItem(obj) || item.Data == 0)
                continue;
            if (cosTable.SelectWhere(BuildPetByIDClause(item.Data), DBLoaders.Connection, row, 0) == 0)
            {
                Diagnostics.AssertFail("AQ_CharDataSelector::LoadPetItem: select failed");
                cosTable.FreeRecords(cos);
                cosTable.FreeRecords(row);
                return false;
            }
            if (row.Count != 1)
                Diagnostics.AssertFail("AQ_CharDataSelector::LoadPetItem: row count " + row.Count);
            if (row.Count == 0)
            {
                cosTable.FreeRecords(cos);
                cosTable.FreeRecords(row);
                return false;
            }
            cos.Add(row[0]);
            row.RemoveAt(0);
            // The original forgets the extra rows; they go back to the table here.
            cosTable.FreeRecords(row);
        }
        wCount = (ushort)(cos.Count - nOldCount);
        return true;
    }

    /// <summary>
    /// A pet of target 9: {ID, RefCharID, name, BYTE State, BYTE Lvl, QWORD ExpOffset, WORD HGP,
    /// rent end text}.
    /// </summary>
    public static void WritePet(MassiveMsg msg, InstanceCOS pet)
    {
        msg.WriteInt32(pet.ID);
        msg.WriteInt32(pet.RefCharID);
        msg.WriteString(pet.CharName);
        msg.WriteByte(pet.State);
        msg.WriteByte(pet.Lvl);
        WriteInt64(msg, pet.ExpOffset);
        msg.WriteUInt16((ushort)pet.HGP);
        msg.WriteString(FormatTimestamp(pet.RentEndTime));
    }

    /// <summary>
    /// QueryPetDetail (0x46c180, targets 9 and 10): the character and its account (none gives
    /// result 4). Target 10: the items of the pet <see cref="TargetID"/> as {1, target, BYTE count,
    /// <see cref="WriteItemList"/>}. Target 9: the latest pet of the character and the pets of
    /// the summon items in its inventory and in the storage of the account as {1, target, WORD
    /// pets, WORD inventory pets, WORD storage pets, pets (<see cref="WritePet"/>)}. When a query
    /// fails the records loaded so far go back to their tables too (the original keeps some).
    /// </summary>
    private bool QueryPetDetail()
    {
        ShardDb db = Services.Db;
        int nCharID = DBLoaders.GetCharIDByName(db, Name);
        int nJID = nCharID != 0 ? DBLoaders.GetJIDByCharName(db, Name) : 0;
        if (nJID == 0)
        {
            Result = AdminQueryResults.NotFound;
            return false;
        }
        if (QueryTarget == 10)
            return QueryPetInventory((int)TargetID);
        if (QueryTarget != 9)
            return true;

        DBTable? cosTable = Table(ShardTableSlot.COS);
        DBTable? itemTable = Table(ShardTableSlot.Item);
        if (cosTable == null || itemTable == null)
        {
            Diagnostics.AssertFail("AQ_CharDataSelector::QueryPetDetail: no table");
            return false;
        }
        List<InstanceCOS> cos = [];
        if (cosTable.SelectCustom(BuildLatestPetSql(nCharID), DBLoaders.Connection, cos, 0) == 0)
        {
            cosTable.FreeRecords(cos);
            return false;
        }
        if (cos.Count > 1)
            Diagnostics.AssertFail("AQ_CharDataSelector::QueryPetDetail: more than one latest pet");
        ushort wCOSCount = (ushort)cos.Count;

        List<InstanceItem> inventory = [];
        List<InstanceItem> chest = [];
        if (itemTable.SelectCustom(BuildPetInventoryItemSql(nCharID), DBLoaders.Connection, inventory, 0) == 0)
        {
            itemTable.FreeRecords(inventory);
            cosTable.FreeRecords(cos);
            return false;
        }
        if (itemTable.SelectCustom(BuildPetChestItemSql(nJID), DBLoaders.Connection, chest, 0) == 0)
        {
            itemTable.FreeRecords(chest);
            cosTable.FreeRecords(cos);
            itemTable.FreeRecords(inventory);
            return false;
        }
        ushort wChestCount = 0;
        if (!LoadPetItem(inventory, cos, out ushort wInventoryCount) || !LoadPetItem(chest, cos, out wChestCount))
        {
            cosTable.FreeRecords(cos);
            itemTable.FreeRecords(inventory);
            itemTable.FreeRecords(chest);
            return false;
        }

        WriteOkHead();
        Response!.WriteUInt16(wCOSCount).WriteUInt16(wInventoryCount).WriteUInt16(wChestCount);
        foreach (InstanceCOS pet in cos)
        {
            // The original resolves the reference object of every pet (unused).
            if (pet.RefObj == null)
                pet.ResolveRefObj(Services.RefData);
            WritePet(Response, pet);
        }
        cosTable.FreeRecords(cos);
        itemTable.FreeRecords(inventory);
        itemTable.FreeRecords(chest);
        return true;
    }

    /// <summary>
    /// The target 10 part of QueryPetDetail: the slots of the pet (connection 4; a failure logs
    /// "Pet Detail Information Inventory ItemSlot Query Failed!!"), its items (connection 1; a
    /// failure logs "Pet Detail Information Item Query Failed!!") and the answer.
    /// </summary>
    private bool QueryPetInventory(int nCOSID)
    {
        DBTable? slotTable = Table(ShardTableSlot.InvCOS);
        DBTable? itemTable = Table(ShardTableSlot.Item);
        if (slotTable == null || itemTable == null)
        {
            Diagnostics.AssertFail("AQ_CharDataSelector::QueryPetDetail: no table");
            return false;
        }
        List<InstanceSlot> slots = [];
        if (slotTable.SelectCustom(BuildPetSlotSql(nCOSID), DBLoaders.Connection, slots, 0) == 0)
        {
            Log.Printf(LogFlags.Warning, "Pet Detail Information Inventory ItemSlot Query Failed!!");
            slotTable.FreeRecords(slots);
            return false;
        }
        List<InstanceItem> items = [];
        if (slots.Count != 0 && itemTable.SelectCustom(BuildPetItemSql(nCOSID), 1, items, 0) == 0)
        {
            Log.Printf(LogFlags.Warning, "Pet Detail Information Item Query Failed!!");
            slotTable.FreeRecords(slots);
            itemTable.FreeRecords(items);
            return false;
        }
        WriteOkHead();
        Response!.WriteByte((byte)items.Count);
        WriteItemList(items, Response, slots, Services.RefData);
        slotTable.FreeRecords(slots);
        itemTable.FreeRecords(items);
        return true;
    }
}
