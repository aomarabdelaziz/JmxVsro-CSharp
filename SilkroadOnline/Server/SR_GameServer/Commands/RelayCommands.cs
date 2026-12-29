using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.CallUser;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The requests of a player the GameServer relays to the shard manager (GObjPC.cpp:
/// RelayRequestB02E 0x702F, RelayRequestB030 0x7031; GObjPC_MsgHandler.cpp: RelayRequest711B
/// 0x711A, RelayRequestB51A 0x751C) and the call NPC check OnCallUserNPCReq (0x7518).
/// </summary>
public static class RelayCommands
{
    /// <summary>The relayed requests (their opcode stays in the relay).</summary>
    public const ushort MsgRelayB02EReq = 0x702F, MsgRelayB030Req = 0x7031, MsgRelay711BReq = 0x711A, MsgRelayB51AReq = 0x751C;
    /// <summary>The opcodes of the 0xBC00 relays to the shard manager.</summary>
    public const ushort RelayOpcodeB02E = 0xB02E, RelayOpcodeB030 = 0xB030, RelayOpcodeB51A = 0xB51A;
    /// <summary>The answer of 0x7031.</summary>
    public const ushort MsgRelayB030Ack = 0xB031;
    /// <summary>The refusal of 0x7031 (a blocked, dead, teleporting, PK, cart or trading player).</summary>
    public const ushort ErrorRelayB030 = 0x18C1;
    /// <summary>The message to the shard manager of 0x711A.</summary>
    public const ushort MsgShard711B = 0x711B;
    /// <summary>The quest block of 0x7031 (QB_IsBlocked (0x20000)).</summary>
    public const uint QuestBlockRelayB030 = 0x20000;

    /// <summary>MSG_CALL_USER_NPC_REQ / MSG_CALL_USER_NPC_ACK: the call NPC check.</summary>
    public const ushort MsgCallUserNpcReq = 0x7518, MsgCallUserNpcAck = 0xB518;
    /// <summary>NPC_INTERACTION_CALL_A: the interaction of the call NPC.</summary>
    public const byte NpcInteractionCallA = 38;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgRelayB02EReq, OnRelayB02ERequest);
        table.RegisterPlayer(MsgRelayB030Req, OnRelayB030Request);
        table.RegisterPlayer(MsgRelay711BReq, OnRelay711BRequest);
        table.RegisterPlayer(MsgCallUserNpcReq, OnCallUserNpcRequest);
        table.RegisterPlayer(MsgRelayB51AReq, OnRelayB51ARequest);
    }

    /// <summary>
    /// CGObjPC::BuildRelay (GObjPC.cpp:1769) with the two DWORDs read first: the relay keeps the
    /// request's opcode and carries {the first DWORD, the JID of the player, the rest of the
    /// request}; the request is read to its end.
    /// </summary>
    private static Msg BuildRelay(PlayerCharacter player, Msg msg)
    {
        uint dwFirst = msg.ReadUInt32();
        msg.ReadUInt32();
        Msg relay = new(msg.Opcode);
        relay.WriteUInt32(dwFirst).WriteUInt32(player.JID);
        relay.WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        return relay;
    }

    /// <summary>
    /// CGObjPC::RelayRequestB02E (sub_4EE090; 0x702F): the request (its second DWORD replaced by
    /// the JID) to the shard manager as 0xBC00 with 0xB02E.
    /// </summary>
    public static void OnRelayB02ERequest(Game game, PlayerCharacter player, Msg msg) =>
        game.Parties.SendBC00(BuildRelay(player, msg), RelayOpcodeB02E);

    /// <summary>
    /// CGObjPC::RelayRequestB030 (sub_4EE1D0; 0x7031): 0xB031 {2, 0x18C1} (the request skipped)
    /// while the player is blocked (quest block 0x20000), dead (life state 2), teleporting, in PK
    /// state 2, with a cart or trading (state byte 6 above 1); otherwise the request goes to the
    /// shard manager as 0xBC00 with 0xB030 (as 0x702F) and 0xB031 {1}.
    /// </summary>
    public static void OnRelayB030Request(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.IsQuestBlocked(QuestBlockRelayB030) || player.LifeState == 2 || player.TeleportState != 0
            || player.State[PlayerStateByte.PK] == 2 || player.CosMgr.HasCart
            || (player.State[PlayerStateByte.Stall] != 0 && player.State[PlayerStateByte.Stall] != 1))
        {
            ExchangeCommands.SendRefused(player, msg, MsgRelayB030Ack, ErrorRelayB030);
            return;
        }
        game.Parties.SendBC00(BuildRelay(player, msg), RelayOpcodeB030);
        if (player.AllocClientMsg(MsgRelayB030Ack) is { } ack)
        {
            ack.WriteByte(1);
            player.SendClientMsg(ack);
        }
    }

    /// <summary>
    /// CGObjPC::RelayRequest711B (0x711A {two bytes}): 0x711B {the JID, the game ID, the two bytes}
    /// to the shard manager.
    /// </summary>
    public static void OnRelay711BRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte by0 = msg.ReadByte();
        byte by1 = msg.ReadByte();
        Msg relay = new(MsgShard711B);
        relay.WriteUInt32(player.JID).WriteUInt32(player.GameID).WriteByte(by0).WriteByte(by1);
        game.ShardManagerSender(relay);
    }

    /// <summary>
    /// CGObjPC::OnCallUserNPCReq (0x7518 {NPC ID}): the NPC the player talks to
    /// (FindInteractionNPC 1) must offer the call interaction 38, else 0xB518 {2, 3} (the rest
    /// skipped); otherwise 0xB518 {1}.
    /// </summary>
    public static void OnCallUserNpcRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwNpcID = msg.ReadUInt32();
        if (player.FindInteractionNPC(game, dwNpcID, out Objects.Npc.NpcNpcObject? npc) != 1 || npc == null
            || !npc.HasInteraction(NpcInteractionCallA))
        {
            ExchangeCommands.SendRefused(player, msg, MsgCallUserNpcAck, CallUserError.Invalid);
            return;
        }
        if (player.AllocClientMsg(MsgCallUserNpcAck) is { } ack)
        {
            ack.WriteByte(1);
            player.SendClientMsg(ack);
        }
    }

    /// <summary>
    /// CGObjPC::RelayRequestB51A (sub_51BF10; 0x751C): as 0x702F, to the shard manager as 0xBC00
    /// with 0xB51A (the party call answers of the shard manager).
    /// </summary>
    public static void OnRelayB51ARequest(Game game, PlayerCharacter player, Msg msg) =>
        game.Parties.SendBC00(BuildRelay(player, msg), RelayOpcodeB51A);
}
