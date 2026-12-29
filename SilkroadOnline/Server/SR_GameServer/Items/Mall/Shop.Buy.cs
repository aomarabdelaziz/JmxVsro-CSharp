using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// The purchase of a package item (CGShop::BuyItem, sub_618FE0, and its checks, GPackageItem.cpp).
/// </summary>
/// <remarks>
/// <para>What the purchase of the item mall (operation 0x18, no NPC) does not reach, and the port
/// leaves out until its system comes:</para>
/// <list type="bullet">
/// <item>the NPC of the shop (fortress tax, AddFortressTax, the special trade checks of a trade
/// good): an item mall group has none;</item>
/// <item>a trade good: it fits only a cart's inventory (CanStoreThisItem, 0x180B), which the
/// operation 0x13 of an NPC shop fills.</item>
/// </list>
/// <para>The trade good parts reach the game through the player's map
/// (<see cref="GameOf"/>): the cart value limit, the special trade quest, the trader state and the
/// special trade timed job.</para>
/// </remarks>
public sealed partial class Shop
{
    /// <summary>MSG_SHARD_SILKMALL_STOCK: the sale of a stock item, to the shard manager.</summary>
    public const ushort MsgStockSold = 0x3167;

    private const string GachaCardCodeName = "ITEM_MALL_GACHA_CARD";

    /// <summary>Shop_IsIntAmount: an amount the original asserts to fit an int (0 .. 0x7FFFFFFE).</summary>
    private static bool IsIntAmount(long nAmount) => nAmount >= 0 && nAmount < 0x7FFFFFFF;

    /// <summary>CGShop::GetNPC (sub_616FE0): the NPC of the group; the item mall's groups have none.</summary>
    private Objects.Npc.NpcNpcObject? GetNPC() => Group.Npc;

    /// <summary>
    /// CGShop::CalcBuyPrice (sub_617000): the price of <paramref name="wCount"/> of the package
    /// (CShopApp::CalcPrice); with <paramref name="bWithTax"/> a gold price gets the fortress tax
    /// of the shop's NPC and is at least 1. A teenage shard's trade good needs the cart.
    /// </summary>
    /// <remarks>
    /// The item mall has no NPC, and the original reads the tax of a NULL NPC for a mall package
    /// with a gold price; the port takes a tax of 0 there (the gold price stays, at least 1).
    /// </remarks>
    public ushort CalcBuyPrice(ShopPrice price, PackageItem package, ushort wCount, PlayerCharacter player, bool bWithTax)
    {
        if (package.Ref.ScrapItems.Count == 1)
        {
            if (package.Items.Count == 0)
                return 2;
            InventoryItem item = package.Items[0];
            if (item.IsSpecialty && _context.IsTeenage())
            {
                CalcPrice(package, price, ref wCount, player);
                if (player.CosMgr.Cart is not { } cart)
                    return 2;
                long nItemPrice = item.RefPrice;
                long nValue = cart.GetInventoryValue();
                long nLimit = GameOf(player) is { } game ? player.GetCartValueLimit(game) : 0;
                if (nValue + nItemPrice > nLimit)
                    return 0x1893;
                ShopPrice full = new();
                CalcPrice(package, full, ref wCount, player);
                if ((full.Mask & 1) == 0)
                    return 2;
                if (nItemPrice != 0 && nValue + full.Costs[0] > nLimit)
                {
                    long nCount = (nLimit - nValue) / nItemPrice;
                    if (nCount < 0)
                        return 0x1893;
                    if (nCount >= 0x7FFF)
                        nCount = 0x7FFF;
                    else if (nCount == 0)
                        return 0x1893;
                    price.SetCost(0, nCount * nItemPrice);
                }
                return 1;
            }
        }
        ushort wResult = CalcPrice(package, price, ref wCount, player);
        if (wResult == 1 && bWithTax && (price.Mask & 1) != 0)
        {
            long nTax = GetNPC() is { } npc ? _context.GetFortressTax(npc, player.GuildID, price.Costs[0]) : 0;
            price.SetCost(0, nTax + price.Costs[0]);
            if (price.Costs[0] <= 0)
                price.SetCost(0, 1);
        }
        return wResult;
    }

