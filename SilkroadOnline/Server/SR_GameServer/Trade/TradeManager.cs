using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Trade;

/// <summary>
/// CTradeMgr (TradeMgr.cpp, the singleton 0xCCEE3C): the exchanges between two players, from
/// the invitation to the database job of the exchange.
/// </summary>
public sealed class TradeManager(Game game)
{
    /// <summary>TRADE_MAX_DISTANCE (0xB460DC): the distance limit of an established trade.</summary>
    public const float MaxDistance = 320.0f;

    internal const string SourceFile = @"D:\WORK2005\Source\SilkroadOnline\Server\SR_GameServer\TradeMgr.cpp";

    private readonly Dictionary<uint, TradeInfo> _trades = [];
    private uint _lastTradeID;

    /// <summary>The running trades.</summary>
    public int Count => _trades.Count;

    /// <summary>m_mapTrade lookup: the trade of the ID, null for none.</summary>
    public TradeInfo? Get(uint dwTradeID) => _trades.GetValueOrDefault(dwTradeID);

    // LogAbuser (TradeMgr.cpp): a failed check of a player to InteractionAbuser.log.
    private static void LogAbuser(string function, int nLine, PlayerCharacter player) =>
        Log.AppendTimestampedLine("InteractionAbuser.log", $"{function}, {SourceFile}, {nLine}, {player.Name}");

    /// <summary>The distance of two players (RegionID::GetOffset and its length).</summary>
    internal static float Distance(PlayerCharacter from, PlayerCharacter to)
    {
        Vector3 offset = RegionId.Offset(from.Place.Position, from.Place.Region, to.Place.Position, to.Place.Region);
        return offset.Length();
    }

    /// <summary>CTradeMgr::FindTrade: 1 and the trade of the player; 0x181B without one, 0x1825 when he is no side.</summary>
    public ushort FindTrade(PlayerCharacter pc, out TradeInfo? trade)
    {
        trade = null;
        uint dwTradeID = pc.TradeID;
        if (dwTradeID == 0)
            return TradeError.NoTrade;
        if (!_trades.TryGetValue(dwTradeID, out trade))
            return TradeError.NoTrade;
        uint dwID = pc.GameID;
        if (trade.Sides[0].ID == dwID || trade.Sides[1].ID == dwID)
            return TradeError.Ok;
        return TradeError.NotSide;
    }

    /// <summary>CTradeMgr::IsParticipant: the object is a side of the trade.</summary>
    public bool IsParticipant(uint dwTradeID, uint dwObjectID) =>
        _trades.TryGetValue(dwTradeID, out TradeInfo? trade) && (trade.Sides[0].ID == dwObjectID || trade.Sides[1].ID == dwObjectID);

    /// <summary>
    /// CTradeMgr::OpenTradeSession: a trade of step 1 between the requester and the target, whose
    /// invitation goes out as a wait-response transaction; both players get state 1 and the trade
    /// ID, and the item log rows 50 / 51. 1 or the error.
    /// </summary>
    public ushort OpenTradeSession(PlayerCharacter requester, uint dwTargetID, out uint dwTradeID)
    {
        dwTradeID = 0;
        if (!requester.CanStartTrade())
        {
            Diagnostics.AssertFail("CTradeMgr::OpenTradeSession: requester cannot trade");
            LogAbuser("CTradeMgr::OpenTradeSession", 236, requester);
            return TradeError.Internal;
        }
        if (game.FindPlayerByGameID(dwTargetID) is not { } target)
            return 3;
        if (!target.CanStartTrade())
            return TradeError.TargetCannot;

        if (++_lastTradeID == 0)
            _lastTradeID = 1;
        dwTradeID = _lastTradeID;
        if (_trades.ContainsKey(dwTradeID))
            return TradeError.Internal;
        if (!WaitResponse.Post(game, WaitResponse.QueryTrade, 0, target, requester.GameID, dwTradeID))
            return 2;

        TradeInfo trade = new() { ContextID = dwTradeID, Step = 1, Context = TradeContext.Exchange };
        for (int i = 0; i < 2; ++i)
        {
            PlayerCharacter pc = i != 0 ? target : requester;
            TradeSide side = trade.Sides[i];
            side.ID = pc.GameID;
            side.Name = pc.Name;
            side.CharID = pc.CharID;
            side.Step = i != 0 ? 0u : 1u;
        }
        _trades.Add(dwTradeID, trade);

        requester.SetTradeState(1);
        requester.SetTradeID(dwTradeID);
        target.SetTradeState(1);
        target.SetTradeID(dwTradeID);
        game.Services.Log.LogItem(requester, target, 50, 0xFF, 0xFF, 0, 0, null, null, 0);
        game.Services.Log.LogItem(target, requester, 51, 0xFF, 0xFF, 0, 0, null, null, 0);
        return TradeError.Ok;
    }

