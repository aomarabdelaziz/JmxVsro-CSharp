using OpenVSRO.ServerCommon.Parties;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Parties;

/// <summary>The party requests of the game servers (0x7866 subtypes 0 and 2, 0x3864 subtypes 3, 6 and 7).</summary>
public sealed partial class PartyManager
{
    /// <summary>
    /// CPartyManager::OnPartyRequest (OnMsg_7866, 0x44ec50): {BYTE subtype, ...}: 0 create, 2 join,
    /// 10..13 the matching board; another subtype asserts.
    /// </summary>
    public void OnPartyRequest(Msg msg)
    {
        byte bySubType = msg.ReadByte();
        switch (bySubType)
        {
            case PartyRequestTypes.Create:
                OnCreateParty(msg);
                break;
            case PartyRequestTypes.Join:
                OnJoinParty(msg);
                break;
            case PartyRequestTypes.RegisterMatch:
                OnRegisterPartyMatch(msg);
                break;
            case PartyRequestTypes.ModifyMatch:
                OnModifyPartyMatch(msg);
                break;
            case PartyRequestTypes.DeleteMatch:
                OnDeletePartyMatch(msg);
                break;
            case PartyRequestTypes.MatchList:
                OnPartyMatchList(msg);
                break;
            default:
                Diagnostics.AssertFail($"CPartyManager::OnPartyRequest: subtype {bySubType}");
                break;
        }
    }

    /// <summary>
    /// CPartyManager::OnCreateParty (0x44ed70): {request, BYTE type, master info, invitee info}.
    /// Both users online, without party, of compatible types; a master with a matching entry needs
    /// his own entry of the same type (a stale entry ID is cleared, 0x2C1C). Success: {request,
    /// 1, party} and 0x3864 {8, party} to the other game servers; the entry gets the party.
    /// Failure: {request, 2, WORD code}.
    /// </summary>
    private void OnCreateParty(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        byte byMatchType = msg.ReadByte();
        ushort wResult;

        PartyMemberInfo infoMaster = new();
        PartyMemberInfo infoInvitee = new();
        infoMaster.Read(msg);
        infoInvitee.Read(msg);
        User? master = Users.FindUserByJID(infoMaster.ID);
        User? invitee = Users.FindUserByJID(infoInvitee.ID);
        PartyRegData? listing = master != null ? FindMatchEntry(master.MatchEntryID) : null;
        if (master == null || invitee == null)
        {
            wResult = PartyResults.NoUser;
        }
        else if (master.PartyMember.PartyID != 0)
        {
            wResult = PartyResults.AlreadyInParty;
        }
        else if (invitee.PartyMember.PartyID != 0)
        {
            wResult = PartyResults.TargetInParty;
        }
        else if (!Party.IsCompatibleType(infoMaster.PartyType, infoInvitee.PartyType))
        {
            wResult = PartyResults.Type;
        }
        else if (master.MatchEntryID != 0 && (listing == null || listing.MasterJID != master.JID))
        {
            master.MatchEntryID = 0;
            wResult = PartyResults.NoMatchEntry;
        }
        else if (listing != null && listing.PartyType != byMatchType)
        {
            wResult = PartyResults.MatchType;
        }
        else
        {
            master.PartyMember.CopyFrom(infoMaster);
            invitee.PartyMember.CopyFrom(infoInvitee);
            Party? party = CreateParty(master, invitee, byMatchType, out wResult);
            if (wResult == PartyResults.Ok && party != null)
            {
                if (listing != null)
                {
                    listing.Party = party;
                    listing.PartyID = party.ID;
                    RebuildMatchListCache();
                }
                Send(dwSessionID, PartyMessages.ReplyOk(dwRequestID, party.ID));
                Msg notify = PartyMessages.Notify(PartyNotifyTypes.Created);
                party.WriteToMsg(notify);
                Broadcast(notify, dwSessionID);
                return;
            }
        }

        msg.SkipRemaining();
        Send(dwSessionID, PartyMessages.ReplyError(dwRequestID, wResult));
    }

