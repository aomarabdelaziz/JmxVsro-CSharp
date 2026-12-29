using System.Globalization;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// AQ_StorageUpdaterForPacakageItem (AsyncQuery_Storage.cpp, job type 18): the database job of a
/// package purchase (STORAGE_UPDATE::Post for the operations 8, 0x13, 0x18 and 0x2B). One
/// statement (_STRG_ADD_PACKAGEITEM, with the stock quantity when the package has a stock record)
/// adds the bought items and pays the price; its rows give the new items' ID64s and serials, the
/// remaining amounts of the currencies paid and the result. An item mall purchase (operation 24)
/// also writes the rent info of each rented item. The main task's side is
/// <see cref="Game.OnPackageItemBought"/>.
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes a job per purchase.</remarks>
public sealed class PackageItemJob : StorageJob
{
    /// <summary>The failure lines of Init and DoWork ("%s() Failed!! - Line: %d").</summary>
    private const string InitFailed = "AQ_StorageUpdaterForPacakageItem::Init() Failed!! - Line: {0}";
    private const string DoWorkFailed = "AQ_StorageUpdaterForPacakageItem::DoWork() Failed!! - Line: {0}";

    /// <summary>The rejected purchases (IsPurchaseRejected).</summary>
    public const uint ResultRejected1 = 0x80010002, ResultRejected2 = 0x80010003;
    /// <summary>PACKAGE_RESULT_OUT_OF_STOCK, PACKAGE_RESULT_6352 (GObjPC.cpp:768).</summary>
    public const long ResultOutOfStock = 6351, Result6352 = 6352;

    private readonly IPackageItemQueries _packageQueries;
    private readonly IShardQueries _db;
    private readonly Action? _countQuery;
    private readonly List<PackageItemRow> _items = [];
    private readonly List<PackageItemRow> _priced = [];
    private readonly List<PackageItemRow> _vec48 = [];

    private PackageItemJob(IPackageItemQueries packageQueries, IShardQueries db, StorageUpdate update, Action? countQuery) : base(update)
    {
        _packageQueries = packageQueries;
        _db = db;
        _countQuery = countQuery;
    }

    /// <inheritdoc/>
    public override int QueryType => 18;
    /// <inheritdoc/>
    public override bool HoldsPlayer => true;
    /// <summary>m_dwCharID: the character of the player.</summary>
    public uint CharID { get; private set; }
    /// <summary>m_strQuery: the statement.</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>m_strRentQuery: the last rent info statement.</summary>
    public string RentQuery { get; private set; } = string.Empty;
    /// <summary>m_vecItems: the rows of the bought items (kind 0, sub-kind 1).</summary>
    public IReadOnlyList<PackageItemRow> ItemRows => _items;
    /// <summary>m_vecPriced: the rows of the amounts (kind 1).</summary>
    public IReadOnlyList<PackageItemRow> PricedRows => _priced;
    /// <summary>m_vec48: the rows of the token stacks (kind 0, sub-kind 2).</summary>
    public IReadOnlyList<PackageItemRow> TokenRows => _vec48;
    /// <summary>+68 m_n68: the result row's value (kind 2), 0 without one.</summary>
    public long Result { get; private set; }

    /// <summary>IsPurchaseRejected: the result is 0x80010002 or 0x80010003.</summary>
    public bool IsPurchaseRejected => unchecked((uint)Result) is ResultRejected1 or ResultRejected2;

    /// <summary>IsCashItemOperation: an item mall purchase (operation 24).</summary>
    public bool IsCashItemOperation => Update.Operation == StorageOp.BuySilkmall;