    /// <summary>
    /// CTradeMgr::EstablishTradeSession: the target said yes; within 320 of each other the trade
    /// becomes step 2: each player stops, gets state 2 and his answer (the requester 0xB081 {1,
    /// target ID}, the target 0x3085 {requester ID}) and the item log row 52. An error closes it.
    /// </summary>
    public void EstablishTradeSession(uint dwTargetID, uint dwTradeID)
    {
        ushort wError;
        if (!_trades.TryGetValue(dwTradeID, out TradeInfo? trade))
            wError = TradeError.NoTrade;
        else if (trade.Sides[0].ID != dwTargetID && trade.Sides[1].ID != dwTargetID)
            wError = TradeError.NotSide;
        else if (trade.Step != 1)
            wError = TradeError.WrongStep;
        else if (!trade.BothPresent(game))
            wError = TradeError.NotPresent;
        else
        {
            wError = 0;
            PlayerCharacter?[] pcs = new PlayerCharacter?[2];
            for (int i = 0; i < 2; ++i)
            {
                pcs[i] = game.FindPlayerByGameID(trade.Sides[i].ID);
                if (pcs[i] == null)
                {
                    wError = TradeError.NotPresent;
                    break;
                }
            }
            if (wError == 0)
            {
                // sqrt((double)fLengthSq) of the float square, as the original.
                Vector3 offset = RegionId.Offset(pcs[0]!.Place.Position, pcs[0]!.Place.Region, pcs[1]!.Place.Position, pcs[1]!.Place.Region);
                float fLengthSq = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
                if (!(Math.Sqrt(fLengthSq) < MaxDistance))
                {
                    wError = 4;
                }
                else
                {
                    trade.Step = 2;
                    for (int i = 0; i < 2; ++i)
                    {
                        PlayerCharacter pc = pcs[i]!;
                        trade.Sides[i].Step = 2;
                        if (pc.StallState != 1)
                        {
                            LogAbuser("CTradeMgr::EstablishTradeSession", 377, pc);
                            wError = TradeError.Internal;
                            break;
                        }
                        pc.StopActions(game.SkillEngine);
                        pc.SetTradeState(2);
                        pc.SetTradeID(dwTradeID);
                        Msg? msg;
                        if (i == 0)
                        {
                            msg = pc.AllocClientMsg(TradeOpcodes.TradeRequestAck);
                            msg?.WriteByte(1).WriteUInt32(trade.Sides[1].ID);
                        }
                        else
                        {
                            msg = pc.AllocClientMsg(TradeOpcodes.TradeOpened);
                            msg?.WriteUInt32(trade.Sides[0].ID);
                        }
                        if (msg != null)
                            pc.SendClientMsg(msg);
                        game.Services.Log.LogItem(pc, null, 52, 0xFF, 0xFF, 0, 0, null, null, 0);
                    }
                    if (wError == 0)
                        return;
                }
            }
        }
        CloseTradeSession(dwTargetID, dwTradeID, wError);
    }

