namespace JmxVsro.GameServer.Social.TrainingCamps;

/// <summary>
/// The opcodes of the training camp (academy): the requests of the players (0x7470 .. 0x7483,
/// GObjPC_MsgHandler.cpp's PC_MSG_TABLE_INIT), their answers, the notices to the clients and the
/// messages to and from the shard manager (TrainingCamp.cpp, Transaction.cpp, Game.cpp).
/// </summary>
public static class TrainingCampOpcodes
{
    /// <summary>0x7470 CGObjPC::OnCampCreateReq (0x518FD0): a new camp at the camp NPC.</summary>
    public const ushort CreateReq = 0x7470;
    /// <summary>0x7471 CGObjPC::OnCampReqB471 (0x519120): the leader's request of query type 1.</summary>
    public const ushort B471Req = 0x7471;
    /// <summary>0x7472 CGObjPC::OnCampInviteReq (0x519230): the leader invites a player.</summary>
    public const ushort InviteReq = 0x7472;
    /// <summary>0x7473 CGObjPC::OnCampKickReq (0x5193A0): the leader removes a member by name.</summary>
    public const ushort KickReq = 0x7473;
    /// <summary>0x7474 CGObjPC::OnCampLeaveReq (0x519510): a member leaves.</summary>
    public const ushort LeaveReq = 0x7474;
    /// <summary>0x7475 CGObjPC::OnCampGraduateReq (0x519600): a member graduates.</summary>
    public const ushort GraduateReq = 0x7475;
    /// <summary>0x7476 CGObjPC::OnCampGraduateMemberReq (0x519770): the leader graduates a member.</summary>
    public const ushort GraduateMemberReq = 0x7476;
    /// <summary>0x7477 CGObjPC::OnCampReqB477 (0x519900): the leader's notice (title, text).</summary>
    public const ushort NoticeReq = 0x7477;
    /// <summary>0x7478 CGObjPC::OnCampReqB478 (0x519AD0): the ranking board at the camp NPC.</summary>
    public const ushort BoardReq = 0x7478;
    /// <summary>0x747A CGObjPC::OnCampBoardRegisterReq (0x519B80): a recruit board entry.</summary>
    public const ushort BoardRegisterReq = 0x747A;
    /// <summary>0x747B CGObjPC::OnCampBoardChangeReq (0x519BD0): the entry changes.</summary>
    public const ushort BoardChangeReq = 0x747B;
    /// <summary>0x747C CGObjPC::OnCampBoardRemoveReq (0x519C20): the entry is removed.</summary>
    public const ushort BoardRemoveReq = 0x747C;
    /// <summary>0x747D CGObjPC::OnCampReqB47D (0x519C70): the answer to an application.</summary>
    public const ushort ApplicationAnswerReq = 0x747D;
    /// <summary>0x747E CGObjPC::OnCampReqB47E (0x519CC0): an application to a board entry.</summary>
    public const ushort ApplyReq = 0x747E;
    /// <summary>0x747F CGObjPC::OnCampRelayReq (0x519D10): relayed to the shard manager (0xBC00).</summary>
    public const ushort RelayReq = 0x747F;
    /// <summary>0x7483 CGObjPC::OnCampBuffNoticeReq (0x519D40): the save-up buff notice to the leader.</summary>
    public const ushort BuffNoticeReq = 0x7483;

    /// <summary>The answers of the requests (MSG_CAMP_*_ACK).</summary>
    public const ushort CreateAck = 0xB470, B471Ack = 0xB471, InviteAck = 0xB472, KickAck = 0xB473, LeaveAck = 0xB474,
                        GraduateAck = 0xB475, GraduateMemberAck = 0xB476, NoticeAck = 0xB477, BoardAck = 0xB478,
                        BoardRegisterAck = 0xB47A, BoardChangeAck = 0xB47B, BoardRemoveAck = 0xB47C,
                        ApplicationAnswerAck = 0xB47D, ApplyAck = 0xB47E, ExpBuffAck = 0xB483;

