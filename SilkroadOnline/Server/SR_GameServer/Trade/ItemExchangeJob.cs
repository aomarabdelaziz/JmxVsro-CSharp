using System.Globalization;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Trade;

/// <summary>
/// AQ_ItemXChanger (AsyncQuery_ItemXChanger.cpp): the database side of an exchange or a stall
/// sale whose items and gold were already moved in memory (DealIt): one _STRG_MOVEITEM_NEW per
/// item and the gold of every side with gold.
/// </summary>
/// <remarks>
/// Deviation (thread safety): the original's Execute looks the receivers and their items up in
/// the game from the database thread. The port builds the statements in <see cref="Init"/>, on
/// the main thread, from the same receivers and items (they are in the receivers' inventories
/// once DealIt ran), so Execute only runs them; the texts, their order and the checks are the
/// original's.
/// </remarks>
public sealed class ItemExchangeJob(Game game) : OverlapJobLocal
{
    // The steps of Execute in their order: an item call, a gold update, or the log line of a
    // side whose gold cannot be written (negative).
    private readonly record struct Step(string Sql, bool IsItemCall, string? NegativeGold);

    private readonly List<Step> _steps = [];
    private readonly long[] _remainGold = [-1, -1];

    /// <summary>m_Trade: the copy of the trade.</summary>
    public TradeInfo Trade { get; } = new();
    /// <summary>m_nResult: the return value of the last item call.</summary>
    public int Result { get; private set; }

    /// <summary>The statements Execute runs, in order (the item calls and the gold updates).</summary>
    public IEnumerable<string> Statements => _steps.Where(s => s.NegativeGold == null).Select(s => s.Sql);

    private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// AQ_ItemXChanger::Init: the copy of the trade, the gold the sides with gold have now, the
    /// checks of every item (in the receiver's inventory, not an equipment slot, with a DBID); for
    /// the exchange the item log rows 57 / 58 per item and 59 / 60 for the side that pays. False
    /// (logged) when the job cannot run.
    /// </summary>
    public bool Init(TradeInfo source)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        Result = 0;
        source.CopyTo(Trade);

        if ((uint)Trade.Context > TradeContext.Pc4)
        {
            Diagnostics.Log(LogFlags.Fatal, $"unknown trading context usage: {Trade.Context}");
            return false;
        }
        if (Trade.Context is TradeContext.Pc3 or TradeContext.Pc4)
        {
            // The storage update contexts come with the NPC trades of later work.
            Diagnostics.AssertFail("AQ_ItemXChanger::Init: context " + Trade.Context + " is not ported yet");
            return false;
        }

