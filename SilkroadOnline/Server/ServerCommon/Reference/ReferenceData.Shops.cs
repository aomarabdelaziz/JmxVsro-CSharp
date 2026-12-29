using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The shop tables (RefDataShop.cpp): CRefInstanceGenerator::BuildShopTables builds them all
// together when slot 0x27 (_RefShop) comes up, in the order their links need; slots 0x15..0x26
// and 0x5B build nothing of their own (BuildWithShopTables).
public sealed partial class ReferenceData
{
    private const string ReferenceDataCpp = "ReferenceData.cpp";
    private const string ReferenceDataH = "ReferenceData.h";

    private readonly SortedDictionary<uint, RefPackageItem> _packageItems = [];
    private readonly SortedDictionary<uint, RefShopTabGroup> _shopTabGroups = [];
    private readonly SortedDictionary<uint, RefShopTab> _shopTabs = [];
    private readonly SortedDictionary<uint, RefShop> _shops = [];
    private readonly SortedDictionary<uint, RefShopGroup> _shopGroups = [];
    private readonly SortedDictionary<uint, RefShopSlot36> _shopSlot36 = [];
    private readonly SortedDictionary<uint, RefShopItemStockPeriod> _shopItemStockPeriods = [];
    private readonly CountryCodeIndex<RefPackageItem> _packageItemsByCodeName = new();
    private readonly CountryCodeIndex<RefShopTabGroup> _shopTabGroupsByCodeName = new();
    private readonly CountryCodeIndex<RefShopTab> _shopTabsByCodeName = new();
    private readonly CountryCodeIndex<RefShop> _shopsByCodeName = new();
    private readonly CountryCodeIndex<RefShopGroup> _shopGroupsByCodeName = new();
    private readonly RefMultiMap<ulong, RefScrapItemRule> _conditionToBuyScrapItem = new();
    private readonly RefMultiMap<ulong, RefScrapItemRule> _conditionToSellScrapItem = new();
    private readonly RefMultiMap<ulong, RefScrapItemRule> _rewardPolicyToSellScrapItem = new();
    private readonly RefMultiMap<ulong, RefScrapItemRule> _rewardPolicyToBuyScrapItem = new();
    private readonly HashSet<int> _specialtyItemIDs = [];

    /// <summary>m_mapPackageItem: by ID.</summary>
    public IReadOnlyDictionary<uint, RefPackageItem> PackageItems => _packageItems;
    /// <summary>m_mapShopTabGroup: by ID.</summary>
    public IReadOnlyDictionary<uint, RefShopTabGroup> ShopTabGroups => _shopTabGroups;
    /// <summary>m_mapShopTab: by ID.</summary>
    public IReadOnlyDictionary<uint, RefShopTab> ShopTabs => _shopTabs;
    /// <summary>m_mapShop: by ID.</summary>
    public IReadOnlyDictionary<uint, RefShop> Shops => _shops;
    /// <summary>m_mapShopGroup: by ID.</summary>
    public IReadOnlyDictionary<uint, RefShopGroup> ShopGroups => _shopGroups;
    /// <summary>m_mapShopItemStockPeriod (slot 0x5B): by ID.</summary>
    public IReadOnlyDictionary<uint, RefShopItemStockPeriod> ShopItemStockPeriods => _shopItemStockPeriods;
    /// <summary>m_mapConditionToBuyScrapItem (0x1D): by <see cref="RefScrapItemRule.Key"/>.</summary>
    public RefMultiMap<ulong, RefScrapItemRule> ConditionToBuyScrapItem => _conditionToBuyScrapItem;
    /// <summary>m_mapConditionToSellScrapItem (0x1F).</summary>
    public RefMultiMap<ulong, RefScrapItemRule> ConditionToSellScrapItem => _conditionToSellScrapItem;
    /// <summary>m_mapRewardPolicyToSellScrapItem (0x1E).</summary>
    public RefMultiMap<ulong, RefScrapItemRule> RewardPolicyToSellScrapItem => _rewardPolicyToSellScrapItem;
    /// <summary>m_mapRewardPolicyToBuyScrapItem (0x1C).</summary>
    public RefMultiMap<ulong, RefScrapItemRule> RewardPolicyToBuyScrapItem => _rewardPolicyToBuyScrapItem;
    /// <summary>m_set22C: the trade goods sold in a tab.</summary>
    public IReadOnlySet<int> SpecialtyItemIDs => _specialtyItemIDs;

    /// <summary>CReferenceData::FindShopGroup: by country and code name (case-sensitive); null when unknown.</summary>
    public RefShopGroup? FindShopGroup(string codeName, int nCountry) => _shopGroupsByCodeName.Find(codeName, nCountry);
    /// <summary>CReferenceData::FindShopTabGroup.</summary>
    public RefShopTabGroup? FindShopTabGroup(string codeName, int nCountry) => _shopTabGroupsByCodeName.Find(codeName, nCountry);
    /// <summary>CReferenceData::FindShopTab.</summary>
    public RefShopTab? FindShopTab(string codeName, int nCountry) => _shopTabsByCodeName.Find(codeName, nCountry);
    /// <summary>CReferenceData::FindPackageItem.</summary>
    public RefPackageItem? FindPackageItem(string codeName, int nCountry) => _packageItemsByCodeName.Find(codeName, nCountry);
    /// <summary>CReferenceData::FindShop.</summary>
    public RefShop? FindShop(string codeName, int nCountry) => _shopsByCodeName.Find(codeName, nCountry);

