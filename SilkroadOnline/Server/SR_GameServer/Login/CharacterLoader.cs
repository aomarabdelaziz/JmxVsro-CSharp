using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Login;

/// <summary>The storages <see cref="CharacterLoader.LoadStorage"/> reads (the first argument of _DelExpiredRentItemInStorage).</summary>
public enum StorageKind
{
    /// <summary>_Inventory by CharID.</summary>
    Inventory = 0,
    /// <summary>_Chest by UserJID.</summary>
    Chest = 1,
    /// <summary>_InvCOS by COSID.</summary>
    Cos = 2,
    /// <summary>_GuildChest by GuildID.</summary>
    GuildChest = 4,
    /// <summary>_InventoryForAvatar by CharID.</summary>
    Avatar = 5,
}

/// <summary>
/// The character data load of a login (AQ_CharDataLoader::Execute, target CHAR_DATA_LOAD_CHAR,
/// AsyncQuery_CharDataLoader.cpp): the character, its inventories, its COS, skills, masteries,
/// quests, timed jobs, static avatar, game world data, trijob, client configuration, blocked
/// whisperers, safe trade, the account's chest information and the collection book. It runs on an
/// overlap task (<see cref="CharDataLoadJob"/>); the statements are the original's.
/// </summary>
/// <remarks>
/// The chest, memo and guild chest loads of the original's other targets are their own jobs
/// (<see cref="Items.ChestLoadJob"/>, <see cref="Social.Messenger.MemoLoadJob"/>,
/// <see cref="Social.Guilds.GuildChestLoadJob"/>).
/// The records of a failed load are dropped instead of going back to their tables.
/// </remarks>
public sealed class CharacterLoader(IShardQueries db, ReferenceData refData, Action? countQuery = null, Func<DateTime>? localNow = null)
{
    private const string LoadFailed = "LOADTARGET_CHARDATA_N_INVENTORY Failed ({0})";

    // What LoadStorage selects per storage kind (the two switches of sub_43D2C0; kind 3 has none).
    private sealed record StorageSql(ShardTableSlot SlotTable, string Slot, string Item, string Binding, string Rent);

    private static readonly Dictionary<StorageKind, StorageSql> s_storageSql = new()
    {
        [StorageKind.Inventory] = new(ShardTableSlot.Inventory,
            "SELECT SLOT FROM _INVENTORY WHERE CharID=%d AND ItemID<>0 ORDER BY Slot ASC",
            "SELECT IT.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.CharID=%d AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "SELECT BIND.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.CharID=%d AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "SELECT R.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _RentItemInfo R ON IT.ID64=R.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.CharID=%d AND INV.ItemID<>0 ORDER BY INV.Slot ASC"),
        [StorageKind.Chest] = new(ShardTableSlot.Chest,
            "SELECT SLOT FROM _CHEST WHERE UserJID=%d AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC",
            "SELECT IT.* FROM _Chest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE C.UserJID=%d AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC",
            "SELECT BIND.* FROM _Chest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE C.UserJID=%d AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC",
            "SELECT R.* FROM _Chest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 JOIN _RentItemInfo R ON IT.ID64=R.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE C.UserJID=%d AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC"),
        [StorageKind.Cos] = new(ShardTableSlot.InvCOS,
            "SELECT SLOT FROM _INVCOS WHERE COSID=%d AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC",
            "SELECT IT.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.COSID=%d AND INV.ItemID IS NOT NULL AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "SELECT BIND.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.COSID=%d AND INV.ItemID IS NOT NULL AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "SELECT R.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _RentItemInfo R ON IT.ID64=R.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.COSID=%d AND INV.ItemID IS NOT NULL AND INV.ItemID<>0 ORDER BY INV.Slot ASC"),
        [StorageKind.GuildChest] = new(ShardTableSlot.GuildChest,
            "SELECT SLOT FROM _GUILDCHEST WHERE GuildID=%d AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC",
            "SELECT IT.* FROM _GuildChest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE C.GuildID=%d AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC",
            "SELECT BIND.* FROM _GuildChest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE C.GuildID=%d AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC",
            "SELECT R.* FROM _GuildChest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 JOIN _RentItemInfo R ON IT.ID64=R.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE C.GuildID=%d AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC"),
        [StorageKind.Avatar] = new(ShardTableSlot.InventoryForAvatar,
            "SELECT SLOT FROM _INVENTORYFORAVATAR WHERE CharID=%d AND ItemID>0 ORDER BY Slot ASC",
            "SELECT IT.* FROM _InventoryForAvatar INV_AVA JOIN _ITEMS IT ON INV_AVA.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV_AVA.CharID=%d AND INV_AVA.ItemID>0 ORDER BY INV_AVA.Slot ASC",
            "SELECT BIND.* FROM _InventoryForAvatar INV_AVA JOIN _ITEMS IT ON INV_AVA.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV_AVA.CharID=%d AND INV_AVA.ItemID>0 ORDER BY INV_AVA.Slot ASC",
            "SELECT R.* FROM _InventoryForAvatar INV_AVA JOIN _ITEMS IT ON INV_AVA.ItemID=IT.ID64 JOIN _RentItemInfo R ON IT.ID64=R.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV_AVA.CharID=%d AND INV_AVA.ItemID>0 ORDER BY INV_AVA.Slot ASC"),
    };

