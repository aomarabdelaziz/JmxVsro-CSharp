using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.TradeJobs;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The job (trader / thief / hunter) requests of a player at the job NPCs
/// (GObjPC_MsgHandler.cpp:3678 .. 3990, 0x70E1 .. 0x70E6): join, leave, nick name, ranking, reward and
/// the old jobs. The database work goes through <see cref="TrijobJob"/>, its answers through
/// <see cref="TrijobAnswers"/>.
/// </summary>
public static class TrijobCommands
{
    /// <summary>The opcodes of the job requests.</summary>
    public static class Opcodes
    {
        /// <summary>CGObjPC::OnTrijobJoinReq.</summary>
        public const ushort JoinReq = 0x70E1;
        /// <summary>CGObjPC::OnTrijobLeaveReq.</summary>
        public const ushort LeaveReq = 0x70E2;
        /// <summary>CGObjPC::OnTrijobNickNameReq.</summary>
        public const ushort NickNameReq = 0x70E3;
        /// <summary>CGObjPC::OnTrijobRankingReq.</summary>
        public const ushort RankingReq = 0x70E4;
        /// <summary>CGObjPC::OnTrijobRewardReq.</summary>
        public const ushort RewardReq = 0x70E5;
        /// <summary>CGObjPC::OnTrijobOldDataReq.</summary>
        public const ushort OldDataReq = 0x70E6;
    }

    /// <summary>The errors of the job requests (TRIJOB_ERR_*).</summary>
    public static class Errors
    {
        /// <summary>TRIJOB_ERR_GOLD.</summary>
        public const ushort Gold = 0x4807;
        /// <summary>TRIJOB_ERR_INTERACTION.</summary>
        public const ushort Interaction = 0x480F;
        /// <summary>TRIJOB_ERR_LEVEL.</summary>
        public const ushort Level = 0x4819;
        /// <summary>TRIJOB_ERR_HAS_JOB.</summary>
        public const ushort HasJob = 0x4820;
        /// <summary>TRIJOB_ERR_NO_JOB_STATE.</summary>
        public const ushort NoJobState = 0x4822;
        /// <summary>TRIJOB_ERR_NAME.</summary>
        public const ushort Name = 0x4823;
        /// <summary>TRIJOB_ERR_SERVICE.</summary>
        public const ushort Service = 0x4824;
        /// <summary>TRIJOB_ERR_TYPE.</summary>
        public const ushort Type = 0x4828;
        /// <summary>TRIJOB_ERR_NO_REWARD.</summary>
        public const ushort NoReward = 0x482A;
        /// <summary>TRIJOB_ERR_QUEST.</summary>
        public const ushort Quest = 0x482E;
    }

    /// <summary>INTERACTION_TRIJOB_FIRST: the interaction of the job type 1 (20 .. 22 for 1 .. 3).</summary>
    public const byte InteractionFirst = 20;
    /// <summary>TRIJOB_JOB_STATE: the job state of a player out of the job suit.</summary>
    public const byte JobStateNone = 4;
    /// <summary>TRIJOB_NAME_MIN / TRIJOB_NAME_MAX: the length of a nick name.</summary>
    public const int NameMin = 2, NameMax = 12;
    // The gold reason of a reward taken.
    private const int GoldReasonReward = 12;

