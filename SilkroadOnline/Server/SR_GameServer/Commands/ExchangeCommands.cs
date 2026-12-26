using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Trade;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The exchange requests of a player and the answer to a wait-response question
/// (GObjPC_MsgHandler.cpp: OnTradeReq ... OnTradeCancelReq, OnOverlappedJobResultReq).
/// </summary>
public static class ExchangeCommands
{
    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(TradeOpcodes.JobResultReq, OnJobResultRequest);
        table.RegisterPlayer(TradeOpcodes.TradeReq, OnTradeRequest);
        table.RegisterPlayer(TradeOpcodes.TradeConfirmReq, OnTradeConfirmRequest);
        table.RegisterPlayer(TradeOpcodes.TradeExchangeReq, OnTradeExchangeRequest);
        table.RegisterPlayer(TradeOpcodes.TradeCancelReq, OnTradeCancelRequest);
    }

    /// <summary>SendOk (GObjPC_MsgHandler.cpp:672): the answer {1}.</summary>
    internal static void SendOk(PlayerCharacter pc, ushort wOpcode)
    {
        if (pc.AllocClientMsg(wOpcode) is not { } ack)
            return;
        ack.WriteByte(1);
        pc.SendClientMsg(ack);
    }

    /// <summary>SendRefused (GObjPC_MsgHandler.cpp:345): the rest of the request is skipped, then {2, error}.</summary>
    internal static void SendRefused(PlayerCharacter pc, Msg msg, ushort wOpcode, ushort wError)
    {
        msg.SkipRemaining();
        pc.SendError(wOpcode, wError);
    }

    /// <summary>
    /// CGObjPC::OnOverlappedJobResultReq (0x5157F0; 0x7080): the answer to the player's
    /// transaction (COverlappedJobMgr::OnJobResult under his game ID).
    /// </summary>
    public static void OnJobResultRequest(Game game, PlayerCharacter player, Msg msg) =>
        game.Transactions.OnJobResult(player.GameID, msg);

    /// <summary>
    /// CGObjPC::OnTradeReq (0x5154E0; 0x7081 {target ID}): the exchange invitation. A blocked chat
    /// skips it; the trade quest block, the player itself, a target that is no player, a player who
    /// may not trade (0x181D / 0x1833) and a distance of 320 or more (4) are refused. A player in a
    /// trade with the same target does nothing; another trade is cancelled first.
    /// </summary>
    public static void OnTradeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(1))
        {
            msg.SkipRemaining();
            return;
        }
        if (player.IsQuestBlocked(PlayerCharacter.QuestBlockTrade))
        {
            SendRefused(player, msg, TradeOpcodes.TradeRequestAck, TradeError.Blocked);
            return;
        }
        player.StopActions(game.SkillEngine);
        uint dwTargetID = msg.ReadUInt32();
        if (dwTargetID == player.GameID)
        {
            SendRefused(player, msg, TradeOpcodes.TradeRequestAck, 3);
            return;
        }
        if (game.FindPlayerByGameID(dwTargetID) is not { } target)
        {
            SendRefused(player, msg, TradeOpcodes.TradeRequestAck, 3);
            return;
        }
        if (!player.CanStartTrade())
        {
            if (player.LifeState != 1 || player.State[PlayerStateByte.State07] == 1)
            {
                SendRefused(player, msg, TradeOpcodes.TradeRequestAck, TradeError.Cannot);
                return;
            }
            byte byState = player.StallState;
            if (byState is 2 or 7)
            {
                SendRefused(player, msg, TradeOpcodes.TradeRequestAck, TradeError.Stall);
                return;
            }
            if (byState != 1)
            {
                SendRefused(player, msg, TradeOpcodes.TradeRequestAck, TradeError.Cannot);
                return;
            }
            // A trade is running already: with the same player nothing happens, another trade is
            // cancelled first (its answer read from a message of its own).
            if (player.TradeID == 0)
                Util.Diagnostics.AssertFail("CGObjPC::OnTradeReq: no trade ID");
            if (game.Trades.IsParticipant(player.TradeID, dwTargetID))
                return;
            OnTradeCancelRequest(game, player, new Msg(TradeOpcodes.TradeCancelReq));
        }

        if (!(TradeManager.Distance(target, player) < TradeManager.MaxDistance))
        {
            SendRefused(player, msg, TradeOpcodes.TradeRequestAck, 4);
            return;
        }
        ushort wResult = game.Trades.OpenTradeSession(player, dwTargetID, out _);
        if (wResult != TradeError.Ok)
            SendRefused(player, msg, TradeOpcodes.TradeRequestAck, wResult);
    }

    /// <summary>CGObjPC::OnTradeConfirmReq (0x515820; 0x7082): the player stops and confirms.</summary>
    public static void OnTradeConfirmRequest(Game game, PlayerCharacter player, Msg msg)
    {
        player.StopActions(game.SkillEngine);
        ushort wResult = game.Trades.ConfirmTrade(player);
        FinishTradeStep(game, player, msg, TradeOpcodes.TradeConfirmAck, wResult);
    }

    /// <summary>CGObjPC::OnTradeExchangeReq (0x5158F0; 0x7083): the player stops and agrees to the exchange.</summary>
    public static void OnTradeExchangeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        player.StopActions(game.SkillEngine);
        ushort wResult = game.Trades.Exchange(player);
        FinishTradeStep(game, player, msg, TradeOpcodes.TradeExchangeAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnTradeCancelReq (0x5159C0; 0x7084): the player's trade closes (0x182C); {1} when
    /// it did, else the error of CloseTradeSession.
    /// </summary>
    public static void OnTradeCancelRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.Trades.CloseTradeSession(player.GameID, player.TradeID, TradeError.Cancelled);
        if (wResult == TradeError.Ok)
            SendOk(player, TradeOpcodes.TradeCancelAck);
        else
            SendRefused(player, msg, TradeOpcodes.TradeCancelAck, wResult);
    }

    /// <summary>
    /// CGObjPC::FinishTradeStep: {1} or the refusal; a result that ends the trade closes it.
    /// </summary>
    private static void FinishTradeStep(Game game, PlayerCharacter player, Msg msg, ushort wAck, ushort wResult)
    {
        if (wResult == TradeError.Ok)
            SendOk(player, wAck);
        else
            SendRefused(player, msg, wAck, wResult);
        if (PlayerCharacter.IsTradeCloseError(wResult))
            game.Trades.CloseTradeSession(player.GameID, player.TradeID, wResult);
    }
}