    // A DWORD as the original's %d prints it.
    private static string D(uint dw) => unchecked((int)dw).ToString(CultureInfo.InvariantCulture);
    private static string Fill(string template, uint dw) => template.Replace("%d", D(dw), StringComparison.Ordinal);

    private void CountQuery() => countQuery?.Invoke();

    private static void LogFailed(string format, int nLine) =>
        Diagnostics.Log(LogFlags.Fatal, string.Format(CultureInfo.InvariantCulture, format, nLine));

    /// <summary>
    /// AQ_CharDataLoader::Execute, target CHAR: the data of the character into <paramref name="data"/>;
    /// false (logged with the original's line numbers) when a required part fails.
    /// </summary>
    public bool LoadCharacter(uint dwJID, uint dwCharID, CharacterData data)
    {
        if (dwCharID == 0)
            return false;

        // The character (slot 1).
        CountQuery();
        List<InstancePC> pcs = [];
        if (!db.SelectByKey(ShardTableSlot.PC, pcs, unchecked((int)dwCharID)) || pcs.Count == 0)
        {
            LogFailed(LoadFailed, 679);
            return false;
        }
        data.Record = TakeSingle(pcs);

        // The inventory and the avatar inventory.
        if (!LoadStorage(StorageKind.Inventory, dwCharID, data))
        {
            LogFailed("LOADTARGET_CHARDATA_N_INVENTORY(PC Inventory) Failed ({0})", 693);
            return false;
        }
        if (!LoadStorage(StorageKind.Avatar, dwCharID, data))
        {
            LogFailed("LOADTARGET_CHARDATA_N_INVENTORY(Avatar Inventory) Failed ({0})", 702);
            return false;
        }

        // The COS of the character, then the COS of the summon items.
        CountQuery();
        if (!db.HasTable(ShardTableSlot.COS))
        {
            Diagnostics.AssertFail("AQ_CharDataLoader: no COS table");
            LogFailed(LoadFailed, 736);
            return false;
        }
        List<InstanceCOS> cosList = [];
        if (!db.SelectCustom(ShardTableSlot.COS, $"SELECT * FROM _CHARCOS WHERE OWNERCHARID = {D(dwCharID)} ORDER BY ID DESC", cosList))
        {
            LogFailed(LoadFailed, 752);
            return false;
        }
        if (!LoadCos(cosList, true, data))
            return false;

        // The skills, masteries, quests and timed jobs: the results are not checked.
        string byChar = $"WHERE CharID = {D(dwCharID)}";
        CountQuery();
        db.SelectWhere(ShardTableSlot.Skill, byChar, data.Skills);
        CountQuery();
        db.SelectWhere(ShardTableSlot.SkillMastery, byChar, data.Masteries);
        CountQuery();
        db.SelectWhere(ShardTableSlot.Quest, byChar, data.Quests);
        CountQuery();
        db.SelectWhere(ShardTableSlot.TimedJob, $"WHERE CharID = {D(dwCharID)} OR JID = {D(dwJID)}", data.TimedJobs);

        // The static avatar must not be empty.
        CountQuery();
        if (!db.SelectWhere(ShardTableSlot.StaticAvatar, byChar, data.StaticAvatars) || data.StaticAvatars.Count == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, $"LOADTARGET_STATICAVARTARS Failed (CharID:{D(dwCharID)})");
            return false;
        }