    /// <summary>
    /// CGShop::CheckPayment (sub_617360): the price (with tax; a failure clears the mask) against
    /// the player's gold (0x180F), tokens (operation 0x2B only), honor points (0x18D4), silk
    /// (0x1880; the point silk part the update holds, at most the point silk and the price) and
    /// guild points (0x18C4 / 0x18C5).
    /// </summary>
    public ushort CheckPayment(PackageItem package, PlayerCharacter player, StorageUpdate update, ShopPrice price)
    {
        ushort wResult = CalcBuyPrice(price, package, update.Count, player, true);
        if (wResult != 1)
        {
            price.Mask = 0;
            return wResult;
        }
        uint dwMask = price.Mask;
        if ((dwMask & 1) != 0 && price.Costs[0] > player.Record.RemainGold)
            return 0x180F;
        player.ReleaseTokens();

        // The token currencies 6 .. 9: only an operation 0x2B pays with them.
        for (int nKind = 6; nKind <= 9; ++nKind)
        {
            if ((price.Mask & 1u << nKind) == 0)
                continue;
            if (update.Operation != StorageOp.BuyPackage)
            {
                Diagnostics.AssertFail("CGShop::CheckPayment: token price");
                return 2;
            }
            if (!player.GetTokenCount(nKind, out uint dwTokens) || unchecked((uint)price.Costs[nKind]) > dwTokens)
                return 0x184A;
        }
        if ((price.Mask & 0x400) != 0)
        {
            if (update.Operation != StorageOp.BuyPackage)
                return 2;
            if (!player.GetTokenCount(10, out uint dwCoins) || unchecked((uint)price.Costs[10]) > dwCoins)
                return 0x184D;
        }
        // CGObjPC::GetHonorPoint: 0 without a training camp.
        uint dwHonor = player.GetHonorPoint();
        if ((price.Mask & 0x20) != 0 && unchecked((uint)price.Costs[5]) > dwHonor)
            return 0x18D4;

        dwMask = price.Mask;
        if (((dwMask & 2) | (dwMask & 4)) != 0)
        {
            long nSilk4 = (dwMask & 0x10) != 0 ? unchecked((int)player.GetSilk(2)) : 0;
            long nSilk1 = (dwMask & 2) != 0 ? unchecked((int)player.GetSilk(0)) : 0;
            long nSilk2 = (dwMask & 4) != 0 ? unchecked((int)player.GetSilk(1)) : 0;
            long nCost = 0;
            if ((dwMask & 2) != 0)
                nCost = price.Costs[1];
            else if ((dwMask & 4) != 0)
                nCost = price.Costs[2];
            if (nSilk2 + nSilk1 + nSilk4 < nCost)
                return 0x1880;
            long nPart4 = update.Costs[4];
            if (nPart4 < 0 || nSilk4 < nPart4 || nCost < nPart4)
                return 2;
            long nRest = nCost - nPart4;
            if ((dwMask & 2) == 0 && (dwMask & 4) != 0)
            {
                if (nSilk2 < nRest)
                    return 0x1880;
            }
            else if ((dwMask & 4) == 0 && (dwMask & 2) != 0)
            {
                if (nSilk1 < nRest)
                    return 0x1880;
            }
            else
            {
                if ((dwMask & 2) == 0 || (dwMask & 4) == 0)
                {
                    Diagnostics.AssertFail("CGShop::CheckPayment: silk mask");
                    return 2;
                }
                long nPart2;
                long nPart1;
                if (nSilk2 < nRest)
                {
                    nPart2 = nSilk2;
                    nPart1 = nRest - nSilk2;
                    if (nPart1 < 0)
                        return 2;
                }
                else
                {
                    nPart2 = nRest;
                    nPart1 = 0;
                }
                if (nPart2 < 0 || nPart1 > nSilk1 || nPart2 > nSilk2)
                    return 2;
            }
        }

        // The guild points: only the guild master pays them, from the guild's gathered SP.
        if ((price.Mask & 8) != 0)
        {
            if (player.Guild is not { } guild || !guild.IsMemberMaster(player.CharID))
                return 0x18C4;
            if (price.Costs[3] > (guild.Record?.GatheredSP ?? 0))
                return 0x18C5;
        }
        if (update.Operation == StorageOp.BuyPackage && (price.Mask & (0x40 | 0x80 | 0x100 | 0x400 | 0x200)) == 0)
        {
            Diagnostics.AssertFail("CGShop::CheckPayment: package without tokens");
            return 2;
        }
        return 1;
    }

