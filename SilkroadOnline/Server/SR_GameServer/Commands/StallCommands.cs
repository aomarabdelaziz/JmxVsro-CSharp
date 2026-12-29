using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The stall requests of a player (GObjPC_MsgHandler.cpp: OnFMarketOpenReq ... OnFMarketBuyReq).
/// </summary>
public static class StallCommands
{
    /// <summary>LOG_OP_FMARKET_OPEN: the item log row of an opened stall.</summary>
    public const byte LogOpOpen = 0x46;
    /// <summary>FMARKET_MAX_DISTANCE: how far a visitor may be from the stall.</summary>
    public const float MaxDistance = 100.0f;
    /// <summary>TARGET_FILTER_FMARKET: the TypeID filter of the stall owner (a player).</summary>
    public const uint TargetFilter = 38;
    /// <summary>JOB_STATE_NONE.</summary>
    public const byte JobStateNone = 4;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(TradeOpcodes.FMarketOpenReq, OnFMarketOpenRequest);
        table.RegisterPlayer(TradeOpcodes.FMarketCloseReq, OnFMarketCloseRequest);
        table.RegisterPlayer(TradeOpcodes.FMarketChangeReq, OnFMarketChangeRequest);
        table.RegisterPlayer(TradeOpcodes.FMarketEnterReq, OnFMarketEnterRequest);
        table.RegisterPlayer(TradeOpcodes.FMarketLeaveReq, OnFMarketLeaveRequest);
        table.RegisterPlayer(TradeOpcodes.FMarketBuyReq, OnFMarketBuyRequest);
    }

    /// <summary>
    /// CGObjPC::IsFMarketAllowed: the world controller's IsFreeForJobMode (the port's worlds use the
    /// player's own, see <see cref="PlayerCharacter.IsFreeForJobMode"/>).
    /// </summary>
    private static bool IsFMarketAllowed(PlayerCharacter pc) => pc.IsFreeForJobMode();

    /// <summary>
    /// CGObjPC::OnFMarketOpenReq (0x515F10; 0x70B1 {title}): a blocked chat skips it; the stall quest
    /// block (0x3C32), a world or state without stalls (0x3C16), riding (0x3C34), PK state 2
    /// (0x3C39) and a job suit (0x3C3B) are refused. A sitting player stands up; the stall opens,
    /// the answer is {1} and the item log row 0x46 follows.
    /// </summary>
    public static void OnFMarketOpenRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(1))
        {
            msg.SkipRemaining();
            return;
        }
        if (player.IsQuestBlocked(PlayerCharacter.QuestBlockFMarket))
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketOpenAck, FMarketError.Blocked);
            return;
        }
        if (!IsFMarketAllowed(player))
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketOpenAck, FMarketError.NotHere);
            return;
        }
        if (player.State[PlayerStateByte.Riding] != 0)
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketOpenAck, FMarketError.Riding);
            return;
        }
        if (player.PKState == 2)
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketOpenAck, FMarketError.StatePK);
            return;
        }
        if (player.JobState != JobStateNone)
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketOpenAck, FMarketError.Job);
            return;
        }
        if (player.MotionState == MotionStates.Sitting)
            player.ChangeMotion(MotionStates.Sitting);
        player.StopActions(game.SkillEngine);
        ushort wResult = game.Stalls.Open(player, msg, out FleaMarket? market);
        if (wResult != 1)
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketOpenAck, wResult);
            return;
        }
        player.SetFMarket(market, true);
        ExchangeCommands.SendOk(player, TradeOpcodes.FMarketOpenAck);
        game.Services.Log.LogItem(player, null, LogOpOpen, 0xFF, 0xFF, 0, 0, null, null, 0);
    }

    /// <summary>
    /// CGObjPC::OnFMarketCloseReq (0x516130; 0x70B2): the owner closes his stall (0x3C17) and gets
    /// {1}; a player who owns none gets {2, 0x3C2A}.
    /// </summary>
    public static void OnFMarketCloseRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!player.IsFMarketOwner)
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketCloseAck, FMarketError.Closed);
            return;
        }
        game.CloseOwnFMarket(player, FMarketError.CloseByOwner);
        ExchangeCommands.SendOk(player, TradeOpcodes.FMarketCloseAck);
    }

    /// <summary>
    /// CGObjPC::OnFMarketChangeReq (0x5161B0; 0x70BA): a change of the owner; its answer 0xB0BA goes
    /// to every participant, a refusal to the owner alone.
    /// </summary>
    public static void OnFMarketChangeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!player.IsFMarketOwner)
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketChangeAck, FMarketError.Closed);
            return;
        }
        Msg ans = new(TradeOpcodes.FMarketChangeAck);
        FleaMarket market = player.Stall!;
        ushort wResult = market.OnChangeRequest(msg, ans);
        if (wResult == 1)
        {
            market.BroadcastToParticipants(ans);
            return;
        }
        msg.SkipRemaining();
        player.SendError(TradeOpcodes.FMarketChangeAck, wResult);
    }

    /// <summary>
    /// CGObjChar::FindTarget (GObjChar.cpp:1958) with <see cref="TargetFilter"/>: 0 when there is no
    /// such object, 3 for a TypeID outside the filter or a region not near, 4 beyond the range of
    /// a player (600), else 1.
    /// </summary>
    /// <remarks>
    /// A target player the skill block does not let through (a hide buff) is found only in the
    /// player's party (else 0), as in <see cref="CharacterObject.FindTarget"/>.
    /// </remarks>
    private static ushort FindStallTarget(Game game, PlayerCharacter player, uint dwTargetID, out GameObject? target)
    {
        target = game.FindObject(dwTargetID);
        if (target == null)
            return 0;
        if (target is PlayerCharacter targetPC && !targetPC.LetsThrough(player))
        {
            if (targetPC.Party == null || player.PartyID != targetPC.PartyID)
                return 0;
        }
        if (!MatchesFilter(target.TypeID, TargetFilter))
            return 3;
        if (!RegionId.IsNear(player.Place.Region, target.Place.Region))
            return 3;
        float fRange = target is PlayerCharacter ? 600.0f : 320.0f;
        System.Numerics.Vector3 offset = RegionId.Offset(player.Place.Position, player.Place.Region, target.Place.Position, target.Place.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        if (fRange < (float)Math.Sqrt(fSquare))
            return 4;
        return 1;
    }

    /// <summary>TypeID_MatchFilter (GObjChar.cpp): every TID the filter sets must match.</summary>
    private static bool MatchesFilter(uint dwTypeID, uint dwFilter)
    {
        uint dwTID1 = (uint)(byte)dwFilter >> 2 & 7;
        if (dwTID1 != 0 && ((uint)(byte)dwTypeID >> 2 & 7) != dwTID1)
            return false;
        uint dwTID2 = (uint)(byte)dwFilter >> 5 & 3;
        if (dwTID2 != 0 && ((uint)(byte)dwTypeID >> 5 & 3) != dwTID2)
            return false;
        uint dwTID3 = dwFilter >> 7 & 0xF;
        if (dwTID3 != 0 && (dwTypeID >> 7 & 0xF) != dwTID3)
            return false;
        uint dwTID4 = (uint)(ushort)dwFilter >> 11;
        if (dwTID4 != 0 && (uint)(ushort)dwTypeID >> 11 != dwTID4)
            return false;
        return true;
    }

    /// <summary>
    /// CGObjPC::OnFMarketEnterReq (0x516270; 0x70B3 {owner ID}): a blocked chat skips it; the
    /// stall quest block (0x3C33), a world or state without stalls (0x3C16), a target not found
    /// or too far (FindTarget, beyond 100: 4), not a player (3) or no open stall (0x3C2A) are
    /// refused. The visitor stops, enters and gets {1, the stall data}.
    /// </summary>
    public static void OnFMarketEnterRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(1))
        {
            msg.SkipRemaining();
            return;
        }
        if (player.IsQuestBlocked(PlayerCharacter.QuestBlockFMarket))
        {
            // Not in the original (fix): the entry answer, where the original refuses with the
            // opcode of the open answer.
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketEnterAck, FMarketError.Blocked2);
            return;
        }
        ushort wResult;
        if (!IsFMarketAllowed(player))
        {
            wResult = FMarketError.NotHere;
        }
        else
        {
            uint dwTargetID = msg.ReadUInt32();
            wResult = FindStallTarget(game, player, dwTargetID, out GameObject? target);
            if (wResult == 1)
            {
                System.Numerics.Vector3 offset = RegionId.Offset(player.Place.Position, player.Place.Region, target!.Place.Position, target.Place.Region);
                if (offset.Length() > MaxDistance)
                {
                    wResult = 4;
                }
                else if (target is not PlayerCharacter owner)
                {
                    wResult = 3;
                }
                else if (!owner.IsFMarketOwner || owner.CanEnterFMarket(player) != 1)
                {
                    wResult = FMarketError.Closed;
                }
                else
                {
                    player.StopActions(game.SkillEngine);
                    if (player.StallState != 0 || player.Stall != null)
                        Diagnostics.AssertFail("CGObjPC::OnFMarketEnterReq: in a stall");
                    FleaMarket market = owner.Stall!;
                    wResult = market.AddParticipant(player);
                    if (wResult == 1)
                    {
                        player.SetFMarket(market, false);
                        if (player.AllocClientMsg(TradeOpcodes.FMarketEnterAck) is { } ack)
                        {
                            ack.WriteByte(1);
                            market.WriteInfo(ack, player);
                            player.SendClientMsg(ack);
                        }
                        return;
                    }
                }
            }
        }
        ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketEnterAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnFMarketLeaveReq (0x5164C0; 0x70B5): a visitor leaves and gets {1}; a player who is
    /// no visitor gets {2, 0x3C0F} and is disconnected.
    /// </summary>
    public static void OnFMarketLeaveRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.StallState != FMarketError.StateVisitor)
        {
            player.SendError(TradeOpcodes.FMarketLeaveAck, FMarketError.NotIn);
            game.DisconnectPlayer(player, 4);
            return;
        }
        if (player.Stall == null)
        {
            player.SendError(TradeOpcodes.FMarketLeaveAck, FMarketError.NotIn);
            return;
        }
        game.LeaveFMarket(player);
        ExchangeCommands.SendOk(player, TradeOpcodes.FMarketLeaveAck);
    }

    /// <summary>
    /// CGObjPC::OnFMarketBuyReq (0x516560; 0x70B4 {slot}): a visitor buys the item of the slot; a
    /// refusal is 0xB0B4 {2, error} (0x3C0F without a stall or for the owner).
    /// </summary>
    public static void OnFMarketBuyRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Stall == null || player.IsFMarketOwner)
        {
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketBuyAck, FMarketError.NotIn);
            return;
        }
        byte bySlot = msg.ReadByte();
        ushort wResult = player.Stall.SellFMarketItem(bySlot, player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TradeOpcodes.FMarketBuyAck, wResult);
    }
}