    /// <summary>0x3C80: the camp notice (shard manager to game server, and the game server's notices to the clients).</summary>
    public const ushort Notice = 0x3C80;
    /// <summary>0x3C81: the camp of a player that enters the world (CGObjPC::vf391).</summary>
    public const ushort LoginInfo = 0x3C81;
    /// <summary>0x3C82: the state of the save-up buff (CGObjPC::Sub4E4410).</summary>
    public const ushort SaveUpBuffState = 0x3C82;
    /// <summary>0x3C86: the minutes left of the save-up buff (NotifyTrainingCampExpBuff).</summary>
    public const ushort SaveUpBuffMinutes = 0x3C86;
    /// <summary>0x3C87: the minutes left of a donor buff (NotifyTrainingCampBuffs).</summary>
    public const ushort DonorBuffMinutes = 0x3C87;
    /// <summary>0x3026: the camp chat to the local members (CTrainingCamp::SendChatToLocal).</summary>
    public const ushort Chat = 0x3026;

    /// <summary>0x7C80 / 0xBC80: the camp job to the shard manager and its answer (trs_sm_trainingcampjob).</summary>
    public const ushort JobRequest = 0x7C80, JobAnswer = 0xBC80;
    /// <summary>0x7C81: a member change to the shard manager (kinds 5, 6, 13).</summary>
    public const ushort MemberChange = 0x7C81;
    /// <summary>0x7C84: the save-up buff notice to the shard manager (OnCampBuffNoticeReq).</summary>
    public const ushort BuffNotice = 0x7C84;
    /// <summary>0x7C85 (GameMsg_7C85_MentorExpBuff, sub_4185A0): the leader's exp buff for the player of the name.</summary>
    public const ushort MentorExpBuff = 0x7C85;
}

/// <summary>The kinds of the notice 0x3C80 (CTrainingCampManager::OnShardMsg, sub_5E0190, and the client notices).</summary>
public static class TrainingCampNotice
{
    /// <summary>The kinds of the shard manager: 0 a new camp, 1 disbanded, 2 a member added, 3 deleted, 4 graduated, 5 a member value, 6 chat, 7 comment, 8 reload, 9 a member name, 11 the honor ranks, 13 a member position, 20 an answer to an application, 21 a member joined.</summary>
    public const byte Created = 0, Disbanded = 1, MemberAdded = 2, MemberDeleted = 3, MemberGraduated = 4, MemberValue = 5,
                      Chat = 6, Comment = 7, Reload = 8, MemberName = 9, HonorRanks = 11, MemberPosition = 13,
                      ApplicationAnswer = 20, MemberJoined = 21;
    /// <summary>The kinds of the clients only: 10 the join answer, 12 the honor rank; 18 the shard manager's take-back of a board entry.</summary>
    public const byte JoinAnswer = 10, HonorRank = 12, BoardTakeBack = 18;

    /// <summary>The values of kind 5: 1 status, 2 max level, 3 honor points, 5 name, 6 current level, 7 RefObjID.</summary>
    public const byte ValueStatus = 1, ValueMaxLevel = 2, ValueHonorPoint = 3, ValueName = 5, ValueCurLevel = 6, ValueRefObjID = 7;
}

/// <summary>The error codes of the camp requests (TrainingCamp.cpp, GObjPC.cpp, GObjPC_MsgHandler.cpp).</summary>
public static class TrainingCampError
{
    /// <summary>CAMP_ERROR_INVALID / CAMP_ERROR_STATE.</summary>
    public const ushort Invalid = 3, State = 5;
    /// <summary>The checks of GObjPC.cpp (0x6806 .. 0x6824).</summary>
    public const ushort JoinBusy = 0x6806, NotAlive = 0x6807, Busy = 0x6808, CreateLevel = 0x6809, CreateGold = 0x680A,
                        NoCamp = 0x680B, InviterGone = 0x680C, TimedOut = 0x680E, SameCamp = 0x680F, MentorFull = 0x6810,
                        Refused = 0x6811, InCamp = 0x6812, NoMember = 0x6815, NotLeader = 0x6816, BadNotice = 0x6817,
                        Level = 0x681A, CreateWait = 0x681C, B471Wait = 0x681D, JoinPenalty = 0x681E, InvitePenalty = 0x681F,
                        Kick = 0x6820, Leave = 0x6821, Graduate = 0x6822, State13 = 0x6823, NoCampID = 0x6824,
                        TraineeFull = 0x6828;
}
