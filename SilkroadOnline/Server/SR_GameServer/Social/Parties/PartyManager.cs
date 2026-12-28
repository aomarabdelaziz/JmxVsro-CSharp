using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Parties;

/// <summary>
/// CPartyManager (Party.cpp; the singleton 0xD6A990): the game server's copies of the parties of
/// its players, kept by the shard manager's notices 0x3864 (<see cref="OnShardMsg"/>), the
/// invitations (the wait-response query types 2 / 3) and the party jobs to the shard manager
/// (<see cref="PartyJob"/>).
/// </summary>
public sealed partial class PartyManager
{
    private readonly Game _game;
    private readonly Dictionary<uint, Party> _parties = [];

    /// <summary>The manager of the game; the invitation queries (types 2 and 3) join its transactions.</summary>
    public PartyManager(Game game)
    {
        _game = game;
        PartyWaitQuery query = new(this);
        game.Transactions.RegisterQuery(WaitResponse.QueryPartyCreate, query);
        game.Transactions.RegisterQuery(WaitResponse.QueryPartyJoin, query);
    }

    /// <summary>The parties of the server.</summary>
    public int Count => _parties.Count;

    /// <summary>CPartyManager::FindParty (sub_5BACD0): the party of the ID, null for none.</summary>
    public Party? FindParty(uint dwPartyID) => _parties.GetValueOrDefault(dwPartyID);

    /// <summary>CPartyManager::NewShardMsg (sub_5BDF50): a 0x3864 {kind} to the shard manager.</summary>
    public static Msg NewShardMsg(byte byKind)
    {
        Msg msg = new(PartyOpcodes.ShardNotice);
        msg.WriteByte(byKind);
        return msg;
    }