    private static int s_nQuestKeepsJobNoted;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(Opcodes.JoinReq, OnJoinRequest);
        table.RegisterPlayer(Opcodes.LeaveReq, OnLeaveRequest);
        table.RegisterPlayer(Opcodes.NickNameReq, OnNickNameRequest);
        table.RegisterPlayer(Opcodes.RankingReq, OnRankingRequest);
        table.RegisterPlayer(Opcodes.RewardReq, OnRewardRequest);
        table.RegisterPlayer(Opcodes.OldDataReq, OnOldDataRequest);
    }

    /// <summary>
    /// CGObjPC::OnTrijobJoinReq (0x70E1, 0x5120F0): the NPC ID and the job type (1 .. 3). The NPC of
    /// the interaction (3), a type 1 .. 3 (0x4828) the NPC offers (interaction 20 + type - 1, 0x480F),
    /// level 20 (0x4819), no job (0x4820), the fee 5000 x (level - 20) (0x4807) and no rejoin penalty
    /// (timed job 2 / 2, 0x4824); then a trader joins through _InsertCharTrijobSafeTradeData (kind 6,
    /// task 1), the others through _QueryOldTrijobInfo (kind 0, task 0). 2 when it cannot be posted.
    /// </summary>
    private static void OnJoinRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        if (player.FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc) != 1 || npc == null)
        {
            player.SendError(TrijobAnswers.JoinAck, 3);
            return;
        }
        if (byType is < 1 or > 3)
        {
            player.SendError(TrijobAnswers.JoinAck, Errors.Type);
            return;
        }
        if (!npc.HasInteraction((byte)(InteractionFirst + byType - 1)))
        {
            player.SendError(TrijobAnswers.JoinAck, Errors.Interaction);
            return;
        }
        if (player.Level < TrijobAnswers.MinLevel)
        {
            player.SendError(TrijobAnswers.JoinAck, Errors.Level);
            return;
        }
        if (player.TrijobJobType != 0)
        {
            player.SendError(TrijobAnswers.JoinAck, Errors.HasJob);
            return;
        }
        if (player.Record.RemainGold < TrijobAnswers.JoinFee * (player.Level - TrijobAnswers.MinLevel))
        {
            player.SendError(TrijobAnswers.JoinAck, Errors.Gold);
            return;
        }
        if (player.TimedJobMgr.HasJobWithID(TimedJobCategory.Penalty, TrijobAnswers.RejoinJobID))
        {
            player.SendError(TrijobAnswers.JoinAck, Errors.Service);
            return;
        }
        TrijobJobData data = TrijobJobData.OfType(byType);
        bool bPosted = byType == TrijobType.Trader
            ? TrijobAnswers.Post(game, player, TrijobJobKind.InsertSafeTrade, data, 1)
            : TrijobAnswers.Post(game, player, TrijobJobKind.QueryOldInfo, data, 0);
        if (!bPosted)
            player.SendError(TrijobAnswers.JoinAck, 2);
    }

    /// <summary>
    /// CGObjPC::OnTrijobLeaveReq (0x70E2, 0x5122B0): the NPC ID. The NPC of the interaction (3), a job
    /// (0x4828) the NPC offers (0x480F), the job suit taken off (job state 4, 0x4822) and no quest that
    /// keeps the job (0x482E); a trader leaves through _DeleteCharTrijobSafeTradeData (kind 7, task 0;
    /// 2 when it cannot be posted), a thief or hunter at once (<see cref="TrijobAnswers.LeaveJob"/>).
    /// </summary>
    /// <remarks>Not ported yet: the quests that keep the job (CGObjPC_QuestManager::Sub572340, Phase 8): none does.</remarks>
    private static void OnLeaveRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        if (player.FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc) != 1 || npc == null)
        {
            player.SendError(TrijobAnswers.LeaveAck, 3);
            return;
        }
        byte byType = player.TrijobJobType;
        if (byType is < 1 or > 3)
        {
            player.SendError(TrijobAnswers.LeaveAck, Errors.Type);
            return;
        }
        if (!npc.HasInteraction((byte)(InteractionFirst + byType - 1)))
        {
            player.SendError(TrijobAnswers.LeaveAck, Errors.Interaction);
            return;
        }
        if (player.GetJobState() != JobStateNone)
        {
            player.SendError(TrijobAnswers.LeaveAck, Errors.NoJobState);
            return;
        }
        NoteOnce(ref s_nQuestKeepsJobNoted, "the quests that keep a trade job (CGObjPC_QuestManager::Sub572340, 0x482E; Phase 8)");
        if (player.TrijobJobType == TrijobType.Trader)
        {
            if (!TrijobAnswers.Post(game, player, TrijobJobKind.DeleteSafeTrade, TrijobJobData.OfType(player.TrijobJobType), 0))
                player.SendError(TrijobAnswers.LeaveAck, 2);
            return;
        }
        TrijobAnswers.LeaveJob(game, player);
    }

    /// <summary>
    /// CGObjPC::OnTrijobNickNameReq (0x70E3, 0x512540): the NPC ID, the kind and the nick name. The NPC
    /// of the interaction (3), a job (0x4828) the NPC offers (0x480F), the job state 4 (0x4822) and a
    /// valid character name (0x4823); kind 0 asks whether the name may be taken (_CanAssignThisNickName,
    /// kind 1), kind 1 takes it (_AssignNickName, kind 2; 2 .. 12 characters (0x4823), 50000 x level
    /// gold when the player has a nick name (0x4807)); another kind 0x480F; a name of 64 characters or
    /// more 0x4823. Both are posted to task 1 (2 when they cannot be). An error answers {2, error,
    /// kind, name}.
    /// </summary>
    private static void OnNickNameRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        string name = msg.ReadString();
        if (player.FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc) != 1 || npc == null)
        {
            SendNickNameError(player, 3, byKind, name);
            return;
        }
        byte byType = player.TrijobJobType;
        if (byType is < 1 or > 3)
        {
            SendNickNameError(player, Errors.Type, byKind, name);
            return;
        }
        if (!npc.HasInteraction((byte)(InteractionFirst + byType - 1)))
        {
            SendNickNameError(player, Errors.Interaction, byKind, name);
            return;
        }
        if (player.GetJobState() != JobStateNone)
        {
            SendNickNameError(player, Errors.NoJobState, byKind, name);
            return;
        }
        if (!game.IsValidCharName(name))
        {
            SendNickNameError(player, Errors.Name, byKind, name);
            return;
        }
        TrijobJobKind kind = TrijobJobKind.AssignNickName;
        if (byKind == 0)
        {
            kind = TrijobJobKind.CanAssignNickName;
        }
        else if (byKind == 1)
        {
            if (name.Length > NameMax || name.Length < NameMin)
            {
                SendNickNameError(player, Errors.Name, byKind, name);
                return;
            }
            if (player.NickName.Length > 0 && player.Record.RemainGold < (long)TrijobAnswers.RenameFee * player.Level)
            {
                SendNickNameError(player, Errors.Gold, byKind, name);
                return;
            }
        }
        else
        {
            SendNickNameError(player, Errors.Interaction, byKind, name);
            return;
        }
        // Kind 0 does not limit the length: a name that does not fit the 64 bytes is refused.
        if (name.Length >= 0x40)
        {
            SendNickNameError(player, Errors.Name, byKind, name);
            return;
        }
        if (!TrijobAnswers.Post(game, player, kind, TrijobJobData.OfName(name), 1))
            SendNickNameError(player, 2, byKind, name);
    }

    /// <summary>
    /// CGObjPC::OnTrijobRankingReq (0x70E4, 0x512C20): the NPC ID, the job type (1 .. 3) and the kind
    /// (0 the activity ranking, 1 the contribution ranking): {1, type, kind, the ranking packet of the
    /// reference data}. The NPC of the interaction (3), the type (0x4828), the kind (0x480F); an error
    /// answers {2, error, type, kind}.
    /// </summary>
    private static void OnRankingRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        byte byKind = msg.ReadByte();
        if (player.FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc) != 1 || npc == null)
        {
            SendRankingError(player, 3, byType, byKind);
            return;
        }
        if (byType == 0 || byType > 3)
        {
            SendRankingError(player, Errors.Type, byType, byKind);
            return;
        }
        ServerCommon.Reference.ReferenceData refData = game.Services.RefData;
        ReadOnlySpan<byte> data;
        if (byKind == 0)
            data = refData.GetRankingActivityPacket(byType);
        else if (byKind == 1)
            data = refData.GetRankingContributionPacket(byType);
        else
        {
            SendRankingError(player, Errors.Interaction, byType, byKind);
            return;
        }
        if (player.AllocClientMsg(TrijobAnswers.RankingAck) is not { } ack)
            return;
        ack.WriteByte(1).WriteByte(byType).WriteByte(byKind).WriteBytes(data);
        player.SendClientMsg(ack);
    }

    /// <summary>
    /// CGObjPC::OnTrijobRewardReq (0x70E5, 0x512E70): the NPC ID and the operation. A thief
    /// (interaction 21) or hunter (22; another job 0x4828, an NPC without it 0x480F) sees the reward of
    /// the job (op 0, {1, 0, reward}) or takes it as gold (op 1: 0x482A without one; the gold (reason
    /// 12), the reward cleared, {1, 1, reward}, the save (0x480) and the char log 0x60 {reward}); another
    /// operation 0x480F. An error answers {2, error, op}.
    /// </summary>
    private static void OnRewardRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        byte byOp = msg.ReadByte();
        if (player.FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc) != 1 || npc == null)
        {
            SendRewardError(player, 3, byOp);
            return;
        }
        byte byInteraction;
        switch (player.TrijobJobType)
        {
            case TrijobType.Thief:
                byInteraction = 21;
                break;
            case TrijobType.Hunter:
                byInteraction = 22;
                break;
            default:
                SendRewardError(player, Errors.Type, byOp);
                return;
        }
        if (!npc.HasInteraction(byInteraction))
        {
            SendRewardError(player, Errors.Interaction, byOp);
            return;
        }
        if (byOp == 0)
        {
            SendReward(player, byOp, unchecked((uint)player.Trijob!.Reward));
            return;
        }
        if (byOp != 1)
        {
            SendRewardError(player, Errors.Interaction, byOp);
            return;
        }
        uint dwReward = unchecked((uint)player.Trijob!.Reward);
        if (dwReward == 0)
        {
            SendRewardError(player, Errors.NoReward, byOp);
            return;
        }
        player.OffsetGold(game.Services.Log, dwReward, GoldReasonReward, 1, 0);
        player.ClearTrijobReward();
        SendReward(player, byOp, dwReward);
        game.BackupPlayer(player, 0x480);
        game.Services.Log.LogChar(null, player, 0x60, dwReward, 0);
    }

    private static void SendReward(PlayerCharacter player, byte byOp, uint dwReward)
    {
        if (player.AllocClientMsg(TrijobAnswers.RewardAck) is not { } ack)
            return;
        ack.WriteByte(1).WriteByte(byOp).WriteUInt32(dwReward);
        player.SendClientMsg(ack);
    }

    /// <summary>
    /// CGObjPC::OnTrijobOldDataReq (0x70E6, 0x513190): the NPC ID; the old jobs of the player are
    /// queried (_GetOldTrijobData, kind 5, task 0). The NPC of the interaction (3); 2 when the job
    /// cannot be posted.
    /// </summary>
    private static void OnOldDataRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        if (player.FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc) != 1 || npc == null)
        {
            player.SendError(TrijobAnswers.OldDataAck, 3);
            return;
        }
        if (!TrijobAnswers.Post(game, player, TrijobJobKind.GetOldData, default, 0))
            player.SendError(TrijobAnswers.OldDataAck, 2);
    }

    // SendNickNameError (GObjPC_MsgHandler.cpp:818): 0xB0E3 {2, error, kind, name}.
    private static void SendNickNameError(PlayerCharacter player, ushort wError, byte byKind, string name)
    {
        if (player.AllocClientMsg(TrijobAnswers.NickNameAck) is not { } ack)
            return;
        ack.WriteByte(2).WriteUInt16(wError).WriteByte(byKind).WriteString(name);
        player.SendClientMsg(ack);
    }

    // SendRankingError (GObjPC_MsgHandler.cpp:829): 0xB0E4 {2, error, type, kind}.
    private static void SendRankingError(PlayerCharacter player, ushort wError, byte byType, byte byKind)
    {
        if (player.AllocClientMsg(TrijobAnswers.RankingAck) is not { } ack)
            return;
        ack.WriteByte(2).WriteUInt16(wError).WriteByte(byType).WriteByte(byKind);
        player.SendClientMsg(ack);
    }

    // SendRewardError (GObjPC_MsgHandler.cpp:840): 0xB0E5 {2, error, op}.
    private static void SendRewardError(PlayerCharacter player, ushort wError, byte byOp)
    {
        if (player.AllocClientMsg(TrijobAnswers.RewardAck) is not { } ack)
            return;
        ack.WriteByte(2).WriteUInt16(wError).WriteByte(byOp);
        player.SendClientMsg(ack);
    }

    private static void NoteOnce(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
