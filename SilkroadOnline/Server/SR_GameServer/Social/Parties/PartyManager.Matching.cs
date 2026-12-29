using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Parties;

namespace JmxVsro.GameServer.Social.Parties;

// The party matching (Party.cpp chunk 86 and the matching answers of chunk 66): the entries of
// the shard manager's matching board, asked for by the requests 0x7069 .. 0x706D.
public sealed partial class PartyManager
{
    /// <summary>
    /// Transaction_NewMsg7C00 (FleaMarket.cpp): 0x7C00 {ID, WORD value} to the shard manager, the
    /// head of a relayed request.
    /// </summary>
    public static Msg NewMsg7C00(uint dwID, ushort wValue)
    {
        Msg msg = new(0x7C00);
        msg.WriteUInt32(dwID).WriteUInt16(wValue);
        return msg;
    }

    /// <summary>CPartyManager::RequestMatchingRegister (sub_5BF4D0): the matching form check, then the register job (10).</summary>
    public ushort RequestMatchingRegister(PlayerCharacter pc, Msg msg)
    {
        ushort wResult = pc.CheckPartyMatchingForm(_game);
        return wResult == 1 ? SendMatchingJob(msg, pc, PartyJob.KindMatchingRegister) : wResult;
    }

    /// <summary>CPartyManager::RequestMatchingChange (sub_5BF500): the matching master check, then the change job (11).</summary>
    public ushort RequestMatchingChange(PlayerCharacter pc, Msg msg)
    {
        ushort wResult = pc.CheckPartyMatchingMaster();
        return wResult == 1 ? SendMatchingJob(msg, pc, PartyJob.KindMatchingChange) : wResult;
    }

    /// <summary>CPartyManager::RequestMatchingDelete (sub_5BF530): the matching entry check, then the delete job (12).</summary>
    public ushort RequestMatchingDelete(PlayerCharacter pc, Msg msg)
    {
        ushort wResult = pc.CheckPartyMatchingEntry();
        return wResult == 1 ? SendMatchingJob(msg, pc, PartyJob.KindMatchingDelete) : wResult;
    }

    /// <summary>CPartyManager::RequestMatchingList (sub_5BF560): the list job (13).</summary>
    public ushort RequestMatchingList(Msg msg, PlayerCharacter pc) => SendMatchingJob(msg, pc, PartyJob.KindMatchingList);

    /// <summary>
    /// CPartyManager::RequestMatchingJoin (sub_5BF570): the matching join check; then the party
    /// info (the entry ID of the request, the player's top masteries, its job state and member
    /// info) goes to the shard manager (<see cref="SendMatchingJoin"/>) and the party state
    /// becomes 1.
    /// </summary>
    public ushort RequestMatchingJoin(Msg msg, PlayerCharacter pc)
    {
        ushort wResult = pc.CheckPartyMatchingJoin(_game);
        if (wResult != 1)
            return wResult;
        PartyMember member = PartyMember.FromPlayer(pc);
        PartyInfo info = new() { PartyID = msg.ReadUInt32() };
        pc.Skills.GetTopMasteries(out uint dwFirst, out uint dwSecond);
        info.Dw04 = dwFirst;
        info.Dw08 = dwSecond;
        info.Setting = pc.JobState;
        info.Member.CopyFrom(member.Info);
        member.Clear();
        if (!SendMatchingJoin(pc, info))
            return 2;
        pc.PartyState = PlayerParty.StateAsking;
        return 1;
    }

    /// <summary>
    /// CPartyManager::SendMatchingJoin (sub_5BF1F0): 0x7C00 {JID, 0x706D, the party info} to the
    /// shard manager; the guild name only goes for party type 4. True.
    /// </summary>
    private bool SendMatchingJoin(PlayerCharacter pc, PartyInfo info)
    {
        Msg msg = NewMsg7C00(pc.JID, PartyOpcodes.MatchingJoinReq);
        if (info.Member.PartyType != 4)
            info.Member.GuildName = string.Empty;
        info.Write(msg);
        _game.ShardManagerSender(msg);
        return true;
    }

    /// <summary>
    /// CPartyManager::SendMatchingJob (sub_5BF2A0): the matching job of the type, owned by the
    /// player: 10 reads the entry (the player's party ID; a purpose the job state may not join
    /// 0x2C23; the nick name as the text without a party); 11 the same with the entry ID as the
    /// subject; 12 the entry ID; 13 the page BYTE (the subject the player's JID). 2 when it does
    /// not start (after OnFailure 2).
    /// </summary>
    private ushort SendMatchingJob(Msg msg, PlayerCharacter pc, byte byQueryType)
    {
        PartyJob job = new(_game, pc.GameID)
        {
            QueryType = byQueryType,
            Requester = pc.JID,
            Target = 0,
            Param1 = byQueryType == PartyJob.KindMatchingList ? msg.ReadByte() : 0u,
        };
        switch (byQueryType)
        {
            case PartyJob.KindMatchingRegister:
            {
                job.Entry.ReadFromMsg(msg);
                job.Entry.PartyID = pc.PartyID;
                ushort wResult = PartyMatch.IsJoinAllowed(pc.JobState, job.Entry.Purpose) ? (ushort)1 : PartyError.Type;
                if (pc.PartyID == 0)
                    job.Text = pc.NickName;
                if (wResult != 1)
                    return wResult;
                break;
            }
            case PartyJob.KindMatchingChange:
                job.Entry.ReadFromMsg(msg);
                job.SubjectID = job.Entry.ID;
                job.Entry.PartyID = pc.PartyID;
                if (!PartyMatch.IsJoinAllowed(pc.JobState, job.Entry.Purpose))
                    return PartyError.Type;
                break;
            case PartyJob.KindMatchingDelete:
                job.SubjectID = msg.ReadUInt32();
                break;
            case PartyJob.KindMatchingList:
                // The page byte is read into the query type parameter, as in the original.
                job.SubjectID = pc.JID;
                break;
            default:
                Diagnostics.AssertFail("CPartyManager::SendMatchingJob: query type " + byQueryType);
                break;
        }
        if (_game.Transactions.Start(job) == 1)
            return 1;
        job.OnFailure(2);
        return 2;
    }

