using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The rows of the shop tables (RefDataShop.h): shops, shop groups, tab groups, tabs and their
// goods, package items with their scrap items and prices, the scrap item rules and the stock
// periods. The readers are in ReferenceData.Shops.cs (they look up the rows read before them).

/// <summary>The four Param / Desc pairs at the end of most shop rows (CRefRow::ReadParams).</summary>
public sealed class RefParams
{
    private readonly RefParam[] _params = [new(), new(), new(), new()];

    /// <summary>Param1..4 with their Desc.</summary>
    public IReadOnlyList<RefParam> Items => _params;

    internal RefParam this[int i] => _params[i];

    internal void Read(ref RefRowReader row)
    {
        foreach (RefParam param in _params)
        {
            param.Param = row.ReadInt32();
            param.Desc = row.ReadString();
        }
    }

    // RefScrapOfPackageItem's default: (-1, "xxx").
    internal void SetUnused()
    {
        foreach (RefParam param in _params)
        {
            param.Param = -1;
            param.Desc = RefText.Unused;
        }
    }
}

/// <summary>
/// The item kind of the scrap item and treat item rows (RefShopItemTID, 64 bytes): the TypeID bits
/// of the Cash / TID1..TID4 columns and an item code name ("xxx" for none).
/// </summary>
public sealed class RefShopItemTID
{
    /// <summary>wTID: the TypeID bits (RefObj_GetTypeID layout).</summary>
    public ushort TypeID { get; internal set; }
    public string ItemCodeName { get; internal set; } = string.Empty;
    /// <summary>RefItemID: 0 for "xxx" or an unknown object.</summary>
    public uint RefItemID { get; internal set; }
}

/// <summary>
/// _RefConditionTo{Buy,Sell}ScrapItem / _RefRewardPolicyTo{Buy,Sell}ScrapItem (RefScrapItemRule
/// 0xD0), also the base of <see cref="RefTreatItemOfShop"/>.
/// </summary>
public class RefScrapItemRule
{
    /// <summary>b00: the high part of the map key.</summary>
    public byte B00 { get; internal set; }
    /// <summary>dw04: the low part of the map key.</summary>
    public uint Dw04 { get; internal set; }
    public RefParams Params { get; } = new();
    public RefShopItemTID Item { get; } = new();
    public byte Service { get; internal set; }
    public uint Country { get; internal set; }

    /// <summary>The key of the rule maps: b00 &lt;&lt; 32 | dw04.</summary>
    public ulong Key => (ulong)B00 << 32 | Dw04;

    // RefShopData_ReadCondition4 (0x493c80).
    internal void ReadCondition(ref RefRowReader row)
    {
        B00 = row.ReadByte();
        Dw04 = row.ReadUInt32();
        Params.Read(ref row);
    }
}

/// <summary>_RefTreatItemOfShop (0xD4): a rule of a shop for an item kind.</summary>
public sealed class RefTreatItemOfShop : RefScrapItemRule
{
    public uint RefShopID { get; internal set; }
}

/// <summary>
/// _RefAccessPermissionOfShop, _RefRewardPolicyToSellPackageItem and
/// _RefConditionToSellPackageItem (RefShopLinkedRule 0x94): a rule of the shop / package item
/// named by its code name column.
/// </summary>
public sealed class RefShopLinkedRule
{
    public byte B00 { get; internal set; }
    public uint Dw04 { get; internal set; }
    public RefParams Params { get; } = new();
    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    /// <summary>LinkID: the ID of the shop / package item (0 for "xxx").</summary>
    public uint LinkID { get; internal set; }

    internal void ReadCondition(ref RefRowReader row)
    {
        B00 = row.ReadByte();
        Dw04 = row.ReadUInt32();
        Params.Read(ref row);
    }
}

/// <summary>_RefScrapOfPackageItem (0x110): the item instance a package item hands out.</summary>
public sealed class RefScrapOfPackageItem
{
    /// <summary>MAX_MAGPARAM_PER_ITEM.</summary>
    public const int MaxMagParams = 12;

    private readonly ulong[] _magParams = new ulong[MaxMagParams];

    public RefScrapOfPackageItem() => Params.SetUnused();

    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    public uint RefPackageItemID { get; internal set; }
    public uint RefItemID { get; internal set; }
    public byte OptLevel { get; internal set; }
    public long Variance { get; internal set; }
    /// <summary>m_dwData: the durability or stack count.</summary>
    public uint Data { get; internal set; }
    public byte MagParamNum { get; internal set; }
    /// <summary>MagParam1..12: the low WORD is the magic option, the high DWORD its value.</summary>
    public IReadOnlyList<ulong> MagParams => _magParams;
    /// <summary>m_pRefObjItem.</summary>
    public RefObjCommon? RefObjItem { get; internal set; }
    public RefParams Params { get; } = new();

    internal ulong[] MagParamArray => _magParams;
}