    /// <summary>SendPartyJoinedTo (Party.cpp): {1, the player's JID} with the opcode (0xB060 the master, 0xB067 the others).</summary>
    public static void SendJoined(PlayerCharacter pc, ushort wOpcode)
    {
        if (pc.AllocClientMsg(wOpcode) is not { } msg)
            return;
        msg.WriteByte(1).WriteUInt32(pc.JID);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// CPartyManager::DismissParty (sub_5BDF90): the party's members hear of it
    /// (<see cref="Party.NotifyDismiss"/>), the shares go, the party leaves the manager and is
    /// released (its members leave the party).
    /// </summary>
    /// <remarks>
    /// Each member here clears the dungeon key of the instance record he entered last
    /// (<see cref="PlayerCharacter.ClearLastInstanceKey"/>); the master's world gets the party slot
    /// (CGameWorldMgr::Sub5F7400 kind 0).
    /// </remarks>
    public void DismissParty(uint dwPartyID, ushort wReason)
    {
        if (!_parties.TryGetValue(dwPartyID, out Party? party))
            return;
        party.NotifyDismiss(wReason);
        party.ClearShares();
        foreach (PartyMember member in party.Members)
        {
            _game.FindPlayerByJID(member.JID)?.ClearLastInstanceKey(_game);
        }
        if (party.GetMasterPC() is { } master)
            _game.Worlds.OnPartyChange(master.WorldID, 0, dwPartyID);
        _parties.Remove(dwPartyID);
        party.Release();
    }

    /// <summary>
    /// CPartyManager::RejoinParty (sub_5BF150; the player's login): a player still in the member
    /// list of the party gets it back (the party, its info, its shares); otherwise 0x3864 {1,
    /// 0x2C0B} to the player. Nothing for party 0.
    /// </summary>
    public void RejoinParty(uint dwPartyID, PlayerCharacter pc)
    {
        if (dwPartyID == 0)
            return;
        if (FindParty(dwPartyID) is { } party && party.GetMemberByJID(pc.JID) != null)
        {
            pc.SetParty(party);
            party.SendInfoTo(pc);
            party.AddMemberShares(_game, pc);
            return;
        }
        if (pc.AllocClientMsg(PartyOpcodes.ShardNotice) is not { } msg)
            return;
        msg.WriteByte(PartyNotice.Dismiss).WriteUInt16(PartyError.Gone);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// CPartyManager::SendChat (CParty::SendChat, sub_5BB8C0): the party chat goes to the shard
    /// manager: 0x3864 {7, party ID, name, text}.
    /// </summary>
    public void SendChat(Party party, string strName, string strText)
    {
        Msg msg = NewShardMsg(PartyNotice.Chat);
        msg.WriteUInt32(party.ID).WriteString(strName).WriteString(strText);
        _game.ShardManagerSender(msg);
    }

    // -----------------------------------------------------------------------------------------
    // The invitations

    /// <summary>
    /// CPartyManager::InviteToNewParty (sub_5BE280): the question of type 2 (the party type) to
    /// the target; then the inviter's party state 1 (3 from a matching entry) and the target's 1.
    /// 2 when the question does not start (a party of either asserts).
    /// </summary>
    public ushort InviteToNewParty(PlayerCharacter inviter, PlayerCharacter target, byte byType)
    {
        if (inviter.Party != null || target.Party != null)
            Diagnostics.AssertFail("CPartyManager::InviteToNewParty: in a party");
        if (!WaitResponse.Post(_game, WaitResponse.QueryPartyCreate, byType, target, inviter.GameID, 0))
            return 2;
        inviter.PartyState = inviter.PartyState == PlayerParty.StateMatching ? PlayerParty.StateAskingFromMatching : PlayerParty.StateAsking;
        target.PartyState = PlayerParty.StateAsking;
        return 1;
    }

    /// <summary>
    /// CPartyManager::InviteToParty (sub_5BE2F0): the question of type 3 (the party flags, the
    /// party ID as subject) to the target, whose party state becomes 1. 2 when it does not start.
    /// </summary>
    public ushort InviteToParty(PlayerCharacter inviter, PlayerCharacter target, byte byFlags)
    {
        if (target.Party != null)
            Diagnostics.AssertFail("CPartyManager::InviteToParty: the target is in a party");
        if (!WaitResponse.Post(_game, WaitResponse.QueryPartyJoin, byFlags, target, inviter.GameID, inviter.PartyID))
            return 2;
        target.PartyState = PlayerParty.StateAsking;
        return 1;
    }

    /// <summary>
    /// CPartyManager::OnWaitResponse (sub_5BE350): the answer of an invitation. The question's
    /// game IDs find the players. Type 2: no inviter 0x2C0E, no target 3, a target party state
    /// that is not 1 any more 2, a no 0x2C0C, else the create job (2 when it does not start). Type
    /// 3 the same with the join job and 0x2C17 for any answer but 1.
    /// </summary>
    internal void OnWaitResponse(WaitResponse job, byte byAnswer)
    {
        PlayerCharacter? requester = _game.FindObject(job.Requester) as PlayerCharacter;
        PlayerCharacter? target = _game.FindObject(job.Target) as PlayerCharacter;
        switch (job.QueryType)
        {
            case WaitResponse.QueryPartyCreate:
                if (requester == null)
                    SendCreateFailed(job, PartyError.InviterGone, 0);
                else if (target == null)
                    SendCreateFailed(job, PartyError.Invalid, 0);
                else if (target.PartyState != PlayerParty.StateAsking)
                    SendCreateFailed(job, 2, 0);
                else if (byAnswer == 0)
                    SendCreateFailed(job, PartyError.CreateRefused, 0);
                else if (!PostPartyJob(PartyJob.KindCreate, requester, job, target))
                    SendCreateFailed(job, 2, 0);
                return;
            case WaitResponse.QueryPartyJoin:
                if (requester == null)
                    SendJoinFailed(job, PartyError.InviterGone, 0);
                else if (target == null)
                    SendJoinFailed(job, PartyError.Invalid, 0);
                else if (target.PartyState != PlayerParty.StateAsking)
                    SendJoinFailed(job, 2, 0);
                else if (byAnswer != 1)
                    SendJoinFailed(job, PartyError.JoinRefused, 0);
                else if (!PostPartyJob(PartyJob.KindJoin, requester, job, target))
                    SendJoinFailed(job, 2, 0);
                return;
            default:
                Diagnostics.AssertFail("CPartyManager::OnWaitResponse: query type " + job.QueryType);
                return;
        }
    }

    /// <summary>
    /// CPartyManager::PostPartyJob (sub_5BE4F0): the job to the shard manager after a yes, owned by
    /// the requester (kind 0) or the target (kind 2), with the JIDs and the question's value; kind
    /// 0 holds both members, kind 2 the party ID. False when it does not start (after OnFailure 2,
    /// and its members released).
    /// </summary>
    private bool PostPartyJob(byte byKind, PlayerCharacter requester, WaitResponse question, PlayerCharacter target)
    {
        PlayerCharacter owner = byKind != 0 ? target : requester;
        PartyJob job = new(_game, owner.GameID)
        {
            QueryType = byKind,
            Requester = requester.JID,
            Target = target.JID,
            Param1 = question.Param1,
        };
        switch (byKind)
        {
            case PartyJob.KindCreate:
                job.Member2 = PartyMember.FromPlayer(requester);
                job.Member3 = PartyMember.FromPlayer(target);
                break;
            case PartyJob.KindJoin:
                job.SubjectID = question.SubjectID;
                break;
            default:
                Diagnostics.AssertFail("CPartyManager::PostPartyJob: kind " + byKind);
                break;
        }
        if (_game.Transactions.Start(job) == 1)
            return true;
        job.OnFailure(2);
        job.ReleaseMembers();
        return false;
    }

    /// <summary>
    /// CPartyManager::OnTrsFailed (sub_5BEAC0): a failed question 0x3080 answers by its type (2
    /// create, 3 join, by game IDs); a failed job 0xB866 by its type (0 create, 2 join, by JIDs;
    /// 10 .. 13 the matching answers). Any other pair asserts.
    /// </summary>
    internal void OnTrsFailed(WaitResponse job, ushort wError)
    {
        if (job.Opcode != PartyOpcodes.JobAnswer)
        {
            if (job.QueryType == WaitResponse.QueryPartyCreate)
                SendCreateFailed(job, wError, 0);
            else if (job.QueryType == WaitResponse.QueryPartyJoin)
                SendJoinFailed(job, wError, 0);
            else
                Diagnostics.AssertFail("CPartyManager::OnTrsFailed: query type " + job.QueryType);
            return;
        }
        switch (job.QueryType)
        {
            case PartyJob.KindCreate:
                SendCreateFailed(job, wError, 1);
                break;
            case PartyJob.KindJoin:
                SendJoinFailed(job, wError, 1);
                break;
            case PartyJob.KindMatchingRegister:
                SendJobError(job, PartyOpcodes.MatchingRegisterAck, wError, true);
                break;
            case PartyJob.KindMatchingChange:
                SendJobError(job, PartyOpcodes.MatchingChangeAck, wError, false);
                break;
            case PartyJob.KindMatchingDelete:
                SendJobError(job, PartyOpcodes.MatchingDeleteAck, wError, true);
                break;
            case PartyJob.KindMatchingList:
                SendJobError(job, PartyOpcodes.MatchingListAck, wError, false);
                break;
            default:
                Diagnostics.AssertFail("CPartyManager::OnTrsFailed: query type " + job.QueryType);
                break;
        }
    }

    // trs_wait_response::FindPlayers: kind 1 by JIDs (the jobs), else by game IDs (the questions).
    private void FindPlayers(WaitResponse job, byte byKind, out PlayerCharacter? requester, out PlayerCharacter? target)
    {
        if (byKind == 1)
        {
            requester = _game.FindPlayerByJID(job.Requester);
            target = _game.FindPlayerByJID(job.Target);
        }
        else
        {
            requester = _game.FindObject(job.Requester) as PlayerCharacter;
            target = _game.FindObject(job.Target) as PlayerCharacter;
        }
    }

    /// <summary>CPartyManager::SendInviteError (sub_5BEA90): the party state 3 becomes 4, any other 0; then the error.</summary>
    private static void SendInviteError(PlayerCharacter? pc, ushort wError, ushort wOpcode)
    {
        if (pc == null)
            return;
        pc.PartyState = pc.PartyState != PlayerParty.StateAskingFromMatching ? PlayerParty.StateNone : PlayerParty.StateMatching;
        pc.SendError(wOpcode, wError);
    }

    /// <summary>CPartyManager::SendCreateFailed (sub_5BE9B0): the requester's 0xB060 and the target's 0xB067 invite errors.</summary>
    private void SendCreateFailed(WaitResponse job, ushort wError, byte byKind)
    {
        FindPlayers(job, byKind, out PlayerCharacter? requester, out PlayerCharacter? target);
        SendInviteError(requester, wError, PartyOpcodes.CreateAck);
        SendInviteError(target, wError, PartyOpcodes.JoinAck);
    }

    /// <summary>CPartyManager::SendJoinFailed (sub_5BEA20): the requester's 0xB062 (its state stays) and the target's 0xB067 invite error.</summary>
    private void SendJoinFailed(WaitResponse job, ushort wError, byte byKind)
    {
        FindPlayers(job, byKind, out PlayerCharacter? requester, out PlayerCharacter? target);
        requester?.SendError(PartyOpcodes.InviteAck, wError);
        SendInviteError(target, wError, PartyOpcodes.JoinAck);
    }

    /// <summary>PartyJob_SendError (Party.cpp): the requester (by JID) gets the error; with <paramref name="bClearState"/> a requester without a party gets party state 0.</summary>
    private void SendJobError(WaitResponse job, ushort wOpcode, ushort wError, bool bClearState)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        pc.SendError(wOpcode, wError);
        if (bClearState && pc.Party == null)
            pc.PartyState = PlayerParty.StateNone;
    }

    // -----------------------------------------------------------------------------------------
    // The members

    /// <summary>CPartyManager::SendLeaveRequest (sub_5BE490): 0x3864 {3, party ID, JID, reason} to the shard manager.</summary>
    public void SendLeaveRequest(Party party, uint dwJID, byte byReason)
    {
        Msg msg = NewShardMsg(PartyNotice.Leave);
        msg.WriteUInt32(party.ID).WriteUInt32(dwJID).WriteByte(byReason);
        _game.ShardManagerSender(msg);
    }

    /// <summary>
    /// CPartyManager::RemoveMember (sub_5BE1A0; the player's leave / kick): a member of the party
    /// leaves it: mode 1 clears the dungeon key of the instance record the player entered last
    /// (<see cref="PlayerCharacter.ClearLastInstanceKey"/>), modes 2 / 4 go to the shard manager
    /// (<see cref="SendLeaveRequest"/>); then the JID leaves the shares and an online player gets
    /// the party slot of his game world (CGameWorldMgr::Sub5F7400 kind 1). A null party asserts.
    /// </summary>
    public void RemoveMember(uint dwJID, Party? party, byte byMode)
    {
        if (party == null)
        {
            Diagnostics.AssertFail("CPartyManager::RemoveMember: no party");
            return;
        }
        if (party.GetMemberByJID(dwJID) == null)
            return;
        if (byMode == 1)
        {
            _game.FindPlayerByJID(dwJID)?.ClearLastInstanceKey(_game);
        }
        else if (byMode is 2 or 4)
        {
            SendLeaveRequest(party, dwJID, byMode);
        }
        party.RemoveMemberFromShares(dwJID);
        if (_game.FindPlayerByJID(dwJID) is { } pc)
            _game.Worlds.OnPartyChange(pc.WorldID, 1, pc.GameID);
    }

    // -----------------------------------------------------------------------------------------
    // The answers of the shard manager

    /// <summary>
    /// CPartyManager::OnShardMsg (sub_5BEB80): the notice 0x3864 of the shard manager by its kind
    /// (1 dismiss, 2 a member joined, 3 a member left, 6 member info, 7 chat, 8 a new party, 15 a
    /// new matching party, 16 a matching member joined, 17 a matching join answer, 18 a matching
    /// ID); another kind asserts. The rest of the message is skipped.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case PartyNotice.Dismiss:
                OnDismiss(msg);
                break;
            case PartyNotice.Join:
                OnMemberJoined(msg);
                break;
            case PartyNotice.Leave:
                OnMemberLeft(msg);
                break;
            case PartyNotice.MemberInfo:
                FindParty(msg.ReadUInt32())?.UpdateMemberInfo(msg);
                break;
            case PartyNotice.Chat:
                OnChat(msg);
                break;
            case PartyNotice.Created:
                OnPartyCreated(msg, bMatching: false);
                break;
            case PartyNotice.MatchingCreated:
                OnPartyCreated(msg, bMatching: true);
                break;
            case PartyNotice.MatchingJoined:
                OnMemberJoined(msg, bMatching: true);
                break;
            case PartyNotice.MatchingJoinAnswer:
                OnMatchingJoinAnswer(msg);
                break;
            case PartyNotice.MatchingID:
                OnMatchingIDChanged(msg);
                break;
            default:
                Diagnostics.AssertFail("CPartyManager::OnShardMsg: kind " + byKind);
                break;
        }
        msg.SkipRemaining();
    }

    /// <summary>CPartyManager::OnDismiss (sub_5BEE30): the party ID and the reason BYTE.</summary>
    private void OnDismiss(Msg msg)
    {
        uint dwPartyID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        DismissParty(dwPartyID, byReason);
    }

    /// <summary>
    /// CPartyManager::OnMemberJoined (sub_5BED20) / OnMatchingMemberJoined (sub_5BFC50): a new
    /// member of a known party; a matching member online here first gets 0xB067 {1, JID}. A
    /// refused member is released.
    /// </summary>
    private void OnMemberJoined(Msg msg, bool bMatching = false)
    {
        if (FindParty(msg.ReadUInt32()) is not { } party)
            return;
        PartyMember member = new();
        member.ReadInfo(msg);
        if (bMatching && _game.FindPlayerByJID(member.JID) is { } pc)
            SendJoined(pc, PartyOpcodes.JoinAck);
        if (party.AddMember(member) != 1)
            member.Release(_game);
    }

    /// <summary>CPartyManager::OnMemberLeft (sub_5BEEA0): the JID and reason of a member that left a known party (reason 3 asserts).</summary>
    private void OnMemberLeft(Msg msg)
    {
        if (FindParty(msg.ReadUInt32()) is not { } party)
            return;
        uint dwJID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        if (byReason == 3)
            Diagnostics.AssertFail("CPartyManager::OnMemberLeft: reason 3");
        party.RemoveMember(dwJID, byReason);
    }

    /// <summary>CPartyManager::OnChat (sub_5BEF50): 0x3026 {4, name, text} to the members of a known party.</summary>
    private void OnChat(Msg msg)
    {
        if (FindParty(msg.ReadUInt32()) is not { } party)
            return;
        string strName = msg.ReadString();
        string strText = msg.ReadString();
        Msg chat = new(PartyOpcodes.Chat);
        chat.WriteByte(4).WriteString(strName).WriteString(strText);
        party.BroadcastToLocalMembers(chat, 0);
    }

    /// <summary>
    /// CPartyManager::OnPartyCreated (sub_5BF0E0) / OnMatchingPartyCreated (sub_5BFBE0): a party
    /// that is not here yet is loaded (<see cref="Party.LoadFromMsg"/> /
    /// <see cref="Party.LoadFromMatchingMsg"/>) and kept, whatever the load answers. ID 0
    /// asserts.
    /// </summary>
    private void OnPartyCreated(Msg msg, bool bMatching)
    {
        uint dwPartyID = msg.ReadUInt32();
        if (dwPartyID == 0)
        {
            Diagnostics.AssertFail("CPartyManager::OnPartyCreated: party 0");
            return;
        }
        if (FindParty(dwPartyID) != null)
            return;
        Party party = new(_game);
        if (bMatching)
            party.LoadFromMatchingMsg(msg, dwPartyID);
        else
            party.LoadFromMsg(msg, dwPartyID);
        _parties.Add(dwPartyID, party);
    }

    /// <summary>
    /// CPartyManager::OnJobResult (sub_5BE680): the answer of a party job by its type; another
    /// type asserts.
    /// </summary>
    internal void OnJobResult(PartyJob job)
    {
        switch (job.QueryType)
        {
            case PartyJob.KindCreate:
                OnCreateJobResult(job);
                break;
            case PartyJob.KindJoin:
                if (_game.FindPlayerByJID(job.Target) is { } pc)
                    SendJoined(pc, PartyOpcodes.JoinAck);
                break;
            case PartyJob.KindMatchingRegister:
                OnMatchingRegistered(job);
                break;
            case PartyJob.KindMatchingChange:
                OnMatchingChanged(job);
                break;
            case PartyJob.KindMatchingDelete:
                OnMatchingDeleted(job);
                break;
            case PartyJob.KindMatchingList:
                OnMatchingListed(job);
                break;
            default:
                Diagnostics.AssertFail("CPartyManager::OnJobResult: query type " + job.QueryType);
                break;
        }
    }

    /// <summary>
    /// CPartyManager::OnCreateJobResult (sub_5BE710): with both members and both players the new
    /// party (the job's type, the requester its master): 0xB060 {1, JID} to the requester and its
    /// member, 0xB067 {1, JID} to the target and its member; the party takes both members and is
    /// kept. Otherwise 0x3864 {3, party ID, requester JID, 1} takes the party back from the shard
    /// manager. A party ID of 0 or one that exists asserts.
    /// </summary>
    private void OnCreateJobResult(PartyJob job)
    {
        uint dwPartyID = job.SubjectID;
        if (dwPartyID == 0 || _parties.ContainsKey(dwPartyID))
            Diagnostics.AssertFail("CPartyManager::OnCreateJobResult: party " + dwPartyID);
        PlayerCharacter? requester = _game.FindPlayerByJID(job.Requester);
        PlayerCharacter? target = _game.FindPlayerByJID(job.Target);
        if (job.Member2 is { } member2 && job.Member3 is { } member3 && requester != null && target != null)
        {
            Party party = new(_game);
            party.Init(dwPartyID, (byte)job.Param1, job.Requester);
            SendJoined(requester, PartyOpcodes.CreateAck);
            if (party.AddMember(member2) != 1)
                Diagnostics.AssertFail("CPartyManager::OnCreateJobResult: the requester's member");
            SendJoined(target, PartyOpcodes.JoinAck);
            if (party.AddMember(member3) != 1)
                Diagnostics.AssertFail("CPartyManager::OnCreateJobResult: the target's member");
            job.Member2 = null;
            job.Member3 = null;
            _parties[dwPartyID] = party;
            return;
        }
        Msg msg = NewShardMsg(3);
        msg.WriteUInt32(dwPartyID).WriteUInt32(job.Requester).WriteByte(1);
        _game.ShardManagerSender(msg);
    }

    /// <summary>
    /// The wait-response query types 2 and 3 (the party invitations, trs_wait_response's party
    /// arms): the question carries the BYTE value (the party type / flags); the answer goes to
    /// <see cref="OnWaitResponse"/>; the timeout fails with 0x2C10; a failure (and a gone target,
    /// error 3) answers through <see cref="OnTrsFailed"/>.
    /// </summary>
    private sealed class PartyWaitQuery(PartyManager manager) : IWaitResponseQuery
    {
        public ushort TimeoutError => PartyError.TimedOut;

        public bool WriteQuestion(Game game, WaitResponse job, PlayerCharacter target, Msg msg)
        {
            msg.WriteByte((byte)job.Param1);
            return true;
        }

        public void OnAnswer(Game game, WaitResponse job, CharacterObject target, byte byAnswer) =>
            manager.OnWaitResponse(job, byAnswer);

        public void OnFailed(Game game, WaitResponse job, ushort wError) => manager.OnTrsFailed(job, wError);
    }
}