    /// <summary>
    /// CGShop::CheckPrice (sub_617950): the payment (a failure releases the tokens), then the
    /// expand term of the package: EXPAND_TERM_ONE (asserted) passes with any price,
    /// EXPAND_TERM_ALL with the whole reference price; another term asserts. 2 otherwise.
    /// </summary>
    public ushort CheckPrice(PackageItem package, PlayerCharacter player, StorageUpdate update)
    {
        ShopPrice price = new();
        ushort wResult = CheckPayment(package, player, update, price);
        if (wResult != 1)
        {
            player.ReleaseTokens();
            return wResult;
        }
        string strTerm = package.Ref.ExpandTerm;
        if (string.Equals(strTerm, "EXPAND_TERM_ONE", StringComparison.Ordinal))
        {
            Diagnostics.AssertFail("CGShop::CheckPrice: EXPAND_TERM_ONE");
            if (price.Mask != 0)
                return 1;
        }
        else if (string.Equals(strTerm, "EXPAND_TERM_ALL", StringComparison.Ordinal))
        {
            if (price.Mask == package.Ref.Price.Mask)
                return 1;
        }
        else
        {
            Diagnostics.AssertFail("CGShop::CheckPrice: expand term " + strTerm);
        }
        return 2;
    }

    /// <summary>
    /// CGShop::CheckBuy (sub_617A50): the request against the shop: the tab (0x1806), the count,
    /// the package and its items (0x1809 / 0x1815), the code name of an item mall request (0x18AB),
    /// the stack of a single expendable, the empty slots (0x1807), the stock (0x18CF) and its
    /// period (0x18AA), the price (CheckPrice) and the package's conditions to sell.
    /// </summary>
    public ushort CheckBuy(PlayerCharacter? player, ItemStorage? storage, int nFirst, StorageUpdate update)
    {
        if (player == null)
            return 2;
        if (update.By02 >= TabCount)
            return 0x1806;
        if (storage == null || unchecked((short)update.Count) <= 0)
            return 2;
        if (nFirst < 0)
            Diagnostics.AssertFail("CGShop::CheckBuy: first slot");
        PackageItem? package = GetPackageItem(update.By02, update.SrcSlot);
        if (package == null || !package.HasValidScraps || package.Items.Count == 0)
            return 0x1809;
        foreach (InventoryItem item in package.Items)
        {
            if (item.Record.RefObj == null)
                return 0x1815;
        }
        if (update.Operation == StorageOp.BuySilkmall && !string.Equals(update.Text, package.Ref.CodeName128, StringComparison.Ordinal))
            return 0x18AB;

        if (package.IsSingleScrap)
        {
            InventoryItem? item = package.FirstItem;
            if (item == null)
            {
                Diagnostics.AssertFail("CGShop::CheckBuy: no item");
                return 2;
            }
            if (item.IsExpendable)
            {
                if (_context.IsTeenage())
                {
                    if (!item.IsSpecialty)
                    {
                        if (item.IsJobSuitType2)
                            return 2;
                    }
                    else
                    {
                        // The cart limit of CalcBuyPrice; here the count of the update is cut.
                        if (player.CosMgr.Cart is not { } cart)
                            return 2;
                        long nItemPrice = item.RefPrice;
                        long nValue = cart.GetInventoryValue();
                        long nLimit = GameOf(player) is { } game ? player.GetCartValueLimit(game) : 0;
                        if (nValue + nItemPrice > nLimit)
                            return 0x1893;
                        ShopPrice full = new();
                        CalcPrice(package, full, ref update.Count, player);
                        if ((full.Mask & 1) == 0)
                            return 2;
                        if (nValue + full.Costs[0] > nLimit)
                        {
                            if (nItemPrice <= 0)
                                return 0x1893;
                            long nCount = (nLimit - nValue) / nItemPrice;
                            if (nCount < 0)
                                return 0x1893;
                            if (nCount >= 0x7FFF)
                                nCount = 0x7FFF;
                            else if (nCount == 0)
                                return 0x1893;
                            update.Count = unchecked((ushort)nCount);
                        }
                    }
                }
                if (item.Record.Data == 0 && item.RefItem?.IsValidDurabilityOrStack(unchecked((uint)(short)update.Count)) != true)
                    return 2;
            }
        }

        byte byCount = package.ClampBuyCount(unchecked((short)update.Count));
        if (byCount > 5)
            return 2;
        if (FindTotalEmptySlot(storage, nFirst) < byCount)
            return 0x1807;
        if (package.StockRecord is { } stock && unchecked((ushort)stock.StockQuantity) < byCount)
            return 0x18CF;
        if (package.StockPeriod != null && !IsInStockPeriod(package))
            return 0x18AA;
        ushort wResult = CheckPrice(package, player, update);
        if (wResult == 1)
            return _context.Conditions.CheckAll(package.Ref.ConditionToSell, player);
        return wResult;
    }

