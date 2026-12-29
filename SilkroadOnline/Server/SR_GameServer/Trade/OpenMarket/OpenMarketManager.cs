using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Trade.OpenMarket;

/// <summary>
/// The open market, the consignment trade (COpenMarketMgr, OpenMarketMgr.cpp; the static object
/// 0xCCEE0C): the requests of the players in the open market mode, the search results per player,
/// the fees, and the answers of the <see cref="OpenMarketJob"/>s.
/// </summary>
/// <remarks>
/// A request that fails is answered by <see cref="OnRequestFailed"/> with the opcode of its answer;
/// a posted job answers later (<see cref="OnQueryDone"/>).
/// </remarks>
public sealed partial class OpenMarketManager(Game game)
{
    private readonly Dictionary<uint, OpenMarketContext> _contexts = [];

    /// <summary>+10 the set fee (deposit) in percent of the price per tier.</summary>
    public int[] SetFeeRates { get; } = [0, 1, 1, 1];
    /// <summary>+20 the sell fee in percent of the price per tier.</summary>
    public int[] SellFeeRates { get; } = [0, 3, 3, 3];

    /// <summary>The search results by CharID (m_mapContext).</summary>
    public IReadOnlyDictionary<uint, OpenMarketContext> Contexts => _contexts;

    // The mode check of the requests: true in interaction mode 9, otherwise the access is logged
    // ("access of a session whose interaction mode has changed").
    private static bool IsInMode(PlayerCharacter pc, string func, int nLine)
    {
        if (pc.StallState == OpenMarketOpcodes.StateSearch)
            return true;
        Diagnostics.Log(LogFlags.Warning,
            $"## {func} {nLine} ## 인터액션 모드가 변질된 세션의 접근 : CharName[{pc.Name}], CharID[{pc.CharID}]");
        return false;
    }

    /// <summary>
    /// COpenMarketMgr::OnPutonGoodsReq (sub_478FC0; 0x7508 {count, {slot, SellCnt, RefItemID,
    /// TidGroupID, Price}}): the goods of the request go on sale (job operation 0). The items must
    /// be sellable, a goods slot free and the set fee payable; the items leave the inventory, the
    /// fee is paid (reason 0x2B) and the insert job posted.
    /// </summary>
    public void OnPutonGoodsRequest(uint dwObjectID, Msg msg)
    {
        ushort wResult = OpenMarketError.Internal;
        List<OpenMarketGoods> list = [];
        OpenMarketAgent? registeredIn = null;
        PlayerCharacter? pc = game.FindPlayerByGameID(dwObjectID);
        if (pc != null)
        {
            if (!IsInMode(pc, "COpenMarketMgr::OnPutonGoodsReq", 837))
            {
                wResult = OpenMarketError.NotInMode;
            }
            else
            {
                byte byCount = msg.ReadByte();
                if (byCount != 0)
                {
                    for (int n = byCount; n != 0; --n)
                    {
                        OpenMarketGoods goods = new();
                        goods.ReadPutonRequest(msg);
                        list.Add(goods);
                    }
                    wResult = CheckPutonItemList(list, pc);
                    if (wResult == 1)
                    {
                        OpenMarketAgent agent = pc.OpenMarket;
                        if (agent.CalcFreeSlots(pc) == 0)
                        {
                            wResult = OpenMarketError.NoFreeSlot;
                        }
                        else
                        {
                            long nFee = 0;
                            wResult = CheckSetFeePayable(list, pc, ref nFee);
                            if (wResult == 1)
                            {
                                game.Services.Saver?.Backup(pc, 0xC0);
                                pc.StopActions(game.SkillEngine);
                                registeredIn = agent;
                                if (!agent.PutonGoods(list, pc, this, game.Services.RefData, game.LocalNow()))
                                {
                                    Diagnostics.Log(LogFlags.FatalToFile,
                                        $"##COpenMarketMgr::OnPutonGoodsReq 916##Pop item from inventory is failed. Requester will be logout! [CharDBID : {pc.CharID}");
                                    wResult = OpenMarketError.Internal;
                                }
                                else
                                {
                                    pc.OffsetGold(game.Services.Log, -nFee, 0x2B, 1, 0);
                                    pc.Record.ClearDirty(3);
                                    wResult = PostAsyncQuery(pc, list, OpenMarketOperation.Insert, 0);
                                    if (wResult == 1)
                                        return;
                                }
                            }
                        }
                    }
                }
            }
        }
        // Goods PutonGoods registered in the agent leave its list before they are released.
        if (registeredIn != null)
        {
            foreach (OpenMarketGoods goods in list)
                registeredIn.Goods.Remove(goods);
        }
        OnRequestFailed(msg, list, wResult, OpenMarketOpcodes.PutonAck, pc);
    }