    // NewMatchingAnswer (Party.cpp): the answer {1, ...} of a matching job.
    private static Msg? NewMatchingAnswer(PlayerCharacter pc, ushort wOpcode)
    {
        Msg? msg = pc.AllocClientMsg(wOpcode);
        msg?.WriteByte(1);
        return msg;
    }

    // SendMatchingAbort (Party.cpp): the matching job of a requester that is gone: 0x3864 {12, subject ID}.
    private void SendMatchingAbort(PartyJob job)
    {
        Msg msg = NewShardMsg(PartyNotice.MatchingAbort);
        msg.WriteUInt32(job.SubjectID);
        _game.ShardManagerSender(msg);
    }

    /// <summary>
    /// CPartyManager::OnMatchingRegistered (sub_5BF7D0): 0xB069 {1, the entry} to the requester;
    /// without a party its state becomes 4; the entry ID is its matching ID. A requester that is
    /// gone aborts the entry.
    /// </summary>
    private void OnMatchingRegistered(PartyJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
        {
            SendMatchingAbort(job);
            return;
        }
        if (NewMatchingAnswer(pc, PartyOpcodes.MatchingRegisterAck) is { } msg)
        {
            job.Entry.WriteToMsg(msg);
            pc.SendClientMsg(msg);
        }
        if (pc.Party == null)
            pc.PartyState = PlayerParty.StateMatching;
        pc.PartyMatchingID = job.Entry.ID;
    }

    /// <summary>CPartyManager::OnMatchingChanged (sub_5BF870): 0xB06A {1, the entry} to the requester; a gone one aborts the entry.</summary>
    private void OnMatchingChanged(PartyJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
        {
            SendMatchingAbort(job);
            return;
        }
        if (NewMatchingAnswer(pc, PartyOpcodes.MatchingChangeAck) is { } msg)
        {
            job.Entry.WriteToMsg(msg);
            pc.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// CPartyManager::OnMatchingDeleted (sub_5BF900): 0xB06B {1, entry ID} to the requester;
    /// without a party its state becomes 0; no matching ID.
    /// </summary>
    private void OnMatchingDeleted(PartyJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        if (NewMatchingAnswer(pc, PartyOpcodes.MatchingDeleteAck) is { } msg)
        {
            msg.WriteUInt32(job.SubjectID);
            pc.SendClientMsg(msg);
        }
        if (pc.Party == null)
            pc.PartyState = PlayerParty.StateNone;
        pc.PartyMatchingID = 0;
    }

    /// <summary>CPartyManager::OnMatchingListed (sub_5BF980): 0xB06C {1, the list page of the answer} to the requester.</summary>
    private void OnMatchingListed(PartyJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        if (NewMatchingAnswer(pc, PartyOpcodes.MatchingListAck) is not { } msg)
            return;
        if (job.ListPage is { } page)
            msg.WriteBytes(page.UnreadSpan);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// CPartyManager::OnMatchingJoinAnswer (sub_5BFAC0): {JID, kind, WORD result}: a refusal
    /// (kind 2 or a result other than 1) takes a party state 1 back to 0; the player gets 0xB06D
    /// {kind, result}.
    /// </summary>
    private void OnMatchingJoinAnswer(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        ushort wResult = msg.ReadUInt16();
        if (_game.FindPlayerByJID(dwJID) is { } pc)
        {
            if ((byKind == 2 || wResult != 1) && pc.PartyState == PlayerParty.StateAsking)
                pc.PartyState = PlayerParty.StateNone;
            if (pc.AllocClientMsg(PartyOpcodes.MatchingJoinAck) is { } answer)
            {
                answer.WriteByte(byKind).WriteUInt16(wResult);
                pc.SendClientMsg(answer);
            }
        }
        msg.SkipRemaining();
    }

    /// <summary>CPartyManager::OnMatchingIDChanged (sub_5BFD80): {party ID, JID, matching ID}: a player of a known party gets a non-zero matching ID.</summary>
    private void OnMatchingIDChanged(Msg msg)
    {
        uint dwPartyID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        uint dwMatchingID = msg.ReadUInt32();
        if (FindParty(dwPartyID) == null)
            return;
        if (_game.FindPlayerByJID(dwJID) is { } pc && dwMatchingID != 0)
            pc.PartyMatchingID = dwMatchingID;
    }

    /// <summary>
    /// GameMsg_SendBC00 (Game.cpp:1392): the two DWORDs of the message, then 0xBC00 {both, the
    /// opcode, the unread rest} to the shard manager; the message is marked read.
    /// </summary>
    public void SendBC00(Msg msg, ushort wOpcode)
    {
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        Msg relay = new(0xBC00);
        relay.WriteUInt32(dw1).WriteUInt32(dw2).WriteUInt16(wOpcode);
        relay.WriteBytes(msg.UnreadSpan);
        _game.ShardManagerSender(relay);
        msg.SkipRemaining();
    }
}