/// <summary>_RefPricePolicyOfItem (0x98): one price of a package item (read, applied, not kept).</summary>
public sealed class RefPricePolicyOfItem
{
    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    /// <summary>PaymentDevice: the currency bits (the lowest set one counts).</summary>
    public uint PaymentDevice { get; internal set; }
    public uint RefPackageItemID { get; internal set; }
    public uint Cost { get; internal set; }
    public RefParams Params { get; } = new();
}

/// <summary>The prices of a package item (RefPrice 0x88): a bit per currency and its amount.</summary>
public sealed class RefPrice
{
    /// <summary>REF_PRICE_CURRENCY_COUNT.</summary>
    public const int CurrencyCount = 16;
    /// <summary>The kind of a silk currency in <see cref="CurrencyKinds"/>.</summary>
    public const int SilkKind = 3;

    // RefPrice_InitCurrencyTypeTable (0x49f690).
    private static readonly int[] s_currencyKinds = [1, 2, 2, 3, 2, 3, 4, 4, 4, 4, 4, 2, 2, 4, 4, 4];

    private readonly long[] _costs = new long[CurrencyCount];

    /// <summary>RefPrice::GetCurrencyTypeTable (0x49f630): the kind of each currency (3: silk).</summary>
    public static ReadOnlySpan<int> CurrencyKinds => s_currencyKinds;

    /// <summary>dwMask: the currencies with a price.</summary>
    public uint Mask { get; private set; }

    /// <summary>aCost: the amount of each currency.</summary>
    public IReadOnlyList<long> Costs => _costs;

    /// <summary>RefPrice::GetSilkCost (0x49f780): the amount of the first silk price, 0 without one.</summary>
    public long GetSilkCost()
    {
        for (int i = 0; i < CurrencyCount; ++i)
        {
            if ((Mask & 1u << i) != 0 && s_currencyKinds[i] == SilkKind)
                return _costs[i];
        }
        return 0;
    }

    /// <summary>RefPrice::SetCost (0x49f5b0): the cost of a currency; a second silk price asserts and is refused.</summary>
    internal void SetCost(int nCurrency, long nCost)
    {
        if ((uint)nCurrency >= CurrencyCount)
        {
            ServerCommonDiagnostics.AssertFail("RefPrice::SetCost currency " + nCurrency);
            return;
        }
        if (nCost == long.MaxValue)
            ServerCommonDiagnostics.AssertFail("RefPrice::SetCost cost");
        if (s_currencyKinds[nCurrency] == SilkKind && GetSilkCost() != 0)
        {
            ServerCommonDiagnostics.AssertFail("RefPrice::SetCost second silk price");
            return;
        }
        Mask |= 1u << nCurrency;
        _costs[nCurrency] = nCost;
    }

    /// <summary>RefPrice::AllCurrenciesOfKind (0x49f830): there is a price and each of them is of the kind.</summary>
    public static bool AllCurrenciesOfKind(int nKind, uint dwMask)
    {
        for (int i = 0; i < CurrencyCount; ++i)
        {
            if ((dwMask & 1u << i) != 0 && s_currencyKinds[i] != nKind)
                return false;
        }
        return dwMask != 0;
    }

    /// <summary>
    /// RefPrice::HasOnlyAllowedCurrencies (0x49f7e0): false when a price of kind 2 stands beside one
    /// of another kind. SM-020 is fixed (as in the C++ OpenVSRO): the original asks whether all
    /// prices are of kind 2 and all of another kind at once, which never is.
    /// </summary>
    public static bool HasOnlyAllowedCurrencies(uint dwMask)
    {
        bool bSilkSuit = false;
        bool bOther = false;
        for (int i = 0; i < CurrencyCount; ++i)
        {
            if ((dwMask & 1u << i) == 0)
                continue;
            if (s_currencyKinds[i] == 2)
                bSilkSuit = true;
            else
                bOther = true;
        }
        return !(bSilkSuit && bOther);
    }

    /// <summary>RefPrice::GetChargedMask (not in the original): the currencies with an amount other than 0.</summary>
    public uint GetChargedMask()
    {
        uint dwCharged = 0;
        for (int i = 0; i < CurrencyCount; ++i)
        {
            if ((Mask & 1u << i) != 0 && _costs[i] != 0)
                dwCharged |= 1u << i;
        }
        return dwCharged;
    }
}

/// <summary>_RefPackageItem (0x188): a sellable package, its scrap items, prices and policies.</summary>
public sealed class RefPackageItem
{
    internal readonly List<RefScrapOfPackageItem> ScrapItemList = [];
    internal readonly List<RefShopLinkedRule> RewardPolicyToSellList = [];
    internal readonly List<RefShopLinkedRule> ConditionToSellList = [];

    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    public uint ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public ushort W28 { get; internal set; }
    /// <summary>ExpandTerm: EXPAND_TERM_ALL / EXPAND_TERM_ONE.</summary>
    public string ExpandTerm { get; internal set; } = string.Empty;
    public RefPrice Price { get; } = new();
    public RefParams Params { get; } = new();
    /// <summary>m_vecAssignedScrapOfPackageItems.</summary>
    public IReadOnlyList<RefScrapOfPackageItem> ScrapItems => ScrapItemList;
    /// <summary>m_vecRewardPolicyToSell.</summary>
    public IReadOnlyList<RefShopLinkedRule> RewardPolicyToSell => RewardPolicyToSellList;
    /// <summary>m_vecConditionToSell.</summary>
    public IReadOnlyList<RefShopLinkedRule> ConditionToSell => ConditionToSellList;
    /// <summary>m_bSpecialty: the first scrap item is a trade good.</summary>
    public bool IsSpecialty { get; internal set; }
}

