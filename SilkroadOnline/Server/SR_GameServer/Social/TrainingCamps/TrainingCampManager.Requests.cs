using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Social.TrainingCamps;

// The camp jobs and questions of the players (CTrainingCampManager's static members of
// TrainingCamp.cpp) and the answers of the shard manager to the jobs.
public sealed partial class TrainingCampManager
{
    // -- the requests -----------------------------------------------------------------------------

    /// <summary>
    /// sub_5DEDC0 (0xB470): the char log 103 "CharName: %s (CurGold: %I64d)", then the create job;
    /// 1, or 2 when the job did not start.
    /// </summary>
    public ushort RequestCreate(PlayerCharacter pc)
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"CharName: {pc.Name} (CurGold: {pc.Record.RemainGold})");
        if (text.Length >= 0x200)
        {
            Diagnostics.AssertFail("CTrainingCampManager::RequestCreate: text");
            return 2;
        }
        _game.Services.Log.LogChar(text, pc, 103, 0, 0);
        return SendJobReq(TrainingCampJob.KindCreate, pc, null, null, 0, 0, 0) == 1 ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// sub_5DEEB0 (kind 1 leave, 2 kick): 0x680B without a camp, 3 when the member's CharID is not
    /// in the camp; else the job 3 (the member, its CharID, the kind, the found member is a
    /// trainee): 1 or 2.
    /// </summary>
    public ushort RequestRemoveMember(PlayerCharacter? pc, TrainingCampMember member, byte byKind)
    {
        if (pc == null)
            return 2;
        if (pc.TrainingCamp is not { } camp)
            return TrainingCampError.NoCamp;
        uint dwCharID = member.CharID;
        if (camp.FindMember(dwCharID) is not { } found)
            return 3;
        uint bTrainee = found.IsTrainee ? 1u : 0u;
        return SendJobReq(TrainingCampJob.KindRemoveMember, pc, null, member, dwCharID, byKind, bTrainee) == 1 ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// sub_5DEF20: the graduation, kind 1 own (char log 111) with the rating, kind 0 by the leader
    /// with 1 (char log 112 for both sides); another kind asserts (2). 0x680B without a camp; the
    /// job 4: 1 or 2.
    /// </summary>
    public ushort RequestGraduate(PlayerCharacter? pc, TrainingCampMember member, byte byKind, int nValue)
    {
        if (pc == null)
            return 2;
        if (pc.TrainingCamp == null)
            return TrainingCampError.NoCamp;
        uint dwCharID = member.CharID;
        if (byKind == 1)
        {
            _game.Services.Log.LogChar(null, pc, 111, 0, 0);
        }
        else if (byKind == 0)
        {
            _game.Services.Log.LogChar(member.Name, pc, 112, 1, 0);
            _game.Services.Log.LogCharByID(null, dwCharID, 112, 0, 0);
        }
        else
        {
            Diagnostics.AssertFail("CTrainingCampManager::RequestGraduate: kind " + byKind);
            return 2;
        }
        return SendJobReq(TrainingCampJob.KindGraduate, pc, null, member, dwCharID, byKind, unchecked((uint)nValue)) == 1 ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// sub_5DF070 (0xB477): 0x6807 not alive, 0x680B without a camp, 0x6816 not its leader, 0x6817
    /// for a title not 1 .. 0x80 or a text not 1 .. 0x800 characters; the job 7 (title, text): 1,
    /// or 2 when the job did not start.
    /// </summary>
    public ushort RequestNotice(PlayerCharacter? pc, string text, string title)
    {
        if (pc == null)
            return 2;
        if (pc.LifeState != 1)
            return TrainingCampError.NotAlive;
        if (pc.TrainingCamp is not { } camp)
            return TrainingCampError.NoCamp;
        if (!camp.IsMemberLeader(pc.CharID))
            return TrainingCampError.NotLeader;
        int nTitle = PlayerTrainingCamp.AnsiLength(title);
        if (nTitle == 0 || nTitle > 0x80)
            return TrainingCampError.BadNotice;
        int nText = PlayerTrainingCamp.AnsiLength(text);
        if (nText == 0 || nText > 0x800)
            return TrainingCampError.BadNotice;
        return SendJobReq(TrainingCampJob.KindNotice, pc, null, null, 0, 0, 0, title, text) != 0 ? (ushort)1 : (ushort)2;
    }

    /// <summary>sub_5DF140 (0xB471): 0x680B without a camp, 0x6816 not its leader; the job 1 with the camp ID: 1 or 2.</summary>
    public ushort RequestB471(PlayerCharacter? pc)
    {
        if (pc == null)
            return 2;
        if (pc.TrainingCamp is not { } camp)
            return TrainingCampError.NoCamp;
        if (!camp.IsMemberLeader(pc.CharID))
            return TrainingCampError.NotLeader;
        return SendJobReq(TrainingCampJob.KindB471, pc, null, null, camp.GetID(), 0, 0) == 1 ? (ushort)1 : (ushort)2;
    }

    /// <summary>sub_5DF1B0 (0xB47A): CheckCampLeaderAction, then the board job 16 (a new entry): 1, 2 when it did not start, or the check's error.</summary>
    public ushort RegisterBoardEntry(PlayerCharacter pc, Msg msg)
    {
        ushort wResult = pc.CheckCampLeaderAction(_game);
        if (wResult == 1)
            return SendBoardJob(msg, pc, TrainingCampJob.KindBoardRegister) != 0 ? (ushort)1 : (ushort)2;
        return wResult;
    }

    /// <summary>sub_5DF1E0 (0xB47B): CheckCampLeader, then the board job 17 (a changed entry).</summary>
    public ushort ChangeBoardEntry(PlayerCharacter pc, Msg msg)
    {
        ushort wResult = pc.CheckCampLeader(_game);
        if (wResult == 1)
            return SendBoardJob(msg, pc, TrainingCampJob.KindBoardChange) != 0 ? (ushort)1 : (ushort)2;
        return wResult;
    }

    /// <summary>sub_5DF210 (0xB47C): CheckCampLeader2, then the board job 18 (a removed entry).</summary>
    public ushort RemoveBoardEntry(PlayerCharacter pc, Msg msg)
    {
        ushort wResult = pc.CheckCampLeader(_game);
        if (wResult == 1)
            return SendBoardJob(msg, pc, TrainingCampJob.KindBoardRemove) != 0 ? (ushort)1 : (ushort)2;
        return wResult;
    }

    /// <summary>sub_5DF240 (0xB47D): the board job 19 (the answer to an application): 1 or 2.</summary>
    public ushort AnswerApplication(PlayerCharacter pc, Msg msg) =>
        SendBoardJob(msg, pc, TrainingCampJob.KindApplicationAnswer) != 0 ? (ushort)1 : (ushort)2;

    /// <summary>
    /// sub_5DF260 (0xB47E): CheckCampApply, then the application {board entry ID of the packet,
    /// JID, level, max level, RefObjID, name} goes to the shard manager as 0x7C00 {JID, 0x747E,
    /// ...} (sub_5DF3F0, sMentorJobData_Write): 1, or the error of the check.
    /// </summary>
    public ushort Apply(PlayerCharacter pc, Msg msg)
    {
        ushort wResult = pc.CheckCampApply();
        if (wResult != 1)
            return wResult;
        uint dwEntryID = msg.ReadUInt32();
        Msg request = PartyManager.NewMsg7C00(pc.JID, TrainingCampOpcodes.ApplyReq);
        request.WriteUInt32(dwEntryID);
        request.WriteUInt32(pc.JID);
        request.WriteByte(pc.Level);
        request.WriteByte(pc.GetMaxLevel());
        request.WriteUInt32(pc.Ref is { } refObj ? unchecked((uint)refObj.ID) : 0);
        request.WriteString(pc.Name);
        _game.ShardManagerSender(request);
        return 1;
    }

    /// <summary>
    /// sub_5DF430: a camp job of the recruit board from the packet (16 a new entry: the entry with
    /// ID -1 and the player's camp ID; 17 a changed entry: the entry (its ID the subject) with the
    /// camp ID; 18 the removed entry's ID; 19 the answer byte, the subject the JID), started. 1
    /// when started; else the job's OnFailure(2) and 0.
    /// </summary>
    public int SendBoardJob(Msg msg, PlayerCharacter pc, byte byQueryType)
    {
        uint dwParam1 = 0;
        uint dwSubject = 0;
        TrainingCampRegInfo info = new();
        switch (byQueryType)
        {
            case TrainingCampJob.KindBoardRegister:
                info.ReadFromMsg(msg);
                info.ID = 0xFFFFFFFF;
                info.Dw04 = pc.GetTrainingCampID();
                break;
            case TrainingCampJob.KindBoardChange:
                info.ReadFromMsg(msg);
                dwSubject = info.ID;
                info.Dw04 = pc.GetTrainingCampID();
                break;
            case TrainingCampJob.KindBoardRemove:
                dwSubject = msg.ReadUInt32();
                break;
            case TrainingCampJob.KindApplicationAnswer:
                dwParam1 = msg.ReadByte();
                dwSubject = pc.JID;
                break;
            default:
                Diagnostics.AssertFail("CTrainingCampManager::SendBoardJob: query type " + byQueryType);
                break;
        }
        TrainingCampJob job = new(_game, pc.GameID)
        {
            QueryType = byQueryType,
            Requester = pc.JID,
            Target = 0,
            Param1 = dwParam1,
            SubjectID = dwSubject,
        };
        job.RegInfo.ID = info.ID;
        job.RegInfo.Dw04 = info.Dw04;
        job.RegInfo.Flags = info.Flags;
        job.RegInfo.Text = info.Text;
        if (_game.Transactions.Start(job) != 1)
        {
            job.OnFailure(2);
            return 0;
        }
        return 1;
    }

    /// <summary>
    /// sub_5DF5C0 ("CTrainingCampMamager::SendOlappedTrainingCampJobReqToSM()"): a camp job of the
    /// player with the fields of the query type: 0 create (requester, CharID), 1 (requester, the
    /// camp ID, CharID), 2 join (the target player: requester, target, camp ID, both CharIDs), 3 /
    /// 4 (the member: requester, its online player's JID, camp ID, the values; 3 the member's
    /// name, 4 the trainee flag), 7 the notice (camp ID, title, text). 1 when started; 0 for
    /// another type, a missing camp or member (logged) or a failed start (the job's OnFailure(2)).
    /// </summary>
    public int SendJobReq(byte byQueryType, PlayerCharacter pc, PlayerCharacter? target, TrainingCampMember? member,
                          uint dwValue1, uint dwValue2, uint dwValue3, string title = "", string text = "")
    {
        TrainingCampJob job;
        switch (byQueryType)
        {
            case TrainingCampJob.KindCreate:
                job = new(_game, pc.GameID) { QueryType = byQueryType, Requester = pc.JID, Param1 = pc.CharID };
                break;
            case TrainingCampJob.KindB471:
                job = new(_game, pc.GameID) { QueryType = byQueryType, Requester = pc.JID, SubjectID = dwValue1, Param1 = pc.CharID };
                break;
            case TrainingCampJob.KindJoin:
            {
                if (pc.TrainingCamp is not { } camp)
                {
                    Diagnostics.Log(LogFlags.Warning, "can't find training camp to join! (CTrainingCampMamager::SendOlappedTrainingCampJobReqToSM())");
                    return 0;
                }
                if (target == null || !target.IsPlayer)
                {
                    Diagnostics.AssertFail("CTrainingCampManager::SendJobReq: no target player");
                    return 0;
                }
                job = new(_game, pc.GameID)
                {
                    QueryType = byQueryType,
                    Requester = pc.JID,
                    Target = target.JID,
                    SubjectID = camp.GetID(),
                    Param1 = pc.CharID,
                    Param2 = target.CharID,
                };
                break;
            }
            case TrainingCampJob.KindRemoveMember:
            case TrainingCampJob.KindGraduate:
            {
                if (pc.TrainingCamp is not { } camp)
                {
                    Diagnostics.Log(LogFlags.Warning, "can't find training camp to leave! (maybe dismissed) (CTrainingCampMamager::SendOlappedTrainingCampJobReqToSM())");
                    return 0;
                }
                if (member == null)
                {
                    Diagnostics.Log(LogFlags.Warning, "invalid training camp member ptr! (CTrainingCampMamager::SendOlappedTrainingCampJobReqToSM())");
                    return 0;
                }
                job = new(_game, pc.GameID)
                {
                    QueryType = byQueryType,
                    Requester = pc.JID,
                    Target = member.User is PlayerCharacter user ? user.JID : 0,
                    SubjectID = camp.GetID(),
                    Param1 = dwValue1,
                    Param2 = dwValue2,
                    Param3 = dwValue3,
                };
                if (byQueryType == TrainingCampJob.KindRemoveMember)
                    job.Text = member.Name ?? string.Empty;
                else
                    job.Param4 = member.IsTrainee ? 1u : 0u;
                break;
            }
            case TrainingCampJob.KindNotice:
            {
                if (pc.TrainingCamp is not { } camp)
                {
                    Diagnostics.Log(LogFlags.Warning, "can't find training camp to leave! (maybe dismissed) (CTrainingCampMamager::SendOlappedTrainingCampJobReqToSM())");
                    return 0;
                }
                job = new(_game, pc.GameID)
                {
                    QueryType = byQueryType,
                    Requester = pc.JID,
                    SubjectID = camp.GetID(),
                    NoticeTitle = title,
                    NoticeText = text,
                };
                break;
            }
            default:
                return 0;
        }
        int nResult = _game.Transactions.Start(job);
        if (nResult != 1)
        {
            job.OnFailure(2);
            return 0;
        }
        return nResult;
    }

    /// <summary>
    /// sub_5DF8B0 (the camp invitation): the char log 107 (the target's name), then the question
    /// of query type 9 (the camp ID) to the target. 1, 2 when it was not posted.
    /// </summary>
    public ushort Invite(PlayerCharacter target, PlayerCharacter pc, TrainingCampCommon camp)
    {
        _game.Services.Log.LogChar(target.Name, pc, 107, 0, 0);
        return WaitResponse.Post(_game, QueryCampJoin, 0, target, pc.GameID, camp.GetID()) ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// sub_5E11B0 (kind 0: the question of type 9 by object IDs; kind 1: the join job by JIDs):
    /// the char log 108 of Param1 (error, kind), 0xB472 {2, error} to the requester and 0x3C80
    /// {10, 2, error} to the target.
    /// </summary>
    public void SendJoinFailed(uint dwKind, WaitResponse job, ushort wError)
    {
        PlayerCharacter? requester;
        PlayerCharacter? target;
        if (dwKind == 1)
        {
            requester = _game.FindPlayerByJID(job.Requester);
            target = _game.FindPlayerByJID(job.Target);
        }
        else
        {
            requester = _game.FindObject(job.Requester) as PlayerCharacter;
            target = _game.FindObject(job.Target) as PlayerCharacter;
        }
        _game.Services.Log.LogCharByID(null, job.Param1, 108, wError, dwKind);
        requester?.SendError(TrainingCampOpcodes.InviteAck, wError);
        if (target?.AllocClientMsg(TrainingCampOpcodes.Notice) is { } notice)
        {
            notice.WriteByte(TrainingCampNotice.JoinAnswer).WriteByte(2).WriteUInt16(wError);
            target.SendClientMsg(notice);
        }
    }

    /// <summary>
    /// sub_5DF910 (trs_wait_response::OnSuccess of type 9): without the requester or the target
    /// the join fails (3 when only the target is gone, else 0x680C); a yes starts the join job
    /// (fails with 2), a no fails with 0x6811.
    /// </summary>
    public void OnWaitResponse(WaitResponse job, byte byAnswer)
    {
        PlayerCharacter? requester = _game.FindObject(job.Requester) as PlayerCharacter;
        PlayerCharacter? target = _game.FindObject(job.Target) as PlayerCharacter;
        if (job.QueryType != QueryCampJoin)
        {
            Diagnostics.AssertFail("CTrainingCampManager::OnWaitResponse: query type " + job.QueryType);
            return;
        }
        if (requester == null || target == null)
        {
            SendJoinFailed(0, job, requester != null ? (ushort)3 : TrainingCampError.InviterGone);
            return;
        }
        if (byAnswer == 1)
        {
            if (SendJobReq(TrainingCampJob.KindJoin, requester, target, null, 0, 0, 0) != 1)
                SendJoinFailed(0, job, 2);
        }
        else
        {
            SendJoinFailed(0, job, TrainingCampError.Refused);
        }
    }

    // -- the answers of the shard manager ----------------------------------------------------------

    /// <summary>sub_5DF9B0: the answer of the job by its query type (0 .. 4, 7, 16 .. 19; others assert).</summary>
    public void OnJobResult(TrainingCampJob job)
    {
        switch (job.QueryType)
        {
            case TrainingCampJob.KindCreate:
                OnCampCreated(job);
                break;
            case TrainingCampJob.KindB471:
                OnJoinRequested(job);
                break;
            case TrainingCampJob.KindJoin:
                OnMemberJoined(job);
                break;
            case TrainingCampJob.KindRemoveMember:
                OnMemberLeft(job);
                break;
            case TrainingCampJob.KindGraduate:
                OnGraduated(job);
                break;
            case TrainingCampJob.KindNotice:
                OnCampLeft(job);
                break;
            case TrainingCampJob.KindBoardRegister:
                OnBoardRegistered(job);
                break;
            case TrainingCampJob.KindBoardChange:
                OnBoardChanged(job);
                break;
            case TrainingCampJob.KindBoardRemove:
                OnBoardRemoved(job);
                break;
            case TrainingCampJob.KindApplicationAnswer:
                OnApplicationAnswered(job);
                break;
            default:
                Diagnostics.AssertFail("CTrainingCampManager::OnJobResult: query type " + job.QueryType);
                break;
        }
    }

    // The answer {1} of a camp job to the player.
    private static void SendAnswer(PlayerCharacter pc, ushort wOpcode, Action<Msg>? write = null)
    {
        if (pc.AllocClientMsg(wOpcode) is not { } msg)
            return;
        msg.WriteByte(1);
        write?.Invoke(msg);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// sub_5DFCC0 (type 0): the requester pays 100000 gold (the char log 104 "Gold: %I64d ==>
    /// %I64d"), the new camp (Param2; asserted) takes him and he gets 0xB470 {1, the camp (mask
    /// 0xFF)}; without the requester the char log 104 of the CharID (Param1).
    /// </summary>
    private void OnCampCreated(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
        {
            _game.Services.Log.LogCharByID(null, job.Param1, 104, 0, 0);
            return;
        }
        long nOldGold = pc.Record.RemainGold;
        pc.PayGold100000(_game);
        _game.Services.Log.LogChar(string.Create(CultureInfo.InvariantCulture, $"Gold: {nOldGold} ==> {pc.Record.RemainGold}"), pc, 104, 1, 0);
        TrainingCamp? camp = FindCampByID(job.Param2);
        if (camp == null)
            Diagnostics.AssertFail("CTrainingCampManager::OnCampCreated: no camp " + job.Param2);
        SendAnswer(pc, TrainingCampOpcodes.CreateAck, msg =>
        {
            if (camp != null)
            {
                camp.AttachPC(pc);
                camp.WriteToMsg(msg, 0xFF);
            }
        });
    }

    /// <summary>sub_5DFA80 (type 1): a timed job (category 2, ID 7: seven days) for the requester, then 0xB471 {1}.</summary>
    private void OnJoinRequested(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        pc.TimedJobMgr.AddJob(_game, PlayerCharacter.TimedJobPenalty, 7, 0, 0, 0, 0, 0, 0, 0, 0);
        SendAnswer(pc, TrainingCampOpcodes.B471Ack);
    }

    /// <summary>
    /// sub_5DFE10 (type 2, a member joined): nothing without the camp of the subject; the target
    /// gets the char log 106, 0x3C80 {10, 1, the camp (mask 0xFF)}, joins the camp and its
    /// relations are updated (OnMemberMoved); without the target the char log 106 of Param2.
    /// </summary>
    private void OnMemberJoined(TrainingCampJob job)
    {
        uint dwCampID = job.SubjectID;
        if (FindCampByID(dwCampID) is not { } camp)
            return;
        if (_game.FindPlayerByJID(job.Target) is not { } target)
        {
            _game.Services.Log.LogCharByID(null, job.Param2, 106, dwCampID, 0);
            return;
        }
        _game.Services.Log.LogChar(null, target, 106, dwCampID, 0);
        Msg? msg = target.AllocClientMsg(TrainingCampOpcodes.Notice);
        msg?.WriteByte(TrainingCampNotice.JoinAnswer).WriteByte(1);
        camp.AttachPC(target);
        if (msg != null)
        {
            camp.WriteToMsg(msg, 0xFF);
            target.SendClientMsg(msg);
        }
        camp.OnMemberMoved(target);
    }

    /// <summary>
    /// sub_5DFB10 (type 3): Param2 1: 0xB474 {1} and the char log 109; else (Param3 1: a timed job
    /// category 2, ID 8) 0xB473 {1}, and for Param2 2 the char log 110 (the member name) and the
    /// CharID log 110 of Param1; another Param2 asserts.
    /// </summary>
    private void OnMemberLeft(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        if (job.Param2 == 1)
        {
            SendAnswer(pc, TrainingCampOpcodes.LeaveAck);
        }
        else
        {
            if (job.Param3 == 1)
                pc.TimedJobMgr.AddJob(_game, PlayerCharacter.TimedJobPenalty, 8, 0, 0, 0, 0, 0, 0, 0, 0);
            SendAnswer(pc, TrainingCampOpcodes.KickAck);
        }
        if (job.Param2 == 1)
        {
            _game.Services.Log.LogChar(null, pc, 109, 0, 0);
        }
        else if (job.Param2 == 2)
        {
            _game.Services.Log.LogChar(job.Text, pc, 110, 1, 0);
            _game.Services.Log.LogCharByID(null, job.Param1, 110, 0, 0);
        }
        else
        {
            Diagnostics.AssertFail("CTrainingCampManager::OnMemberLeft: kind " + job.Param2);
        }
    }

    /// <summary>sub_5DFC30 (type 4): Param2 1: 2,000,000 experience when Param4 is 1, 0xB475 {1}; else 0xB476 {1}.</summary>
    private void OnGraduated(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        if (job.Param2 == 1)
        {
            if (job.Param4 == 1)
                pc.OffsetExpPoint(_game, 0, 2000000, 0, false);
            SendAnswer(pc, TrainingCampOpcodes.GraduateAck);
        }
        else
        {
            SendAnswer(pc, TrainingCampOpcodes.GraduateMemberAck);
        }
    }

    /// <summary>sub_5DFF00 (type 7): 0xB477 {1} to the requester; a missing requester or camp of the subject asserts.</summary>
    private void OnCampLeft(TrainingCampJob job)
    {
        PlayerCharacter? pc = _game.FindPlayerByJID(job.Requester);
        if (pc == null || FindCampByID(job.SubjectID) == null)
        {
            Diagnostics.AssertFail("CTrainingCampManager::OnCampLeft: no requester or camp");
            return;
        }
        SendAnswer(pc, TrainingCampOpcodes.NoticeAck);
    }

    // sub_5DCBD0 + the send: 0x3C80 {18, the entry ID} to the shard manager (the entry of a gone requester).
    private void SendBoardTakeBack(uint dwEntryID)
    {
        Msg msg = new(TrainingCampOpcodes.Notice);
        msg.WriteByte(TrainingCampNotice.BoardTakeBack).WriteUInt32(dwEntryID);
        _game.ShardManagerSender(msg);
    }

    /// <summary>
    /// sub_5DFF70 (type 16): 0xB47A {1, the entry, the graduate count of the player's camp
    /// (asserted)}; without the requester 0x3C80 {18, subject} goes to the shard manager.
    /// </summary>
    private void OnBoardRegistered(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
        {
            SendBoardTakeBack(job.SubjectID);
            return;
        }
        SendAnswer(pc, TrainingCampOpcodes.BoardRegisterAck, msg =>
        {
            job.RegInfo.WriteToMsg(msg);
            TrainingCamp? camp = pc.TrainingCamp;
            if (camp == null)
                Diagnostics.AssertFail("CTrainingCampManager::OnBoardRegistered: no camp");
            msg.WriteInt32(camp?.GetGraduateCount() ?? 0);
        });
    }

    /// <summary>sub_5E0020 (type 17): 0xB47B {1, the entry}; without the requester as type 16.</summary>
    private void OnBoardChanged(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
        {
            SendBoardTakeBack(job.SubjectID);
            return;
        }
        SendAnswer(pc, TrainingCampOpcodes.BoardChangeAck, job.RegInfo.WriteToMsg);
    }

    /// <summary>sub_5E00B0 (type 18): 0xB47C {1, subject}; nothing without the requester.</summary>
    private void OnBoardRemoved(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        SendAnswer(pc, TrainingCampOpcodes.BoardRemoveAck, msg => msg.WriteUInt32(job.SubjectID));
    }

    /// <summary>sub_5E0120 (type 19): 0xB47D {1, the payload of the answer}.</summary>
    private void OnApplicationAnswered(TrainingCampJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        SendAnswer(pc, TrainingCampOpcodes.ApplicationAnswerAck, msg =>
        {
            if (job.AnswerPayload != null)
                msg.WriteBytes(job.AnswerPayload.PayloadSpan);
        });
    }

    /// <summary>
    /// sub_5E1140 (type 0): an online requester gets 0xB470 {2, error} and the char log 105 (the
    /// error); without him the char log 105 of the CharID (Param1).
    /// </summary>
    private void SendCreateFailed(WaitResponse job, ushort wError)
    {
        if (_game.FindPlayerByJID(job.Requester) is { } pc)
        {
            pc.SendError(TrainingCampOpcodes.CreateAck, wError);
            _game.Services.Log.LogChar(null, pc, 105, wError, 0);
        }
        else
        {
            _game.Services.Log.LogCharByID(null, job.Param1, 105, wError, 0);
        }
    }

    /// <summary>
    /// sub_5E0FA0: the failed camp transaction: the question 0x3080 of type 9 SendJoinFailed kind
    /// 0; the jobs 0xBC80: 0 SendCreateFailed, 1 0xB471, 2 SendJoinFailed kind 1, 3 0xB474 /
    /// 0xB473 (by Param2), 4 0xB475 / 0xB476, 7 0xB477, 16 .. 19 0xB47A .. 0xB47D ({2, error} to
    /// the requester). Any other pair asserts.
    /// </summary>
    public void OnTrsFailed(WaitResponse job, ushort wError)
    {
        if (job.Opcode == TradeOpcodes.WaitResponseNotice)
        {
            if (job.QueryType == QueryCampJoin)
                SendJoinFailed(0, job, wError);
            else
                Diagnostics.AssertFail("CTrainingCampManager::OnTrsFailed: query type " + job.QueryType);
            return;
        }
        if (job.Opcode != TrainingCampOpcodes.JobAnswer || job is not TrainingCampJob campJob)
        {
            Diagnostics.AssertFail("CTrainingCampManager::OnTrsFailed: opcode " + job.Opcode);
            return;
        }
        switch (job.QueryType)
        {
            case TrainingCampJob.KindCreate:
                SendCreateFailed(job, wError);
                break;
            case TrainingCampJob.KindB471:
                SendError(job, TrainingCampOpcodes.B471Ack, wError);
                break;
            case TrainingCampJob.KindJoin:
                SendJoinFailed(1, job, wError);
                break;
            case TrainingCampJob.KindRemoveMember:
                SendError(job, campJob.Param2 == 1 ? TrainingCampOpcodes.LeaveAck : TrainingCampOpcodes.KickAck, wError);
                break;
            case TrainingCampJob.KindGraduate:
                SendError(job, campJob.Param2 == 1 ? TrainingCampOpcodes.GraduateAck : TrainingCampOpcodes.GraduateMemberAck, wError);
                break;
            case TrainingCampJob.KindNotice:
                SendError(job, TrainingCampOpcodes.NoticeAck, wError);
                break;
            case TrainingCampJob.KindBoardRegister:
                SendError(job, TrainingCampOpcodes.BoardRegisterAck, wError);
                break;
            case TrainingCampJob.KindBoardChange:
                SendError(job, TrainingCampOpcodes.BoardChangeAck, wError);
                break;
            case TrainingCampJob.KindBoardRemove:
                SendError(job, TrainingCampOpcodes.BoardRemoveAck, wError);
                break;
            case TrainingCampJob.KindApplicationAnswer:
                SendError(job, TrainingCampOpcodes.ApplicationAnswerAck, wError);
                break;
            default:
                Diagnostics.AssertFail("CTrainingCampManager::OnTrsFailed: query type " + job.QueryType);
                break;
        }
    }

    // WaitResponse_SendError: {2, error} to the requester (by JID) when he is online.
    private void SendError(WaitResponse job, ushort wOpcode, ushort wError) =>
        _game.FindPlayerByJID(job.Requester)?.SendError(wOpcode, wError);
}