    /// <summary>
    /// The stock period of CheckBuy: B64 1 takes the begin and the end into the current year (the
    /// time of day kept); the purchase needs now - begin &gt;= 0 and end - now &gt; 0 (whole
    /// seconds).
    /// </summary>
    /// <remarks>
    /// A 29 February moved into a year without one is no date for DateTime; the port treats the
    /// period as closed then (the original's CDateTime result for such a date is not known).
    /// </remarks>
    private bool IsInStockPeriod(PackageItem package)
    {
        DateTime now = TruncateToSeconds(_context.LocalNow());
        DateTime begin = package.GetStockPeriodBegin();
        DateTime end = package.GetStockPeriodEnd();
        if (package.StockPeriod!.B64 == 1)
        {
            int nYear = now.Year;
            if (!TryWithYear(begin, nYear, out begin) || !TryWithYear(end, nYear, out end))
                return false;
        }
        if ((long)(now - begin).TotalSeconds < 0)
            return false;
        if ((long)(end - now).TotalSeconds <= 0)
            return false;
        return true;

        static bool TryWithYear(DateTime t, int nYear, out DateTime result)
        {
            result = t;
            if (t.Day > DateTime.DaysInMonth(nYear, t.Month))
                return false;
            result = new DateTime(nYear, t.Month, t.Day, t.Hour, t.Minute, t.Second, t.Kind);
            return true;
        }
    }

    private static DateTime TruncateToSeconds(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Kind);

    /// <summary>
    /// CGStorageOP::FindTotalEmptySlot (vf11, 0x4B9F80): the empty slots from
    /// <paramref name="nFirst"/> (an inventory asserts a start below 13); 0xFF past the size.
    /// </summary>
    private static byte FindTotalEmptySlot(ItemStorage storage, int nFirst)
    {
        if (storage.Type == StorageType.Inventory && nFirst < PlayerCharacter.FirstBagSlot)
            Diagnostics.AssertFail("CGStorageOP::FindTotalEmptySlot: equipment slot");
        if (nFirst > storage.Size)
            return 0xFF;
        byte byEmpty = 0;
        for (int i = nFirst; i < storage.Size; ++i)
        {
            if (storage[i] == null)
                ++byEmpty;
        }
        return byEmpty;
    }

    /// <summary>
    /// CGStorageOP::CountItemsHasSameRefObj (vf20, 0x4BA270): the stack counts of the items of the
    /// reference object in [nFirst, nEnd) (with <paramref name="bInDB"/> only items with an ID64);
    /// 0 for a range outside the storage.
    /// </summary>
    internal static int CountItemsHasSameRefObj(ItemStorage storage, bool bInDB, int nFirst, int nEnd, RefObjCommon? refObj)
    {
        if (refObj == null)
            return 0;
        if (nFirst < 0 || nEnd > storage.Size || nFirst > nEnd)
            return 0;
        int nTotal = 0;
        for (int i = nFirst; i < nEnd; ++i)
        {
            InventoryItem? item = storage[i];
            if (item == null)
                continue;
            if (bInDB && item.ID64 == 0)
                continue;
            if (ReferenceEquals(item.Record.RefObj, refObj))
                nTotal += item.IsExpendable ? item.Record.Data : 1;
        }
        return nTotal;
    }

