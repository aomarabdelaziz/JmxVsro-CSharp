using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// A shop (CShopApp, ServerCommon\ShopApp.cpp, with the game server's CGShop, GPackageItem.cpp):
/// the shop row, its group, and the goods (a package item, or null, for every slot of every tab).
/// The purchase (CGShop::BuyItem and its checks) is in Shop.Buy.cs.
/// </summary>
/// <remarks>
/// The original keeps the goods of the shops in the shop data model (g_ShopDataModel, the goods by
/// shop); here each shop holds its goods. The NPC of the group (GetNPC) is the town NPC of an NPC
/// shop's group (CGObjNPCNPC::InitShop), null for the item mall's groups.
/// </remarks>
public sealed partial class Shop
{
    private readonly ShopContext _context;
    private List<PackageItem?[]>? _goods;

    internal Shop(ShopContext context) => _context = context;

    /// <summary>+04 m_pGroup: the group.</summary>
    public ShopGroup Group { get; private set; } = null!;
    /// <summary>+08 m_pRefShop: the shop row.</summary>
    public RefShop Ref { get; private set; } = null!;

    /// <summary>CShopApp::GetTabCount (sub_616760): the number of tabs of the goods (0 without goods).</summary>
    public ushort TabCount => _goods is { Count: > 0 } goods ? unchecked((ushort)goods.Count) : (ushort)0;

    /// <summary>CShopApp::Initialize / CGShop::Initialize (vf02): the group and the row (set once, asserted).</summary>
    internal void Initialize(ShopGroup group, RefShop refShop)
    {
        if (Group != null)
            Diagnostics.AssertFail("CShopApp::Initialize: group");
        if (Ref != null)
            Diagnostics.AssertFail("CShopApp::Initialize: shop");
        Group = group;
        Ref = refShop;
    }

    /// <summary>
    /// CShopApp::LoadGoods / CGShop::LoadGoods (vf03, BuildGoods): the goods
    /// (CShopDataModel::GetGoods, sub_866BE0): every tab of the row gets its slots; a package item
    /// (CGShop::CreatePackageItem, a CGPackageItem) of each goods row, with its stock quantity and
    /// stock period, at the row's slot. A goods row without its package item, past the slots or on
    /// a slot taken already asserts and is skipped.
    /// </summary>
    internal void LoadGoods()
    {
        if (_goods != null)
            return;
        List<PackageItem?[]> goods = [];
        int nTabCount = Ref.Tabs.Count;
        if (nTabCount <= 0)
            Diagnostics.AssertFail("CShopDataModel::GetGoods: no tab");
        for (int nTab = 0; nTab < nTabCount; ++nTab)
        {
            RefShopTab tab = Ref.Tabs[nTab];
            int nSlotCount = tab.Goods.Count;
            if (nSlotCount > RefShopTab.MaxItems)
                Diagnostics.AssertFail("CShopDataModel::GetGoods: slot count");
            PackageItem?[] slots = new PackageItem?[nSlotCount];
            for (int nSlot = 0; nSlot < nSlotCount; ++nSlot)
            {
                RefShopGoods? refGoods = tab.Goods[nSlot];
                if (refGoods == null)
                    continue;
                if (refGoods.PackageItem == null || refGoods.SlotIndex >= slots.Length || slots[refGoods.SlotIndex] != null)
                {
                    Diagnostics.AssertFail("CShopDataModel::GetGoods: goods row");
                    continue;
                }
                PackageItem package = new(this, refGoods.PackageItem, _context);
                LoadStockQuantity(package);
                LoadStockPeriod(package);
                slots[refGoods.SlotIndex] = package;
            }
            goods.Add(slots);
        }
        _goods = goods;
    }

    /// <summary>CGShop::GetPackageItem (sub_616780): the package item of the tab and slot, null outside the goods.</summary>
    public PackageItem? GetPackageItem(ushort wTab, byte bySlot)
    {
        if (_goods is not { Count: > 0 } goods || wTab >= unchecked((ushort)goods.Count))
            return null;
        PackageItem?[] tab = goods[wTab];
        return bySlot < tab.Length ? tab[bySlot] : null;
    }

    /// <summary>
    /// CShopApp::LoadStockQuantity (sub_867000): the stock quantity record of the group and the
    /// package (table 0x23, "WHERE RefShopGroupCodeName='%s' AND RefPackageItemCodeName='%s' AND
    /// Service = 1" on connection 1); more than one asserts; the first joins the package and the
    /// group's stock map.
    /// </summary>
    private void LoadStockQuantity(PackageItem package)
    {
        List<InstanceShopItemStockQuantity> records = [];
        string clause = string.Create(CultureInfo.InvariantCulture,
            $"WHERE RefShopGroupCodeName='{Group.Ref.CodeName128}' AND RefPackageItemCodeName='{package.Ref.CodeName128}' AND Service = 1");
        _context.Db().SelectWhere(ShardTableSlot.ShopItemStockQuantity, clause, records);
        if (records.Count > 1)
            Diagnostics.AssertFail("CShopApp::LoadStockQuantity: more than one record");
        if (records.Count != 0)
        {
            package.StockRecord = records[0];
            Group.AddStockQuantityItem(package);
        }
    }

    /// <summary>
    /// CShopApp::LoadStockPeriod (sub_867190): the first stock period row of the group's and the
    /// package's code names (compared as std::string) joins the package and the group's period map.
    /// </summary>
    private void LoadStockPeriod(PackageItem package)
    {
        string strGroup = Group.Ref.CodeName128;
        string strPackage = package.Ref.CodeName128;
        foreach (RefShopItemStockPeriod period in _context.RefData.ShopItemStockPeriods.Values)
        {
            if (string.Equals(period.Str0C, strGroup, StringComparison.Ordinal) && string.Equals(period.Str28, strPackage, StringComparison.Ordinal))
            {
                package.StockPeriod = period;
                Group.AddStockPeriodItem(package);
                return;
            }
        }
    }

    /// <summary>
    /// CShopApp::CalcPrice (vf05, 0x867480): each currency of the reference price: gold through
    /// the package item (CGPackageItem::CalcPrice), currency 4 at 0, the others through
    /// CalcCurrencyPrice; a result 1 stores the cost (RefPrice::SetCost). The cost is shared by the
    /// rounds. 1.
    /// </summary>
    public ushort CalcPrice(PackageItem package, ShopPrice price, ref ushort wCount, PlayerCharacter? buyer)
    {
        long nCost = 0;
        bool bTeenage = _context.IsTeenage();
        for (int i = 0; i < RefPrice.CurrencyCount; ++i)
        {
            uint dwMask = package.Ref.Price.Mask;
            if ((1u << i & dwMask) == 0)
                continue;
            if (i == 0)
            {
                if (package.CalcPrice(ref nCost, ref wCount, buyer, bTeenage) != 1)
                    continue;
            }
            else if (i == 4)
            {
                nCost = 0;
            }
            else if (package.CalcCurrencyPrice(i, out nCost, wCount) != 1)
            {
                continue;
            }
            price.SetCost(i, nCost);
        }
        return 1;
    }

    /// <summary>
    /// CGShop::CheckAccess (sub_617A30): the access permissions of the shop row (SC_CheckAll).
    /// </summary>
    public ushort CheckAccess(PlayerCharacter player) => _context.Conditions.CheckAll(Ref.AccessPermissions, player);
}