    /// <summary>
    /// CTradeMgr::SetSideStep: in the trade step <paramref name="dwStep"/>, the player's side gets
    /// <paramref name="dwSideStep"/>; <paramref name="bBoth"/> when both sides have it. 1 or the error.
    /// </summary>
    public ushort SetSideStep(PlayerCharacter pc, uint dwStep, uint dwSideStep, out TradeInfo? trade,
                              out PlayerCharacter? other, out bool bBoth)
    {
        other = null;
        bBoth = false;
        uint dwID = pc.GameID;
        ushort wResult = FindTrade(pc, out trade);
        if (wResult != TradeError.Ok)
            return wResult;
        if (trade!.Step != dwStep)
            return TradeError.WrongStep;

        uint dwOtherID = 0;
        for (int i = 0; i < 2; ++i)
        {
            if (trade.Sides[i].ID != dwID)
            {
                dwOtherID = trade.Sides[i].ID;
                break;
            }
        }
        if (dwOtherID == 0 || dwOtherID == dwID)
            Diagnostics.AssertFail("CTradeMgr::SetSideStep: other side");
        other = game.FindPlayerByGameID(dwOtherID);
        if (other == null)
            return TradeError.OtherGone;

        int nSide = 0;
        while (trade.Sides[nSide].ID != dwID)
        {
            if (++nSide >= 2)
            {
                Diagnostics.AssertFail("CTradeMgr::SetSideStep: no side");
                return 2;
            }
        }
        trade.Sides[nSide].Step = dwSideStep;
        int nCount = trade.Sides[0].Step == dwSideStep ? 1 : 0;
        if (trade.Sides[1].Step == dwSideStep)
            ++nCount;
        bBoth = nCount == 2;
        return TradeError.Ok;
    }

    /// <summary>
    /// CTradeMgr::ConfirmTrade: the side confirms (2 → 3, the trade 3 once both did); both get its
    /// items (SendSideItems mode 0), the other player 0x3089 {2, its gold} and 0x3086.
    /// </summary>
    public ushort ConfirmTrade(PlayerCharacter pc)
    {
        ushort wResult = SetSideStep(pc, 2, 3, out TradeInfo? trade, out PlayerCharacter? other, out bool bBoth);
        if (wResult != TradeError.Ok)
            return wResult;
        if (bBoth)
            trade!.Step = 3;
        uint dwID = pc.GameID;
        if (dwID == 0)
            return 2;
        wResult = SendSideItems(trade!, dwID, 0);
        if (wResult != TradeError.Ok)
            return wResult;

        if (other!.AllocClientMsg(TradeOpcodes.TradeGold) is { } gold)
        {
            long nGold = trade!.Sides[trade.Sides[1].ID == dwID ? 1 : 0].Gold;
            gold.WriteByte(2).WriteUInt64(unchecked((ulong)nGold));
            other.SendClientMsg(gold);
        }
        if (other.AllocClientMsg(TradeOpcodes.TradeConfirmed) is { } confirmed)
            other.SendClientMsg(confirmed);
        return wResult;
    }

