using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// A package item of a shop (CPackageItem, ServerCommon\ShardDB.cpp, with the game server's
/// CGPackageItem, GPackageItem.cpp): the reference row, the item objects of its scrap items, the
/// rent rows of the scrap items, and the stock quantity record and stock period the shop loaded
/// for it.
/// </summary>
/// <remarks>
/// The original builds the item records in a list (BuildRecords) and moves them into item objects
/// (CreateItems, the object factory). The port's items are not game objects: the records become
/// <see cref="InventoryItem"/>s with <see cref="InventoryItem.Create"/>.
/// </remarks>
public sealed class PackageItem
{
    // The "xxx" of an unused Desc column (0x783f08).
    private const string UnusedRentCode = "xxx";

    private readonly Dictionary<uint, RefRentItem> _rentItems = [];

    /// <summary>CPackageItem::Initialize (vf01) and CGPackageItem::Initialize: the records, then the items.</summary>
    internal PackageItem(Shop owner, RefPackageItem refPackage, ShopContext context)
    {
        Owner = owner;
        Ref = refPackage;
        List<InstanceItem> records = BuildRecords(context);
        CreateItems(records, context.RefData);
    }

    /// <summary>+04 m_pRef: the reference row.</summary>
    public RefPackageItem Ref { get; }
    /// <summary>+08 m_pOwner: the shop.</summary>
    public Shop Owner { get; }
    /// <summary>m_vecItems: the item of each scrap item (in the scrap order).</summary>
    public List<InventoryItem> Items { get; } = [];
    /// <summary>+18 m_pRecord18: the stock quantity record (CShopApp::LoadStockQuantity), null without stock.</summary>
    public InstanceShopItemStockQuantity? StockRecord { get; internal set; }
    /// <summary>m_pStockPeriod: the stock period row (CShopApp::LoadStockPeriod), null without one.</summary>
    public RefShopItemStockPeriod? StockPeriod { get; internal set; }

    /// <summary>CGPackageItem::GetFirstItem (0x616E50): the first item, null without items.</summary>
    public InventoryItem? FirstItem => Items.Count == 0 ? null : Items[0];

    /// <summary>CPackageItem::IsSingleScrap (sub_4DE0F0): the package has one scrap item.</summary>
    public bool IsSingleScrap => Ref.ScrapItems.Count == 1;

    /// <summary>
    /// CPackageItem::HasValidScraps: the package has scrap items and each has its reference object.
    /// </summary>
    public bool HasValidScraps
    {
        get
        {
            if (Ref.ScrapItems.Count == 0)
                return false;
            foreach (RefScrapOfPackageItem? scrap in Ref.ScrapItems)
            {
                if (scrap?.RefObjItem == null)
                    return false;
            }
            return true;
        }
    }

    /// <summary>CPackageItem::GetRefID (sub_459E00): the ID of the reference row.</summary>
    public uint RefID => Ref.ID;

    /// <summary>
    /// CPackageItem::GetStockShopGroupID (sub_459DB0): the ID of the shop group the stock record
    /// names (CReferenceData::FindShopGroup with the package's country). No stock record or no
    /// group asserts (0).
    /// </summary>
    public ushort GetStockShopGroupID(ReferenceData refData)
    {
        if (StockRecord == null)
        {
            Diagnostics.AssertFail("CPackageItem::GetStockShopGroupID: no stock record");
            return 0;
        }
        RefShopGroup? group = refData.FindShopGroup(StockRecord.RefShopGroupCodeName, unchecked((int)Ref.Country));
        if (group == null)
        {
            Diagnostics.AssertFail("CPackageItem::GetStockShopGroupID: no group");
            return 0;
        }
        return group.ID;
    }

    /// <summary>CPackageItem::FindRentItem (sub_865E80): the rent row of the scrap item's RefItemID, null without one.</summary>
    public RefRentItem? FindRentItem(uint dwRefItemID) => _rentItems.GetValueOrDefault(dwRefItemID);