    /// <summary>
    /// CGShop::CheckBuyItem (sub_6182A0): one item of the package into the storage: the storage
    /// takes it (0x180B), a teenage shard refuses job suits of type 2 and the gacha card, the item
    /// may be sold (0x183B), the most of it a player may hold (MaxContain, 0x1872), the stack
    /// (0x1815) and the reference data's conditions to sell the scrap item.
    /// </summary>
    private ushort CheckBuyItem(ItemStorage storage, InventoryItem item, PlayerCharacter player, ushort wCount)
    {
        // CGPCInventoryOP::CanStoreThisItem: no trade goods in the inventory.
        if (storage.Type == StorageType.Inventory && item.IsSpecialty)
            return 0x180B;
        if (_context.IsTeenage())
        {
            if (item.IsJobSuitType2)
                return 2;
            if (string.Equals(item.Record.RefObj?.CodeName128, GachaCardCodeName, StringComparison.OrdinalIgnoreCase))
                return 2;
        }
        if (item.IsSpecialty)
        {
            // CGObjChar::HasCartAndJobState1.
            if (!player.CosMgr.HasCart || player.JobState != 1)
                return 0x1860;
            if (player.Level < 20)
                return 0x184E;
            if (GetNPC() is { } npc && GameOf(player) is { } game)
            {
                if (!player.HasSpecialTradeQuest(game, npc))
                    return 0x18B0;
                if (item.IsSpecialtyType2)
                {
                    if (!game.Services.HasMain || game.Services.Main.ShardInfo.B05 == 0)
                        return 0x18AF;
                    if (player.TimedJobMgr.HasJobWithID(TimedJobCategory.SpecialTrade, 1))
                        return 0x18D1;
                }
            }
            if (player.IsCartTooFar())
                return 0x1865;
        }
        RefObjCommon? refObj = item.Record.RefObj;
        if (refObj == null || (refObj.Flags & RefObjFlags.CanSell) == 0)
            return 0x183B;
        int nMaxContain = refObj.MaxContain;
        if (nMaxContain != -1)
        {
            if (wCount > unchecked((uint)nMaxContain))
                return 0x1872;
            int nHave = CountItemsHasSameRefObj(player.Inventory, true, PlayerCharacter.FirstBagSlot, player.Inventory.Size, refObj);
            if (nHave < 0)
                Diagnostics.AssertFail("CGShop::CheckBuyItem: count");
            if (unchecked((uint)(nHave + wCount)) > unchecked((uint)nMaxContain))
                return 0x1872;
        }
        if (item.RefItem?.IsWithinMaxStack(wCount) != true)
            return 0x1815;
        return _context.Conditions.CheckItemConditions(player, _context.RefData.ConditionToSellScrapItem, item);
    }

    /// <summary>
    /// CGShop::PutBoughtItem (sub_618580) with CGShop::OnItemBought (sub_6185F0): an expendable
    /// gets the count, the item goes into the slot and the slot into the update's bought slots;
    /// then the reference data's reward policies to sell the scrap item.
    /// </summary>
    /// <remarks>
    /// A trade good gets the player's name as its maker, the trader state follows it (the level
    /// before, Sub5237A0, then UpdateTraderState) and a trade good of type 2 gives the player the
    /// special trade timed job (category 7, job ID 0) when it has none (asserted when it cannot be
    /// registered).
    /// </remarks>
    private ushort PutBoughtItem(InventoryItem item, ItemStorage storage, PlayerCharacter player, byte bySlot, StorageUpdate update, ushort wCount)
    {
        if (item.IsExpendable)
            item.StockCount = wCount;
        Game? game = GameOf(player);
        byte byTraderFlag = game != null ? player.GetTraderStateValue(game, item.IsSpecialty) : (byte)0;
        storage.SetItem(bySlot, item);
        update.BoughtSlots.Add(bySlot);
        // CGShop::OnItemBought.
        if (item.IsSpecialty)
            item.Record.CreaterName = player.NickName;
        if (game != null)
        {
            player.UpdateTraderState(game, item.IsSpecialty, byTraderFlag);
            if (item.IsSpecialtyType2 && !player.TimedJobMgr.HasJobWithID(TimedJobCategory.SpecialTrade, 0)
                && !player.TimedJobMgr.AddJob(game, TimedJobCategory.SpecialTrade, 0, 0, 0, 0, 0, 0, 0, 0, 0))
                Diagnostics.AssertFail("CGShop::OnItemBought: the special trade job");
        }
        return _context.Conditions.CheckItemConditions(player, _context.RefData.RewardPolicyToSellScrapItem, item);
    }

