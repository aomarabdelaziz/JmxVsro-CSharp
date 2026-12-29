using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.CallUser;
using JmxVsro.GameServer.Social.Parties;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The party call requests of a player (GObjPC_MsgHandler.cpp: OnPartyCallReq 0x7519,
/// OnPartyCallMemberReq 0x751A).
/// </summary>
public static class CallUserCommands
{
    /// <summary>NPC_INTERACTION_CALL_B: the interaction of the party call NPC.</summary>
    public const byte NpcInteractionCallB = 39;
    /// <summary>TARGET_FILTER_NPC: the filter of the call NPC.</summary>
    public const uint TargetFilterNpc = 0x146;
    /// <summary>PARTY_CALL_RANGE: the range the party call carries.</summary>
    public const float PartyCallRange = 15.0f;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(CallUserOpcodes.PartyCallReq, OnPartyCallRequest);
        table.RegisterPlayer(CallUserOpcodes.PartyCallMemberReq, OnPartyCallMemberRequest);
    }

    /// <summary>CGObjPC::FindCallNPC: the target of the request's DWORD (filter 0x146) is a town NPC with the interaction.</summary>
    private static bool FindCallNPC(Game game, PlayerCharacter pc, Msg msg, byte byInteraction)
    {
        uint dwTargetID = msg.ReadUInt32();
        if (pc.FindTarget(game, dwTargetID, TargetFilterNpc, out CharacterObject? npc) != 1 || npc == null || !npc.IsNpcNpc)
            return false;
        return npc.HasInteraction(byInteraction);
    }

    // The master test of the party call: the master member of the party is the player.
    private static bool IsMaster(Party party, PlayerCharacter pc) =>
        party.GetMemberByJID(party.MasterJID) is { } master && master.JID == pc.JID;

    /// <summary>
    /// CGObjPC::OnPartyCallReq (0x51BB70; 0x7519 {NPC ID}): at a call NPC (3) the master (0x1C34)
    /// of a party (0x1C33) of two or more (2) asks the shard manager: 0x7C00 {JID, 0x7D1B} {the
    /// world and layer, the range 15}.
    /// </summary>
    public static void OnPartyCallRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!FindCallNPC(game, player, msg, NpcInteractionCallB))
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallAck, CallUserError.Invalid);
            return;
        }
        if (player.Party is not { } party)
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallAck, CallUserError.NoParty);
            return;
        }
        if (!IsMaster(party, player))
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallAck, CallUserError.NotMaster);
            return;
        }
        if (party.MemberCount < 2)
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallAck, CallUserError.Failed);
            return;
        }
        Msg transaction = PartyManager.NewMsg7C00(player.JID, CallUserOpcodes.TransactionPartyCall);
        transaction.WriteUInt32(PlayerParty.WorldKey(player));
        transaction.WriteSingle(PartyCallRange);
        game.ShardManagerSender(transaction);
    }

    /// <summary>
    /// CGObjPC::OnPartyCallMemberReq (0x51BD60; 0x751A {JID}): the master of a party calls
    /// another member (3 for himself or no member, 2 for fewer than two (the count's low byte),
    /// 0x1C35 for a member in the same world and layer); the recall request (2 when it fails) and
    /// the char log 0xF4 (0, 0).
    /// </summary>
    public static void OnPartyCallMemberRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        if (player.Party is not { } party)
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallMemberAck, CallUserError.NoParty);
            return;
        }
        if (!IsMaster(party, player))
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallMemberAck, CallUserError.NotMaster);
            return;
        }
        if (player.JID == dwJID)
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallMemberAck, CallUserError.Invalid);
            return;
        }
        if ((byte)party.MemberCount < 2)
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallMemberAck, CallUserError.Failed);
            return;
        }
        if (party.GetMemberByJID(dwJID) is not { } member)
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallMemberAck, CallUserError.Invalid);
            return;
        }
        if (PlayerParty.WorldKey(player) == member.Info.Angle)
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallMemberAck, CallUserError.SameWorld);
            return;
        }
        if (!game.CallUsers.RequestUserRecall(player, dwJID))
        {
            ExchangeCommands.SendRefused(player, msg, CallUserOpcodes.PartyCallMemberAck, CallUserError.Failed);
            return;
        }
        game.Services.Log.LogChar(null, player, 0xF4, 0, 0);
    }
}