    /// <summary>
    /// CTradeMgr::Exchange: the side agrees (3 → 4); once both did, the checks, the gains, the
    /// receiver slots, the move in memory (DealIt) and the database job (AQ_ItemXChanger). A job
    /// that is not posted disconnects both players and closes the trade (0x1811).
    /// </summary>
    public ushort Exchange(PlayerCharacter pc)
    {
        ushort wResult = SetSideStep(pc, 3, 4, out TradeInfo? trade, out PlayerCharacter? other, out bool bBoth);
        if (wResult != TradeError.Ok)
            return wResult;
        if (trade == null)
            return TradeError.Lost;
        if (!bBoth)
            return TradeError.Ok;
        if (!trade.VerifyLoadedItemValidity(game))
            return TradeError.CannotExchange;
        if (pc.StallState != 2)
        {
            LogAbuser("CTradeMgr::Exchange", 538, pc);
            return TradeError.Internal;
        }
        if (other!.StallState != 2)
        {
            LogAbuser("CTradeMgr::Exchange", 544, other);
            return TradeError.Internal;
        }
        if (game.FindObject(trade.Sides[0].ID) == null || game.FindObject(trade.Sides[1].ID) == null)
            Diagnostics.AssertFail("CTradeMgr::Exchange: side gone");
        if (!trade.HasContent())
            return TradeError.Empty;

        // Each player needs the empty inventory slots for the items of the other side, and his
        // gold plus what he gains must not become negative.
        PlayerCharacter[] pcs = new PlayerCharacter[2];
        long[] anGain = new long[2];
        for (int i = 0; i < 2; ++i)
        {
            int nOther = i == 0 ? 1 : 0;
            PlayerCharacter sidePc = game.FindPlayerByGameID(trade.Sides[i].ID)!;
            pcs[i] = sidePc;
            game.Services.Saver?.Backup(sidePc, 0x80);
            int nEmpty = sidePc.Inventory.CountEmptySlot(PlayerCharacter.FirstBagSlot, -1);
            if ((uint)nEmpty < (uint)trade.Sides[nOther].Items.Count)
                return TradeError.CannotExchange;
            long nGain = trade.Sides[nOther].Gold - trade.Sides[i].Gold;
            if (sidePc.Record.RemainGold + nGain < 0)
                return TradeError.CannotExchange;
            anGain[i] = nGain;
        }
        if (!trade.AssignReceiverSlots(game))
        {
            Diagnostics.Log(LogFlags.Fatal, "Exchange(): exchange bay corrupted! trade session will be terminated!");
            return TradeError.CannotExchange;
        }

        long[] offers = [trade.Sides[0].Gold, trade.Sides[1].Gold];
        uint dwPreviousStep = trade.Step;
        trade.Sides[0].Gold = anGain[0];
        trade.Sides[1].Gold = anGain[1];
        trade.Step = 5;
        if (!DealIt(game, trade))
        {
            trade.Sides[0].Gold = offers[0];
            trade.Sides[1].Gold = offers[1];
            trade.Step = dwPreviousStep;
            LogAbuser("CTradeMgr::Exchange", 615, pc);
            LogAbuser("CTradeMgr::Exchange", 616, other);
            return TradeError.Internal;
        }

        ItemExchangeJob job = new(game);
        if (job.Init(trade))
        {
            if (game.PostExchangeJob(job))
                return TradeError.Ok;
            Diagnostics.Log(LogFlags.Fatal,
                $"Exchange(): failed to post AQ_ItemXChanger. both of participants will be logout! [CharDBIDs: {trade.Sides[0].CharID}, {trade.Sides[1].CharID}]");
        }
        else
        {
            job.ReturnToPool();
            Diagnostics.Log(LogFlags.Fatal,
                $"Exchange(): Failed To Initialize AQ_ItemXChanger. This trading session will be terminated abnormaly! [CharDBIDs: {trade.Sides[0].CharID}, {trade.Sides[1].CharID}]");
        }
        // The first disconnect closes the trade (0x182B) and deletes it: the ID is kept first.
        uint dwContextID = trade.ContextID;
        for (int i = 0; i < 2; ++i)
            game.DisconnectPlayer(pcs[i], 4);
        CloseTradeSession(0, dwContextID, TradeError.Internal);
        return TradeError.Internal;
    }

    // One planned move of DealIt: the item from the giver's slot to the receiver's slot.
    private readonly record struct TradeMove(ItemStorage From, ItemStorage To, InventoryItem Item, byte Src, byte Dest);

    /// <summary>
    /// CTradeMgr::DealIt: every offered item moves to its slot in the other player's inventory
    /// (all checked first; a failed move undoes the done ones), then each side with gold gets it
    /// (ChangeGold reason 0x22 with the 0x304E notice, the gold group then clean). False when
    /// anything does not fit.
    /// </summary>
    public static bool DealIt(Game game, TradeInfo trade)
    {
        if (!trade.VerifyLoadedItemValidity(game))
            return false;
        PlayerCharacter[] pcs = new PlayerCharacter[2];
        ItemStorage[] inventory = new ItemStorage[2];
        for (int i = 0; i < 2; ++i)
        {
            if (game.FindPlayerByGameID(trade.Sides[i].ID) is not { } pc)
                return false;
            pcs[i] = pc;
            inventory[i] = pc.Inventory;
        }
        if (inventory[0] == inventory[1])
            return false;

        List<TradeMove> moves = [];
        for (int i = 0; i < 2; ++i)
        {
            bool[] usedSource = new bool[256];
            bool[] usedDest = new bool[256];
            foreach (TradeItem entry in trade.Sides[i].Items)
            {
                ItemStorage from = inventory[i];
                ItemStorage to = inventory[1 - i];
                InventoryItem? item = from.FindItemByDBID(entry.DBID);
                if (item == null || entry.DBID == 0)
                    return false;
                byte bySrc = from.FindItemSlot(item);
                byte byDest = entry.DestSlot;
                if (bySrc < PlayerCharacter.FirstBagSlot || bySrc == 0xFF || bySrc >= from.Size ||
                    byDest < PlayerCharacter.FirstBagSlot || byDest == 0xFF || byDest >= to.Size ||
                    usedSource[bySrc] || usedDest[byDest] ||
                    from[bySrc] != item || to[byDest] != null)
                    return false;
                usedSource[bySrc] = usedDest[byDest] = true;
                entry.Slot = bySrc;
                moves.Add(new TradeMove(from, to, item, bySrc, byDest));
            }
        }

        for (int n = 0; n < moves.Count; ++n)
        {
            TradeMove move = moves[n];
            InventoryItem? item = move.From.PopItem(move.Src);
            if (item == move.Item && move.To.SetItem(move.Dest, item))
                continue;
            if (item != null && !move.From.SetItem(move.Src, item))
                Diagnostics.AssertFail("CTradeMgr::DealIt: put back");
            while (n > 0)
            {
                TradeMove undo = moves[--n];
                InventoryItem? back = undo.To.PopItem(undo.Dest);
                if (back == null || !undo.From.SetItem(undo.Src, back))
                    Diagnostics.AssertFail("CTradeMgr::DealIt: undo");
            }
            return false;
        }

        for (int i = 0; i < 2; ++i)
        {
            long nGold = trade.Sides[i].Gold;
            if (nGold != 0)
            {
                pcs[i].OffsetGold(game.Services.Log, nGold, 0x22, 1, 0);
                pcs[i].Record.ClearDirty(3);
            }
        }
        return true;
    }