    /// <summary>The game of the player (through its map); null for a player outside a map (tests).</summary>
    private static Game? GameOf(PlayerCharacter player) => player.Map?.Worlds.Game;

    /// <summary>
    /// CGObj::CloneItem (vf216, 0x484FD0; CGItemContainer's for COS summoners and storage items
    /// clears Data): a copy of the item's record (no ID64, no dirty bits) as a new item.
    /// </summary>
    private InventoryItem? CloneItem(InventoryItem item)
    {
        InstanceItem clone = ItemRecords.CreateLike(item.Record);
        item.Record.CopyTo(clone);
        InventoryItem? copy = InventoryItem.Create(clone, _context.RefData);
        if (copy == null)
            return null;
        clone.ID64 = 0;
        clone.ClearAllDirty();
        if (copy is CosSummonerItem or StorageItem)
        {
            clone.Data = 0;
            clone.ClearAllDirty();
        }
        return copy;
    }

    /// <summary>
    /// CInstanceItem::CreateRentInfo (sub_845D00) with CInstanceRentItemInfo::SetFromRentItem
    /// (sub_85FB80): a new rent info record (InitData) from the rent row: the type (Flags) and
    /// can-delete; type bit 0 the period; type bit 1 the meter time (now + PickValue() minutes) and
    /// can-recharge; its item DBID the item's ID64. False when no record is made (asserted).
    /// </summary>
    private bool CreateRentInfo(InventoryItem item, RefRentItem rent)
    {
        InstanceRentItemInfo? info = _context.CreateRentRecord?.Invoke();
        if (info == null)
        {
            Diagnostics.AssertFail("CInstanceItem::CreateRentInfo: no record");
            return false;
        }
        info.InitData();
        RentInfo.SetFromRentItem(info, rent, _context.LocalNow());
        info.nItemDBID = item.Record.ID64;
        item.Record.RentItemInfo = info;
        return true;
    }

    /// <summary>
    /// CGShop::BuyItem (sub_618FE0): the checks (CheckBuy), then for each item of the package
    /// (copied first) and each of the clamped count: CheckBuyItem, the first empty slot (0x1807),
    /// the rent row (a period that ended or no rent table: 0x1842), a copy of the item with its
    /// rent info, PutBoughtItem; then the payment and the stock (PayAndUpdateStock). A failure
    /// takes the bought items out again and releases the tokens.
    /// </summary>
    public ushort BuyItem(PlayerCharacter player, ItemStorage storage, int nFirst, StorageUpdate update)
    {
        ushort wResult = CheckBuy(player, storage, nFirst, update);
        if (wResult != 1)
            return wResult;
        PackageItem package = GetPackageItem(update.By02, update.SrcSlot)!;
        update.PackageOrder = package;
        List<InventoryItem> items = [.. package.Items];
        byte byCount = package.ClampBuyCount(unchecked((short)update.Count));
        wResult = BuyItems();
        if (wResult == 1)
        {
            wResult = PayAndUpdateStock(update, player, package);
            if (wResult == 1)
                return wResult;
        }

        foreach (byte bySlot in update.BoughtSlots)
        {
            if (storage[bySlot] == null)
                Diagnostics.AssertFail("CGShop::BuyItem: bought slot empty");
            storage.RemoveItem(bySlot);
        }
        update.BoughtSlots.Clear();
        player.ReleaseTokens();
        return wResult;

        ushort BuyItems()
        {
            foreach (InventoryItem item in items)
            {
                ushort wItemCount;
                if (item.IsExpendable)
                {
                    uint dwData = unchecked((uint)item.Record.Data);
                    if (dwData != 0)
                    {
                        if (dwData >= 0xFFFF)
                            Diagnostics.AssertFail("CGShop::BuyItem: Data");
                        wItemCount = unchecked((ushort)item.Record.Data);
                    }
                    else
                    {
                        wItemCount = update.Count;
                    }
                }
                else
                {
                    wItemCount = 1;
                }
                for (int i = 0; i < byCount; ++i)
                {
                    ushort wCheck = CheckBuyItem(storage, item, player, wItemCount);
                    if (wCheck != 1)
                        return wCheck;
                    byte bySlot = storage.FindFirstEmptySlot(nFirst);
                    if (bySlot == 0xFF)
                    {
                        Diagnostics.AssertFail("CGShop::BuyItem: no empty slot");
                        return 0x1807;
                    }
                    if (storage[bySlot] != null)
                    {
                        Diagnostics.AssertFail("CGShop::BuyItem: slot taken");
                        return 2;
                    }
                    RefRentItem? rent = package.FindRentItem(unchecked((uint)item.Record.RefItemID));
                    if (rent != null && (rent.Flags & 1) != 0)
                    {
                        // A rent row with a period: its end must lie ahead.
                        DateTime now = TruncateToSeconds(_context.LocalNow());
                        DateTime end = new(rent.Ts1C.Year, rent.Ts1C.Month, rent.Ts1C.Day, rent.Ts1C.Hour, rent.Ts1C.Minute, rent.Ts1C.Second, DateTimeKind.Local);
                        if ((long)(now - end).TotalSeconds >= 0)
                            return 0x1842;
                    }
                    if (rent != null && _context.CreateRentRecord == null)
                        return 0x1842;
                    InventoryItem? copy = CloneItem(item);
                    if (copy == null)
                        return 2;
                    if (rent != null && !CreateRentInfo(copy, rent))
                        return 0x1842;
                    ushort wPut = PutBoughtItem(copy, storage, player, bySlot, update, wItemCount);
                    if (wPut != 1)
                        return wPut;
                }
            }
            return 1;
        }
    }