    /// <summary>
    /// CPackageItem::ClampBuyCount (sub_4DE170): 1 for a package of one scrap item that is an
    /// expendable 3-3 of TID3 3 without Data; otherwise the count between 1 and 5.
    /// </summary>
    public byte ClampBuyCount(short nCount)
    {
        if (Ref.ScrapItems.Count == 1)
        {
            RefScrapOfPackageItem scrap = Ref.ScrapItems[0];
            ushort wTypeID = scrap.RefObjItem?.TypeID ?? 0;
            if ((wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0x0C && (wTypeID & 0x60) == 0x60 && scrap.Data == 0)
                return 1;
        }
        if (nCount < 1)
            return 1;
        if (nCount >= 5)
            return 5;
        return (byte)nCount;
    }

    /// <summary>CPackageItem::SetStockQuantity (sub_4DE120): the stock quantity of the record (its dirty bits cleared); nothing without one.</summary>
    public void SetStockQuantity(short nQuantity)
    {
        if (StockRecord == null)
            return;
        StockRecord.StockQuantity = nQuantity;
        StockRecord.ClearAllDirty();
    }

    /// <summary>
    /// CPackageItem::ReduceStockQuantity (sub_865D50): the quantity (read as a WORD) less the
    /// count, 0 when the count takes all of it.
    /// </summary>
    public void ReduceStockQuantity(byte byCount)
    {
        InstanceShopItemStockQuantity? record = StockRecord;
        ushort wQuantity = record != null ? unchecked((ushort)record.StockQuantity) : (ushort)0;
        if (wQuantity <= byCount)
            SetStockQuantity(0);
        else if (record != null)
            SetStockQuantity(unchecked((short)(record.StockQuantity - byCount)));
        else
            SetStockQuantity(unchecked((short)-byCount));
    }

    /// <summary>
    /// CGPackageItem::GetStockPeriodBegin (sub_616D70): the begin of the stock period (the time
    /// 0, 1970-01-01, without one).
    /// </summary>
    public DateTime GetStockPeriodBegin() => StockPeriod == null ? DateTime.UnixEpoch.ToLocalTime() : ToDateTime(StockPeriod.Ts44);

    /// <summary>CGPackageItem::GetStockPeriodEnd (sub_616DE0): the end of the stock period.</summary>
    public DateTime GetStockPeriodEnd() => StockPeriod == null ? DateTime.UnixEpoch.ToLocalTime() : ToDateTime(StockPeriod.Ts54);

    private static DateTime ToDateTime(DBTimestamp ts) => new(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second, DateTimeKind.Local);

    /// <summary>
    /// CPackageItem::GetCurrencyCost (sub_865D90): the amount of the currency for the count (read
    /// as a short); a product of long.MaxValue asserts.
    /// </summary>
    public long GetCurrencyCost(int nCurrency, ushort wCount)
    {
        long nCount = unchecked((short)wCount);
        long nCost = unchecked(Ref.Price.Costs[nCurrency] * nCount);
        if (nCost == long.MaxValue)
            Diagnostics.AssertFail("CPackageItem::GetCurrencyCost: overflow");
        return nCost;
    }

    /// <summary>
    /// CPackageItem::CalcCurrencyPrice (sub_865DF0): the amount of a currency of the reference
    /// price for the count. A package without scrap items, or a currency the price does not have,
    /// asserts (the amount is computed anyway). 1.
    /// </summary>
    public ushort CalcCurrencyPrice(int nCurrency, out long nPrice, ushort wCount)
    {
        if (Ref.ScrapItems.Count == 0)
            Diagnostics.AssertFail("CPackageItem::CalcCurrencyPrice: no scrap item");
        if (nCurrency >= RefPrice.CurrencyCount)
            Diagnostics.AssertFail("CPackageItem::CalcCurrencyPrice: currency");
        if ((Ref.Price.Mask & 1u << nCurrency) == 0)
            Diagnostics.AssertFail("CPackageItem::CalcCurrencyPrice: no price of the currency");
        nPrice = GetCurrencyCost(nCurrency, wCount);
        return 1;
    }

    /// <summary>
    /// CGPackageItem::CalcPrice (vf03): the gold price. On a teenage shard a package of one scrap
    /// item that is a job suit of type 2 gives 2, and a trade good needs the buyer's cart (2
    /// without): its reference price must fit the cart's value limit (0x1893), and a count that
    /// does not fit is cut to what does (at most 0x7FFF; none 0x1893) at the reference price. A
    /// reference price of 0 always fits. Everything else is CPackageItem::CalcPrice (vf03,
    /// CalcCurrencyPrice of currency 0).
    /// </summary>
    /// <remarks>
    /// The cart's value limit needs the game, reached through the buyer's map; a buyer outside a
    /// map has a limit of 0.
    /// </remarks>
    public ushort CalcPrice(ref long nPrice, ref ushort wCount, PlayerCharacter? buyer, bool bTeenage)
    {
        if (!bTeenage || Ref.ScrapItems.Count != 1)
            return CalcCurrencyPrice(0, out nPrice, wCount);
        InventoryItem item = Items[0];
        if (!item.IsSpecialty)
        {
            if (item.IsJobSuitType2)
                return 2;
            return CalcCurrencyPrice(0, out nPrice, wCount);
        }
        if (buyer?.CosMgr.Cart is not { } cart)
            return 2;
        long nItemPrice = item.RefPrice;
        long nValue = cart.GetInventoryValue();
        long nLimit = buyer.Map?.Worlds.Game is { } game ? buyer.GetCartValueLimit(game) : 0;
        if (nValue + nItemPrice > nLimit)
            return 0x1893;
        if (nItemPrice == 0 || nValue + nPrice <= nLimit)
            return CalcCurrencyPrice(0, out nPrice, wCount);
        long nCount = (nLimit - nValue) / nItemPrice;
        if (nCount < 0)
            return 0x1893;
        if (nCount >= 0x7FFF)
            nCount = 0x7FFF;
        else if (nCount == 0)
            return 0x1893;
        wCount = (ushort)nCount;
        nPrice = nCount * nItemPrice;
        return 1;
    }

    /// <summary>
    /// CPackageItem::BuildRecords (sub_865910): an item record of each scrap item (no ID64, the
    /// RefItemID, OptLevel, Variance, Data and the magic parameters of the row), its reference
    /// object, no dirty bits. A pet summon scroll with Data stops the build (asserted). The rent
    /// code of the scrap item's Param1 Desc (not "xxx" nor empty) maps the RefItemID to its rent
    /// row (the first one stays).
    /// </summary>
    private List<InstanceItem> BuildRecords(ShopContext context)
    {
        ReferenceData refData = context.RefData;
        List<InstanceItem> records = [];
        foreach (RefScrapOfPackageItem scrap in Ref.ScrapItems)
        {
            InstanceItem record = context.CreateItemRecord?.Invoke() ?? ItemRecords.Create(null);
            record.ID64 = 0;
            record.RefItemID = unchecked((int)scrap.RefItemID);
            record.OptLevel = scrap.OptLevel;
            record.Variance = scrap.Variance;
            record.Data = unchecked((int)scrap.Data);
            record.MagParamNum = scrap.MagParamNum;
            for (int i = 0; i < record.MagParamNum; ++i)
            {
                if (i >= RefScrapOfPackageItem.MaxMagParams)
                {
                    Diagnostics.AssertFail("CPackageItem::BuildRecords: magic parameter");
                    break;
                }
                record.SetMagParam(i, unchecked((long)scrap.MagParams[i]));
            }
            record.ResolveRefObj(refData);
            record.ClearAllDirty();
            if (!CheckPetSummonScroll(record))
            {
                // The remaining scrap items are not built.
                Diagnostics.AssertFail("CPackageItem::BuildRecords: pet summon scroll");
                return records;
            }
            records.Add(record);

            string strRent = scrap.Params.Items[0].Desc;
            if (strRent != UnusedRentCode && strRent.Length != 0 && refData.FindRentItem(strRent) is { } rent)
                _rentItems.TryAdd(unchecked((uint)record.RefItemID), rent);
        }
        return records;
    }

    /// <summary>
    /// CPackageItem::CheckPetSummonScroll (sub_8658B0): a pet summon scroll (3-2) with Data
    /// asserts, shows "can't assign overlap count greater than 1 to pet summon scroll ! [cur
    /// overlap count: %d]" and fails.
    /// </summary>
    private static bool CheckPetSummonScroll(InstanceItem record)
    {
        if (record.RefObj == null)
            Diagnostics.AssertFail("CPackageItem::CheckPetSummonScroll: no reference object");
        if (!RefTypeID.Is(record.RefObj?.TypeID ?? 0, 0, 3, 2) || record.Data == 0)
            return true;
        Diagnostics.AssertFail("CPackageItem::CheckPetSummonScroll");
        Diagnostics.MessageBox($"can't assign overlap count greater than 1 to pet summon scroll ! [cur overlap count: {record.Data}]");
        return false;
    }

    /// <summary>
    /// CGPackageItem::CreateItems (sub_6161C0): an item of each record (a failure stops). A stack
    /// above its MaxStack (no gold) is logged ("Stoackable Item count is exceeded maximum count!
    /// [PackageItemID: %s, ItemCodeName: %s]"), cut to MaxStack and asserted.
    /// </summary>
    private bool CreateItems(List<InstanceItem> records, ReferenceData refData)
    {
        foreach (InstanceItem record in records)
        {
            InventoryItem? item = InventoryItem.Create(record, refData);
            if (item == null)
                return false;
            if (!item.IsGold)
            {
                int nMaxStack = item.MaxStack;
                int nStock = item.IsExpendable ? item.Record.Data : 1;
                if (nStock > nMaxStack)
                {
                    Diagnostics.Log(LogFlags.Fatal,
                        $"Stoackable Item count is exceeded maximum count! [PackageItemID: {Ref.CodeName128}, ItemCodeName: {record.RefObj?.CodeName128}]");
                    if (item.IsExpendable)
                        item.StockCount = unchecked((ushort)nMaxStack);
                    Diagnostics.AssertFail("CGPackageItem::CreateItems: stack count");
                }
            }
            Items.Add(item);
        }
        return true;
    }
}