    /// <summary>
    /// COpenMarketMgr::OnPutoutGoodsReq (sub_479280; 0x7509 {mode, [PersnalID]}): mode 1 takes one
    /// goods back (operation 3), any other mode every expired goods (operation 2; 0x701F without
    /// one).
    /// </summary>
    public void OnPutoutGoodsRequest(uint dwObjectID, Msg msg)
    {
        ushort wResult = OpenMarketError.Internal;
        List<OpenMarketGoods> list = [];
        PlayerCharacter? pc = game.FindPlayerByGameID(dwObjectID);
        if (pc != null)
        {
            if (!IsInMode(pc, "COpenMarketMgr::OnPutoutGoodsReq", 993))
            {
                wResult = OpenMarketError.NotInMode;
            }
            else
            {
                byte byMode = msg.ReadByte();
                OpenMarketAgent agent = pc.OpenMarket;
                OpenMarketOperation operation;
                if (byMode == 1)
                {
                    int nPersnalID = msg.ReadInt32();
                    wResult = agent.PutoutItemWithDBIDX(pc, nPersnalID, list);
                    operation = OpenMarketOperation.CancelOne;
                }
                else
                {
                    wResult = agent.PutoutItemOverTime(pc, list);
                    operation = OpenMarketOperation.CancelExpired;
                }
                if (wResult == 1)
                {
                    if (byMode == 0 && list.Count == 0)
                    {
                        wResult = OpenMarketError.NothingExpired;
                    }
                    else
                    {
                        game.Services.Saver?.Backup(pc, 0x80);
                        pc.StopActions(game.SkillEngine);
                        wResult = PostAsyncQuery(pc, list, operation, 0);
                        if (wResult == 1)
                            return;
                    }
                }
            }
        }
        OnRequestFailed(msg, list, wResult, OpenMarketOpcodes.PutoutAck, pc);
    }

    /// <summary>
    /// COpenMarketMgr::OnPurchaseGoodsReq (sub_479480; 0x750A {seller name, PersnalID, DWORD}): a
    /// goods of the search results is bought (operation 5): it must be on sale before its end, the
    /// gold must cover the price and a bag slot must be free. The goods takes the slot, status 1 and
    /// an end 28 days from now.
    /// </summary>
    public void OnPurchaseGoodsRequest(uint dwObjectID, Msg msg)
    {
        DateTime now = game.LocalNow();
        DateTime end = now.AddSeconds(OpenMarketGoods.KeepSeconds);
        ushort wResult = OpenMarketError.Internal;
        PlayerCharacter? pc = game.FindPlayerByGameID(dwObjectID);
        if (pc != null)
        {
            uint dwCharID = pc.CharID;
            if (!IsInMode(pc, "COpenMarketMgr::OnPurchaseGoodsReq", 1088))
            {
                wResult = OpenMarketError.NotInMode;
            }
            else
            {
                string charName = msg.ReadString();
                int nPersnalID = msg.ReadInt32();
                msg.ReadUInt32();
                OpenMarketGoods? goods = FindContextGoods(dwCharID, charName, nPersnalID);
                if (goods == null)
                {
                    wResult = OpenMarketError.NotFound;
                }
                else if (goods.Status != OpenMarketStatus.OnSale)
                {
                    wResult = OpenMarketError.NotOnSale;
                }
                else if (!goods.IsBeforeEnd(now))
                {
                    wResult = OpenMarketError.Expired;
                }
                else if (pc.Record.RemainGold < goods.Price)
                {
                    wResult = OpenMarketError.NotEnoughGold;
                }
                else
                {
                    byte bySlot = pc.Inventory.FindFirstEmptySlot(PlayerCharacter.FirstBagSlot);
                    if (bySlot == 0xFF)
                    {
                        wResult = OpenMarketError.InventoryFull;
                    }
                    else
                    {
                        goods.Slot = bySlot;
                        goods.Status = OpenMarketStatus.Sold;
                        goods.EndDate = OpenMarketGoods.ToTimestamp(end);
                        game.Services.Saver?.Backup(pc, 0x80);
                        pc.StopActions(game.SkillEngine);
                        wResult = PostAsyncQuery(pc, [goods], OpenMarketOperation.Purchase, 0);
                        if (wResult == 1)
                            return;
                    }
                }
            }
        }
        OnRequestFailed(msg, null, wResult, OpenMarketOpcodes.PurchaseAck, pc);
    }