    /// <summary>
    /// CGShop::PayAndUpdateStock (sub_6186D0): the price with tax; a stock below the clamped count
    /// gives 0x18CF; an NPC shop's NPC gets the tax part (AddFortressTax); the payment (the reason
    /// 0x13 for a trade good package); Params[2] the NPC (0)
    /// and the guild ID; then a stock package loses the count, the player gets the group's stock
    /// (SendStockInfo) and the shard manager hears of the sale: 0x3167 {WORD group ID, DWORD
    /// package ID, BYTE count}.
    /// </summary>
    private ushort PayAndUpdateStock(StorageUpdate update, PlayerCharacter player, PackageItem package)
    {
        ShopPrice price = new();
        ushort wResult = CalcBuyPrice(price, package, update.Count, player, true);
        if (wResult != 1)
            return wResult;
        byte byCount = package.ClampBuyCount(unchecked((short)update.Count));
        InstanceShopItemStockQuantity? stock = package.StockRecord;
        if (stock != null && unchecked((ushort)stock.StockQuantity) < byCount)
            return 0x18CF;
        byte byReason = package.Ref.IsSpecialty ? (byte)0x13 : (byte)0;
        if (GetNPC() is { } npc)
        {
            ShopPrice priceNoTax = new();
            wResult = CalcBuyPrice(priceNoTax, package, update.Count, player, false);
            if (wResult != 1)
                return wResult;
            if ((priceNoTax.Mask & 1) != 0 && (price.Mask & 1) != 0 && price.Costs[0] > priceNoTax.Costs[0])
                _context.AddFortressTax(npc, price.Costs[0] - priceNoTax.Costs[0]);
        }
        PayPrice(price, player, update, byReason);
        update.Params[2] = 0;
        update.GuildID = player.GuildID;
        if (stock == null)
            return 1;
        package.ReduceStockQuantity(byCount);
        Group.SendStockInfo(player);
        if (GetNPC() == null)
        {
            Msg msg = new(MsgStockSold);
            msg.WriteUInt16(Group.Ref.ID);
            msg.WriteUInt32(package.Ref.ID);
            msg.WriteByte(byCount);
            _context.SendToShardManager(msg);
        }
        return 1;
    }

