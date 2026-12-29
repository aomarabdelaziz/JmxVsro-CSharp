using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer;

/// <summary>
/// The item mall of the game (the silk mall): the shop factory (g_ShopFactory), the package item
/// job of a purchase and its answer (OnPackageItemBought, GObjPC.cpp:1305), and the shard
/// manager's stock and silk messages.
/// </summary>
public sealed partial class Game
{
    private ShopFactory? _shopFactory;

    /// <summary>
    /// The shop factory (CGShopFactory, 0xD15604): the item mall groups after
    /// <see cref="InitializeSilkmall"/>. Made on first use with the game's services.
    /// </summary>
    public ShopFactory ShopFactory => _shopFactory ??= new ShopFactory(new ShopContext
    {
        RefData = _services.RefData,
        Db = () => _services.Queries,
        IsTeenage = () => _services.HasMain && _services.Main.ShardInfo.Teenage != 0,
        LocalNow = () => LocalNow(),
        SendToShardManager = msg => ShardManagerSender(msg),
        CreateRentRecord = () => _services.Db.GetTable(ShardTableSlot.RentItemInfo)?.CreateRecord() as InstanceRentItemInfo,
        CreateItemRecord = () => NewItemRecord(),
        Log = _services.Log,
        GetFortressTax = (npc, dwGuildID, nAmount) => npc.GetFortressTax(this, dwGuildID, nAmount),
        AddFortressTax = (npc, nAmount) => npc.AddFortressTax(this, nAmount),
    });

    /// <summary>The statement of the package item jobs (the shard database's by default).</summary>
    public IPackageItemQueries PackageItemQueries
    {
        get => _packageItemQueries ??= new ShardDbPackageItemQueries(_services.Db);
        set => _packageItemQueries = value;
    }
    private IPackageItemQueries? _packageItemQueries;

    /// <summary>
    /// CGame::Initialize: GetSingleton_CGShopFactory()->Build(), then "Silkmall is successfully
    /// initialized".
    /// </summary>
    private void InitializeSilkmall()
    {
        ShopFactory.Build();
        Diagnostics.Log(LogFlags.Notify, "Silkmall is successfully initialized");
    }

    /// <summary>
    /// STORAGE_UPDATE::Post for the purchases (operations 8, 0x13, 0x18 and 0x2B): the package item
    /// job (AQ_StorageUpdaterForPacakageItem), null when its statement cannot be built.
    /// </summary>
    private StorageJob? CreatePackageItemJob(StorageUpdate update) =>
        PackageItemJob.Create(_services.HasMain ? _services.Main.MainTask : null, PackageItemQueries, _services.Queries,
                              _services.RefData, update, CountQuery);

    // LogQueryLine (GObjPC.cpp:792): "%s, %s, %d" with the source file and CGObjPC::_AsyncQuerySucceeded.
    private static void LogQueryLine(int nLine) =>
        Diagnostics.Log(LogFlags.FatalToFile,
            $@"D:\WORK2005\Source\SilkroadOnline\Server\SR_GameServer\GObjPC.cpp, CGObjPC::_AsyncQuerySucceeded, {nLine}");

