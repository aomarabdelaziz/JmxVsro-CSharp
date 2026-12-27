using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Social.TrainingCamps;

/// <summary>
/// trs_sm_trainingcampjob (Transaction.cpp:2651): a camp job to the shard manager, 0x7C80 {query
/// type, owner game ID, ...}, answered by 0xBC80 {job ID, result, ...} within 30 s. The requester
/// and target are JIDs. Query types: 0 create, 1 the leader's request 0xB471, 2 join, 3 leave /
/// kick, 4 graduate, 7 the notice, 16 .. 19 the recruit board (new, changed, removed entry, the
/// answer to an application).
/// </summary>
public sealed class TrainingCampJob : WaitResponse
{
    /// <summary>The query types.</summary>
    public const byte KindCreate = 0, KindB471 = 1, KindJoin = 2, KindRemoveMember = 3, KindGraduate = 4, KindNotice = 7,
                      KindBoardRegister = 16, KindBoardChange = 17, KindBoardRemove = 18, KindApplicationAnswer = 19;

    /// <summary>trs_sm_trainingcampjob::ctor: owned by the game ID, answer 0xBC80, 30 s.</summary>
    public TrainingCampJob(Game game, uint dwOwnerID) : base(game, dwOwnerID, TrainingCampOpcodes.JobAnswer)
    {
        Timeout = 30.0f;
    }

    /// <summary>+38 m_dwParam2 (m_dwParam1 is the base's Param1: the requester's CharID, the camp ID, the member's CharID or the answer byte): the target's CharID (type 2), the remove / graduate kind (3 / 4), the new camp ID (type 0 answer).</summary>
    public uint Param2 { get; set; }
    /// <summary>+3C m_dwParam3: the trainee flag (type 3) or the rating (type 4).</summary>
    public uint Param3 { get; set; }
    /// <summary>+40 m_dwParam4: the member is a trainee (type 4).</summary>
    public uint Param4 { get; set; }
    /// <summary>m_strText: the name of the removed member (type 3).</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>The notice title and text of type 7 (the original passes the two strings as m_dwParam1 / m_dwParam2).</summary>
    public string NoticeTitle { get; set; } = string.Empty;
    /// <inheritdoc cref="NoticeTitle"/>
    public string NoticeText { get; set; } = string.Empty;
    /// <summary>m_RegInfo: the recruit board entry of types 16 / 17.</summary>
    public TrainingCampRegInfo RegInfo { get; } = new();
    /// <summary>m_Msg: the payload of the answer of type 19.</summary>
    public Msg? AnswerPayload { get; private set; }

    /// <summary>trs_sm_trainingcampjob::OnTimeout: CTrainingCampManager::OnTrsFailed with 0x680E.</summary>
    public override void OnTimeout() => Game.TrainingCamps.OnTrsFailed(this, TrainingCampError.TimedOut);

    /// <summary>trs_sm_trainingcampjob::OnFailure: CTrainingCampManager::OnTrsFailed with the error.</summary>
    public override void OnFailure(ushort wError) => Game.TrainingCamps.OnTrsFailed(this, wError);

    /// <summary>
    /// trs_sm_trainingcampjob::OnSuccess: type 0 reads the new camp ID (Param2); 16 the entry ID
    /// (also the subject), the rest skipped; 17 / 18 skip the rest; 19 copies the rest (the answer
    /// payload). Then CTrainingCampManager::OnJobResult.
    /// </summary>
    public override void OnSuccess(Msg msg)
    {
        switch (QueryType)
        {
            case KindCreate:
                Param2 = msg.ReadUInt32();
                break;
            case KindBoardRegister:
                RegInfo.ID = msg.ReadUInt32();
                SubjectID = RegInfo.ID;
                msg.SkipRemaining();
                break;
            case KindBoardChange:
            case KindBoardRemove:
                msg.SkipRemaining();
                break;
            case KindApplicationAnswer:
                AnswerPayload = new Msg();
                AnswerPayload.WriteBytes(msg.UnreadSpan);
                msg.SkipRemaining();
                break;
        }
        Game.TrainingCamps.OnJobResult(this);
    }

