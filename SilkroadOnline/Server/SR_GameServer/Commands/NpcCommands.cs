using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The NPC requests of a player (PC_MSG_TABLE_INIT, GObjPC_MsgHandler.cpp): the selection 0x7045,
/// the talk 0x7046 and its end 0x704B (this file), the chest 0x703C (NpcCommands.Services.cs) and
/// the designate request 0x7059 (NpcCommands.Teleport.cs).
/// </summary>
public static partial class NpcCommands
{
    /// <summary>MSG_SELECT_ACK.</summary>
    public const ushort MsgSelectAck = 0xB045;
    /// <summary>SELECT_ERR_TARGET.</summary>
    public const ushort SelectErrorTarget = 3;
    /// <summary>The refusal of a siege structure that cannot be selected (level 0 or a state).</summary>
    public const ushort SelectErrorSiegeStruct = 0x6008;
    /// <summary>The range of the selection of a character (0x140; a monster 0x38E).</summary>
    public const int SelectRange = 0x140, SelectRangeMonster = 0x38E;

    /// <summary>Registers the NPC requests of the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(0x7045, OnWorldSelectRequest);
        table.RegisterPlayer(0x7046, OnNpcTalkRequest);
        table.RegisterPlayer(0x704B, OnCloseNpcRequest);
        table.RegisterPlayer(0x703C, OnChestRequest);
        table.RegisterPlayer(0x7059, OnDesignateRequest);
    }

    /// <summary>SendSelectError (GObjPC_MsgHandler.cpp:1225): the rest is skipped, error 3.</summary>
    private static void SendSelectError(PlayerCharacter player, Msg msg)
    {
        msg.SkipRemaining();
        player.SendError(MsgSelectAck, SelectErrorTarget);
    }

    /// <summary>
    /// CGObjPC::OnWorldSelectReq (0x7045, 0x50FE50): the object of the ID is selected by the world
    /// controller of the player (slot 13); an unknown ID answers error 3. Every controller forwards
    /// to CGObjPC::SelectObject (CWorldContextController::ForwardSelectObject).
    /// </summary>
    private static void OnWorldSelectRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwID = msg.ReadUInt32();
        if (game.FindObject(dwID) is not { } obj)
        {
            SendSelectError(player, msg);
            return;
        }
        player.Controller.SelectObject(game, player, obj);
    }

    /// <summary>
    /// CGObjPC::SelectObject (sub_52B040): a player in a state other than 0 (state 1 with a trade
    /// excepted) or with a forced target other than the object gets error 3. FindTarget (no filter)
    /// failing answers {2, result}; otherwise {1, ID}, the data of a teleport gate
    /// (<see cref="WriteTeleportGateData"/>), then for a character or structure its interactions (a
    /// character that is not a pet is observed: relation 0, mask 2, range 320, a monster 910), the
    /// fortress tax rate WORD of an object of a fortress and the trader's safe trade state; any other
    /// object (a ground item) adds {2, result} after {1, ID}, as the original does.
    /// </summary>
    /// <remarks>
    /// The event 28 handlers are those of the battle arena and flag worlds
    /// (<see cref="World.IWorldEventHooks.OnSelectObject"/>; 3 refuses with error 3).
    /// A siege structure of type 4 / 5 at level 0 or of type 3 in a state refuses with 0x6008.
    /// The abnormal status 9 of the player (SELECT_BLOCKING_STATUS) refuses selecting its caster
    /// (GObjPC_2.cpp:519).
    /// </remarks>
    public static void SelectObject(Game game, PlayerCharacter player, GameObject obj)
    {
        byte byState = player.StallState;
        if (byState != 0 && (byState != 1 || player.TradeID == 0))
        {
            player.SendError(MsgSelectAck, SelectErrorTarget);
            return;
        }
        if (player.SkillBlock.HitmBuff is { } forced && forced.Data.CasterID != obj.GameID)
        {
            player.SendError(MsgSelectAck, SelectErrorTarget);
            return;
        }
        // SELECT_BLOCKING_STATUS (9): the caster of the status cannot be selected.
        if ((player.Abnormal.Mask & (1u << CombatCommands.SelectBlockingStatus)) != 0
            && game.FindObject(player.Abnormal[CombatCommands.SelectBlockingStatus].CasterID) == obj)
        {
            player.SendError(MsgSelectAck, SelectErrorTarget);
            return;
        }
        // The select event 28 of kind 0 {player, object}: a handler answering 3 refuses the select
        // (the player's handlers, then the battle arena / flag world's).
        if ((!player.IsEventBlocked(Events.GameEvents.KindBefore, Events.GameEvents.SelectObject)
             && player.FireEvent(Events.GameEvents.KindBefore, Events.GameEvents.SelectObject,
                                 new Events.GameEventArg().WriteObject(player).WriteObject(obj)) == Events.GameEvents.Handled)
            || (player.World is JmxVsro.GameServer.World.IWorldEventHooks hooks && hooks.OnSelectObject(game, player, obj) == 3))
        {
            player.SendError(MsgSelectAck, SelectErrorTarget);
            return;
        }
        if (player.AllocClientMsg(MsgSelectAck) is not { } ack)
            return;
        ushort wResult = player.FindTargetObject(game, obj.GameID, 0, out GameObject? target);
        if (wResult != FindTargetResult.Ok || target == null)
        {
            ack.WriteByte(2);
            ack.WriteUInt16(wResult);
            player.SendClientMsg(ack);
            return;
        }
        // A siege structure of type 4 / 5 still at level 0, or of type 3 in a state, refuses.
        if (target.IsSiegeStructOfType(4) || target.IsSiegeStructOfType(5))
        {
            if (target is CharacterObject { Level: 0 })
            {
                player.SendError(MsgSelectAck, SelectErrorSiegeStruct);
                return;
            }
        }
        else if (target.IsSiegeStructOfType(3) && target is Objects.Siege.SiegeStructObject { State: not 0 })
        {
            player.SendError(MsgSelectAck, SelectErrorSiegeStruct);
            return;
        }
        ack.WriteByte(1);
        ack.WriteUInt32(target.GameID);
        if (target.IsStruct && RefTypeID.Is(target.TypeID, 0, 4, 1) && !WriteTeleportGateData(game, player, target, ack))
        {
            player.SendError(MsgSelectAck, SelectErrorTarget);
            return;
        }
        if (target.IsChar || target.IsStruct)
        {
            player.Relations.DetachFirst(0);
            if (target != player)
            {
                if (target is CharacterObject chr)
                {
                    chr.WriteAvailableInteractions(game, player, ack);
                    if (!chr.IsPet)
                        player.Relations.GetRelation(0)?.Observe(chr, 2, chr.IsMonster ? SelectRangeMonster : SelectRange);
                }
                else
                {
                    target.WriteObjectInteractions(ack);
                }
            }
            if (target.HasFortressID)
                ack.WriteUInt16(target.GetFortressTaxRate(game, 0));
            if (target is CharacterObject trader)
                player.WriteSafeTradeState(game, trader, ack);
        }
        else
        {
            ack.WriteByte(2);
            ack.WriteUInt16(wResult);
        }
        player.SendClientMsg(ack);
    }

    /// <summary>
    /// The teleport gate part of CGObjPC::SelectObject (slot 37 IsTeleportGate, TypeID 4-1):
    /// STORE_TOMB_GATE_IN adds a BYTE (0, 1 from level 100, 2 with QNO_SD_MA_021 achieved, 3 with
    /// QNO_SD_HW_008 achieved); the desert merchant-hunter and thief gates add the WORD counts of the
    /// temple association lists (merchants + hunters, thieves), a teenage shard refusing the thief
    /// gate (false: error 3); INS_TEMPLE_SETH_TELEPORT adds the user count of layer 1 of
    /// INS_TEMPLE_SETH and its WorldMaxUserCount as BYTEs (0, 0 asserted without the world).
    /// </summary>
    private static bool WriteTeleportGateData(Game game, PlayerCharacter player, GameObject gate, Msg ack)
    {
        string codeName = gate.Ref?.CodeName128 ?? string.Empty;
        if (string.Equals(codeName, "STORE_TOMB_GATE_IN", StringComparison.OrdinalIgnoreCase))
        {
            byte byGate = 0;
            if (player.Level >= 100)
                byGate = 1;
            if (player.GetAchievementCountByName(game, "QNO_SD_MA_021") != 0)
                byGate = 2;
            if (player.GetAchievementCountByName(game, "QNO_SD_HW_008") != 0)
                byGate = 3;
            ack.WriteByte(byGate);
        }
        else if (string.Equals(codeName, "STORE_DESERT_MERCHANT_HUNTER_GATE", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(codeName, "STORE_DESERT_THIEF_GATE", StringComparison.OrdinalIgnoreCase))
        {
            if (game.Services.HasMain && game.Services.Main.ShardInfo.Teenage == 1
                && string.Equals(codeName, "STORE_DESERT_THIEF_GATE", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            World.Instances.TempleUsers users = game.Worlds.TempleUsers;
            ack.WriteUInt16(unchecked((ushort)(users.MerchantCount + users.HunterCount)));
            ack.WriteUInt16(unchecked((ushort)users.ThiefCount));
        }
        else if (string.Equals(codeName, "INS_TEMPLE_SETH_TELEPORT", StringComparison.OrdinalIgnoreCase))
        {
            byte byOpen = 0, byValue = 0;
            if (game.Worlds.FindByCodeName("INS_TEMPLE_SETH") is { } world)
            {
                byOpen = unchecked((byte)(world.GetLayer(1)?.Users.Count ?? 0));
                byValue = unchecked((byte)world.Ref.WorldMaxUserCount);
            }
            else
            {
                Diagnostics.AssertFail("CGObjPC::SelectObject: no INS_TEMPLE_SETH");
            }
            ack.WriteByte(byOpen);
            ack.WriteByte(byValue);
        }
        return true;
    }

    /// <summary>
    /// CGObjPC::OnNPCTalkReq (0x7046, 0x510250): the hide buff ends and a moving player stops; a
    /// player in a state or casting is busy (0x1C0B). The ID and the kind are read; the town NPC
    /// in range (filter 0x146) must offer the kind (3 / 5). Kind 1 sends the stock of the NPC's
    /// shop group (3 without one; the job changers refuse some jobs, 0x1C26); kind 35 starts the
    /// open market search. The answer is {1, kind} (10 is sent as 2; 12 adds the byte +0x42405 of
    /// the main process), then the talk state: 5 for kinds 2 and 10, 6 for the others (12 only with
    /// quotations; 35 none).
    /// </summary>
    /// <remarks>
    /// Kind 2 shows the player's first talk menu when the NPC has one, else the NPC raises event 1
    /// with the player; kind 10 raises event 18. Kind 12 renews the trade timed job; an NPC with quotations sends them all
    /// (0x30E0) and the talk state is 6.
    /// </remarks>
    private static void OnNpcTalkRequest(Game game, PlayerCharacter player, Msg msg)
    {
        player.SkillBlock.HideBuff?.End(0);
        if (player.Movement.IsMoving)
            player.StopMove(player.Movement.MoveAngle, true);
        if (player.StallState != 0 || player.IsCasting)
        {
            msg.SkipRemaining();
            player.SendError(NpcTalk.MsgTalkAck, NpcTalk.ErrorBusy);
            return;
        }

        uint dwTargetID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        ushort wResult = player.FindTarget(game, dwTargetID, NpcTalk.NpcTypeFilter, out CharacterObject? target);
        NpcNpcObject? npc = target as NpcNpcObject;
        if (wResult == 1)
        {
            if (npc == null)
                wResult = NpcTalk.ErrorTarget;
            else if (!npc.HasTalkerInteraction(byKind))
                wResult = NpcTalk.ErrorNoInteraction;
            else if (byKind == NpcInteraction.Trade)
                wResult = CheckShopTalk(game, player, npc);
            else if (byKind == NpcInteraction.OpenMarket)
                wResult = game.StartOpenMarketSearch(player);
        }
        if (wResult != 1 || npc == null)
        {
            msg.SkipRemaining();
            player.SendError(NpcTalk.MsgTalkAck, wResult);
            return;
        }

        if (player.AllocClientMsg(NpcTalk.MsgTalkAck) is { } ack)
        {
            ack.WriteByte(1);
            ack.WriteByte(byKind == NpcInteraction.Talk18 ? NpcInteraction.Talk : byKind);
            if (byKind == NpcInteraction.SpecialTrade)
                ack.WriteByte(game.Services.HasMain ? game.Services.Main.ShardInfo.B05 : (byte)0);
            player.SendClientMsg(ack);
        }
        if (byKind == NpcInteraction.SpecialTrade)
            player.RenewTradeTimedJob(game);

        switch (byKind)
        {
            case NpcInteraction.Talk:
                player.SetTalkState(NpcTalk.StateTalk);
                if (npc.IsFirstTalkMenuEnable)
                    player.ShowFirstTalkMenu(game);
                else
                    npc.RaiseEvent2(1, 0, player);
                break;
            case NpcInteraction.Talk18:
                player.SetTalkState(NpcTalk.StateTalk);
                npc.RaiseEvent2(18, 0, player);
                break;
            case NpcInteraction.SpecialTrade:
                if (npc.HasQuotations)
                {
                    npc.SendQuotation(player, null);
                    player.SetTalkState(NpcTalk.StateMenu);
                }
                break;
            case NpcInteraction.OpenMarket:
                break;
            default:
                player.SetTalkState(NpcTalk.StateMenu);
                break;
        }
    }

    // The shop part of OnNPCTalkReq (kind 1): the stock of the NPC's group; the merchant changer
    // refuses the jobs 0 and 2, the thief agent changer the jobs 0, 1 and 3 (0x1C26).
    private static ushort CheckShopTalk(Game game, PlayerCharacter player, NpcNpcObject npc)
    {
        ushort wResult = 1;
        ShopGroup? shop = npc.Shop;
        if (shop != null)
            shop.SendStockInfo(player);
        else
            wResult = NpcTalk.ErrorTarget;
        string code = npc.Ref?.CodeName128 ?? string.Empty;
        byte byType = player.Trijob?.JobType ?? 0;
        bool bRefused = false;
        if (string.Equals(code, "NPC_SD_MERCHANT_CHANGER", StringComparison.Ordinal))
            bRefused = byType is 0 or 2;
        else if (string.Equals(code, "NPC_SD_THIEF_AGENT_CHANGER", StringComparison.Ordinal))
            bRefused = byType <= 1 || byType == 3;
        if (bRefused)
            wResult = NpcTalk.ErrorTrijob;
        return wResult;
    }

    /// <summary>
    /// CGObjPC::OnCloseNPCReq (0x704B, 0x510660): the rest is skipped; the NPC of a talk (state 5)
    /// would hear event 1 (or the menu event); the menu ends (TerminateMenuReq).
    /// </summary>
    /// <remarks>The NPC raises the registration of the player's menu (+0x2028) with 1, or event 1 with the filter 1.</remarks>
    private static void OnCloseNpcRequest(Game game, PlayerCharacter player, Msg msg)
    {
        msg.SkipRemaining();
        if (player.Relations.FirstTarget is { } npc && player.StallState == NpcTalk.StateTalk)
        {
            if (player.Menu.Event is { } registration)
                npc.RaiseEventSingle(registration, 1, player);
            else
                npc.RaiseEvent2(1, 1, player);
        }
        player.TerminateMenuReq(game);
    }
}