        // The game world data.
        CountQuery();
        if (!db.HasTable(ShardTableSlot.CharInstanceGameWorldData))
            return FailAssert(LoadFailed, 866);
        db.SelectWhere(ShardTableSlot.CharInstanceGameWorldData, byChar, data.GameWorldData);

        // The trijob record.
        CountQuery();
        if (!db.HasTable(ShardTableSlot.CharTrijob))
            return FailAssert(LoadFailed, 881);
        List<InstanceCharTrijob> trijobs = [];
        if (!db.SelectWhere(ShardTableSlot.CharTrijob, byChar, trijobs) || trijobs.Count == 0)
        {
            LogFailed(LoadFailed, 889);
            return false;
        }
        data.Trijob = TakeSingle(trijobs);

        // The client configuration and the blocked whisperers.
        CountQuery();
        if (!db.HasTable(ShardTableSlot.ClientConfig))
            return FailAssert(LoadFailed, 906);
        db.SelectWhere(ShardTableSlot.ClientConfig, $"WHERE CharID = {D(dwCharID)} ORDER BY ConfigType, SlotSeq", data.ClientConfigs);
        CountQuery();
        if (!db.HasTable(ShardTableSlot.BlockedWhispererEntity))
            return FailAssert(LoadFailed, 945);
        db.SelectWhere(ShardTableSlot.BlockedWhispererEntity, $"WHERE OwnerID = {D(dwCharID)}", data.BlockedWhisperers);

        // The safe trade record of a trader (trijob type 1).
        data.SafeTrade = null;
        if (data.Trijob.JobType == 1)
        {
            const string safeTradeFailed = "LOADTARGET_CHARDATA_N_INVENTORY Failed SafeTrade ({0})";
            CountQuery();
            if (!db.HasTable(ShardTableSlot.CharTrijobSafeTrade))
                return FailAssert(safeTradeFailed, 978);
            List<InstanceCharTrijobSafeTrade> safeTrades = [];
            if (!db.SelectWhere(ShardTableSlot.CharTrijobSafeTrade, byChar, safeTrades) || safeTrades.Count == 0)
                return FailAssert(safeTradeFailed, 986);
            data.SafeTrade = TakeSingle(safeTrades);
        }

        // The chest information of the account.
        CountQuery();
        List<InstanceChestInfo> chests = [];
        if (!db.SelectByKey(ShardTableSlot.ChestInfo, chests, unchecked((int)dwJID)) || chests.Count == 0)
        {
            LogFailed("LOADTARGET_CHEST Failed ({0})", 1012);
            Diagnostics.Log(LogFlags.Fatal, $"failed to load user's chest size [UserJID: {D(dwJID)}]");
            return false;
        }
        data.ChestInfo = TakeSingle(chests);