    /// <summary>
    /// COpenMarketMgr::OnSearchReq (sub_479780; 0x750C {operation, page, [TidGroupID, ItemClass,
    /// text]}): operation 1 a new search, 2 a new search after dropping the old results, 3 a page of
    /// the results (no job). A new search must be on page 0 with a group (0x701B otherwise).
    /// </summary>
    public void OnSearchRequest(uint dwObjectID, Msg msg)
    {
        ushort wResult = OpenMarketError.Internal;
        List<OpenMarketGoods> list = [];
        PlayerCharacter? pc = game.FindPlayerByGameID(dwObjectID);
        if (pc != null)
        {
            uint dwCharID = pc.CharID;
            if (pc.StallState != OpenMarketOpcodes.StateSearch)
            {
                Diagnostics.Log(LogFlags.Warning,
                    $"## COpenMarketMgr::OnSearchReq 1221 ## 인터액션 모드가 변질된 세션의 접근 : CharName[{pc.Name}], CharID[{dwCharID}]");
                wResult = OpenMarketError.NotInMode;
            }
            else
            {
                byte byOperation = msg.ReadByte();
                byte byPage = msg.ReadByte();
                bool bSearch = false;
                if (byOperation == 2)
                {
                    if (RemoveContext(dwCharID))
                        bSearch = true;
                    else
                        Diagnostics.AssertFail("COpenMarketMgr::OnSearchReq: no context");
                }
                else if (byOperation == 3)
                {
                    msg.SkipRemaining();
                    SendSearchPage(pc, byPage);
                    return;
                }
                else if (byOperation == 1)
                {
                    bSearch = true;
                }
                if (bSearch)
                {
                    if (byPage != 0)
                    {
                        wResult = OpenMarketError.BadSearch;
                    }
                    else
                    {
                        PrepareContext(dwCharID, 0);
                        OpenMarketGoods goods = new();
                        // The text after the item class is read and not used.
                        goods.TidGroupID = msg.ReadInt32();
                        goods.ItemClass = msg.ReadByte();
                        msg.ReadString();
                        if (goods.TidGroupID == 0)
                        {
                            wResult = OpenMarketError.BadSearch;
                        }
                        else
                        {
                            list.Add(goods);
                            wResult = PostAsyncQuery(pc, list, OpenMarketOperation.Search, 0);
                            if (wResult == 1)
                                return;
                        }
                    }
                }
            }
        }
        OnRequestFailed(msg, list, wResult, OpenMarketOpcodes.SearchAck, pc);
    }

    /// <summary>
    /// COpenMarketMgr::OnSelectGoodsReq (sub_4799E0; 0x750E): the goods of the player are selected
    /// (operation 6; a job that is not posted asserts). The mode is not checked.
    /// </summary>
    public void OnSelectGoodsRequest(uint dwObjectID, Msg msg)
    {
        ushort wResult = OpenMarketError.Internal;
        PlayerCharacter? pc = game.FindPlayerByGameID(dwObjectID);
        if (pc != null)
        {
            wResult = PostAsyncQuery(pc, pc.OpenMarket.Goods, OpenMarketOperation.Select, 0);
            if (wResult == 1)
                return;
            Diagnostics.AssertFail("COpenMarketMgr::OnSelectGoodsReq: post");
        }
        OnRequestFailed(msg, null, wResult, OpenMarketOpcodes.SelectAck, pc);
    }