    /// <summary>
    /// CTradeMgr::OnExchanged (TradeMgr.cpp:715, the AQ_ItemXChanger of the exchange completed):
    /// step 6; every quest / event item a side offered (now in the other player's inventory) raises
    /// the quest event 0x21 of both players; then the trade closes with 1 (0x3087 to both).
    /// </summary>
    public ushort OnExchanged(uint dwTradeID)
    {
        if (dwTradeID == 0)
            Diagnostics.AssertFail("CTradeMgr::OnExchanged: ID 0");
        if (_trades.TryGetValue(dwTradeID, out TradeInfo? trade))
        {
            trade.Step = 6;
            RaiseExchangedQuestEvents(trade);
        }
        return CloseTradeSession(0, dwTradeID, TradeError.Ok);
    }

    // The event 0x21 part of OnExchanged: both characters must still be there (else nothing).
    private void RaiseExchangedQuestEvents(TradeInfo trade)
    {
        CharacterObject? first = game.FindObject(trade.Sides[0].ID) as CharacterObject;
        CharacterObject? second = game.FindObject(trade.Sides[1].ID) as CharacterObject;
        if (first == null || second == null)
            return;
        for (int nSide = 0; nSide < 2; ++nSide)
        {
            if ((nSide == 0 ? second : first) is not PlayerCharacter receiver)
                continue;
            foreach (TradeItem entry in trade.Sides[nSide].Items)
            {
                if (receiver.Inventory.FindItemByDBID(entry.DBID) is not { IsQuestOrEventItem: true } item)
                    continue;
                first.RaiseEvent2(0x21, 0, item);
                second.RaiseEvent2(0x21, 0, item);
            }
        }
    }