/// <summary>_RefShopGoods (0xCC): a package item at a slot of a tab.</summary>
public sealed class RefShopGoods
{
    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    /// <summary>m_pRefPackageItem.</summary>
    public RefPackageItem? PackageItem { get; internal set; }
    public string RefPackageItemCodeName { get; internal set; } = string.Empty;
    public string RefTabCodeName { get; internal set; } = string.Empty;
    /// <summary>m_btSlotIndex.</summary>
    public byte SlotIndex { get; internal set; }
    public RefParams Params { get; } = new();
}

/// <summary>_RefShopTab (0x58): a tab and its goods by slot index.</summary>
public sealed class RefShopTab
{
    /// <summary>MAX_ITEM_PER_SHOP_TAB.</summary>
    public const int MaxItems = 240;

    internal readonly RefShopGoods?[] GoodsSlots = new RefShopGoods?[MaxItems];

    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    public uint ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public string RefTabGroupCodeName { get; internal set; } = string.Empty;
    public uint RefTabGroupID { get; internal set; }
    /// <summary>m_AssignedGoods: 240 slots.</summary>
    public IReadOnlyList<RefShopGoods?> Goods => GoodsSlots;
}

/// <summary>_RefShopTabGroup (0x54): a group of tabs.</summary>
public sealed class RefShopTabGroup
{
    internal readonly List<RefShopTab> TabList = [];

    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    public uint ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public string StrID128_Group { get; internal set; } = string.Empty;
    /// <summary>m_vecRefShopTabs.</summary>
    public IReadOnlyList<RefShopTab> Tabs => TabList;
}

/// <summary>_RefShop (0xD4): a shop, its tabs, access permissions and treat items.</summary>
public sealed class RefShop
{
    internal readonly List<RefShopTab> TabList = new(10);
    internal readonly List<RefShopLinkedRule> AccessPermissionList = [];
    internal readonly RefMultiMap<uint, RefTreatItemOfShop> TreatItemMap = new();

    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    public uint ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public RefParams Params { get; } = new();
    /// <summary>m_vecRefShopTabs: the tabs of the mapped tab groups in mapping order.</summary>
    public IReadOnlyList<RefShopTab> Tabs => TabList;
    /// <summary>m_vecAccessPermission.</summary>
    public IReadOnlyList<RefShopLinkedRule> AccessPermissions => AccessPermissionList;
    /// <summary>m_mmapTreatItem: by the TypeID bits of the row.</summary>
    public RefMultiMap<uint, RefTreatItemOfShop> TreatItems => TreatItemMap;
}

/// <summary>_RefShopGroup (0xBC): the shops of an NPC.</summary>
public sealed class RefShopGroup
{
    internal readonly List<RefShop> ShopList = [];

    public byte Service { get; internal set; }
    public uint Country { get; internal set; }
    public ushort ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    /// <summary>RefNPCID: 0 for "xxx".</summary>
    public uint RefNPCID { get; internal set; }
    public RefParams Params { get; } = new();
    /// <summary>m_vecRefShops.</summary>
    public IReadOnlyList<RefShop> Shops => ShopList;
}

/// <summary>_RefShopItemStockPeriod (0x68).</summary>
public sealed class RefShopItemStockPeriod
{
    public byte Service { get; internal set; }
    public uint Dw04 { get; internal set; }
    public uint ID { get; internal set; }
    public string Str0C { get; internal set; } = string.Empty;
    public string Str28 { get; internal set; } = string.Empty;
    public DBTimestamp Ts44 { get; internal set; }
    public DBTimestamp Ts54 { get; internal set; }
    /// <summary>b64: 0 or 1.</summary>
    public byte B64 { get; internal set; }

    /// <summary>RefShopItemStockPeriod::Read (0x4960a0): the ID; a type other than 0 / 1 drops the row.</summary>
    internal uint Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return 0;
        Dw04 = row.ReadUInt32();
        ID = row.ReadUInt32();
        Str0C = row.ReadString();
        Str28 = row.ReadString();
        Ts44 = row.ReadTimestamp();
        Ts54 = row.ReadTimestamp();
        B64 = row.ReadByte();
        return B64 is 0 or 1 ? ID : 0;
    }
}

/// <summary>The rows of shop slot 0x24, which is never registered (RefShopSlot36Row, reader 0x494730).</summary>
public sealed class RefShopSlot36
{
    public uint Dw00 { get; internal set; }
    public string Str04 { get; internal set; } = string.Empty;

    internal uint Read(ref RefRowReader row)
    {
        Dw00 = row.ReadUInt32();
        Str04 = row.ReadString();
        return Dw00;
    }
}