    /// <summary>
    /// CGShop::PayPrice (sub_618930): the gold (CGObjPC::OffsetGold), the token, guild point and
    /// honor point prices into the update's paid price, then the silk: the point silk part of the
    /// update first, the rest from the gift silk and then the silk; the player's new amounts
    /// (SetSilk, not sent) and the parts paid into the update. A failed range check asserts.
    /// </summary>
    private void PayPrice(ShopPrice price, PlayerCharacter player, StorageUpdate update, byte byReason)
    {
        if ((price.Mask & 1) != 0)
        {
            if (price.Costs[0] >= 0x7FFFFFFF)
                Diagnostics.AssertFail("CGShop::PayPrice: gold");
            player.OffsetGold(_context.Log, -price.Costs[0], byReason, 1, 0);
        }
        for (int nKind = 6; nKind <= 10; ++nKind)
        {
            if ((price.Mask & 1u << nKind) != 0)
            {
                ShopPrice.SetUpdateCost(update, nKind, price.Costs[nKind]);
                player.PayWithTokens(update, nKind);
            }
        }
        if ((price.Mask & 8) != 0)
        {
            if (price.Costs[3] >= 0x7FFFFFFF)
                Diagnostics.AssertFail("CGShop::PayPrice: guild points");
            ShopPrice.SetUpdateCost(update, 3, price.Costs[3]);
        }
        if ((price.Mask & 0x20) != 0)
        {
            if (price.Costs[5] >= 0x7FFFFFFF)
                Diagnostics.AssertFail("CGShop::PayPrice: honor points");
            ShopPrice.SetUpdateCost(update, 5, price.Costs[5]);
        }
        uint dwMask = price.Mask;
        if ((dwMask & 4) == 0 && (dwMask & 2) == 0 && (dwMask & 0x10) == 0)
            return;

        long nSilk4 = unchecked((int)player.GetSilk(2));
        long nSilk1 = unchecked((int)player.GetSilk(0));
        long nSilk2 = unchecked((int)player.GetSilk(1));
        long nCost = 0;
        if ((dwMask & 2) != 0)
            nCost = price.Costs[1];
        else if ((dwMask & 4) != 0)
            nCost = price.Costs[2];
        long nPart2 = 0;
        long nPart1 = 0;
        long nPart4 = 0;
        if ((dwMask & 0x10) != 0)
            nPart4 = update.Costs[4];
        nCost -= nPart4;
        bool bValid;
        if ((dwMask & 2) == 0 && (dwMask & 4) != 0)
        {
            nPart2 = nCost;
            bValid = IsIntAmount(nPart2) && IsIntAmount(nPart1) && IsIntAmount(nPart4);
        }
        else if ((dwMask & 4) == 0 && (dwMask & 2) != 0)
        {
            nPart1 = nCost;
            bValid = IsIntAmount(nPart1) && IsIntAmount(nPart4);
        }
        else if ((dwMask & 2) != 0 && (dwMask & 4) != 0)
        {
            if (nSilk2 >= nCost)
            {
                nPart2 = nCost;
                nPart1 = 0;
            }
            else
            {
                nPart2 = nSilk2;
                nPart1 = nCost - nSilk2;
            }
            bValid = IsIntAmount(nPart2) && IsIntAmount(nPart1) && IsIntAmount(nPart4);
        }
        else
        {
            Diagnostics.AssertFail("CGShop::PayPrice: silk mask");
            bValid = IsIntAmount(nPart4);
        }
        if (!bValid)
            Diagnostics.AssertFail("CGShop::PayPrice: silk amounts");
        long nNew1 = nSilk1 - nPart1;
        long nNew2 = nSilk2 - nPart2;
        long nNew4 = nSilk4 - nPart4;
        if (unchecked((ulong)nNew1) > 0x7FFFFFFE || unchecked((ulong)nNew2) > 0x7FFFFFFE || !IsIntAmount(nNew4))
            Diagnostics.AssertFail("CGShop::PayPrice: new silk");
        player.SetSilk(unchecked((int)nNew1), unchecked((int)nNew2), unchecked((int)nNew4), 0);
        if ((dwMask & 2) != 0)
            ShopPrice.SetUpdateCost(update, 1, unchecked((int)nPart1));
        else if (nPart1 != 0)
            Diagnostics.AssertFail("CGShop::PayPrice: silk part");
        if ((dwMask & 4) != 0)
            ShopPrice.SetUpdateCost(update, 2, unchecked((int)nPart2));
        else if (nPart2 != 0)
            Diagnostics.AssertFail("CGShop::PayPrice: gift silk part");
    }
}