    /// <summary>
    /// CTradeMgr::CloseTradeSession: the trade ends (a participant or the server may end it). The
    /// item locks of the offered items are released; a running exchange (step 5) or the error
    /// 0x1811 disconnects both players (0x182A); otherwise both get state 0, 0x3087 (1) or 0x3088
    /// {error} and the item log row 53.
    /// </summary>
    public ushort CloseTradeSession(uint dwObjectID, uint dwTradeID, ushort wError)
    {
        if (!_trades.TryGetValue(dwTradeID, out TradeInfo? trade))
            return TradeError.NoTrade;
        ushort wResult = TradeError.Ok;
        if (dwObjectID != 0 && trade.Sides[0].ID != dwObjectID && trade.Sides[1].ID != dwObjectID)
            return TradeError.NotSide;

        // At steps 5 and 6 DealIt has already moved the items to the other player.
        for (int i = 0; i < 2; ++i)
        {
            TradeSide side = trade.Sides[i];
            if (side.Items.Count == 0)
                continue;
            int nOwner = trade.Step is 5 or 6 ? 1 - i : i;
            if (game.FindPlayerByGameID(trade.Sides[nOwner].ID) is not { } owner)
                continue;
            foreach (TradeItem entry in side.Items)
            {
                InventoryItem? item = owner.Inventory.FindItemByDBID(entry.DBID);
                if (item != null && item.ItemLock == 1)
                    item.ItemLock = 0;
            }
        }
        if (trade.Step == 5 || wError == TradeError.Internal)
        {
            if (wError == TradeError.Internal)
                Diagnostics.Log(LogFlags.Fatal, "Trading Session Closed Abnormally [reason: SERVER_INTERNAL_ERROR]");
            else
                Diagnostics.Log(LogFlags.Fatal, $"Trading Session Closed Abnormally [reason: {(int)wError}][state: TRADEP2P_STATE_WAIT_FOR_ASYNC_DBQUERY]");
            if (wError == TradeError.Ok)
                Diagnostics.AssertFail("CTradeMgr::CloseTradeSession: success at step 5");
            wResult = TradeError.Irreversible;
            Diagnostics.Log(LogFlags.Warning, "CloseTradeSession() 호출됬는데 이미 되될릴 수 없는 상태라서 둘다 끊는다");
            // The trade ID is cleared first, so the disconnect does not close the trade again.
            for (int i = 0; i < 2; ++i)
            {
                if (game.FindPlayerByGameID(trade.Sides[i].ID) is { } pc)
                {
                    pc.SetTradeID(0);
                    game.DisconnectPlayer(pc, 4);
                }
            }
        }
        else
        {
            for (int i = 0; i < 2; ++i)
            {
                if (game.FindPlayerByGameID(trade.Sides[i].ID) is not { } pc)
                    continue;
                pc.SetTradeState(0);
                pc.SetTradeID(0);
                Msg? msg;
                if (wError == TradeError.Ok)
                {
                    msg = pc.AllocClientMsg(TradeOpcodes.TradeDone);
                }
                else
                {
                    msg = pc.AllocClientMsg(TradeOpcodes.TradeClosed);
                    msg?.WriteUInt16(wError);
                }
                if (msg != null)
                    pc.SendClientMsg(msg);
                LogTradeClosed(pc, wError, i == 0);
            }
        }
        _trades.Remove(dwTradeID);
        return wResult;
    }

    /// <summary>CTradeMgr::LogTradeClosed: the item log row 53 with the reason of the error.</summary>
    private void LogTradeClosed(PlayerCharacter pc, ushort wError, bool bFirstSide)
    {
        uint dwReason;
        long nError = 0;
        switch (wError)
        {
            case TradeError.Ok: dwReason = 1; break;
            case TradeError.Internal: dwReason = 2; break;
            case TradeError.Declined: dwReason = bFirstSide ? 7u : 8u; break;
            case TradeError.LeftWorld: dwReason = bFirstSide ? 3u : 4u; break;
            case TradeError.Cancelled: dwReason = 5; break;
            case TradeError.TargetDead: dwReason = 6; break;
            default:
                dwReason = 9;
                nError = wError;
                break;
        }
        game.Services.Log.LogItem(pc, null, 53, 0xFF, 0xFF, dwReason, nError, null, null, 0);
    }