    /// <summary>
    /// OnPackageItemBought (GObjPC.cpp:1305, the job types 18 / 22): the paid price is cleared; a
    /// rejected purchase (logged "Package purchase failed 0x%08X"), a package without valid scrap
    /// items or rows that do not match the bought items fail (LogQueryLine); the amounts the
    /// database returned become the paid price, the new items get their ID64 and serial; a result
    /// (6351 out of stock: the stock is 0 and the items go again) answers {2, result}; otherwise
    /// the item log of each bought item, the equipment and avatar set checks, and the answer.
    /// </summary>
    /// <remarks>
    /// The original resolves the update's player and owner again in OnComplete (FindPCByJID,
    /// FindObjectByID); the port does that here. An operation 0x2B checks the token rows of the job
    /// against the sub-updates of the token stacks paid (slot, reference ID, count left).
    /// </remarks>
    private bool OnPackageItemBought(PlayerCharacter player, StorageJob storageJob)
    {
        if (storageJob is not PackageItemJob job)
            return false;
        StorageUpdate update = job.Update;
        update.PC = player;
        update.PC2 = FindObject(job.OwnerID) ?? (player.GameID == job.OwnerID ? player : null);
        update.CostMask = 0;
        if (update.PackageOrder is not PackageItem order)
            return false;
        RefPackageItem package = order.Ref;
        if (job.IsPurchaseRejected)
        {
            Diagnostics.Log(LogFlags.Warning, $"Package purchase failed 0x{unchecked((uint)job.Result):X8}");
            return false;
        }
        if (!order.HasValidScraps)
            return false;
        byte byCount = order.ClampBuyCount(unchecked((short)update.Count));
        if (order.IsSingleScrap)
        {
            RefScrapOfPackageItem scrap = package.ScrapItems[0];
            // InstanceItem_IsTypeID(TypeID, 3): an expendable (item 3-3).
            if (RefTypeID.Is(scrap.RefObjItem!.TypeID, 0, 3, 3) && scrap.Data == 0)
            {
                if (job.ItemRows.Count != 1)
                {
                    LogQueryLine(7237);
                    return false;
                }
            }
            else if (job.ItemRows.Count != byCount)
            {
                LogQueryLine(7275);
                return false;
            }
        }
        else if (job.ItemRows.Count != byCount * package.ScrapItems.Count)
        {
            LogQueryLine(7284);
            return false;
        }

        if (PackageItemJob.HolderInventory(update.PC2) is not { } destInventory)
        {
            LogQueryLine(7295);
            return false;
        }
        InventoryItem?[] items = new InventoryItem?[256];
        int nItemError = job.CollectPurchasedItems(destInventory, items);
        if (nItemError != 0)
        {
            LogQueryLine(nItemError);
            return false;
        }

        // The price: the first currency of each priced row.
        foreach (PackageItemRow row in job.PricedRows)
        {
            if (row.Kind != 1)
                Diagnostics.AssertFail("OnPackageItemBought: priced row kind");
            uint dwMask = unchecked((uint)row.Value);
            for (int i = 0; i < RefPrice.CurrencyCount; ++i)
            {
                if ((dwMask & 1u << i) == 0)
                    continue;
                if (row.Ab05 >= 0x7FFFFFFF)
                    Diagnostics.AssertFail("OnPackageItemBought: amount");
                ShopPrice.SetUpdateCost(update, i, unchecked((int)row.Ab05));
                break;
            }
        }

        if (update.Operation == StorageOp.BuyPackage)
        {
            IReadOnlyList<PackageItemRow> tokenRows = job.TokenRows;
            bool bMatch = tokenRows.Count != 0 && tokenRows.Count == update.Subs.Count;
            for (int i = 0; bMatch && i < tokenRows.Count; ++i)
            {
                PackageItemRow row = tokenRows[i];
                StorageUpdate sub = update.Subs[i];
                if (row.Slot != sub.SrcSlot || row.Ab15 != sub.Params[1] || row.Ab05 != unchecked((short)sub.Count))
                    bMatch = false;
            }
            if (!bMatch)
            {
                Diagnostics.AssertFail("OnPackageItemBought: token rows");
                return false;
            }
        }

        foreach (PackageItemRow row in job.ItemRows)
        {
            InventoryItem item = items[row.Slot]!;
            item.Record.ID64 = row.Value;
            item.Record.Serial64 = row.Ab05;
        }

        if (job.Result != 0)
        {
            if (job.Result == PackageItemJob.ResultOutOfStock)
            {
                order.SetStockQuantity(0);
                foreach (byte bySlot in update.BoughtSlots)
                {
                    if (destInventory[bySlot] == null)
                        Diagnostics.AssertFail("OnPackageItemBought: bought slot empty");
                    destInventory.RemoveItem(bySlot);
                }
                update.BoughtSlots.Clear();
            }
            else if (job.Result != PackageItemJob.Result6352)
            {
                Diagnostics.AssertFail("OnPackageItemBought: result " + job.Result);
            }
            // Not in the original (fix): the full WORD of the result (the original sends its low byte).
            player.SendError(PlayerCharacter.MsgStorageUpdate, unchecked((ushort)job.Result));
            return true;
        }

        ushort wCount = update.Count;
        if (!ItemStorage.CheckType(update.Operation, update.Move))
        {
            byte byLogCount = order.ClampBuyCount(unchecked((short)update.Count));
            if (byLogCount == 0)
                Diagnostics.AssertFail("OnPackageItemBought: log count");
            IReadOnlyList<RefScrapOfPackageItem> scraps = package.ScrapItems;
            if (byLogCount * scraps.Count != update.BoughtSlots.Count)
                Diagnostics.AssertFail("OnPackageItemBought: bought slots");
            for (int nIndex = 0; nIndex < scraps.Count; ++nIndex)
            {
                RefScrapOfPackageItem scrap = scraps[nIndex];
                ushort wTypeID = scrap.RefObjItem!.TypeID;
                if ((wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0xC && (wTypeID & 0x60) == 0x60 && scrap.Data != 0)
                {
                    if (scrap.Data >= 0x7FFF)
                        Diagnostics.AssertFail("OnPackageItemBought: Data");
                    update.Count = unchecked((ushort)scrap.Data);
                }
                byte byBase = unchecked((byte)(byLogCount * (byte)nIndex));
                for (byte j = 0; j < byLogCount; ++j)
                {
                    update.Slot = update.BoughtSlots[byBase + j];
                    _services.Log.LogStorageUpdate(update);
                }
            }
            foreach (StorageUpdate sub in update.Subs)
                _services.Log.LogStorageUpdate(sub);
        }
        DateTime now = LocalNow();
        if (!player.CheckEquipsetIntegrity(_services.RefData, now))
        {
            Diagnostics.Log(LogFlags.Fatal, "equipset data has been corrupted!! while StorageUpdater Commit!");
            return false;
        }
        if (!player.CheckAvatarsetIntegrity(_services.RefData, now))
        {
            Diagnostics.Log(LogFlags.Fatal, "Avatarset data has been corrupted!! while StorageUpdater Commit!");
            return false;
        }
        update.Count = wCount;
        player.SendStorageUpdate(job.OwnerID, update, this);
        return true;
    }

    /// <summary>
    /// The shard manager's 0x3167 {WORD group ID, DWORD package ID, BYTE count} (CGame::OnUnhandledMsg):
    /// another game server sold a stock item; the group's stock package loses the count.
    /// </summary>
    private void OnShardStockSold(Msg msg)
    {
        ushort wGroupID = msg.ReadUInt16();
        uint dwPackageID = msg.ReadUInt32();
        byte byCount = msg.ReadByte();
        ShopFactory.FindGroup(wGroupID)?.ReduceStockQuantity(dwPackageID, byCount);
    }

    /// <summary>
    /// CGame::OnShardMsg_AA00 (sub_414930): {DWORD JID, the silk update}: the player of the JID
    /// gets it (<see cref="PlayerCharacter.OnShardSilkUpdate"/>); without one the rest is skipped.
    /// </summary>
    /// <remarks>
    /// Reached through 0xB808 (CGame::OnShardMsg, <see cref="OnShardSubMsg"/>).
    /// </remarks>
    public void OnShardSilkUpdate(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        PlayerCharacter? player = FindPlayerByJID(dwJID);
        if (player == null)
        {
            msg.SkipRemaining();
            return;
        }
        player.OnShardSilkUpdate(msg);
    }
}
