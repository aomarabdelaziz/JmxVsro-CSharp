using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.ServerCommon.Parties;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The party and party matching requests of a player (GObjPC_MsgHandler.cpp: OnPartyCreateReq
/// 0x7060 .. OnPartyMatchingCancelReq 0x706F).
/// </summary>
public static class PartyCommands
{
    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(PartyOpcodes.CreateReq, OnPartyCreateRequest);
        table.RegisterPlayer(PartyOpcodes.LeaveReq, OnPartyLeaveRequest);
        table.RegisterPlayer(PartyOpcodes.InviteReq, OnPartyInviteRequest);
        table.RegisterPlayer(PartyOpcodes.KickReq, OnPartyKickRequest);
        table.RegisterPlayer(PartyOpcodes.MatchingRegisterReq, OnMatchingRegisterRequest);
        table.RegisterPlayer(PartyOpcodes.MatchingChangeReq, OnMatchingChangeRequest);
        table.RegisterPlayer(PartyOpcodes.MatchingDeleteReq, OnMatchingDeleteRequest);
        table.RegisterPlayer(PartyOpcodes.MatchingListReq, OnMatchingListRequest);
        table.RegisterPlayer(PartyOpcodes.MatchingJoinReq, OnMatchingJoinRequest);
        table.RegisterPlayer(PartyOpcodes.MatchingRelayReq, OnMatchingRelayRequest);
        table.RegisterPlayer(PartyOpcodes.MatchingCancelReq, OnMatchingCancelRequest);
    }

    /// <summary>
    /// CGObjPC::OnPartyCreateReq (0x5143B0; 0x7060 {target game ID, party type}): the master check
    /// (<see cref="PlayerCharacter.CheckPartyMaster"/>), the player itself does nothing, the target
    /// (filter 38) must be a player who may be invited; then the invitation to a new party. A
    /// refusal skips the rest and answers 0xB060 {2, error}.
    /// </summary>
    public static void OnPartyCreateRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = player.CheckPartyMaster();
        if (wResult != 1)
        {
            ExchangeCommands.SendRefused(player, msg, PartyOpcodes.CreateAck, wResult);
            return;
        }
        uint dwTargetID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        if (dwTargetID == player.GameID)
            return;
        wResult = player.FindTarget(game, dwTargetID, PlayerParty.TargetFilter, out CharacterObject? target);
        if (wResult == 1)
        {
            if (target is not PlayerCharacter targetPC)
            {
                wResult = PartyError.Invalid;
            }
            else
            {
                wResult = player.CheckPartyInvitee(game, targetPC);
                if (wResult == 1)
                {
                    wResult = game.Parties.InviteToNewParty(player, targetPC, byType);
                    if (wResult == 1)
                        return;
                }
            }
        }
        ExchangeCommands.SendRefused(player, msg, PartyOpcodes.CreateAck, wResult);
    }

    /// <summary>CGObjPC::OnPartyLeaveReq (0x514530; 0x7061): a player in a party leaves it (mode 2).</summary>
    public static void OnPartyLeaveRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Party == null)
            return;
        player.LeaveParty(game, PlayerParty.LeaveRequested);
    }

    /// <summary>
    /// CGObjPC::OnPartyInviteReq (0x514560; 0x7062 {target game ID}): the master (or any member
    /// of a party with flag 4) invites a player other than itself; a full party 0x2C13 (8
    /// members) / 0x2C14 (4); the target (filter 38) must be a player who may be invited. The
    /// refusals answer 0xB062 {2, error}.
    /// </summary>
    /// <remarks>
    /// The C++ source's fix is kept: a refusal of the party manager answers 0xB062 (the original
    /// used 0xB060).
    /// </remarks>
    public static void OnPartyInviteRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        if (player.Party is not { } party)
            return;
        if (player.JID != party.MasterJID && (party.Type & Party.TypeAnyInvites) == 0)
            return;
        if (dwTargetID == player.GameID)
            return;
        bool bShareExp = (party.Type & Party.TypeShareExp) != 0;
        if (party.MemberCount == (bShareExp ? 8 : 4))
        {
            player.SendError(PartyOpcodes.InviteAck, bShareExp ? PartyError.FullExp : PartyError.Full);
            return;
        }
        ushort wResult = player.FindTarget(game, dwTargetID, PlayerParty.TargetFilter, out CharacterObject? target);
        if (wResult == 1 && target is not PlayerCharacter)
            wResult = PartyError.Invalid;
        if (wResult == 1)
            wResult = player.CheckPartyInvitee(game, (PlayerCharacter)target!);
        if (wResult != 1)
        {
            player.SendError(PartyOpcodes.InviteAck, wResult);
            return;
        }
        wResult = game.Parties.InviteToParty(player, (PlayerCharacter)target!, party.Type);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, PartyOpcodes.InviteAck, wResult);
    }

    /// <summary>CGObjPC::OnPartyKickReq (0x5146D0; 0x7063 {JID}): the master removes another member (mode 4).</summary>
    public static void OnPartyKickRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        if (player.Party is not { } party || player.JID != party.MasterJID || dwJID == player.JID)
            return;
        game.Parties.RemoveMember(dwJID, party, PlayerParty.LeaveKicked);
    }

    /// <summary>CGObjPC::OnPartyMatchingRegisterReq (0x514750; 0x7069): a matching entry; a refusal answers 0xB069.</summary>
    public static void OnMatchingRegisterRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.Parties.RequestMatchingRegister(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, PartyOpcodes.MatchingRegisterAck, wResult);
    }

    /// <summary>CGObjPC::OnPartyMatchingChangeReq (0x5147C0; 0x706A): the entry changes; a refusal answers 0xB06A.</summary>
    public static void OnMatchingChangeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.Parties.RequestMatchingChange(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, PartyOpcodes.MatchingChangeAck, wResult);
    }

    /// <summary>CGObjPC::OnPartyMatchingDeleteReq (0x514810; 0x706B): the entry is deleted; a refusal answers 0xB06B.</summary>
    public static void OnMatchingDeleteRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.Parties.RequestMatchingDelete(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, PartyOpcodes.MatchingDeleteAck, wResult);
    }

    /// <summary>CGObjPC::OnPartyMatchingReqA (0x514860; 0x706C): a page of the matching list; a refusal answers 0xB06C.</summary>
    public static void OnMatchingListRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.Parties.RequestMatchingList(msg, player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, PartyOpcodes.MatchingListAck, wResult);
    }

    /// <summary>CGObjPC::OnPartyMatchingReqB (0x5148B0; 0x706D): the request to join a matching entry; a refusal answers 0xB06D.</summary>
    public static void OnMatchingJoinRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.Parties.RequestMatchingJoin(msg, player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, PartyOpcodes.MatchingJoinAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnPartyMatchingRelayReq (0x514900; 0x706E {DWORD, DWORD, BYTE with info, ...}):
    /// the master's answer to a join request goes to the shard manager (0xBC00 with 0xB06D). A
    /// player in a party relays it as it is; one without a party relays the two DWORDs, the BYTE,
    /// with info 1 its member info (all parts; the member is cleared, the player keeps its state)
    /// and the rest.
    /// </summary>
    public static void OnMatchingRelayRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.PartyID != 0)
        {
            game.Parties.SendBC00(msg, PartyOpcodes.MatchingJoinAck);
            return;
        }
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        byte byWithInfo = msg.ReadByte();
        Msg relay = new(msg.Opcode);
        relay.WriteUInt32(dw1).WriteUInt32(dw2).WriteByte(byWithInfo);
        if (byWithInfo == 1)
        {
            PartyMember member = PartyMember.FromPlayer(player);
            member.Info.Write(relay, PartyMemberFields.All);
            member.Clear();
        }
        if (msg.UnreadSize != 0)
        {
            relay.WriteBytes(msg.UnreadSpan);
            msg.SkipRemaining();
        }
        game.Parties.SendBC00(relay, PartyOpcodes.MatchingJoinAck);
    }

    /// <summary>
    /// CGObjPC::OnPartyMatchingCancelReq (0x514AF0; 0x706F): a player without a party in party
    /// state 4 (a matching entry) goes back to 0 without its matching ID. No answer.
    /// </summary>
    public static void OnMatchingCancelRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.PartyID != 0 || player.PartyState != PlayerParty.StateMatching)
            return;
        player.PartyState = PlayerParty.StateNone;
        player.PartyMatchingID = 0;
    }
}