    /// <summary>
    /// CPartyManager::OnJoinParty (0x44f130): {request, party, member info}: the user joins the
    /// party (compatible type with the master, online, without matching entry, room). Success:
    /// {request, 1}, 0x3864 {2, party, member} to every game server (the board is rebuilt when
    /// the master has an entry). Failure: {request, 2, WORD code}.
    /// </summary>
    private void OnJoinParty(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwPartyID = msg.ReadUInt32();
        ushort wResult;

        Party? party = FindParty(dwPartyID);
        if (party == null)
        {
            wResult = PartyResults.NoParty;
        }
        else
        {
            PartyMemberInfo info = new();
            info.Read(msg);
            User? master = party.FindMemberByJID(party.MasterJID);
            User? user = null;
            if (master == null)
            {
                wResult = PartyResults.NoParty;
            }
            else if (!Party.IsCompatibleType(master.PartyMember.PartyType, info.PartyType))
            {
                wResult = PartyResults.Type;
            }
            else if ((user = Users.FindUserByJID(info.ID)) == null)
            {
                wResult = PartyResults.NoUser;
            }
            else if (user.MatchEntryID != 0)
            {
                wResult = PartyResults.HasMatchEntry;
            }
            else
            {
                wResult = party.AddMember(user);
                if (wResult == PartyResults.Ok)
                {
                    info.PartyID = party.ID;
                    user.PartyMember.CopyFrom(info);
                    master = party.FindMemberByJID(party.MasterJID);
                    if (master == null)
                        Diagnostics.AssertFail("CPartyManager::OnJoinParty: no master");
                    else if (master.MatchEntryID != 0)
                        RebuildMatchListCache();
                    Send(dwSessionID, PartyMessages.Reply(dwRequestID).WriteByte(1));
                    Broadcast(PartyMessages.MemberJoined(PartyNotifyTypes.MemberJoined, dwPartyID, info), 0);
                    return;
                }
            }
        }

        msg.SkipRemaining();
        Send(dwSessionID, PartyMessages.ReplyError(dwRequestID, wResult));
    }

    /// <summary>
    /// CPartyManager::OnPartyNotify (OnMsg_3864, 0x44f3f0): {BYTE subtype, ...}: 3 leave, 6 member
    /// info, 7 relay; another subtype asserts. The rest of the message is dropped.
    /// </summary>
    public void OnPartyNotify(Msg msg)
    {
        byte bySubType = msg.ReadByte();
        switch (bySubType)
        {
            case PartyNotifyTypes.MemberLeft:
                OnLeaveParty(msg);
                break;
            case PartyNotifyTypes.MemberInfo:
                OnPartyInfoRequest(msg);
                break;
            case PartyNotifyTypes.Relay:
                OnPartyNotifyRelay(msg);
                break;
            default:
                Diagnostics.AssertFail($"CPartyManager::OnPartyNotify: subtype {bySubType}");
                break;
        }
        msg.SkipRemaining();
    }

    /// <summary>CPartyManager::OnPartyInfoRequest (0x44f490): {party, JID, member info} of a known party.</summary>
    private void OnPartyInfoRequest(Msg msg)
    {
        uint dwPartyID = msg.ReadUInt32();
        Party? party = FindParty(dwPartyID);
        if (party != null)
            SendPartyInfo(msg, party);
        msg.SkipRemaining();
    }

    /// <summary>
    /// CPartyManager::SendPartyInfo (0x44e460): {JID, member info}: the member's info is updated
    /// and 0x3864 {6, party, JID, member (the read mask)} goes to every game server.
    /// </summary>
    private void SendPartyInfo(Msg msg, Party party)
    {
        uint dwJID = msg.ReadUInt32();
        User? member = party.FindMemberByJID(dwJID);
        if (member == null)
            return;
        PartyMemberInfo info = member.PartyMember;
        PartyMemberFields mask = info.Read(msg);
        Msg notify = PartyMessages.Notify(PartyNotifyTypes.MemberInfo).WriteUInt32(party.ID).WriteUInt32(dwJID);
        info.Write(notify, mask);
        Broadcast(notify, 0);
    }

    /// <summary>CPartyManager::OnPartyNotifyRelay (0x44e840): {party, string, string} of a known party to every game server (subtype 7).</summary>
    private void OnPartyNotifyRelay(Msg msg)
    {
        uint dwPartyID = msg.ReadUInt32();
        if (FindParty(dwPartyID) == null)
            return;
        string first = msg.ReadString();
        string second = msg.ReadString();
        Broadcast(PartyMessages.Relay(dwPartyID, first, second), 0);
    }

    /// <summary>CPartyManager::OnLeaveParty (0x44f4f0): {party, JID, BYTE reason}.</summary>
    private void OnLeaveParty(Msg msg)
    {
        uint dwPartyID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        RemoveMember(dwPartyID, dwJID, byReason);
    }

    /// <summary>
    /// CPartyManager::RemoveMember (0x44f580): leave, kick or logout (reason 1, CUser::Reset) of a
    /// member. A party of two is disbanded; otherwise 0x3864 {3, party, JID, reason} goes to
    /// every game server, the member leaves (the matching entry moves to the new master) and
    /// the board is rebuilt.
    /// </summary>
    public void RemoveMember(uint dwPartyID, uint dwJID, byte byReason)
    {
        Party? party = FindParty(dwPartyID);
        if (party == null)
            return;
        User? member = party.FindMemberByJID(dwJID);
        if (member == null)
            return;
        if (party.Members.Count <= 2)
        {
            DisbandParty(dwPartyID);
            return;
        }
        Broadcast(PartyMessages.MemberLeft(party.ID, dwJID, byReason), 0);
        party.RemoveMemberAndNotify(member, this);
        RebuildMatchListCache();
    }
}