    /// <summary>
    /// CTradeMgr::AddTradeItem: the inventory item of the slot into the player's side (its index
    /// out); the side's items go to its player (SendSideItems mode 1), the item log row 54 and
    /// the item lock follow. 1 or the error.
    /// </summary>
    public ushort AddTradeItem(PlayerCharacter pc, byte bySlot, out byte byIndex)
    {
        if (bySlot == 0xFF)
            Diagnostics.AssertFail("CTradeMgr::AddTradeItem: slot 0xFF");
        byIndex = 0xFF;
        uint dwID = pc.GameID;
        ushort wResult = FindTrade(pc, out TradeInfo? trade);
        if (wResult != TradeError.Ok)
            return wResult;
        if (trade!.Step != 2)
            return TradeError.WrongStep;
        // FindTrade made sure the player is a side (the original reads +0x24 of NULL otherwise).
        if (trade.FindSide(pc.GameID)!.Step != 2)
            return TradeError.WrongStep;

        InventoryItem? item = pc.Inventory[bySlot];
        if (item == null || item.Record.RefObj == null || item.ID64 == 0)
            return StorageError.NoItem;
        // Not the item lock: SetTradeID locks every item of the inventory while the trade lasts
        // (ProtectItemsFromPenaltyDrop), so it would refuse them all.
        if (trade.HasItem(dwID, item.ID64))
            return 0x182D;
        if (bySlot < PlayerCharacter.FirstBagSlot)
            return StorageError.BadSlot;
        int nCount = trade.GetItemCount(dwID);
        if (nCount >= TradeInfo.MaxItems)
            return 0x1821;
        uint dwOtherID = trade.Sides[0].ID == dwID ? trade.Sides[1].ID : trade.Sides[0].ID;
        if (dwOtherID == 0)
            Diagnostics.AssertFail("CTradeMgr::AddTradeItem: other side");
        if (game.FindPlayerByGameID(dwOtherID) is not { } other)
            return TradeError.OtherGone;
        if (other.Inventory.CountEmptySlot(PlayerCharacter.FirstBagSlot, -1) < nCount + 1)
            return 0x1836;
        if (item.IsSpecialty)
            return 0x1850;

        TradeItem entry = new() { Slot = bySlot, DBID = item.ID64 };
        trade.AddItem(dwID, entry, out byIndex);
        if (byIndex == 0xFF || byIndex >= TradeInfo.MaxItems)
            Diagnostics.AssertFail("CTradeMgr::AddTradeItem: index " + byIndex);
        wResult = SendSideItems(trade, dwID, 1);
        if (wResult != TradeError.Ok)
        {
            trade.RemoveItem(dwID, byIndex, out _);
            byIndex = 0xFF;
            return wResult;
        }
        uint dwData = unchecked((uint)item.Record.Data);
        game.Services.Log.LogItem(pc, null, 54, bySlot, byIndex, dwData, 0, null, null, 0);
        item.ItemLock = 1;
        return TradeError.Ok;
    }

    /// <summary>
    /// CTradeMgr::RemoveTradeItem: the item of the index leaves the player's side; the side's
    /// items go to its player (mode 1) and the item log row 55 follows. 1 or the error.
    /// </summary>
    public ushort RemoveTradeItem(PlayerCharacter pc, byte byIndex)
    {
        if (byIndex == 0xFF)
            Diagnostics.AssertFail("CTradeMgr::RemoveTradeItem: index 0xFF");
        uint dwID = pc.GameID;
        ushort wResult = FindTrade(pc, out TradeInfo? trade);
        if (wResult != TradeError.Ok)
            return wResult;
        if (trade!.Step != 2)
            return TradeError.WrongStep;
        if (trade.FindSide(pc.GameID)!.Step != 2)
            return TradeError.WrongStep;

        int nCount = trade.GetItemCount(dwID);
        if (nCount == 0)
            return 0x1824;
        if (byIndex >= nCount || byIndex >= TradeInfo.MaxItems)
            return StorageError.BadSlot;
        uint dwOtherID = trade.Sides[0].ID == dwID ? trade.Sides[1].ID : trade.Sides[0].ID;
        if (dwOtherID == 0)
            Diagnostics.AssertFail("CTradeMgr::RemoveTradeItem: other side");
        if (game.FindObject(dwOtherID) == null)
            return TradeError.OtherGone;
        if (!trade.RemoveItem(dwID, byIndex, out long nDBID))
            return StorageError.NoItem;

        InventoryItem? item = pc.Inventory.FindItemByDBID(nDBID);
        if (item == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Invalid Item GID is detected. OwnerGID[{dwID}] | ItemGID[{nDBID}]");
            return StorageError.NoItem;
        }
        // The lock stays: SetTradeID protected every item of the inventory from the penalty drop
        // until the trade ends (the original 0x480DA8 .. 0x480DD9 does not touch it).
        uint dwRefID = unchecked((uint)item.Record.RefItemID);
        byte bySlot = pc.Inventory.FindItemSlot(item);
        wResult = SendSideItems(trade, dwID, 1);
        if (wResult != TradeError.Ok)
            return wResult;
        game.Services.Log.LogItem(pc, null, 55, bySlot, byIndex, 0, dwRefID, null, null, 0);
        return TradeError.Ok;
    }