    /// <summary>
    /// COpenMarketMgr::OnGoodsDetailDataReq (sub_479A40; 0x7506 {kind, seller name, PersnalID,
    /// RefItemID}): the item of one goods of the search results (kind 0) or of the player (kind 1)
    /// (operation 7). A goods of kind 0 whose RefItemID differs is not added (the job then fails to
    /// fill: 2); a missing goods of kind 1 asserts.
    /// </summary>
    public void OnGoodsDetailRequest(uint dwObjectID, Msg msg)
    {
        ushort wResult = OpenMarketError.Internal;
        List<OpenMarketGoods> list = [];
        PlayerCharacter? pc = game.FindPlayerByGameID(dwObjectID);
        if (pc != null)
        {
            uint dwCharID = pc.CharID;
            if (!IsInMode(pc, "COpenMarketMgr::OnGoodsDetailDataReq", 1358))
            {
                wResult = OpenMarketError.NotInMode;
            }
            else
            {
                byte byKind = msg.ReadByte();
                string charName = msg.ReadString();
                int nPersnalID = msg.ReadInt32();
                uint dwRefItemID = msg.ReadUInt32();
                bool bPost = true;
                switch (byKind)
                {
                    case 0:
                    {
                        OpenMarketGoods? goods = FindContextGoods(dwCharID, charName, nPersnalID);
                        if (goods == null)
                        {
                            wResult = OpenMarketError.NotFound;
                            bPost = false;
                        }
                        else if (dwRefItemID == unchecked((uint)goods.RefItemID))
                        {
                            list.Add(goods);
                        }
                        break;
                    }
                    case 1:
                    {
                        OpenMarketGoods? goods = pc.OpenMarket.FindGoods(nPersnalID);
                        if (goods != null && dwRefItemID == unchecked((uint)goods.RefItemID))
                        {
                            list.Add(goods);
                            break;
                        }
                        Diagnostics.AssertFail("COpenMarketMgr::OnGoodsDetailDataReq: own goods");
                        wResult = OpenMarketError.NotFound;
                        bPost = false;
                        break;
                    }
                    default:
                        Diagnostics.AssertFail("COpenMarketMgr::OnGoodsDetailDataReq: kind " + byKind);
                        break;
                }
                if (bPost)
                {
                    wResult = PostAsyncQuery(pc, list, OpenMarketOperation.SelectItems, byKind);
                    if (wResult == 1)
                        return;
                    Diagnostics.AssertFail("COpenMarketMgr::OnGoodsDetailDataReq: post");
                }
            }
        }
        OnRequestFailed(msg, null, wResult, OpenMarketOpcodes.GoodsDetailAck, pc);
    }

    /// <summary>
    /// COpenMarketMgr::OnReceiptReq (sub_479CE0; 0x750B {count, PersnalID...}): the money of sold
    /// goods is received (operation 1); once the job is posted the gold is added (reason 0x2D). A
    /// failed batch gives the goods their status 1 back.
    /// </summary>
    public void OnReceiptRequest(uint dwObjectID, Msg msg)
    {
        ushort wResult = OpenMarketError.Internal;
        List<OpenMarketGoods> list = [];
        PlayerCharacter? pc = game.FindPlayerByGameID(dwObjectID);
        if (pc != null)
        {
            if (!IsInMode(pc, "COpenMarketMgr::OnReceiptReq", 1451))
            {
                wResult = OpenMarketError.NotInMode;
            }
            else
            {
                game.Services.Saver?.Backup(pc, 0x80);
                pc.StopActions(game.SkillEngine);
                byte byCount = msg.ReadByte();
                OpenMarketAgent agent = pc.OpenMarket;
                long nGold = 0;
                if (byCount != 0)
                {
                    for (int i = 0; i < byCount; ++i)
                    {
                        int nPersnalID = msg.ReadInt32();
                        wResult = agent.ReceiptGoods(nPersnalID, ref nGold, list);
                        if (wResult != 1)
                            break;
                    }
                    if (wResult == 1)
                    {
                        wResult = PostAsyncQuery(pc, list, OpenMarketOperation.Receipt, 0, nGold);
                        if (wResult == 1)
                        {
                            pc.OffsetGold(game.Services.Log, nGold, 0x2D, 1, 0);
                            pc.Record.ClearDirty(3);
                            return;
                        }
                    }
                    // ReceiptGoods reserved the sold entries with 0xFF; no job owns a failed batch.
                    foreach (OpenMarketGoods goods in list)
                        goods.Status = OpenMarketStatus.Sold;
                }
            }
        }
        OnRequestFailed(msg, null, wResult, OpenMarketOpcodes.ReceiptAck, pc);
    }