    /// <summary>The package item of an ID; null when unknown.</summary>
    public RefPackageItem? FindPackageItem(uint dwID) => _packageItems.GetValueOrDefault(dwID);

    /// <summary>CReferenceData::FindShopGroupByNPC (sub_4ccaa0): the first shop group by ID of the NPC; null for none.</summary>
    public RefShopGroup? FindShopGroupByNPC(uint dwRefObjID)
    {
        foreach (RefShopGroup group in _shopGroups.Values)
        {
            if (group.RefNPCID == dwRefObjID)
                return group;
        }
        return null;
    }

    // TypeID 3/3/3/8 without the bit 1: a trade good (IsSpecialty).
    private static bool IsSpecialtyType(ushort wTID) =>
        (wTID & 2) == 0 && (wTID & 0x1C) == 0xC && (wTID & 0x60) == 0x60 && (wTID & 0x780) == 0x400;

    // A BSAssertDialog of the original (an assert the dialog can ignore).
    private static void AssertAt(string file, int nLine, string expression) =>
        ServerCommonDiagnostics.AssertFail($"{file}({nLine}): {expression}");

    // exit(0) of the original: the data cannot be used.
    private static void ExitProcess()
    {
        ServerCommonDiagnostics.AssertFail("reference data: exit(0)");
        Environment.Exit(0);
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildShopTables (slot 0x27): the package items, their scrap items,
    /// prices and policies, the tab groups, (slot 0x24 when registered), tabs, goods, shops,
    /// shop groups and their mappings, the shop rules and the four scrap item rule tables; then
    /// the stock periods (optional) and ValidatePackageItemPrices. Any table that is empty or
    /// whose loader fails stops the build.
    /// </summary>
    private bool BuildShopTables()
    {
        RefTableEntry? Table(int nSlot) => _tables != null && nSlot < _tables.Count ? _tables[nSlot] : null;

        if (!BuildShopTable(Table(0x17), LoadPackageItem) ||
            !BuildShopTable(Table(0x16), LoadScrapOfPackageItem) ||
            !BuildShopTable(Table(0x18), LoadPricePolicyOfItem) ||
            !BuildShopTable(Table(0x1B), record => LoadPackageItemRule(record, isReward: true)) ||
            !BuildShopTable(Table(0x20), record => LoadPackageItemRule(record, isReward: false)) ||
            !BuildShopTable(Table(0x23), LoadShopTabGroup))
        {
            return false;
        }
        // Slot 0x24 is never registered: its table is only read when it is there.
        if (Table(0x24) is { } slot36 && !BuildShopTable(slot36, record => AddShopRowUnique(record, _shopSlot36,
                static (RefShopSlot36 r, ref RefRowReader row) => unchecked((int)r.Read(ref row)))))
        {
            return false;
        }
        if (!BuildShopTable(Table(0x26), LoadShopTab) ||
            !BuildShopTable(Table(0x25), LoadShopGoods) ||
            !BuildShopTable(Table(0x27), LoadShop) ||
            !BuildShopTable(Table(0x21), LoadShopGroup) ||
            !BuildShopTable(Table(0x22), LoadMappingShopGroup) ||
            !BuildShopTable(Table(0x15), LoadMappingShopWithTab) ||
            !BuildShopTable(Table(0x19), LoadAccessPermissionOfShop) ||
            !BuildShopTable(Table(0x1A), LoadTreatItemOfShop) ||
            !BuildShopTable(Table(0x1D), record => LoadScrapItemRule(record, _conditionToBuyScrapItem)) ||
            !BuildShopTable(Table(0x1F), record => LoadScrapItemRule(record, _conditionToSellScrapItem)) ||
            !BuildShopTable(Table(0x1E), record => LoadScrapItemRule(record, _rewardPolicyToSellScrapItem)) ||
            !BuildShopTable(Table(0x1C), record => LoadScrapItemRule(record, _rewardPolicyToBuyScrapItem)))
        {
            return false;
        }
        // The stock periods are optional: an empty table is skipped.
        if (Table(0x5B) is { Rows.Count: > 0 } stock && !BuildShopTable(stock, record => AddShopRowUnique(record,
                _shopItemStockPeriods, static (RefShopItemStockPeriod r, ref RefRowReader row) => unchecked((int)r.Read(ref row)))))
        {
            return false;
        }
        // ValidatePackageItemPrices (0x4a99e0).
        foreach (RefPackageItem item in _packageItems.Values)
            ValidatePrice(item);
        return true;
    }

    // BuildShopTable (RefData_BuildRefShopPackageTables 0x4ce910 ...): false for a missing or empty
    // table; a row the loader fails asserts and stops the build.
    private static bool BuildShopTable(RefTableEntry? table, Func<DBRecord, bool> load)
    {
        if (table == null || table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            if (!load(record))
            {
                ServerCommonDiagnostics.AssertFail("BuildShopTable " + table.TableName);
                return false;
            }
        }
        return true;
    }

    // RefShop_AddIndexedRow: key 0 drops the row; an ID that is there asserts and fails; else the
    // row goes into the ID map and the country / code name index (a code name that is there
    // asserts and the first row keeps it).
    private static bool AddIndexedRow<T>(SortedDictionary<uint, T> map, CountryCodeIndex<T> index, T row, uint dwKey,
        uint dwCountry, string codeName) where T : class
    {
        if (dwKey == 0)
            return true;
        if (!map.TryAdd(dwKey, row))
        {
            ServerCommonDiagnostics.AssertFail("shop row duplicate " + dwKey);
            return false;
        }
        index.Add(unchecked((int)dwCountry), codeName, row);
        return true;
    }

    // AddShopRowUnique (RefData_AddRowRefShopSlot36 0x4d1c80 / ..StockPeriod 0x4d1d60).
    private static bool AddShopRowUnique<T>(DBRecord record, SortedDictionary<uint, T> map, RowRead<T> read) where T : new()
    {
        T value = new();
        RefRowReader row = new(record);
        uint dwKey = unchecked((uint)read(value, ref row));
        if (dwKey == 0)
            return true;
        if (!map.TryAdd(dwKey, value))
        {
            ServerCommonDiagnostics.AssertFail("shop row duplicate " + dwKey);
            return false;
        }
        return true;
    }

    // ---------------------------------------------------------------------------------------------
    // Package items (LoadPackageItemTables 0x4a31a0)

    /// <summary>
    /// _RefPackageItem (RefPricePolicyConditionLevel::Read 0x495130): Service, Country, ID,
    /// CodeName128, w28, ExpandTerm (neither EXPAND_TERM_ALL nor _ONE shows a message and asserts;
    /// the game server's reader 0x6a94a0 drops the row), three columns skipped, the params.
    /// </summary>
    private bool LoadPackageItem(DBRecord record)
    {
        RefPackageItem item = new();
        RefRowReader row = new(record);
        uint dwKey = ReadPackageItem(item, ref row);
        return AddIndexedRow(_packageItems, _packageItemsByCodeName, item, dwKey, item.Country, item.CodeName128);
    }

    private uint ReadPackageItem(RefPackageItem item, ref RefRowReader row)
    {
        item.Service = row.ReadByte();
        if (item.Service == 0)
            return 0;
        item.Country = row.ReadUInt32();
        item.ID = row.ReadUInt32();
        item.CodeName128 = row.ReadString();
        item.W28 = row.ReadUInt16();
        item.ExpandTerm = row.ReadString();
        if (item.ExpandTerm != "EXPAND_TERM_ALL" && item.ExpandTerm != "EXPAND_TERM_ONE")
        {
            ServerCommonDiagnostics.MessageBox($"insert a PricePolicyConditionLevel {item.CodeName128}");
            AssertAt(ReferenceDataCpp, 3110, "FALSE");
            if (GameServerRules)
                return 0;
        }
        row.Skip(3);
        item.Params.Read(ref row);
        return item.ID;
    }

    /// <summary>_RefScrapOfPackageItem: the scrap item goes to its package item (RefPackageItem::AddScrapItem 0x4952c0).</summary>
    private bool LoadScrapOfPackageItem(DBRecord record)
    {
        RefScrapOfPackageItem scrap = new();
        RefRowReader row = new(record);
        uint dwKey = ReadScrapOfPackageItem(scrap, ref row);
        if (dwKey == 0)
            return true;
        if (FindPackageItem(dwKey) is not { } item || scrap.RefObjItem == null)
        {
            // The original goes on with the null package item and crashes; the row is dropped.
            ServerCommonDiagnostics.AssertFail("scrap of an unknown package item " + dwKey);
            return true;
        }
        item.ScrapItemList.Add(scrap);
        bool bFirstSpecialty = IsSpecialtyType(item.ScrapItemList[0].RefObjItem!.TypeID);
        if (bFirstSpecialty != IsSpecialtyType(scrap.RefObjItem.TypeID))
        {
            ServerCommonDiagnostics.MessageBox($"({item.CodeName128}) Specialty don't discord with Normal Type Item");
            AssertAt(ReferenceDataCpp, 3157, "m_vecAssignedScrapOfPackageItems[0]->m_InstanceInfoOfItem.m_pRefObjItem->GetTID().IsSpecialty() == pScrapItem->m_InstanceInfoOfItem.m_pRefObjItem->GetTID().IsSpecialty()");
        }
        item.IsSpecialty = bFirstSpecialty;
        return true;
    }

    /// <summary>
    /// RefScrapOfPackageItem::Read (0x494a10): the package item ID. An unknown package item shows a
    /// message and drops the row; an unknown item ends the process; a durability / stack, opt
    /// level or magic option the item does not allow shows a message and drops the row.
    /// </summary>
    private uint ReadScrapOfPackageItem(RefScrapOfPackageItem scrap, ref RefRowReader row)
    {
        scrap.Service = row.ReadByte();
        if (scrap.Service == 0)
            return 0;
        scrap.Country = row.ReadUInt32();
        string packageName = row.ReadString();
        string itemName = row.ReadString();
        scrap.OptLevel = row.ReadByte();
        scrap.Variance = row.ReadInt64();
        scrap.Data = row.ReadUInt32();
        scrap.MagParamNum = row.ReadByte();
        RefPackageItem? package = FindPackageItem(packageName, unchecked((int)scrap.Country));
        if (package == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {packageName} from _RefPackageItem. check _RefScrapOfPackageItem");
            return 0;
        }
        scrap.RefPackageItemID = package.ID;
        RefObjCommon? obj = FindRefObjByCodeName(itemName);
        if (obj == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find assoc Item with this Package [PackageID: {packageName}, ItemCode: {itemName}]");
            ExitProcess();
            return 0;
        }
        scrap.RefItemID = unchecked((uint)obj.ID);
        ulong[] magParams = scrap.MagParamArray;
        for (int i = 0; i < magParams.Length; ++i)
            magParams[i] = unchecked((ulong)row.ReadInt64());
        scrap.Params.Read(ref row);
        RefObjCommon? item = FindRefObj(obj.ID);
        scrap.RefObjItem = item;
        if (item is not RefObjItem objItem || !objItem.IsValidDurabilityOrStack(scrap.Data))
        {
            ServerCommonDiagnostics.MessageBox($"error data that is a durability or maxstack of a item. [PackageID: {packageName}, ItemCode: {itemName}]");
            AssertAt(ReferenceDataCpp, 2989, "FALSE");
            return 0;
        }
        if (!item.IsValidSlotForItem(scrap.OptLevel))
        {
            ServerCommonDiagnostics.MessageBox($"error data that is a magicoption level. [PackageID: {packageName}, ItemCode: {itemName}]");
            AssertAt(ReferenceDataCpp, 3006, "FALSE");
            return 0;
        }
        int nParamCount = scrap.MagParamNum;
        if (nParamCount >= RefScrapOfPackageItem.MaxMagParams)
        {
            AssertAt(ReferenceDataCpp, 3011, "m_InstanceInfoOfItem.m_btMagParamNum < MAX_MAGPARAM_PER_ITEM");
            nParamCount = RefScrapOfPackageItem.MaxMagParams;   // the original reads past the array
        }
        for (int nParam = 0; nParam < nParamCount; ++nParam)
        {
            ushort wMagicOptID = unchecked((ushort)magParams[nParam]);
            uint dwValue = (uint)(magParams[nParam] >> 32);
            if (!MagicOpt.IsMagicOptEntryAllowed(item, wMagicOptID))
            {
                ServerCommonDiagnostics.MessageBox($"error data that is a magicoption value. [PackageID: {packageName}, ItemCode: {itemName}]");
                AssertAt(ReferenceDataCpp, 3034, "FALSE");
                return 0;
            }
            RefMagicOptLevel? level = MagicOpt.FindMagicOptLevelEntry(wMagicOptID);
            if (level == null)
            {
                ServerCommonDiagnostics.MessageBox($"({packageName}) can't find {wMagicOptID} from MagOptEachLevel. check _RefScrapOfPackageItem");
                return 0;
            }
            if (level.Group == null || !level.Group.IsValueInRange(dwValue, level.MLevel))
            {
                ServerCommonDiagnostics.MessageBox($"({packageName}) error data out of range to MagicoptionValue");
                AssertAt(ReferenceDataCpp, 3069, "FALSE");
                return 0;
            }
        }
        row.Skip();
        return scrap.RefPackageItemID;
    }

    /// <summary>
    /// _RefPricePolicyOfItem (RefPricePolicyOfItem::Read 0x494810): Service, Country, the package
    /// item, PaymentDevice, one column skipped, Cost, the params; then RefPackageItem::ValidateCost
    /// (0x495650). The row is not kept.
    /// </summary>
    private bool LoadPricePolicyOfItem(DBRecord record)
    {
        RefPricePolicyOfItem policy = new();
        RefRowReader row = new(record);
        policy.Service = row.ReadByte();
        if (policy.Service == 0)
            return true;
        policy.Country = row.ReadUInt32();
        string packageName = row.ReadString();
        policy.PaymentDevice = row.ReadUInt32();
        row.Skip();
        policy.Cost = row.ReadUInt32();
        RefPackageItem? item = FindPackageItem(packageName, unchecked((int)policy.Country));
        if (item == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {packageName} from _RefPackageItem. check _RefPricePolicyOfItem");
            return true;
        }
        policy.RefPackageItemID = item.ID;
        policy.Params.Read(ref row);
        ValidateCost(item, policy);
        return true;
    }

    /// <summary>
    /// RefPackageItem::ValidateCost (0x495650): the lowest currency of the row gets the cost; a row
    /// without a currency shows a message and ends the process.
    /// </summary>
    /// <remarks>
    /// Not in the original (fix of the C++ OpenVSRO): the silk price check works, on the prices that
    /// cost something (PACKAGE_ITEM_COS_C_OSTRICH_SCROLL has a gold price of 0 beside its silk
    /// price). It logs once per package; the original's message box and exit(0) would stop servers
    /// that run with such data today.
    /// </remarks>
    private static void ValidateCost(RefPackageItem item, RefPricePolicyOfItem policy)
    {
        for (int nCurrency = 0; nCurrency < RefPrice.CurrencyCount; ++nCurrency)
        {
            if ((policy.PaymentDevice & 1u << nCurrency) != 0)
            {
                bool bWasAllowed = RefPrice.HasOnlyAllowedCurrencies(item.Price.GetChargedMask());
                item.Price.SetCost(nCurrency, policy.Cost);
                if (bWasAllowed && !RefPrice.HasOnlyAllowedCurrencies(item.Price.GetChargedMask()))
                    ServerCommonDiagnostics.LogPrintf(LogFlags.FatalToFile, $"Remove all price of ({item.CodeName128}) except silkprice suit.");
                return;
            }
        }
        ServerCommonDiagnostics.MessageBox($"insert cost to {item.CodeName128}");
        AssertAt(ReferenceDataCpp, 3319, "FALSE");
        ExitProcess();
    }

    /// <summary>
    /// RefPackageItem::ValidatePrice (0x4954d0): a single item needs a silk price (cash item) or a
    /// gold price (a message otherwise); an expendable item of a package without a stock count
    /// shows a message and ends the process.
    /// </summary>
    private static void ValidatePrice(RefPackageItem item)
    {
        if (item.ScrapItemList.Count == 1)
        {
            uint dwMask = item.Price.Mask;
            if ((item.ScrapItemList[0].RefObjItem!.TypeID & 1) != 0)
            {
                if ((dwMask & 2) == 0)
                    ServerCommonDiagnostics.MessageBox($"({item.CodeName128}) register silk price.");
            }
            else if ((dwMask & 1) == 0)
            {
                ServerCommonDiagnostics.MessageBox($"({item.CodeName128}) register gold price.");
            }
            return;
        }
        foreach (RefScrapOfPackageItem scrap in item.ScrapItemList)
        {
            ushort wTID = scrap.RefObjItem!.TypeID;
            if ((wTID & 2) == 0 && (wTID & 0x1C) == 0xC && (wTID & 0x60) == 0x60 && scrap.Data == 0)
            {
                ServerCommonDiagnostics.MessageBox($"({item.CodeName128}) Expandable Items must be set StockCount > 0");
                AssertAt(ReferenceDataCpp, 3265, "pRefScrap->m_InstanceInfoOfItem.m_dwData");
                ExitProcess();
                return;
            }
        }
    }

    /// <summary>
    /// _RefRewardPolicyToSellPackageItem (0x494320) / _RefConditionToSellPackageItem (0x494570):
    /// appended to the rules of their package item.
    /// </summary>
    private bool LoadPackageItemRule(DBRecord record, bool isReward)
    {
        RefShopLinkedRule rule = new();
        RefRowReader row = new(record);
        string table = isReward ? "_RefRewardPolicyToSellPackageItem" : "_RefConditionToSellPackageItem";
        if (!ReadLink(ref row, rule, isShop: false, $"check {table}"))
            return true;
        rule.ReadCondition(ref row);
        if (rule.LinkID == 0)
            return true;
        if (FindPackageItem(rule.LinkID) is not { } item)
        {
            ServerCommonDiagnostics.AssertFail("package item rule " + rule.LinkID);
            return true;
        }
        (isReward ? item.RewardPolicyToSellList : item.ConditionToSellList).Add(rule);
        return true;
    }

    // CRefRow::ReadLink: Service, Country and the code name of the shop / package item the row
    // belongs to; false out of service or for an unknown one (a message). "xxx" links to ID 0.
    private bool ReadLink(ref RefRowReader row, RefShopLinkedRule rule, bool isShop, string check)
    {
        rule.Service = row.ReadByte();
        if (rule.Service == 0)
            return false;
        rule.Country = row.ReadUInt32();
        rule.LinkID = ReadLinkID(ref row, rule.Country, isShop, check, out bool bFound);
        return bFound;
    }

    private uint ReadLinkID(ref RefRowReader row, uint dwCountry, bool isShop, string check, out bool bFound)
    {
        string codeName = row.ReadString();
        bFound = true;
        if (codeName == RefText.Unused)
            return 0;
        uint? dwID = isShop
            ? FindShop(codeName, unchecked((int)dwCountry))?.ID
            : FindPackageItem(codeName, unchecked((int)dwCountry))?.ID;
        if (dwID == null)
        {
            ServerCommonDiagnostics.MessageBox(isShop
                ? $"can't find {codeName} from RefShop. {check}"
                : $"can't find {codeName} from _RefPackageItem. {check}");
            bFound = false;
            return 0;
        }
        return dwID.Value;
    }

    // ---------------------------------------------------------------------------------------------
    // Tab groups, tabs and goods

    /// <summary>_RefShopTabGroup (LoadShopObject 0x4a3fd0, reader 0x494770): Service, Country, ID, CodeName128, StrID128_Group.</summary>
    private bool LoadShopTabGroup(DBRecord record)
    {
        RefShopTabGroup group = new();
        RefRowReader row = new(record);
        group.Service = row.ReadByte();
        if (group.Service == 0)
            return true;
        group.Country = row.ReadUInt32();
        group.ID = row.ReadUInt32();
        group.CodeName128 = row.ReadString();
        group.StrID128_Group = row.ReadString();
        return AddIndexedRow(_shopTabGroups, _shopTabGroupsByCodeName, group, group.ID, group.Country, group.CodeName128);
    }

    /// <summary>
    /// _RefShopTab (LoadShopTabAndGoods 0x4a3940 case 0, reader 0x495a10): Service, Country, ID,
    /// CodeName128, the tab group (one column skipped; unknown: a message and the row is
    /// dropped); the tab is appended to its tab group (RefShopTabGroup::AddShopTab 0x5165b0).
    /// </summary>
    private bool LoadShopTab(DBRecord record)
    {
        RefShopTab tab = new();
        RefRowReader row = new(record);
        uint dwKey = 0;
        tab.Service = row.ReadByte();
        if (tab.Service != 0)
        {
            tab.Country = row.ReadUInt32();
            tab.ID = row.ReadUInt32();
            tab.CodeName128 = row.ReadString();
            tab.RefTabGroupCodeName = row.ReadString();
            row.Skip();
            RefShopTabGroup? group = FindShopTabGroup(tab.RefTabGroupCodeName, unchecked((int)tab.Country));
            if (group == null)
            {
                ServerCommonDiagnostics.MessageBox($"can't find {tab.RefTabGroupCodeName} from _RefShopTabGroup. check _RefShopTab");
            }
            else
            {
                tab.RefTabGroupID = group.ID;
                dwKey = tab.ID;
            }
        }
        if (!AddIndexedRow(_shopTabs, _shopTabsByCodeName, tab, dwKey, tab.Country, tab.CodeName128))
            return false;
        if (dwKey == 0)
            return true;
        RefShopTabGroup tabGroup = FindShopTabGroup(tab.RefTabGroupCodeName, unchecked((int)tab.Country))!;
        if (tabGroup.TabList.Contains(tab))
            AssertAt(ReferenceDataH, 1574, "m_vecRefShopTabs.end() == std::find(m_vecRefShopTabs.begin(), m_vecRefShopTabs.end(), pRefShopTab)");
        tabGroup.TabList.Add(tab);
        return true;
    }

    /// <summary>
    /// _RefShopGoods (case 1, reader 0x495740): Service, Country, the tab, the package item, the
    /// slot, the params (an unknown tab or package item: a message, the row is dropped). Every
    /// item of the package must be sellable; cash items only go into MALL_ tabs; trade goods are
    /// collected. The goods go into their slot (RefShopTab::AssignGoods 0x5163d0).
    /// </summary>
    private bool LoadShopGoods(DBRecord record)
    {
        RefShopGoods goods = new();
        RefRowReader row = new(record);
        goods.Service = row.ReadByte();
        if (goods.Service == 0)
            return true;
        goods.Country = row.ReadUInt32();
        goods.RefTabCodeName = row.ReadString();
        goods.RefPackageItemCodeName = row.ReadString();
        goods.SlotIndex = row.ReadByte();
        RefShopTab? tab = FindShopTab(goods.RefTabCodeName, unchecked((int)goods.Country));
        if (tab == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {goods.RefTabCodeName} from _RefShopTab. check _RefShopGoods");
            return true;
        }
        RefPackageItem? package = FindPackageItem(goods.RefPackageItemCodeName, unchecked((int)goods.Country));
        if (package == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {goods.RefPackageItemCodeName} from _RefPackageItem. check _RefShopGoods");
            return true;
        }
        goods.Params.Read(ref row);
        goods.PackageItem = package;
        foreach (RefScrapOfPackageItem scrap in package.ScrapItemList)
        {
            RefObjCommon? item = scrap.RefObjItem;
            if (item == null || (item.Flags & RefObjFlags.CanSell) == 0)
                AssertAt(ReferenceDataCpp, 3400, "pRefItem != NULL && (pRefItem->m_dwAvailableOPs & OBJ_INTERACT_FLAG_CAN_SELL)");
            if (item == null)
                continue;
            ushort wTID = item.TypeID;
            if ((wTID & 2) == 0 && (wTID & 0x1C) == 0xC && (wTID & 1) != 0 &&
                !tab.CodeName128.Contains("MALL_", StringComparison.Ordinal))
            {
                ServerCommonDiagnostics.AssertFail("cash item outside a MALL_ tab " + item.CodeName128);
            }
            if (IsSpecialtyType(wTID))
                _specialtyItemIDs.Add(item.ID);
        }

        // RefShopTab::AssignGoods.
        if (goods.SlotIndex >= RefShopTab.MaxItems)
        {
            AssertAt(ReferenceDataH, 1809, "0 <= pGoods->m_btSlotIndex && pGoods->m_btSlotIndex < MAX_ITEM_PER_SHOP_TAB");
            return true;   // the original's at() throws
        }
        if (package.ScrapItemList.Count == 0)
            AssertAt(ReferenceDataH, 1820, "pGoods->m_pRefPackageItem->m_vecAssignedScrapOfPackageItems.size()");
        if (tab.GoodsSlots[goods.SlotIndex] != null)
            AssertAt(ReferenceDataH, 1822, "!m_AssignedGoods[pGoods->m_btSlotIndex]");
        tab.GoodsSlots[goods.SlotIndex] = goods;
        return true;
    }

    // ---------------------------------------------------------------------------------------------
    // Shops and shop groups (LoadShopTables 0x4a3580, LoadShopGroupTables 0x4a3d10)

    /// <summary>_RefShop (reader 0x495b10): Service, Country, ID, CodeName128, the params.</summary>
    private bool LoadShop(DBRecord record)
    {
        RefShop shop = new();
        RefRowReader row = new(record);
        shop.Service = row.ReadByte();
        if (shop.Service == 0)
            return true;
        shop.Country = row.ReadUInt32();
        shop.ID = row.ReadUInt32();
        shop.CodeName128 = row.ReadString();
        shop.Params.Read(ref row);
        return AddIndexedRow(_shops, _shopsByCodeName, shop, shop.ID, shop.Country, shop.CodeName128);
    }

    /// <summary>
    /// _RefShopGroup (reader 0x495c40): Service, Country, ID, CodeName128, the NPC ("xxx": none;
    /// unknown: a message, an assert and the row is dropped), the params.
    /// </summary>
    private bool LoadShopGroup(DBRecord record)
    {
        RefShopGroup group = new();
        RefRowReader row = new(record);
        group.Service = row.ReadByte();
        if (group.Service == 0)
            return true;
        group.Country = row.ReadUInt32();
        group.ID = row.ReadUInt16();
        group.CodeName128 = row.ReadString();
        string npcName = row.ReadString();
        if (npcName != RefText.Unused)
        {
            RefObjCommon? npc = FindRefObjByCodeName(npcName);
            if (npc == null)
            {
                ServerCommonDiagnostics.MessageBox($"can't find assoc NPC with this shop [shopGroup: {group.CodeName128}, NPC: {npcName}]");
                AssertAt(ReferenceDataCpp, 3539, "FALSE");
                return true;
            }
            group.RefNPCID = unchecked((uint)npc.ID);
        }
        group.Params.Read(ref row);
        return AddIndexedRow(_shopGroups, _shopGroupsByCodeName, group, group.ID, group.Country, group.CodeName128);
    }

    /// <summary>
    /// _RefMappingShopGroup (reader 0x495e80): Service, Country, the shop group and the shop (an
    /// unknown one: a message, the row is dropped); the shop is appended to the group.
    /// </summary>
    private bool LoadMappingShopGroup(DBRecord record)
    {
        RefRowReader row = new(record);
        if (row.ReadByte() == 0)
            return true;
        int nCountry = row.ReadInt32();
        string groupName = row.ReadString();
        string shopName = row.ReadString();
        RefShopGroup? group = FindShopGroup(groupName, nCountry);
        if (group == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {groupName} from _RefShopGroup. check _RefMappingShopGroup");
            return true;
        }
        RefShop? shop = FindShop(shopName, nCountry);
        if (shop == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {shopName} from _RefShop. check _RefMappingShopGroup");
            return true;
        }
        if (group.ID == 0)
            return true;   // the key of the mapping is the group ID
        group.ShopList.Add(shop);
        return true;
    }

    /// <summary>
    /// _RefMappingShopWithTab (reader 0x495f90): Service, Country, the shop and the tab group (an
    /// unknown one: a message, the row is dropped); the tabs of the group are appended to the
    /// shop (RefShop::AddTabGroups 0x495be0).
    /// </summary>
    private bool LoadMappingShopWithTab(DBRecord record)
    {
        RefRowReader row = new(record);
        if (row.ReadByte() == 0)
            return true;
        int nCountry = row.ReadInt32();
        string shopName = row.ReadString();
        string tabGroupName = row.ReadString();
        RefShop? shop = FindShop(shopName, nCountry);
        if (shop == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {shopName} from _RefShop. check RefMappingShopWithTab");
            return true;
        }
        RefShopTabGroup? group = FindShopTabGroup(tabGroupName, nCountry);
        if (group == null)
        {
            ServerCommonDiagnostics.MessageBox($"can't find {tabGroupName} from _RefShopTabGroup. check _RefMappingShopWithTab");
            return true;
        }
        if (shop.ID == 0)
            return true;
        shop.TabList.AddRange(group.TabList);
        return true;
    }

    /// <summary>_RefAccessPermissionOfShop (reader 0x494160): appended to the rules of its shop.</summary>
    private bool LoadAccessPermissionOfShop(DBRecord record)
    {
        RefShopLinkedRule rule = new();
        RefRowReader row = new(record);
        if (!ReadLink(ref row, rule, isShop: true, "check _RefAccessPermissionOfShop"))
            return true;
        rule.ReadCondition(ref row);
        if (rule.LinkID == 0)
            return true;
        if (_shops.GetValueOrDefault(rule.LinkID) is not { } shop)
        {
            ServerCommonDiagnostics.AssertFail("access permission shop " + rule.LinkID);
            return true;
        }
        shop.AccessPermissionList.Add(rule);
        return true;
    }

    /// <summary>
    /// _RefTreatItemOfShop (RefTreatItemOfShop::Read 0x493f90): Service, Country, the shop, the
    /// item kind and the condition columns; by its TypeID bits in its shop (RefShop::AddTreatItem 0x516cb0).
    /// </summary>
    private bool LoadTreatItemOfShop(DBRecord record)
    {
        RefTreatItemOfShop treat = new();
        RefRowReader row = new(record);
        treat.Service = row.ReadByte();
        if (treat.Service == 0)
            return true;
        treat.Country = row.ReadUInt32();
        treat.RefShopID = ReadLinkID(ref row, treat.Country, isShop: true, "check _RefTreatItemOfShop", out bool bFound);
        if (!bFound)
            return true;
        ReadItemTID(ref row, treat.Item);
        treat.ReadCondition(ref row);
        if (treat.RefShopID == 0)
            return true;
        if (_shops.GetValueOrDefault(treat.RefShopID) is not { } shop)
        {
            ServerCommonDiagnostics.AssertFail("treat item shop " + treat.RefShopID);
            return true;
        }
        shop.TreatItemMap.Add(treat.Item.TypeID, treat);
        return true;
    }

    /// <summary>
    /// LoadConditionToBuyScrapItem (0x4a4680) and the three loaders like it: the rows in service
    /// (RefScrapItemPolicy::Read 0x4944e0: Service, Country, the item kind, the condition columns)
    /// by their key; a key of 0 drops the row.
    /// </summary>
    private bool LoadScrapItemRule(DBRecord record, RefMultiMap<ulong, RefScrapItemRule> map)
    {
        RefScrapItemRule rule = new();
        RefRowReader row = new(record);
        rule.Service = row.ReadByte();
        if (rule.Service == 0)
            return true;
        rule.Country = row.ReadUInt32();
        ReadItemTID(ref row, rule.Item);
        rule.ReadCondition(ref row);
        if (rule.Key != 0)
            map.Add(rule.Key, rule);
        return true;
    }

    /// <summary>
    /// RefShopData_ReadItemTID (0x493d20): Cash, TID1..TID4 (each out of range asserts) and the
    /// item code name ("xxx": none; unknown: a message, ID 0).
    /// </summary>
    private void ReadItemTID(ref RefRowReader row, RefShopItemTID tid)
    {
        byte btCash = row.ReadByte();
        byte btType1 = row.ReadByte();
        byte btType2 = row.ReadByte();
        byte btType3 = row.ReadByte();
        byte btType4 = row.ReadByte();
        tid.ItemCodeName = row.ReadString();
        if (btCash >= 2)
            AssertAt(ReferenceDataCpp, 2466, "btCash < MAX_CASHITEM_TID_COUNT");
        if (btType1 >= 8)
            AssertAt(ReferenceDataCpp, 2467, "btType1 < MAX_TID1_COUNT");
        if (btType2 >= 4)
            AssertAt(ReferenceDataCpp, 2468, "btType2 < MAX_TID2_COUNT");
        if (btType3 >= 16)
            AssertAt(ReferenceDataCpp, 2469, "btType3 < MAX_TID3_COUNT");
        if (btType4 >= 32)
            AssertAt(ReferenceDataCpp, 2470, "btType4 < MAX_TID4_COUNT");
        tid.TypeID = unchecked((ushort)((btCash & 1) | 4 * ((btType1 & 7) | (btType4 << 9)) |
                                        ((32 * ((btType2 & 3) | 4 * (btType3 & 0xF))) & 0x7FF)));
        if (tid.ItemCodeName != RefText.Unused)
        {
            RefObjCommon? obj = FindRefObjByCodeName(tid.ItemCodeName);
            if (obj != null)
                tid.RefItemID = unchecked((uint)obj.ID);
            else
                ServerCommonDiagnostics.MessageBox($"can't find {tid.ItemCodeName} from _RefObjCommon. check _RefObjCommon");
        }
        else
        {
            tid.RefItemID = 0;
        }
    }
}

/// <summary>
/// The shop lookups by country and code name (std::map&lt;int, std::map&lt;std::string, T*&gt;*&gt;):
/// a code name that is there asserts and the first row keeps it.
/// </summary>
internal sealed class CountryCodeIndex<T> where T : class
{
    private readonly Dictionary<int, Dictionary<string, T>> _byCountry = [];

    public T? Find(string codeName, int nCountry) =>
        _byCountry.TryGetValue(nCountry, out Dictionary<string, T>? byCodeName) ? byCodeName.GetValueOrDefault(codeName) : null;

    public void Add(int nCountry, string codeName, T row)
    {
        if (!_byCountry.TryGetValue(nCountry, out Dictionary<string, T>? byCodeName))
        {
            byCodeName = new Dictionary<string, T>(StringComparer.Ordinal);
            _byCountry.Add(nCountry, byCodeName);
        }
        if (!byCodeName.TryAdd(codeName, row))
            ServerCommonDiagnostics.AssertFail("shop code name duplicate " + codeName);
    }
}