        bool bGold = false;
        int nItems = 0;
        for (int i = 0; i < 2; ++i)
        {
            if (Trade.Sides[i].Gold != 0)
                bGold = true;
            nItems += Trade.Sides[i].Items.Count;
        }
        if (!bGold && nItems == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "nothing to exchange");
            return false;
        }

        for (int i = 0; i < 2; ++i)
        {
            TradeSide side = Trade.Sides[i];
            if (side.CharID == 0)
            {
                Diagnostics.Log(LogFlags.Fatal, "Char DBID of trading participant is 0");
                Diagnostics.AssertFail("AQ_ItemXChanger::Init: CharID 0");
                return false;
            }
            if (game.FindObject(side.ID) is not { } obj)
            {
                Diagnostics.Log(LogFlags.Fatal, "can't find trading participant object");
                Diagnostics.AssertFail("AQ_ItemXChanger::Init: participant gone");
                return false;
            }
            if (side.Gold != 0)
            {
                if (obj is not PlayerCharacter pc)
                    Diagnostics.AssertFail("AQ_ItemXChanger::Init: not a player");
                else
                    _remainGold[i] = pc.Record.RemainGold;
            }
            else
            {
                _remainGold[i] = -1;
            }
        }

        for (int i = 0; i < 2; ++i)
        {
            TradeSide side = Trade.Sides[i];
            PlayerCharacter? receiver = FindReceiver(i);
            foreach (TradeItem entry in side.Items)
            {
                if (receiver == null)
                    return false;
                bool bEquipSlot = entry.Slot < PlayerCharacter.FirstBagSlot || entry.DestSlot < PlayerCharacter.FirstBagSlot;
                if (bEquipSlot)
                {
                    Diagnostics.AssertFail("AQ_ItemXChanger::Init: equipment slot");
                    Diagnostics.Log(LogFlags.Fatal, $"[P2P exchange or Flemarket error] can't trade Equiped Item!! [from: {entry.Slot}, to: {entry.DestSlot}]");
                    return false;
                }
                InventoryItem? item = receiver.Inventory.FindItemByDBID(entry.DBID);
                if (item == null)
                {
                    Diagnostics.AssertFail("AQ_ItemXChanger::Init: item gone");
                    Diagnostics.Log(LogFlags.Fatal, $"[P2P exchange or Flemarket error] given Item is NULL [{receiver.Name}, from: {entry.Slot}, to: {entry.DestSlot}]");
                    return false;
                }
                if (item.ID64 == 0)
                {
                    Diagnostics.AssertFail("AQ_ItemXChanger::Init: DBID 0");
                    Diagnostics.Log(LogFlags.Fatal, $"[P2P trade or Flemarket error] given Item DBID is 0 [char: {receiver.Name}, item: {item.Record.RefObj?.CodeName128} from: {entry.Slot}, to: {entry.DestSlot}]");
                    return false;
                }
            }
        }

        if (Trade.Context == TradeContext.Exchange)
        {
            for (int i = 0; i < 2; ++i)
            {
                TradeSide side = Trade.Sides[i];
                PlayerCharacter? giver = game.FindPlayerByGameID(side.ID);
                PlayerCharacter? receiver = FindReceiver(i);
                if (giver == null || receiver == null)
                    return false;
                foreach (TradeItem entry in side.Items)
                {
                    InventoryItem? item = receiver.Inventory.FindItemByDBID(entry.DBID);
                    if (item == null)
                        return false;
                    LogTradedItem(57, giver, receiver, entry, item);
                    LogTradedItem(58, receiver, giver, entry, item);
                }
                // Exchange stores each player's net gain. Log both sides once from the payer.
                if (side.Gold < 0)
                {
                    game.Services.Log.LogItem(giver, receiver, 59, 0xFE, 0xFE, 0, side.Gold, null, null, 0);
                    game.Services.Log.LogItem(receiver, giver, 60, 0xFE, 0xFE, 0, side.Gold, null, null, 0);
                }
            }
        }
        return BuildSteps();
    }

    // The receiver of the items of side i (the other side's player).
    private PlayerCharacter? FindReceiver(int i) => game.FindPlayerByGameID(Trade.Sides[i == 0 ? 1 : 0].ID);

    // The _LogItem row of a traded item (log operations 57 / 58).
    private void LogTradedItem(byte byOperation, PlayerCharacter pc, PlayerCharacter other, TradeItem entry, InventoryItem item) =>
        game.Services.Log.LogItem(pc, other, byOperation, entry.Slot, entry.DestSlot, 0, unchecked((uint)item.Record.RefItemID), item, null, 0);

    // The statements of AQ_ItemXChanger::Execute in its order: per side its items, then its gold.
    private bool BuildSteps()
    {
        _steps.Clear();
        for (int i = 0; i < 2; ++i)
        {
            TradeSide side = Trade.Sides[i];
            TradeSide other = Trade.Sides[i == 0 ? 1 : 0];
            if (game.FindPlayerByGameID(other.ID) is not { } receiver)
            {
                Diagnostics.AssertFail("AQ_ItemXChanger::Execute: receiver gone");
                return false;
            }
            foreach (TradeItem entry in side.Items)
            {
                InventoryItem? item = receiver.Inventory.FindItemByDBID(entry.DBID);
                if (item == null)
                    return false;
                // Operation 0x26 for the contexts 0 .. 2 (3 / 4 take the storage update's).
                const byte byOperation = 0x26;
                _steps.Add(new Step(Format($"{{?=CALL _STRG_MOVEITEM_NEW ({byOperation}, {0}, {side.CharID}, {other.CharID}, {entry.Slot}, {entry.DestSlot}, {0}, {item.Record.Data}, {0})}}"), true, null));
            }
            if (side.Gold != 0)
            {
                if (_remainGold[i] < 0)
                    _steps.Add(new Step(string.Empty, false, Format($"can't be assigned negative values for remaingold column [CharDBID: {side.CharID}, Gold: {_remainGold[i]}]")));
                else
                    _steps.Add(new Step(Format($"UPDATE _Char SET RemainGold = {_remainGold[i]} WHERE CharID = {side.CharID}"), false, null));
            }
        }
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_ItemXChanger::Execute: the item calls (flag 3, a return value of 0 or less is an
    /// error) and the gold updates; false (logged) at the first error.
    /// </summary>
    public override bool Execute()
    {
        if (Result != 0)
            Diagnostics.AssertFail("AQ_ItemXChanger::Execute: result");
        foreach (Step step in _steps)
        {
            if (step.NegativeGold != null)
            {
                Diagnostics.AssertFail("AQ_ItemXChanger::Execute: negative gold");
                Diagnostics.Log(LogFlags.Fatal, step.NegativeGold);
                continue;
            }
            game.CountQuery();
            if (step.IsItemCall)
            {
                int nResult = game.Services.Queries.ExecuteWithReturnValue(step.Sql, out int nValue);
                if ((nResult & ~1) != 0)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {step.Sql}");
                    return false;
                }
                Result = nValue;
                if (nValue <= 0)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"item exchange stored procedure returns error [{step.Sql}, ret: {nValue}]");
                    return false;
                }
            }
            else
            {
                int nResult = game.Services.Queries.Execute(step.Sql);
                if ((nResult & ~1) != 0)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {step.Sql}");
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>AQ_ItemXChanger::OnPost: both players are held by the job.</summary>
    public void OnPost()
    {
        for (int i = 0; i < 2; ++i)
            game.FindPlayerByGameID(Trade.Sides[i].ID)?.SetAsyncQueryPending(1);
    }

    /// <summary>AQ_ItemXChanger::OnUnpost: both players are let go.</summary>
    public void OnUnpost()
    {
        for (int i = 0; i < 2; ++i)
        {
            if (game.FindPlayerByGameID(Trade.Sides[i].ID) is { } pc && pc.GameID == Trade.Sides[i].ID)
                pc.SetAsyncQueryPending(0);
        }
    }

    /// <summary>
    /// AQ_ItemXChanger::OnComplete: the exchange is done (CTradeMgr::OnExchanged) or the sale
    /// (CFMarketManager::OnSold).
    /// </summary>
    public override bool OnComplete()
    {
        OnUnpost();
        switch (Trade.Context)
        {
            case TradeContext.Exchange:
                game.Trades.OnExchanged(Trade.ContextID);
                return true;
            case TradeContext.FMarketSell:
                game.Stalls.OnSold(Trade.ContextID);
                return true;
            case TradeContext.FMarketBuy:
                game.Stalls.OnBought(Trade.ContextID);
                return true;
            default:
                Diagnostics.AssertFail("AQ_ItemXChanger::OnComplete: context " + Trade.Context);
                return true;
        }
    }

    /// <summary>
    /// AQ_ItemXChanger::OnFail: the exchange closes with 0x1811, the stall with 0x3C2F (a sale)
    /// or 0x3C48 (a purchase).
    /// </summary>
    public override bool OnFail()
    {
        OnUnpost();
        switch (Trade.Context)
        {
            case TradeContext.Exchange:
                game.Trades.CloseTradeSession(0, Trade.ContextID, Protocol.TradeError.Internal);
                return true;
            case TradeContext.FMarketSell:
                game.Stalls.Close(Trade.ContextID, Protocol.FMarketError.CloseSoldOut);
                return true;
            case TradeContext.FMarketBuy:
                game.Stalls.Close(Trade.ContextID, Protocol.FMarketError.CloseBoughtFailed);
                return true;
            default:
                Diagnostics.AssertFail("AQ_ItemXChanger::OnFail: context " + Trade.Context);
                return true;
        }
    }

    /// <summary>AQ_ItemXChanger::ReleaseId: the trade, the result and the gold are reset.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Trade.Reset();
        Result = 0;
        _remainGold[0] = -1;
        _remainGold[1] = -1;
        _steps.Clear();
    }
}