    /// <summary>
    /// COpenMarketMgr::OnRELAY_OPEN_MARKET_SOLD_ITEM_NOTICE (sub_479F00; 0x3510 after the JID
    /// {count, {PersnalID, DWORD, status, end time}}): every entry updates a goods on sale of the
    /// player; the 0x350D answer lists them. An unknown goods or one not on sale is logged and
    /// disconnects the player (the entries before it keep their new values, no answer).
    /// </summary>
    public void OnSoldItemNotice(Msg msg, PlayerCharacter pc)
    {
        List<OpenMarketGoods> list = [];
        byte byCount = msg.ReadByte();
        for (int i = 0; i < byCount; ++i)
        {
            int nPersnalID = msg.ReadInt32();
            msg.ReadUInt32();
            byte byStatus = msg.ReadByte();
            int nEndTime = msg.ReadInt32();
            OpenMarketGoods? goods = pc.OpenMarket.FindGoods(nPersnalID);
            if (goods == null || goods.Status != OpenMarketStatus.OnSale)
            {
                msg.SkipRemaining();
                Diagnostics.Log(LogFlags.Warning,
                    $"##COpenMarketMgr::OnRELAY_OPEN_MARKET_SOLD_ITEM_NOTICE 1568## Invalid sold item status! [JID:{pc.JID}],[PersnalID:{nPersnalID}],[Status:{byStatus}]");
                game.DisconnectPlayer(pc, 4);
                return;
            }
            goods.Status = byStatus;
            goods.EndDate = InstanceRecordTime(nEndTime);
            list.Add(goods);
        }
        if (pc.AllocClientMsg(OpenMarketOpcodes.GoodsChanged) is not { } answer)
            return;
        WriteGoodsList(answer, OpenMarketOpcodes.GoodsChanged, list, null);
        pc.SendClientMsg(answer);
    }

    // CDateTime((__time32_t)dwEndTime) as a timestamp (OpenMarket_ToTimestamp).
    private static BSLib.DB.DBTimestamp InstanceRecordTime(int nTime) => ServerCommon.Records.InstanceRecordUtil.LocalTimestamp(nTime);