        // The result of the collection book load is not checked.
        LoadCollectionBook(dwCharID, data);
        return true;
    }

    private static bool FailAssert(string format, int nLine)
    {
        LogFailed(format, nLine);
        Diagnostics.AssertFail("AQ_CharDataLoader::Execute line " + nLine);
        return false;
    }

    // The single record of a select (asserts when there are more).
    private static T TakeSingle<T>(List<T> list)
    {
        if (list.Count != 1)
            Diagnostics.AssertFail("AQ_CharDataLoader: " + list.Count + " records");
        T record = list[0];
        list.Clear();
        return record;
    }

    /// <summary>
    /// CharData::LoadStorage (sub_43D2C0): the expired rent items of the storage are deleted
    /// (_DelExpiredRentItemInStorage), then the slots, the items, their binding options and rent infos
    /// are read into <paramref name="records"/> (the avatar lists for <see cref="StorageKind.Avatar"/>).
    /// A storage without slots is empty (true). False on failure.
    /// </summary>
    public bool LoadStorage(StorageKind kind, uint dwStorageID, CharRecords records)
    {
        CountQuery();
        string now = FormatTimestamp(localNow?.Invoke() ?? DateTime.Now);
        int nResult = db.CallWithReturnValue(
            $"{{?=CALL _DelExpiredRentItemInStorage ({(int)kind}, {D(dwStorageID)},'{now}')}}", false, out long nReturn);
        if ((nResult & ~1) != 0 && nResult != 100)  // SQL_NO_DATA
        {
            Diagnostics.AssertFail("CharData::LoadStorage: call");
            Diagnostics.Log(LogFlags.FatalToFile, $"CALL _DelExpiredRentItemInStorage failed!! StorageType[{(int)kind}],StorageID[{D(dwStorageID)}]");
            return false;
        }
        int nProcResult = unchecked((int)nReturn);
        if (nProcResult < 0)
        {
            string error = nProcResult switch
            {
                -3 => "_DelExpiredRentItemInStorage::Item delete Failed! StorageType[{0}],StorageID[{1}]",
                -2 => "_DelExpiredRentItemInStorage::Unknown Storage Type!! StorageType[{0}],StorageID[{1}]",
                -1 => "_DelExpiredRentItemInStorage::Storage Update Failed!! StorageType[{0}],StorageID[{1}]",
                _ => "_DelExpiredRentItemInStorage failed!! StorageType[{0}],StorageID[{1}]",
            };
            Diagnostics.AssertFail("CharData::LoadStorage: procedure " + nProcResult);
            Diagnostics.Log(LogFlags.FatalToFile, string.Format(CultureInfo.InvariantCulture, error, (int)kind, D(dwStorageID)));
            return false;
        }
        if (!s_storageSql.TryGetValue(kind, out StorageSql? sql))
        {
            Diagnostics.AssertFail("CharData::LoadStorage: kind " + kind);
            return false;
        }

        // The result of the slot select is not checked.
        List<InstanceSlot> slots = [];
        CountQuery();
        db.SelectCustom(sql.SlotTable, Fill(sql.Slot, dwStorageID), slots);
        if (slots.Count == 0)
            return true;
        CountQuery();
        List<byte> slotList = kind == StorageKind.Avatar ? records.AvatarSlots : records.InventorySlots;
        SetSlots(slots, slotList);

        List<InstanceItem> items = kind == StorageKind.Avatar ? records.AvatarItems : records.Items;
        return db.SelectCustom(ShardTableSlot.Item, Fill(sql.Item, dwStorageID), items)
            && db.SelectCustom(ShardTableSlot.BindingOptionWithItem, Fill(sql.Binding, dwStorageID), records.BindingOptions)
            && db.SelectCustom(ShardTableSlot.RentItemInfo, Fill(sql.Rent, dwStorageID), records.RentItemInfos);
    }

    // SlotList_ToVector (sub_44A9D0): the slot of every record by its position.
    private static void SetSlots(List<InstanceSlot> slots, List<byte> target)
    {
        target.Clear();
        foreach (InstanceSlot slot in slots)
            target.Add(slot.GetSlot());
    }

    // GM_FormatTimestamp: "%d-%d-%d %d:%d:%d".
    private static string FormatTimestamp(DateTime t) =>
        string.Create(CultureInfo.InvariantCulture, $"{t.Year}-{t.Month}-{t.Day} {t.Hour}:{t.Minute}:{t.Second}");

    /// <summary>
    /// AQ_CharDataLoader::LoadCOS (sub_43E770): the COS of the summon items of the inventory (type
    /// 0/3/2/1 with a Data value) join <paramref name="cosList"/>, the magic cubes (type 0/3/2/3/1 with
    /// Data 0xFF) get their linked storage; then every COS becomes an entry of the data with its
    /// timed jobs and, with <paramref name="bLoadInventory"/>, its inventory (a summoned, alive COS with
    /// an inventory). False on failure.
    /// </summary>
    public bool LoadCos(List<InstanceCOS>? cosList, bool bLoadInventory, CharacterData data)
    {
        if (!db.HasTable(ShardTableSlot.COS))
        {
            Diagnostics.AssertFail("AQ_CharDataLoader::LoadCOS: no COS table");
            return false;
        }
        List<InstanceCOS> allCos = cosList != null ? [.. cosList] : [];

        foreach (InstanceItem item in data.Items)
        {
            if (item.RefObj == null)
                item.ResolveRefObj(refData);
            if (item.RefObj is not { } refObj)
            {
                Diagnostics.AssertFail("AQ_CharDataLoader::LoadCOS: item without reference object");
                continue;
            }
            if (RefTypeID.Is(refObj.TypeID, 0, 3, 2, 1) && item.Data != 0)
            {
                List<InstanceCOS> row = [];
                CountQuery();
                if (!db.SelectWhere(ShardTableSlot.COS, $"WHERE ID = {item.Data.ToString(CultureInfo.InvariantCulture)}", row))
                {
                    Diagnostics.AssertFail("AQ_CharDataLoader::LoadCOS: select");
                    return false;
                }
                if (row.Count != 1)
                    Diagnostics.AssertFail("AQ_CharDataLoader::LoadCOS: " + row.Count + " COS");
                if (row.Count == 0)
                    return false;
                allCos.Add(row[0]);
            }
            if (RefTypeID.Is(refObj.TypeID, 0, 3, 2, 3, 1) && item.Data == 0xFF)
            {
                LinkedStorageData entry = new();
                if (!LoadLinkedStorage(item.ID64, entry))
                {
                    LogFailed("LOADTARGET_CHARDATA_N_INVENTORY(MagicCubeStorage) Failed ({0})", 1656);
                    return false;
                }
                data.LinkedStorages.TryAdd(item.ID64, entry);
            }
        }

        // One entry per COS.
        foreach (InstanceCOS cos in allCos.Take(ushort.MaxValue))
        {
            if (cos.RefObj == null)
                cos.ResolveRefObj(refData);
            CosData entry = new(cos);
            data.Cos.Add(entry);
            if (bLoadInventory)
            {
                if (cos.RefObj is not RefObjChar refChar)
                    Diagnostics.AssertFail("AQ_CharDataLoader::LoadCOS: COS without reference character");
                else if (refChar.InventorySize > 0 && (cos.State & 2) != 0 && (cos.State & 1) != 0
                         && !LoadStorage(StorageKind.Cos, unchecked((uint)cos.ID), entry))
                {
                    Diagnostics.AssertFail("AQ_CharDataLoader::LoadCOS: COS inventory");
                    data.Cos.Clear();
                    LogFailed(LoadFailed, 1708);
                    return false;
                }
            }
            if (!LoadTimedJobForPet(entry.TimedJobs, unchecked((uint)cos.ID)))
            {
                data.Cos.Clear();
                LogFailed(LoadFailed, 1717);
                return false;
            }
        }
        return true;
    }

    /// <summary>CharData::LoadTimedJobForPet (sub_43E630): the timed jobs of a COS (slot 0x12).</summary>
    public bool LoadTimedJobForPet(List<InstanceTimedJobForPet> list, uint dwCOSID)
    {
        CountQuery();
        if (db.SelectWhere(ShardTableSlot.TimedJobForPet, $"WHERE CharID = {D(dwCOSID)}", list))
            return true;
        list.Clear();
        LogFailed("LOADTARGET_CHARDATA_N_INVENTORY_OF_LOADTIMEDJOB_FORPET Failed ({0})", 1562);
        return false;
    }

    /// <summary>
    /// DB_Select_INVENTORYFORLINKEDSTORAGE (0x43eec0): the slots and items of the storage linked to an
    /// item (a magic cube); an empty storage is not an error.
    /// </summary>
    public bool LoadLinkedStorage(long nLinkedItemID, LinkedStorageData entry)
    {
        string id = nLinkedItemID.ToString(CultureInfo.InvariantCulture);
        List<InstanceSlot> slots = [];
        CountQuery();
        db.SelectCustom(ShardTableSlot.InventoryForLinkedStorage,
            $"SELECT SLOT FROM _INVENTORYFORLINKEDSTORAGE WHERE LinkedItemID = {id} AND ItemID <> 0 AND ItemID IS NOT NULL ORDER BY SLOT ASC", slots);
        if (slots.Count == 0)
            return true;
        CountQuery();
        SetSlots(slots, entry.Slots);
        return db.SelectCustom(ShardTableSlot.Item,
            $"SELECT IT.* FROM _INVENTORYFORLINKEDSTORAGE INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t   WHERE INV.LinkedItemID={id} AND INV.ItemID<>0 AND INV.ItemID IS NOT NULL ORDER BY INV.Slot ASC",
            entry.Items);
    }

    /// <summary>DB_Select_CharCollectionBook (0x43f1b0): the collection book of the character (slot 0x37).</summary>
    public bool LoadCollectionBook(uint dwCharID, CharacterData data)
    {
        if (!db.HasTable(ShardTableSlot.CollectionBook))
        {
            LogFailed("LOADTARGET INSTANCE_COLLECTION_BOOK fail ({0})", 2077);
            return false;
        }
        if (db.SelectCustom(ShardTableSlot.CollectionBook, $"SELECT * FROM _CharCollectionBook WHERE CharID = {D(dwCharID)} ", data.CollectionBook))
            return true;
        LogFailed("LOADTARGET INSTANCE_COLLECTION_BOOK fail ({0})", 2086);
        return false;
    }
}