    /// <summary>
    /// AQ_StorageUpdaterForPacakageItem::Init (0x45E080): the player and the owner of the update
    /// (line 2646 without them; 2653 for a pet operation whose owner is no COS; 2661 for an owner
    /// without a CharID, logged and asserted), then the statement with the stock quantity
    /// ("{CALL _STRG_ADD_PACKAGEITEM_WITH_STOCKQUANTITY (%d,%d,%d,%d,%d,%d,%I64d,%d,%d,%d,%d,'%s')}":
    /// the operation, the owner's CharID, the price mask, the stock's shop group, the package, the
    /// count, the player's gold, the silk, gift silk, silk price and point silk, the nickname) or
    /// without it ("{CALL _STRG_ADD_PACKAGEITEM (%d,%d,%d,%d,%d,%I64d,%d,%d,%d,%d,'%s')}").
    /// </summary>
    public static PackageItemJob? Create(ProcessTask? owner, IPackageItemQueries packageQueries, IShardQueries db,
                                         ServerCommon.Reference.ReferenceData refData, StorageUpdate update, Action? countQuery = null)
    {
        PlayerCharacter? player = update.PC;
        GameObject? holder = update.PC2;
        if (player == null || holder == null)
            return Fail(2646);
        // A pet operation needs a COS as the holder (the cart of a trade good purchase, 0x13).
        if (update.Operation is >= 16 and <= 20 && holder is not Objects.Cos.CosObject)
            return Fail(2653);
        // GetCharID: the low DWORD of the holder's GetID64 (a COS: the ID of its record).
        uint dwOwnerCharID = holder switch
        {
            PlayerCharacter pc => pc.CharID,
            Objects.Cos.CosObject cos => unchecked((uint)cos.ID64),
            _ => 0,
        };
        if (dwOwnerCharID == 0)
            return Fail(2661);

        PackageItemJob job = new(packageQueries, db, update, countQuery)
        {
            JID = player.JID,
            CharID = player.CharID,
            OwnerID = holder.GameID,
        };
        if (update.PackageOrder is not PackageItem order)
        {
            Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::Init: no package order");
            return null;
        }
        long nSilk = ShopPrice.GetUpdateSilkCost(update);
        long nGold = player.Record.RemainGold;
        if (nGold < 0 || update.Costs[1] < 0 || update.Costs[2] < 0 || nSilk < 0 || update.Costs[4] < 0)
            Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::Init: negative amount");
        int nMask = update.CostMask;
        string name = player.NickName;
        int nCharID = unchecked((int)dwOwnerCharID);
        int nPackageID = unchecked((int)order.RefID);
        short nCount = unchecked((short)update.Count);
        int nCost1 = unchecked((int)update.Costs[1]), nCost2 = unchecked((int)update.Costs[2]);
        int nSilkCost = unchecked((int)nSilk), nCost4 = unchecked((int)update.Costs[4]);
        if (order.StockRecord != null)
        {
            ushort wStock = order.GetStockShopGroupID(refData);
            job.Query = string.Create(CultureInfo.InvariantCulture,
                $"{{CALL _STRG_ADD_PACKAGEITEM_WITH_STOCKQUANTITY ({update.Operation},{nCharID},{nMask},{wStock},{nPackageID},{nCount},{nGold},{nCost1},{nCost2},{nSilkCost},{nCost4},'{name}')}}");
        }
        else
        {
            job.Query = string.Create(CultureInfo.InvariantCulture,
                $"{{CALL _STRG_ADD_PACKAGEITEM ({update.Operation},{nCharID},{nMask},{nPackageID},{nCount},{nGold},{nCost1},{nCost2},{nSilkCost},{nCost4},'{name}')}}");
        }
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    private static PackageItemJob? Fail(int nLine)
    {
        Diagnostics.Log(LogFlags.Fatal, string.Format(CultureInfo.InvariantCulture, InitFailed, nLine));
        Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::Init: line " + nLine);
        return null;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_StorageUpdaterForPacakageItem::OnQueryRow (the trigger after a row): the rows of the
    /// operations 8, 19, 24 and 43 by kind: 0 the items (sub-kind 1) and the token stacks (2), 1
    /// the amounts of the currencies 1, 2, 4, 3 and 5 (another mask asserts), 2 the result. Another
    /// operation asserts.
    /// </summary>
    private void OnQueryRow(PackageItemRow row)
    {
        switch (row.Operation)
        {
            case 8:
            case 19:
            case 24:
            case 43:
                switch (row.Kind)
                {
                    case 0:
                        if (row.SubKind == 1)
                            _items.Add(row);
                        else if (row.SubKind == 2)
                            _vec48.Add(row);
                        break;
                    case 1:
                        uint dwMask = unchecked((uint)row.Value);
                        if ((dwMask & (0x02 | 0x04 | 0x10 | 0x08 | 0x20)) != 0)
                            _priced.Add(row);
                        else
                            Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::OnQueryRow: currency");
                        break;
                    case 2:
                        Result = row.Slot;
                        break;
                }
                break;
            default:
                Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::OnQueryRow: operation " + row.Operation);
                break;
        }
    }

    /// <summary>The inventory of the update's holder (m_pPC2): the player's, or its COS's.</summary>
    public static ItemStorage? HolderInventory(GameObject? holder) => holder switch
    {
        PlayerCharacter pc => pc.Inventory,
        Objects.Cos.CosObject cos => cos.Inventory,
        _ => null,
    };

    /// <summary>
    /// AQ_StorageUpdaterForPacakageItem::CollectPurchasedItems: the items of the item rows, checked
    /// against the bought slots (one row per slot), the owner's inventory, the RefObjID of the row
    /// and the items' missing ID64 and serial. 0 when they match, else the line that failed (7295,
    /// 7312, 7319, 7326, 7332).
    /// </summary>
    public int CollectPurchasedItems(ItemStorage? inventory, InventoryItem?[] items)
    {
        if (inventory == null || _items.Count == 0 || _items.Count != Update.BoughtSlots.Count)
            return 7295;
        bool[] expected = new bool[256];
        foreach (byte bySlot in Update.BoughtSlots)
            expected[bySlot] = true;
        foreach (PackageItemRow row in _items)
        {
            if (row.Slot >= 256 || !expected[row.Slot])
                return 7312;
            expected[row.Slot] = false;
            InventoryItem? item = inventory[(int)row.Slot];
            if (item == null)
                return 7312;
            if (unchecked((uint)item.Record.RefItemID) != row.Ab15)
                return 7319;
            if (item.ID64 != 0)
                return 7326;
            if (item.Record.Serial64 != 0)
                return 7332;
            items[row.Slot] = item;
        }
        return 0;
    }

    /// <summary>
    /// AQ_StorageUpdaterForPacakageItem::Execute: the statement (a negative result logs
    /// "_STRG_ADD_PACKAGEITEM Failed (%d)" with 2940 and fails). A rejected purchase, or one that
    /// is no item mall purchase, is done. Otherwise the items must match the rows
    /// (CollectPurchasedItems, "AQ_StorageUpdaterForPacakageItem::DoWork() Failed!! - Line: %d"),
    /// and each rented item gets its rent info DBID (line 2987) and its rent info statement
    /// (_Rent_Info_Manager, AQ_ExecRentInfo with line 3165; an empty one: line 3003).
    /// </summary>
    public override bool Execute()
    {
        _countQuery?.Invoke();
        List<PackageItemRow> rows = [];
        int nResult = _packageQueries.Execute(Query, rows);
        foreach (PackageItemRow row in rows)
            OnQueryRow(row);
        if (nResult < 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "_STRG_ADD_PACKAGEITEM Failed (2940)");
            return false;
        }
        if (IsPurchaseRejected || !IsCashItemOperation)
            return true;

        InventoryItem?[] items = new InventoryItem?[256];
        int nLine = CollectPurchasedItems(HolderInventory(Update.PC2), items);
        if (nLine != 0)
            return LogDoWorkFailure(nLine);
        foreach (PackageItemRow row in _items)
        {
            InventoryItem item = items[row.Slot]!;
            if (item.Record.GetRentType() == 0)
                continue;
            if (item.Record.SetRentItemDBID(row.Value) == 0)
            {
                Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::DoWork() Failed!! - Line: 2987");
                Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::Execute: rent DBID");
                return false;
            }
            RentQuery = StorageUpdateJob.FormatRentInfo(item.Record);
            if (RentQuery.Length == 0)
                return LogDoWorkFailure(3003);
            if (!StorageUpdateJob.ExecRentInfo(_db, RentQuery, "AQ_StorageUpdaterForPacakageItem::DoWork_AddRentInfo", 3165))
                return false;
        }
        return true;
    }

    private static bool LogDoWorkFailure(int nLine)
    {
        Diagnostics.Log(LogFlags.Fatal, string.Format(CultureInfo.InvariantCulture, DoWorkFailed, nLine));
        Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::DoWork: line " + nLine);
        return false;
    }

    /// <summary>
    /// AQ_StorageUpdaterForPacakageItem::OnComplete: the player of the JID gets the result; for a
    /// player who left, the game calls <see cref="OnPlayerGone"/>.
    /// </summary>
    public override bool OnComplete()
    {
        Host?.OnStorageJobDone(this, true);
        return true;
    }

    /// <summary>
    /// AQ_StorageUpdaterForPacakageItem::OnComplete (AsyncQuery_Storage.cpp:2343) without the player:
    /// a purchase not rejected that cost guild points sends them to the guild manager
    /// (SendGatheredSPChange reason 6 with the update's guild ID, the JID and the negative price).
    /// </summary>
    public void OnPlayerGone(Game game)
    {
        if (IsPurchaseRejected || (Update.CostMask & 8) == 0)
            return;
        if (Update.Costs[3] >= 0x7FFFFFFF)
            Diagnostics.AssertFail("AQ_StorageUpdaterForPacakageItem::OnComplete: guild points");
        game.Guilds.SendGatheredSPChange(6, Update.GuildID, JID, -(int)Update.Costs[3]);
    }

    /// <summary>AQ_StorageUpdaterForPacakageItem::OnFail: the player of the JID gets the failure.</summary>
    public override bool OnFail()
    {
        Host?.OnStorageJobDone(this, false);
        return true;
    }

    /// <inheritdoc/>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        _items.Clear();
        _priced.Clear();
        _vec48.Clear();
        Result = 0;
        CharID = 0;
        Query = string.Empty;
        RentQuery = string.Empty;
    }
}
