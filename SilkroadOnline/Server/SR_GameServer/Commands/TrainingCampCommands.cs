using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Social.TrainingCamps;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The training camp requests of a player (GObjPC_MsgHandler.cpp: OnCampCreateReq 0x7470 ..
/// OnCampBuffNoticeReq 0x7483).
/// </summary>
public static class TrainingCampCommands
{
    /// <summary>NPC_INTERACTION_CAMP: the interaction of a camp NPC.</summary>
    public const byte NpcInteractionCamp = 3;
    /// <summary>TARGET_FILTER_PLAYER: the filter of the invited player.</summary>
    public const uint TargetFilterPlayer = 38;
    /// <summary>CAMP_TRAINEE_MAX_LEVEL / CAMP_MENTOR_MAX_LEVEL: the highest levels of a trainee and a mentor.</summary>
    public const byte TraineeMaxLevel = 0x27, MentorMaxLevel = 0x3B;

    /// <summary>s_anTraineeRating: the value of a trainee's rating of the camp (0 .. 4).</summary>
    private static readonly int[] s_anTraineeRating = [-3, -1, 1, 3, 5];

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(TrainingCampOpcodes.CreateReq, OnCampCreateRequest);
        table.RegisterPlayer(TrainingCampOpcodes.B471Req, OnCampRequestB471);
        table.RegisterPlayer(TrainingCampOpcodes.InviteReq, OnCampInviteRequest);
        table.RegisterPlayer(TrainingCampOpcodes.KickReq, OnCampKickRequest);
        table.RegisterPlayer(TrainingCampOpcodes.LeaveReq, OnCampLeaveRequest);
        table.RegisterPlayer(TrainingCampOpcodes.GraduateReq, OnCampGraduateRequest);
        table.RegisterPlayer(TrainingCampOpcodes.GraduateMemberReq, OnCampGraduateMemberRequest);
        table.RegisterPlayer(TrainingCampOpcodes.NoticeReq, OnCampNoticeRequest);
        table.RegisterPlayer(TrainingCampOpcodes.BoardReq, OnCampBoardRequest);
        table.RegisterPlayer(TrainingCampOpcodes.BoardRegisterReq, OnCampBoardRegisterRequest);
        table.RegisterPlayer(TrainingCampOpcodes.BoardChangeReq, OnCampBoardChangeRequest);
        table.RegisterPlayer(TrainingCampOpcodes.BoardRemoveReq, OnCampBoardRemoveRequest);
        table.RegisterPlayer(TrainingCampOpcodes.ApplicationAnswerReq, OnCampApplicationAnswerRequest);
        table.RegisterPlayer(TrainingCampOpcodes.ApplyReq, OnCampApplyRequest);
        table.RegisterPlayer(TrainingCampOpcodes.RelayReq, OnCampRelayRequest);
        table.RegisterPlayer(TrainingCampOpcodes.BuffNoticeReq, OnCampBuffNoticeRequest);
    }

    /// <summary>SendRefusedWithValue: {2, error, DWORD value} of a refusal that carries the check's value.</summary>
    private static void SendRefusedWithValue(PlayerCharacter pc, ushort wOpcode, ushort wError, uint dwValue)
    {
        if (pc.AllocClientMsg(wOpcode) is not { } ack)
            return;
        ack.WriteByte(2).WriteUInt16(wError).WriteUInt32(dwValue);
        pc.SendClientMsg(ack);
    }

    /// <summary>CGObjPC::FindCampNPC: the NPC of the request's first DWORD the player talks to has the interaction 3.</summary>
    private static bool FindCampNPC(Game game, PlayerCharacter pc, Msg msg)
    {
        uint dwNPCID = msg.ReadUInt32();
        if (pc.FindInteractionNPC(game, dwNPCID, out NpcNpcObject? npc) != 1 || npc == null)
            return false;
        return npc.HasInteraction(NpcInteractionCamp);
    }

    /// <summary>
    /// CGObjPC::OnCampCreateReq (0x518FD0; 0x7470 {NPC ID}): CheckCreateCamp (0x681C with its
    /// seconds {2, error, seconds}, other errors {2, error}), the camp NPC (3), then the create job.
    /// </summary>
    public static void OnCampCreateRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = player.CheckCreateCamp(game, out uint dwValue);
        if (wResult != 1)
        {
            msg.SkipRemaining();
            if (wResult == TrainingCampError.CreateWait)
                SendRefusedWithValue(player, TrainingCampOpcodes.CreateAck, wResult, dwValue);
            else
                player.SendError(TrainingCampOpcodes.CreateAck, wResult);
            return;
        }
        if (!FindCampNPC(game, player, msg))
        {
            player.SendError(TrainingCampOpcodes.CreateAck, TrainingCampError.Invalid);
            return;
        }
        wResult = game.TrainingCamps.RequestCreate(player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.CreateAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCampReqB471 (0x519120; 0x7471): CheckCampLeaderRequest (0x681D with the seconds
    /// of the first week), then the job 1.
    /// </summary>
    /// <remarks>The source's fix: a refusal of the check answers 0xB471 (the original 0xB470).</remarks>
    public static void OnCampRequestB471(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = player.CheckCampLeaderRequest(game, out uint dwValue);
        if (wResult == TrainingCampError.B471Wait)
        {
            msg.SkipRemaining();
            SendRefusedWithValue(player, TrainingCampOpcodes.B471Ack, wResult, dwValue);
            return;
        }
        if (wResult != 1)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.B471Ack, wResult);
            return;
        }
        wResult = game.TrainingCamps.RequestB471(player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.B471Ack, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCampInviteReq (0x519230; 0x7472 {game ID}): CheckCampInvite, the target (filter
    /// 38) must be a player: above level 0x27 a mentor (above 0x3B 3, a full camp 0x6810), else a
    /// trainee (a full camp 0x6828); the target's CheckCampJoin; then the question of type 9.
    /// </summary>
    public static void OnCampInviteRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwGameID = msg.ReadUInt32();
        ushort wResult = player.CheckCampInvite(dwGameID);
        if (wResult != 1)
        {
            player.SendError(TrainingCampOpcodes.InviteAck, wResult);
            return;
        }
        wResult = player.FindTarget(game, dwGameID, TargetFilterPlayer, out CharacterObject? target);
        if (wResult != 1)
        {
            player.SendError(TrainingCampOpcodes.InviteAck, wResult);
            return;
        }
        if (target is not PlayerCharacter targetPC)
        {
            player.SendError(TrainingCampOpcodes.InviteAck, TrainingCampError.Invalid);
            return;
        }
        TrainingCamp camp = player.TrainingCamp!;
        if (targetPC.Level > TraineeMaxLevel)
        {
            if (targetPC.Level > MentorMaxLevel)
            {
                player.SendError(TrainingCampOpcodes.InviteAck, TrainingCampError.Invalid);
                return;
            }
            if (camp.IsMentorFull())
            {
                player.SendError(TrainingCampOpcodes.InviteAck, TrainingCampError.MentorFull);
                return;
            }
        }
        else if (camp.IsTraineeFull())
        {
            player.SendError(TrainingCampOpcodes.InviteAck, TrainingCampError.TraineeFull);
            return;
        }
        wResult = targetPC.CheckCampJoin(player);
        if (wResult != 1)
        {
            player.SendError(TrainingCampOpcodes.InviteAck, wResult);
            return;
        }
        wResult = game.TrainingCamps.Invite(targetPC, player, camp);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.InviteAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCampKickReq (0x5193A0; 0x7473 {name}): the leader of a camp removes a member by
    /// name (0x6815 unknown, 0x6816 himself, 0x6820 within its first day): the job 3 kind 2.
    /// </summary>
    public static void OnCampKickRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.TrainingCamp is not { } camp)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.KickAck, TrainingCampError.NoCamp);
            return;
        }
        if (!camp.IsMemberLeader(player.CharID))
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.KickAck, TrainingCampError.NotLeader);
            return;
        }
        string name = msg.ReadString();
        if (TrainingCamp.FindMemberByName(camp, name) is not { } member)
        {
            player.SendError(TrainingCampOpcodes.KickAck, TrainingCampError.NoMember);
            return;
        }
        if (member.CharID == player.CharID)
        {
            player.SendError(TrainingCampOpcodes.KickAck, TrainingCampError.NotLeader);
            return;
        }
        if (!member.IsPastFirstDay(game.LocalNow()))
        {
            player.SendError(TrainingCampOpcodes.KickAck, TrainingCampError.Kick);
            return;
        }
        ushort wResult = game.TrainingCamps.RequestRemoveMember(player, member, 2);
        if (wResult != 1)
            player.SendError(TrainingCampOpcodes.KickAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCampLeaveReq (0x519510; 0x7474): a member that is not the leader leaves after its
    /// first day: the job 3 kind 1.
    /// </summary>
    /// <remarks>The source's fix: the first-day refusal answers 0xB474 (the original 0xB473).</remarks>
    public static void OnCampLeaveRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.TrainingCamp is not { } camp)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.LeaveAck, TrainingCampError.NoCamp);
            return;
        }
        uint dwCharID = player.CharID;
        if (camp.IsMemberLeader(dwCharID))
        {
            player.SendError(TrainingCampOpcodes.LeaveAck, TrainingCampError.NotLeader);
            return;
        }
        if (camp.FindMember(dwCharID) is not { } member)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.LeaveAck, TrainingCampError.NoMember);
            return;
        }
        if (!member.IsPastFirstDay(game.LocalNow()))
        {
            player.SendError(TrainingCampOpcodes.LeaveAck, TrainingCampError.Leave);
            return;
        }
        ushort wResult = game.TrainingCamps.RequestRemoveMember(player, member, 1);
        if (wResult != 1)
            player.SendError(TrainingCampOpcodes.LeaveAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCampGraduateReq (0x519600; 0x7475 {rating}): a member that is not the leader
    /// graduates: a trainee from max level 0x28, a mentor from 0x3C (0x681A); a trainee's rating
    /// (below 5, else 5) gives the value -3 .. 5. The job 4 kind 1.
    /// </summary>
    public static void OnCampGraduateRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.TrainingCamp is not { } camp)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.GraduateAck, TrainingCampError.NoCamp);
            return;
        }
        uint dwCharID = player.CharID;
        if (camp.IsMemberLeader(dwCharID))
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.GraduateAck, TrainingCampError.State);
            return;
        }
        if (camp.FindMember(dwCharID) is not { } member)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.GraduateAck, TrainingCampError.NoMember);
            return;
        }
        bool bTooLow = false;
        if (member.IsTrainee)
            bTooLow = player.GetMaxLevel() < TraineeMaxLevel + 1;
        else if (member.IsMentor)
            bTooLow = player.GetMaxLevel() < MentorMaxLevel + 1;
        if (bTooLow)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.GraduateAck, TrainingCampError.Level);
            return;
        }
        byte byRating = msg.ReadByte();
        int nValue = 0;
        if (member.IsTrainee)
        {
            if (byRating >= 5)
            {
                player.SendError(TrainingCampOpcodes.GraduateAck, TrainingCampError.State);
                return;
            }
            nValue = s_anTraineeRating[byRating];
        }
        ushort wResult = game.TrainingCamps.RequestGraduate(player, member, 1, nValue);
        if (wResult != 1)
            player.SendError(TrainingCampOpcodes.GraduateAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCampGraduateMemberReq (0x519770; 0x7476 {name}): the leader graduates a member
    /// by name (0x6815 unknown, 5 himself; a trainee up to max level 0x28 or a mentor up to 0x3C
    /// 0x6822): the job 4 kind 0.
    /// </summary>
    public static void OnCampGraduateMemberRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.TrainingCamp is not { } camp)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.GraduateMemberAck, TrainingCampError.NoCamp);
            return;
        }
        if (!camp.IsMemberLeader(player.CharID))
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.GraduateMemberAck, TrainingCampError.NotLeader);
            return;
        }
        string name = msg.ReadString();
        if (TrainingCamp.FindMemberByName(camp, name) is not { } member)
        {
            player.SendError(TrainingCampOpcodes.GraduateMemberAck, TrainingCampError.NoMember);
            return;
        }
        if (member.CharID == player.CharID)
        {
            player.SendError(TrainingCampOpcodes.GraduateMemberAck, TrainingCampError.State);
            return;
        }
        byte byMaxLevel = member.Record!.CharMaxLevel;
        if ((member.IsTrainee && byMaxLevel <= TraineeMaxLevel + 1) || (member.IsMentor && byMaxLevel <= MentorMaxLevel + 1))
        {
            player.SendError(TrainingCampOpcodes.GraduateMemberAck, TrainingCampError.Graduate);
            return;
        }
        ushort wResult = game.TrainingCamps.RequestGraduate(player, member, 0, 1);
        if (wResult != 1)
            player.SendError(TrainingCampOpcodes.GraduateMemberAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCampReqB477 (0x519900; 0x7477 {title, text}): a blocked player (kind 0) is
    /// skipped; the leader's camp notice; a text CheckSqlInjection refuses drops the request
    /// without an answer; then the job 7.
    /// </summary>
    public static void OnCampNoticeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(0))
        {
            msg.SkipRemaining();
            return;
        }
        if (player.TrainingCamp is not { } camp)
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.NoticeAck, TrainingCampError.NoCamp);
            return;
        }
        if (!camp.IsMemberLeader(player.CharID))
        {
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.NoticeAck, TrainingCampError.NotLeader);
            return;
        }
        string first = msg.ReadString();
        string second = msg.ReadString();
        if (ShardDb.CheckSqlInjection(first, out _) == 1)
            return;
        if (ShardDb.CheckSqlInjection(second, out _) == 1)
            return;
        ushort wResult = game.TrainingCamps.RequestNotice(player, second, first);
        if (wResult != 1)
            player.SendError(TrainingCampOpcodes.NoticeAck, wResult);
    }

    /// <summary>CGObjPC::OnCampReqB478 (0x519AD0; 0x7478 {NPC ID}): the ranking board at a camp NPC (3 without one).</summary>
    public static void OnCampBoardRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!FindCampNPC(game, player, msg))
        {
            player.SendError(TrainingCampOpcodes.BoardAck, TrainingCampError.Invalid);
            return;
        }
        ushort wResult = game.TrainingCamps.SendRecruitBoard(player);
        if (wResult != 1)
            player.SendError(TrainingCampOpcodes.BoardAck, wResult);
    }

    /// <summary>CGObjPC::OnCampBoardRegisterReq (0x519B80; 0x747A): a new recruit board entry.</summary>
    public static void OnCampBoardRegisterRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.TrainingCamps.RegisterBoardEntry(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.BoardRegisterAck, wResult);
    }

    /// <summary>CGObjPC::OnCampBoardChangeReq (0x519BD0; 0x747B): a changed recruit board entry.</summary>
    public static void OnCampBoardChangeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.TrainingCamps.ChangeBoardEntry(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.BoardChangeAck, wResult);
    }

    /// <summary>CGObjPC::OnCampBoardRemoveReq (0x519C20; 0x747C): a removed recruit board entry.</summary>
    public static void OnCampBoardRemoveRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.TrainingCamps.RemoveBoardEntry(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.BoardRemoveAck, wResult);
    }

    /// <summary>CGObjPC::OnCampReqB47D (0x519C70; 0x747D): the answer to an application.</summary>
    public static void OnCampApplicationAnswerRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.TrainingCamps.AnswerApplication(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.ApplicationAnswerAck, wResult);
    }

    /// <summary>CGObjPC::OnCampReqB47E (0x519CC0; 0x747E): the application to a board entry.</summary>
    public static void OnCampApplyRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = game.TrainingCamps.Apply(player, msg);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, TrainingCampOpcodes.ApplyAck, wResult);
    }

    /// <summary>CGObjPC::OnCampRelayReq (0x519D10; 0x747F): relayed to the shard manager as 0xBC00 with the opcode 0xB47E.</summary>
    public static void OnCampRelayRequest(Game game, PlayerCharacter player, Msg msg) =>
        game.Parties.SendBC00(msg, TrainingCampOpcodes.ApplyAck);

    /// <summary>
    /// CGObjPC::OnCampBuffNoticeReq (0x519D40; 0x7483): a member that is not the leader whose
    /// save-up buff started an hour ago or more tells the shard manager 0x7C84 {own name, the
    /// leader's name, the buff's points}.
    /// </summary>
    public static void OnCampBuffNoticeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.TrainingCamp is not { } camp)
            return;
        if (camp.FindMember(player.CharID) is not { } member || member.IsLeader)
            return;
        if (member.Buffs.Count == 0 || member.GetSaveUpBuff().Record is not { } record)
            return;
        if ((uint)PlayerTrainingCamp.MinutesSince(record.StartingTime, game.LocalNow()) < 60)
            return;
        if (camp.Leader is not { } leader)
            return;
        Msg notice = new(TrainingCampOpcodes.BuffNotice);
        notice.WriteString(player.Name);
        notice.WriteString(leader.CharName);
        notice.WriteInt32(record.RemainBuffPoint);
        game.ShardManagerSender(notice);
    }
}