    /// <summary>
    /// trs_sm_trainingcampjob::Request: 0x7C80 {type, owner, ...} to the shard manager: 0
    /// {requester, Param1} (Param1 asserted); 1 {subject, Param1}; 2 {subject, target}; 3 / 4
    /// {subject, Param1, BYTE Param2, Param3}; 7 {subject, title, text}; 16 / 17 {requester, the
    /// entry}; 18 {requester, subject}; 19 {requester, BYTE Param1}. 1.
    /// </summary>
    public override int Request()
    {
        Msg msg = NewShardRequest(TrainingCampOpcodes.JobRequest);
        switch (QueryType)
        {
            case KindCreate:
                if (Param1 == 0)
                    Diagnostics.AssertFail("trs_sm_trainingcampjob::Request: no CharID");
                msg.WriteUInt32(Requester).WriteUInt32(Param1);
                break;
            case KindB471:
                msg.WriteUInt32(SubjectID).WriteUInt32(Param1);
                break;
            case KindJoin:
                msg.WriteUInt32(SubjectID).WriteUInt32(Target);
                break;
            case KindRemoveMember:
            case KindGraduate:
                msg.WriteUInt32(SubjectID).WriteUInt32(Param1).WriteByte((byte)Param2).WriteUInt32(Param3);
                break;
            case KindNotice:
                msg.WriteUInt32(SubjectID);
                msg.WriteString(NoticeTitle);
                msg.WriteString(NoticeText);
                break;
            case KindBoardRegister:
            case KindBoardChange:
                msg.WriteUInt32(Requester);
                RegInfo.WriteToMsg(msg);
                break;
            case KindBoardRemove:
                msg.WriteUInt32(Requester).WriteUInt32(SubjectID);
                break;
            case KindApplicationAnswer:
                msg.WriteUInt32(Requester).WriteByte((byte)Param1);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_trainingcampjob::Request: query type " + QueryType);
                break;
        }
        Game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>
    /// trs_sm_trainingcampjob::Lock: the async query lock of the requester (types 0, 1, 3, 4, 7,
    /// 16 .. 19) or of the target (type 2); SetPCLock (the player of the JID, when it is one).
    /// </summary>
    public override void Lock()
    {
        switch (QueryType)
        {
            case KindCreate:
            case KindB471:
            case KindRemoveMember:
            case KindGraduate:
            case KindNotice:
            case KindBoardRegister:
            case KindBoardChange:
            case KindBoardRemove:
            case KindApplicationAnswer:
                SetPCLock(Requester, 1);
                break;
            case KindJoin:
                SetPCLock(Target, 1);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_trainingcampjob::Lock: query type " + QueryType);
                break;
        }
    }

    /// <summary>
    /// trs_sm_trainingcampjob::Unlock: types 0, 1, 3, 4, 7 the counted unlock of the requester
    /// (UnlockCounted), 2 the target, 16 .. 19 the requester.
    /// </summary>
    /// <remarks>
    /// Deviation: the port's player has no lock count (CGObjPC::m_nLockCount; its
    /// SetAsyncQueryPending sets the state byte). UnlockCounted unlocks a player whose async query
    /// byte is set and otherwise logs "trs_sm_trainingcampjob::Unlock() - QueryType: %d, RefCount:
    /// %d, Registered: %d" with the byte as the count.
    /// </remarks>
    public override void Unlock()
    {
        switch (QueryType)
        {
            case KindCreate:
            case KindB471:
            case KindRemoveMember:
            case KindGraduate:
            case KindNotice:
                UnlockCounted(Requester);
                break;
            case KindJoin:
                SetPCLock(Target, 0);
                break;
            case KindBoardRegister:
            case KindBoardChange:
            case KindBoardRemove:
            case KindApplicationAnswer:
                SetPCLock(Requester, 0);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_trainingcampjob::Unlock: query type " + QueryType);
                break;
        }
    }

    // FindLockablePC: the player of the JID that is a player with that JID.
    private PlayerCharacter? FindLockablePC(uint dwJID) =>
        Game.FindPlayerByJID(dwJID) is { } pc && pc.IsPlayer && pc.JID == dwJID ? pc : null;

    private void SetPCLock(uint dwJID, byte byLock) => FindLockablePC(dwJID)?.SetAsyncQueryPending(byLock);

    private void UnlockCounted(uint dwJID)
    {
        if (FindLockablePC(dwJID) is not { } pc)
            return;
        byte byCount = pc.State[PlayerStateByte.AsyncQuery];
        if (byCount > 0)
        {
            pc.SetAsyncQueryPending(0);
            return;
        }
        int nRegistered = Game.Transactions.Find(OwnerID) != null ? 1 : 0;
        Diagnostics.Log(LogFlags.Fatal, $"trs_sm_trainingcampjob::Unlock() - QueryType: {QueryType}, RefCount: {byCount}, Registered: {nRegistered}");
    }
}