    /// <summary>
    /// COpenMarketMgr::UpdateOpenMarketGoods (sub_47A2E0; CGObjPC::OnTick60s, the end of a ticket,
    /// the select): the goods changed by the end of the ticket of the reference ID (OnServiceEnded)
    /// or, for 0, by their end time (CheckExpired) are written back (operation 8); a failed post
    /// disconnects the player.
    /// </summary>
    public void UpdateOpenMarketGoods(uint dwServiceRefID, uint dwJID)
    {
        PlayerCharacter? pc = game.FindPlayerByJID(dwJID);
        if (pc == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"##COpenMarketMgr::UpdateOpenMarketGoods 1580## Requester is offline. [JID: {dwJID}]");
            return;
        }
        List<OpenMarketGoods> list = [];
        DateTime now = game.LocalNow();
        if (dwServiceRefID != 0)
            pc.OpenMarket.OnServiceEnded(list, dwServiceRefID, game.Services.RefData, now);
        else
            pc.OpenMarket.CheckExpired(list, now);
        if (list.Count != 0 && PostAsyncQuery(pc, list, OpenMarketOperation.Update, 0) != 1)
            game.DisconnectPlayer(pc, 4);
    }

    /// <summary>
    /// COpenMarketMgr::GetPriceTier (sub_47A410): the fee tier of a price: 0 below 1 000 000, 1 below
    /// 10 000 000, 2 below 100 000 000, 3 above; -1 for a price below 1.
    /// </summary>
    public static int GetPriceTier(long nPrice)
    {
        if (nPrice < 1)
            return -1;
        if (nPrice < 1000000)
            return 0;
        if (nPrice < 10000000)
            return 1;
        if (nPrice < 100000000)
            return 2;
        return 3;
    }

    /// <summary>COpenMarketMgr::CalcSetFee (sub_47A4A0): price / 100 times the set fee rate of its tier; -1 for an invalid price.</summary>
    public long CalcSetFee(long nPrice)
    {
        int nTier = GetPriceTier(nPrice);
        if (nTier == -1)
            return -1;
        return SetFeeRates[nTier] * (nPrice / 100);
    }

    /// <summary>
    /// COpenMarketMgr::CalcSellFee (sub_47A4F0): price / 100 times the sell fee rate of its tier (Data3
    /// of the player's open market ticket instead when he has one); 0 in tier 0, -1 for an invalid
    /// price.
    /// </summary>
    public long CalcSellFee(PlayerCharacter pc, long nPrice)
    {
        int nTier = GetPriceTier(nPrice);
        if (nTier == -1)
            return -1;
        if (nTier == 0)
            return 0;
        int nRate = pc.FindTimedJob(PlayerCharacter.TimedJobOpenMarketTicket) is { } ticket ? ticket.Data3 : SellFeeRates[nTier];
        return nPrice / 100 * nRate;
    }

    /// <summary>
    /// COpenMarketMgr::CheckSetFeePayable (sub_47A580): every goods gets its set fee as Deposit and
    /// the sum goes to <paramref name="nFee"/>; 1 when the gold covers it, 0x7008 (the fee 0) when
    /// it does not, 2 (logged) for an invalid price.
    /// </summary>
    public ushort CheckSetFeePayable(List<OpenMarketGoods> list, PlayerCharacter pc, ref long nFee)
    {
        foreach (OpenMarketGoods goods in list)
        {
            goods.Deposit = CalcSetFee(goods.Price);
            if (goods.Deposit == -1)
            {
                Diagnostics.Log(LogFlags.Warning, $"##COpenMarketMgr::CheckSetFeePayable 1690## Fail to get Open market goods set fee! [Price : {goods.Price}]");
                return OpenMarketError.Internal;
            }
            nFee += goods.Deposit;
        }
        if (pc.Record.RemainGold < nFee)
        {
            nFee = 0;
            return OpenMarketError.SetFeeNotPayable;
        }
        return 1;
    }

    /// <summary>
    /// COpenMarketMgr::CheckPutonItemList (sub_47AA80): 1 when every entry matches a sellable item of
    /// the inventory, otherwise the error of the first one that does not: a slot outside 0x700F, no
    /// item / another reference / no ID64 3, a cash item 0x700A, a summon item whose COS is out
    /// 0x7022, untradable or a trade good 0x7010, a rent item 0x700B, an equipment slot 0x700C, a
    /// price outside 1 .. 9 999 999 999 0x701C, a count other than 1 (equipment) or the stack
    /// (expendables, logged) 0x7018.
    /// </summary>
    public static ushort CheckPutonItemList(List<OpenMarketGoods> list, PlayerCharacter pc)
    {
        Items.ItemStorage inventory = pc.Inventory;
        foreach (OpenMarketGoods goods in list)
        {
            byte bySlot = goods.Slot;
            if (bySlot >= inventory.Size)
                return OpenMarketError.BadSlot;
            Items.InventoryItem? item = inventory[bySlot];
            if (item == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"##COpenMarketMgr::CheckPutonItemList 1880## Client slot data is not async server data. [CharID: {pc.CharID}]");
                return OpenMarketError.NotFound;
            }
            if (goods.RefItemID != item.Record.RefItemID)
                return OpenMarketError.NotFound;
            if (item.ID64 == 0)
                return OpenMarketError.NotFound;
            if (item.IsCashItem)
                return OpenMarketError.CashItem;
            if (item.IsContainerSummoner && item.IsSummonerCosOut)
                return OpenMarketError.CosOut;
            if (!item.CanTrade || item.IsSpecialty)
                return OpenMarketError.NotTradable;
            if (item.Record.GetRentType() != 0)
                return OpenMarketError.RentItem;
            if (bySlot < PlayerCharacter.FirstBagSlot)
                return OpenMarketError.EquipSlot;
            if (goods.Price < 1 || goods.Price > 9999999999L)
                return OpenMarketError.BadPrice;
            if (item.IsEquip)
            {
                if (goods.SellCnt != 1)
                    return OpenMarketError.BadCount;
            }
            else if (item.IsExpendable && goods.SellCnt != item.StockCount)
            {
                Diagnostics.Log(LogFlags.Warning, string.Create(CultureInfo.InvariantCulture,
                    $"##COpenMarketMgr::CheckPutonItemList 1981## Invalid stock count used! : CharID[{pc.CharID}] Slot[{goods.Slot}] RefItemID[{goods.RefItemID}] Recv Count[{goods.SellCnt}] Stock Count[{item.StockCount}]"));
                return OpenMarketError.BadCount;
            }
        }
        return 1;
    }

    /// <summary>
    /// COpenMarketMgr::PrepareContext (sub_47AD60): the search context of the CharID (made when there
    /// is none) gets the page.
    /// </summary>
    public void PrepareContext(uint dwCharID, byte byPage)
    {
        if (!_contexts.TryGetValue(dwCharID, out OpenMarketContext? context))
        {
            context = new OpenMarketContext();
            _contexts.Add(dwCharID, context);
        }
        context.Page = byPage;
    }

    /// <summary>
    /// COpenMarketMgr::AddSearchResult (sub_47ADF0): a goods made from the search record joins the
    /// context of the CharID. False (asserted) without a context or when a goods with the record's
    /// JID and PersnalID is in it already.
    /// </summary>
    public bool AddSearchResult(uint dwCharID, ServerCommon.Records.InstanceOpenMarket record)
    {
        if (!_contexts.TryGetValue(dwCharID, out OpenMarketContext? context))
        {
            Diagnostics.AssertFail("COpenMarketMgr::AddSearchResult: no context");
            return false;
        }
        foreach (OpenMarketGoods existing in context.Goods)
        {
            if (existing.JID == record.JID && existing.PersnalID == record.PersnalID)
            {
                Diagnostics.AssertFail("COpenMarketMgr::AddSearchResult: duplicate");
                return false;
            }
        }
        OpenMarketGoods goods = new();
        goods.CopyFromSearchRecord(record);
        context.Goods.Add(goods);
        return true;
    }

    /// <summary>
    /// COpenMarketMgr::SendSearchPage (sub_47AEE0): the 0xB50C answer {1, the page}; 0x701B without
    /// a context.
    /// </summary>
    public void SendSearchPage(PlayerCharacter pc, byte byPage)
    {
        if (pc.AllocClientMsg(OpenMarketOpcodes.SearchAck) is not { } msg)
            return;
        msg.WriteByte(1);
        if (!WriteSearchPage(msg, pc.CharID, byPage))
        {
            pc.SendError(OpenMarketOpcodes.SearchAck, OpenMarketError.BadSearch);
            return;
        }
        pc.SendClientMsg(msg);
    }

    /// <summary>COpenMarketMgr::RemoveContext (sub_47AF70): the search context of the CharID is cleared and erased; false when there is none.</summary>
    public bool RemoveContext(uint dwCharID)
    {
        if (!_contexts.Remove(dwCharID, out OpenMarketContext? context))
            return false;
        context.Clear();
        return true;
    }

    /// <summary>
    /// COpenMarketMgr::WriteSearchPage (sub_47B000): the page (10 goods) of the search results: the
    /// count, the page count, the goods still on sale of the page. False without a context.
    /// </summary>
    public bool WriteSearchPage(Msg msg, uint dwCharID, byte byPage)
    {
        if (!_contexts.TryGetValue(dwCharID, out OpenMarketContext? context))
            return false;
        int nCountPos = msg.WritePos;
        context.Page = byPage;
        List<OpenMarketGoods> goods = context.Goods;
        if (goods.Count == 0)
        {
            // The original writes the page count 0 first, then the count 0.
            msg.WriteByte(0).WriteByte(0);
            return true;
        }
        msg.WriteByte(0);
        byte byPages = goods.Count <= 10 ? (byte)1 : unchecked((byte)(goods.Count / 10 + (goods.Count % 10 != 0 ? 1 : 0)));
        msg.WriteByte(byPages);
        byte byCount = 0;
        int nEnd = context.Page * 10 + 10;
        for (int nIndex = context.Page * 10; nIndex < nEnd && nIndex < goods.Count; ++nIndex)
        {
            if (goods[nIndex].Status == OpenMarketStatus.OnSale)
            {
                goods[nIndex].WriteTo(OpenMarketOpcodes.SearchAck, msg);
                ++byCount;
            }
        }
        // The count goes back to its place.
        msg.Data[nCountPos] = byCount;
        return true;
    }

    /// <summary>
    /// COpenMarketMgr::PostAsyncQeury (sub_47B230): an <see cref="OpenMarketJob"/> for the goods; 1,
    /// 2 (logged) when it cannot be initialized or posted.
    /// </summary>
    public ushort PostAsyncQuery(PlayerCharacter pc, List<OpenMarketGoods> list, OpenMarketOperation operation, uint dwArg, long nGoldOffset = 0)
    {
        uint dwCharID = pc.CharID;
        OpenMarketJob job = new(game);
        if (!job.Init(list, operation, dwCharID, dwArg, nGoldOffset))
        {
            job.ReturnToPool();
            Diagnostics.Log(LogFlags.FatalToFile,
                $"##COpenMarketMgr::PostAsyncQeury 2187##AQ Initializing is failed. Requester will be logout! [OPERATION : {(int)operation}] [CharDBID : {dwCharID}]");
            return OpenMarketError.Internal;
        }
        if (!game.PostOpenMarketJob(job))
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"##COpenMarketMgr::PostAsyncQeury 2202##Open market AQ posting is failed. Requester will be logout! [OPERATION : {(int)operation}] [CharDBID : {dwCharID}]");
            return OpenMarketError.Internal;
        }
        return 1;
    }

    /// <summary>
    /// COpenMarketMgr::OnRequestFailed (sub_47BE40): the rest of the request is skipped; the error 2,
    /// 0x7018 or 0x701D disconnects the player, any other is answered with the opcode; without a
    /// player (the requester left) nothing is answered.
    /// </summary>
    public void OnRequestFailed(Msg msg, List<OpenMarketGoods>? list, ushort wError, ushort wOpcode, PlayerCharacter? pc)
    {
        msg.SkipRemaining();
        list?.Clear();
        if (pc == null)
            return;
        if (wError is OpenMarketError.Internal or OpenMarketError.BadCount or OpenMarketError.Disconnect)
            game.DisconnectPlayer(pc, 4);
        else
            pc.SendError(wOpcode, wError);
    }

    /// <summary>COpenMarketMgr::FindContextGoods (sub_47BEE0): the goods of the search results of the CharID, null when there is none.</summary>
    public OpenMarketGoods? FindContextGoods(uint dwCharID, string charName, int nPersnalID) =>
        _contexts.TryGetValue(dwCharID, out OpenMarketContext? context) ? context.FindItem(charName, nPersnalID) : null;

    /// <summary>COpenMarketMgr::EraseContextGoods (sub_47BF50): the goods leaves the search results of the CharID; false without a context.</summary>
    public bool EraseContextGoods(uint dwCharID, string charName, int nPersnalID) =>
        _contexts.TryGetValue(dwCharID, out OpenMarketContext? context) && context.EraseItem(nPersnalID, charName);

    /// <summary>
    /// COpenMarketMgr::SetSetFeeRates / SetSellFeeRates (sub_47BFC0 / sub_47C0D0; GameConfig
    /// SET_FEE_RATE / SELL_FEE_RATE): the numbers of the comma list become the rates of the tiers
    /// 0 .. 3 (more are ignored; a tier without a number keeps its rate).
    /// </summary>
    /// <remarks>
    /// Cfg_ReadNextToken reads the words of the value with "," as a word of its own, which the loop
    /// skips; the port splits on the commas and the blanks.
    /// </remarks>
    public static void ParseFeeRates(string? value, int[] rates)
    {
        if (value == null)
            return;
        int nRates = 0;
        foreach (string token in value.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (nRates >= rates.Length)
                break;
            rates[nRates++] = ServerConfig.Atol(token);
        }
    }
}