    /// <summary>
    /// CTradeMgr::SetTradeGold: the gold of the player's side (1 .. 1,000,000,000, at most his
    /// gold); the item log row 56. 1 or the error.
    /// </summary>
    public ushort SetTradeGold(PlayerCharacter pc, long nGold)
    {
        if (nGold <= 0)
            return StorageError.BadCount;
        if (nGold > 1000000000)
            return 2;
        uint dwID = pc.GameID;
        ushort wResult = FindTrade(pc, out TradeInfo? trade);
        if (wResult != TradeError.Ok)
            return wResult;
        if (trade!.Step != 2 || trade.FindSide(pc.GameID)!.Step != 2)
            return TradeError.WrongStep;
        uint dwOtherID = trade.Sides[0].ID == dwID ? trade.Sides[1].ID : trade.Sides[0].ID;
        if (dwOtherID == 0)
            Diagnostics.AssertFail("CTradeMgr::SetTradeGold: other side");
        if (game.FindObject(dwOtherID) == null)
            return TradeError.OtherGone;
        if (nGold > pc.Record.RemainGold)
            return 0x180F;
        trade.SetGold(dwID, nGold);
        game.Services.Log.LogItem(pc, null, 56, 0xFE, 0xFE, 0, nGold, null, null, 0);
        return TradeError.Ok;
    }

    /// <summary>
    /// CTradeMgr::SendSideItems: 0x308C {side ID, count, per item [the slot for the side's own
    /// player] the index and the item (mode 1)} of the player's side; mode 1 only to the side's
    /// own player, mode 0 to both. The items are resolved by DBID first.
    /// </summary>
    public ushort SendSideItems(TradeInfo trade, uint dwID, int nMode)
    {
        int nSide = 0;
        while (trade.Sides[nSide].ID != dwID)
        {
            if (++nSide >= 2)
            {
                Diagnostics.AssertFail("CTradeMgr::SendSideItems: no side");
                return 2;
            }
        }
        TradeSide side = trade.Sides[nSide];
        if (game.FindPlayerByGameID(dwID) is not { } owner)
            return TradeError.OtherGone;
        ItemStorage inventory = owner.Inventory;
        List<InventoryItem> items = [];
        foreach (TradeItem entry in side.Items)
        {
            InventoryItem? item = inventory.FindItemByDBID(entry.DBID);
            if (item == null || item.Record.RefObj == null || items.Count >= TradeInfo.MaxItems)
                return StorageError.NoItem;
            items.Add(item);
        }
        for (int i = 0; i < 2; ++i)
        {
            if (game.FindPlayerByGameID(trade.Sides[i].ID) is not { } pc)
                return TradeError.OtherGone;
            if (nMode != 1 || trade.Sides[i].ID == dwID)
            {
                if (pc.AllocClientMsg(TradeOpcodes.TradeItems) is { } msg)
                {
                    WriteItems(msg, side, pc.GameID == dwID, inventory, items);
                    pc.SendClientMsg(msg);
                }
            }
        }
        return TradeError.Ok;
    }

    /// <summary>
    /// TRADE_SIDE::WriteItems (sub_47EF00): the ID, the item count and per item the inventory
    /// slot (only with <paramref name="bWithSlot"/>), the index and the item (mode 1).
    /// </summary>
    private static void WriteItems(Msg msg, TradeSide side, bool bWithSlot, ItemStorage inventory, List<InventoryItem> items)
    {
        msg.WriteUInt32(side.ID).WriteByte((byte)items.Count);
        byte byIndex = 0;
        foreach (InventoryItem item in items)
        {
            byte bySlot = inventory.FindItemSlot(item);
            if (bWithSlot)
                msg.WriteByte(bySlot);
            msg.WriteByte(byIndex++);
            WriteItem(msg, item);
        }
    }

    /// <summary>CGObj::WriteToStream (mode 1) of the item through the shared stream into the message.</summary>
    internal static void WriteItem(Msg msg, InventoryItem item)
    {
        ServerCommon.Util.ByteStream stream = new(0x1000);
        item.Write(stream, 1);
        msg.WriteBytes(stream.Data);
    }
}
