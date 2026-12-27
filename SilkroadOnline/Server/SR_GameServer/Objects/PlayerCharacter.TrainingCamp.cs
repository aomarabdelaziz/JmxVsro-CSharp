using JmxVsro.GameServer.Social.TrainingCamps;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Objects;

// The training camp of a player (GObjPC.cpp: the checks of the camp requests, the exp buffs,
// GetTrainingCampID, GetHonorPoint, NotifyTrainingCampExpBuff / NotifyTrainingCampBuffs).
public sealed partial class PlayerCharacter
{
    private static int s_nCampTickNoted;

    /// <summary>+1CCC m_pTrainingCamp: the camp of the player, null for none.</summary>
    public TrainingCamp? TrainingCamp { get; internal set; }

    /// <summary>The camp penalty jobs of the checks: CTimedJobManager::HasJobWithID (category 2, TIMED_JOB_PENALTY).</summary>
    private bool HasCampPenalty(int nJobID) => TimedJobMgr.HasJobWithID(TimedJobPenalty, nJobID);

    /// <summary>
    /// sub_4E4680 (the creation of a camp): busy 0x6808, not alive 0x6807, below level 60 0x6809,
    /// below 100000 gold 0x680A, in a camp 0x6812; the penalty 2 / 7 gives 0x681C with its
    /// seconds left (the seconds from now to its end time, at least 0); else 1.
    /// </summary>
    public ushort CheckCreateCamp(Game game, out uint dwSecondsLeft)
    {
        dwSecondsLeft = 0;
        if (_state[PlayerStateByte.AsyncQuery] == 1)
            return TrainingCampError.Busy;
        if (LifeState != 1)
            return TrainingCampError.NotAlive;
        if (Level < 60)
            return TrainingCampError.CreateLevel;
        if (Record.RemainGold < 100000)
            return TrainingCampError.CreateGold;
        if (TrainingCamp != null)
            return TrainingCampError.InCamp;
        if (TimedJobMgr.FindJobWithID(TimedJobPenalty, 7) is not { } entry)
            return 1;
        int nSpan = unchecked(entry.TimeToKeep - (int)game.UnixNow());
        dwSecondsLeft = nSpan < 0 ? 0 : unchecked((uint)nSpan);
        return TrainingCampError.CreateWait;
    }

    /// <summary>
    /// sub_4E4780 (0x7471): busy / not alive, no camp 3, not its leader 0x6816; the seconds left
    /// of the camp's first week: 0x681D while there are some, else 1.
    /// </summary>
    public ushort CheckCampLeaderRequest(Game game, out uint dwSecondsLeft)
    {
        dwSecondsLeft = 0;
        if (_state[PlayerStateByte.AsyncQuery] == 1)
            return TrainingCampError.Busy;
        if (LifeState != 1)
            return TrainingCampError.NotAlive;
        if (TrainingCamp is not { } camp)
            return 3;
        if (!camp.IsMemberLeader(CharID))
            return TrainingCampError.NotLeader;
        dwSecondsLeft = camp.GetFirstWeekSecondsLeft(game.LocalNow());
        return dwSecondsLeft != 0 ? TrainingCampError.B471Wait : (ushort)1;
    }

    /// <summary>
    /// sub_4E4800 (0x7472): busy / not alive, no camp or the own game ID 3, not its leader
    /// 0x6816; the penalty 2 / 8 0x681F, else 1.
    /// </summary>
    public ushort CheckCampInvite(uint dwGameID)
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1)
            return TrainingCampError.Busy;
        if (LifeState != 1)
            return TrainingCampError.NotAlive;
        if (TrainingCamp is not { } camp)
            return 3;
        if (!camp.IsMemberLeader(CharID))
            return TrainingCampError.NotLeader;
        if (dwGameID == GameID)
            return 3;
        return HasCampPenalty(8) ? TrainingCampError.InvitePenalty : (ushort)1;
    }

    /// <summary>
    /// sub_4E4890 (the invited player): busy or a stall 0x6806, not alive 3, the penalty 2 / 9 or
    /// 10 0x681E; 1 without a camp, 0x680F in the inviter's camp, else 0x6812.
    /// </summary>
    /// <remarks>The original reads the inviter's camp without a test; an inviter without one counts as ID 0 here.</remarks>
    public ushort CheckCampJoin(PlayerCharacter inviter)
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1 || _state[PlayerStateByte.Stall] != 0)
            return TrainingCampError.JoinBusy;
        if (LifeState != 1)
            return 3;
        if (HasCampPenalty(9) || HasCampPenalty(10))
            return TrainingCampError.JoinPenalty;
        if (TrainingCamp is not { } camp)
            return 1;
        return camp.GetID() != inviter.GetTrainingCampID() ? TrainingCampError.InCamp : TrainingCampError.SameCamp;
    }

    /// <summary>
    /// CQue_CGObjNPCNPC::vf01 (0x4E4950, the new board entry): busy or not alive 0x6808, the state
    /// 0x13 0x6823, no camp ID 0x6824, no camp of the ID 3, not its leader 0x6816; the penalty 2 /
    /// 8 0x681F, else 1.
    /// </summary>
    public ushort CheckCampLeaderAction(Game game)
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1)
            return TrainingCampError.Busy;
        if (LifeState != 1)
            return TrainingCampError.Busy;
        if (_state[PlayerStateByte.State13] != 0)
            return TrainingCampError.State13;
        uint dwCampID = GetTrainingCampID();
        if (dwCampID == 0)
            return TrainingCampError.NoCampID;
        if (game.TrainingCamps.FindCampByID(dwCampID) is not { } camp)
            return 3;
        if (!camp.IsMemberLeader(CharID))
            return TrainingCampError.NotLeader;
        return HasCampPenalty(8) ? TrainingCampError.InvitePenalty : (ushort)1;
    }

    /// <summary>
    /// sub_4E4A10 / sub_4E4A90 (CheckCampLeader2; the changed and removed board entries): busy or
    /// not alive 0x6808, no camp ID 0x6824, no camp of the ID 3, not its leader 0x6816, else 1.
    /// </summary>
    public ushort CheckCampLeader(Game game)
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1)
            return TrainingCampError.Busy;
        if (LifeState != 1)
            return TrainingCampError.Busy;
        uint dwCampID = GetTrainingCampID();
        if (dwCampID == 0)
            return TrainingCampError.NoCampID;
        if (game.TrainingCamps.FindCampByID(dwCampID) is not { } camp)
            return 3;
        return camp.IsMemberLeader(CharID) ? (ushort)1 : TrainingCampError.NotLeader;
    }

    /// <summary>
    /// sub_4E4AA0 (0x747E, the application): busy 0x6808, neither alive nor dead 3, the penalty 2 /
    /// 9 or 10 0x681E; 0x6812 with a camp, else 1.
    /// </summary>
    public ushort CheckCampApply()
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1)
            return TrainingCampError.Busy;
        if (LifeState is not (1 or 2))
            return 3;
        if (HasCampPenalty(9) || HasCampPenalty(10))
            return TrainingCampError.JoinPenalty;
        return GetTrainingCampID() != 0 ? TrainingCampError.InCamp : (ushort)1;
    }

    /// <summary>sub_4E4650 (the new camp): 100000 gold (reason 0x16, 0x304E), then BackupData (0x80, 0).</summary>
    public void PayGold100000(Game game)
    {
        OffsetGold(game.Services.Log, -100000, 0x16, 1, 0);
        game.BackupPlayer(this, 0x80);
    }

    /// <summary>sub_4EA5F0: the ID of the player's camp, 0 without one.</summary>
    public uint GetTrainingCampID() => TrainingCamp?.GetID() ?? 0;

    /// <summary>sub_4EA600: the honor points of the player's member record, 0 without a camp or member.</summary>
    public uint GetHonorPoint()
    {
        if (TrainingCamp?.FindMember(CharID) is not { } member)
            return 0;
        return member.Record is { } record ? unchecked((uint)record.HonorPoint) : 0;
    }

    // -- the exp buffs -------------------------------------------------------------------------------

    /// <summary>
    /// sub_4E4410 (the save-up buff of the player): the manager takes the kind
    /// (OnSaveUpBuffChanged); a kind without donor (5, 8, 9) sends 0x3C82 {kind}, another one
    /// 0x3C82 {kind, minutes left, points} of the save-up buff (nothing without it).
    /// </summary>
    public void UpdateSaveUpBuff(Game game, byte byKind)
    {
        if (!game.TrainingCamps.OnSaveUpBuffChanged(CharID, byKind))
            return;
        if (TrainingCampBuffKind.IsWithoutDonor(byKind))
        {
            if (AllocClientMsg(TrainingCampOpcodes.SaveUpBuffState) is { } state)
            {
                state.WriteByte(byKind);
                SendClientMsg(state);
            }
            return;
        }
        if (TrainingCamp?.FindMember(CharID) is not { } member || member.Buffs.Count == 0)
            return;
        if (member.GetSaveUpBuff().Record is not { } record)
            return;
        int nLeft = PlayerTrainingCamp.MinutesLeft(record.StartingTime, game.LocalNow());
        if (AllocClientMsg(TrainingCampOpcodes.SaveUpBuffState) is { } msg)
        {
            msg.WriteByte(byKind).WriteInt32(nLeft).WriteInt32(record.RemainBuffPoint);
            SendClientMsg(msg);
        }
    }

    /// <summary>
    /// sub_4E4580 (a donor buff of the player): when the manager took it (UpdateExpBuffOfPC),
    /// 0xB483 {kind, 1, the minutes left, donor, value}.
    /// </summary>
    public void UpdateTrainingCampExpBuff(Game game, byte byKind, uint dwValue, uint dwDonor)
    {
        if (game.TrainingCamps.UpdateExpBuffOfPC(this, byKind, unchecked((int)dwValue), dwDonor, out uint dwResult) == 0)
            return;
        if (AllocClientMsg(TrainingCampOpcodes.ExpBuffAck) is { } msg)
        {
            msg.WriteByte(byKind).WriteByte(1).WriteUInt32(dwResult).WriteUInt32(dwDonor).WriteUInt32(dwValue);
            SendClientMsg(msg);
        }
    }

    /// <summary>
    /// sub_4E4170 (a level above the maximum from level 40): a trainee ends his save-up buff (kind
    /// 8, when it is on) and, once per buff slot, the first donor buff of type 4 (kind 8).
    /// </summary>
    /// <remarks>The original reads the camp and the member without a test; without them nothing happens here.</remarks>
    public void EndTraineeBuffs(Game game)
    {
        if (TrainingCamp?.FindMember(CharID) is not { IsTrainee: true } member)
            return;
        if (member.BuffType12 == 1)
            UpdateSaveUpBuff(game, TrainingCampBuffKind.Graduated);
        for (int i = 0; i < member.Buffs.Count; ++i)
        {
            if (member.FindDonorBuff()?.Record is { } record)
                UpdateTrainingCampExpBuff(game, TrainingCampBuffKind.Graduated, 0, (uint)record.DonorCharID);
        }
    }

    /// <summary>
    /// sub_4EB860 (CGObjPC::OnTick60s, the logout): the save-up buff (slot 0) of a member whose
    /// buff is on, unless of type 2: at the notify time (forced, a full ten minutes or the last
    /// ten) 0x3C86 {minutes left}, or the end (UpdateSaveUpBuff 7); a changed record is saved
    /// (kind 1, buff type 10).
    /// </summary>
    /// <remarks>Not ported yet: the 60 s tick of the player (CGObjPC::OnTick60s); only the logout calls it.</remarks>
    public void NotifyTrainingCampExpBuff(Game game, bool bForce)
    {
        if (TrainingCamp?.FindMember(CharID) is not { } member)
            return;
        NoteCampTick();
        if (member.BuffType12 == 0)
            return;
        if (member.Buffs.Count == 0 || member.Buffs[0].Record is not { } record || record.BuffType == 2)
            return;
        int nRemain = PlayerTrainingCamp.MinutesLeft(record.StartingTime, game.LocalNow());
        if (!PlayerTrainingCamp.IsNotifyTime(bForce, nRemain))
            return;
        if (nRemain > 0)
        {
            if (AllocClientMsg(TrainingCampOpcodes.SaveUpBuffMinutes) is { } msg)
            {
                msg.WriteInt32(nRemain);
                SendClientMsg(msg);
            }
        }
        else
        {
            UpdateSaveUpBuff(game, TrainingCampBuffKind.StayOnExpired);
        }
        if (member.Buffs[0].Record is not { Dirty: not 0 })
            return;
        game.TrainingCamps.PostBuffQuery(TrainingCampQueryJob.KindSaveUpBuff, CharID, 0, TrainingCampBuffKind.Save, string.Empty, -1);
    }

    /// <summary>
    /// sub_4EBA60 (CGObjPC::OnTick60s, the logout): the donor buffs of the slots 1 .. of the
    /// class: at the notify time 0x3C87 {minutes left, donor}, or the end (kind 5); a changed
    /// record is saved (kind 2, the donor, buff type 10).
    /// </summary>
    public void NotifyTrainingCampBuffs(Game game, bool bForce)
    {
        if (TrainingCamp?.FindMember(CharID) is not { } member)
            return;
        member.CountDonorBuffs();
        int nSlots = member.GetBuffSlotCount();
        for (int i = 1; i < nSlots && i < member.Buffs.Count; ++i)
        {
            if (member.Buffs[i].Record is not { } record)
                continue;
            int nRemain = PlayerTrainingCamp.MinutesLeft(record.StartingTime, game.LocalNow());
            if (!PlayerTrainingCamp.IsNotifyTime(bForce, nRemain))
                continue;
            if (nRemain > 0)
            {
                if (AllocClientMsg(TrainingCampOpcodes.DonorBuffMinutes) is { } msg)
                {
                    msg.WriteInt32(nRemain).WriteInt32(record.DonorCharID);
                    SendClientMsg(msg);
                }
            }
            else
            {
                UpdateTrainingCampExpBuff(game, TrainingCampBuffKind.Expired, 0, (uint)record.DonorCharID);
            }
            if (member.Buffs[i].Record is not { Dirty: not 0 } saved)
                continue;
            game.TrainingCamps.PostBuffQuery(TrainingCampQueryJob.KindExpBuff, CharID, (uint)saved.DonorCharID, TrainingCampBuffKind.Save, string.Empty, -1);
        }
    }

    private static void NoteCampTick() =>
        PlayerTrainingCamp.NoteOnce(ref s_nCampTickNoted, "the 60 s tick of the camp buffs (CGObjPC::OnTick60s: NotifyTrainingCampExpBuff / NotifyTrainingCampBuffs; the player's 60 s schedule, Phase 4): only the logout tells them");

    /// <summary>
    /// The camp part of CGObjPC::SetLevel: 0x7C81 {5, camp, CharID, 6, level}; a level above the
    /// old maximum ends a trainee's buffs from level 40 (<see cref="EndTraineeBuffs"/>) and sends
    /// 0x7C81 {5, camp, CharID, 2, level}.
    /// </summary>
    internal void OnCampLevelChanged(Game game, byte byLevel, byte byOldMaxLevel)
    {
        if (TrainingCamp is not { } camp)
            return;
        Social.TrainingCamps.TrainingCamp.SendMemberChanged(game, camp, CharID, 6, byLevel);
        if (byLevel <= byOldMaxLevel)
            return;
        if (byLevel >= 40)
            EndTraineeBuffs(game);
        Social.TrainingCamps.TrainingCamp.SendMemberChanged(game, camp, CharID, 2, byLevel);
    }
}
