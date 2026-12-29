using System.Numerics;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.NavMesh;
using JmxVsro.GameServer.Objects.Cos;

namespace JmxVsro.GameServer.Objects;

/// <summary>The values of a character's motion state (state byte 2, CGObjChar::SetMotionState).</summary>
public static class MotionStates
{
    /// <summary>Standing.</summary>
    public const byte Standing = 0;
    /// <summary>Walking.</summary>
    public const byte Walking = 2;
    /// <summary>Running.</summary>
    public const byte Running = 3;
    /// <summary>Sitting.</summary>
    public const byte Sitting = 4;
    /// <summary>The motion state 8 (a cast that keeps the character from moving).</summary>
    public const byte Casting8 = 8;
    /// <summary>Motion 12 (ChangeMotion's last kind).</summary>
    public const byte Motion12 = 0x0C;
    /// <summary>The motion state 0x10 (a cast that keeps the character from moving).</summary>
    public const byte Casting16 = 0x10;
    /// <summary>Sitting down or standing up (1.5 s, then the next state).</summary>
    public const byte Changing = 0x12;
    /// <summary>No abnormal state restricts the character (CGObjChar::GetRestrictState).</summary>
    public const byte NoRestriction = 21;
}

/// <summary>The movement and motion of a player (the CGObjMobile and CGObjChar parts of CGObjPC).</summary>
public sealed partial class PlayerCharacter
{
    /// <summary>The state change of a character to its region: game ID, kind, value (CGObjChar::SendStateChange).</summary>
    public const ushort MsgStateChange = 0x30BF;
    /// <summary>The position of a character to its region: region, position, angle, game ID (CGObjChar::BroadcastPosition).</summary>
    public const ushort MsgPosition = 0x3028;

    // The schedules of CGObjChar::Reset (m_Scheduler, CScheduledCallbacker<CGObjChar, float>): 4 s,
    // 5 s (CheckLastPlace), 0.3 s (UpdateStates), 0.3 s (UpdateAsyncJobs), then those of a player
    // (CGObjChar::Init): 1 s (OnTick1s), 60 s (OnTick60s), 600 s (OnTick600s), 10 s (OnTick10s);
    // their elapsed times.
    private static readonly float[] s_schedulePeriods = [4f, 5f, 0.3f, 0.3f, 1f, 60f, 600f, 10f];
    private readonly float[] _scheduleElapsed = new float[8];

    // The timed state changes (CAsyncJobMgr's AJStateChanger jobs of the kinds ported so far).
    private readonly List<TimedStateChange> _stateChanges = [];
    private uint _stateChangeTick;

    /// <inheritdoc/>
    public override bool HasMotionStateChange => _stateChanges.Exists(c => c.Kind == StateChangeKind.Motion);

    private enum StateChangeKind : byte
    {
        /// <summary>AJ_STATE_SLOT343: the motion state.</summary>
        Motion,
        /// <summary>AJ_STATE_TELEPORT: the move of a teleport (PlayerCharacter.Teleport.cs).</summary>
        Teleport,
        /// <summary>AJ_STATE_SLOT198: the body mode (PlayerCharacter.Revive.cs).</summary>
        BodyMode,
        /// <summary>AJ_STATE_PC_BYTE13: the job slot move of a job suit change (PlayerCharacter.JobSuit.cs).</summary>
        State13,
        /// <summary>AJ_STATE_PC_CLEAR_FLAGS: the item cooldown bits (PlayerCharacter.Potions.cs).</summary>
        ClearFlags,
    }

    private sealed class TimedStateChange(StateChangeKind kind, byte byValue, float fTimer)
    {
        public readonly StateChangeKind Kind = kind;
        public readonly byte Value = byValue;
        public float Timer = fTimer;
        /// <summary>m_nTarget / m_pTarget of a teleport.</summary>
        public TeleportTarget? Teleport;
        /// <summary>m_nTarget of a type 14 job (2: the free battle team of StartState13Job).</summary>
        public int Target;
        /// <summary>m_pTarget of a type 14 job of target 2: the free battle team.</summary>
        public byte TargetTeam;
    }

    /// <summary>m_LastPlace: the place the region last saw the player at (SaveLastPlace).</summary>
    public NavPlace LastPlace;

    // The schedules start with every reset (the constructor here).
    private void InitSchedules() => Array.Clear(_scheduleElapsed);

    /// <summary>
    /// CGObjPC::CanChangeRegion (slot 220, 0x4EB220): a player may cross into another region; not
    /// to none. A player with a cart (IHaveCart) of job state 2 may not leave a battlefield region
    /// (the info's byte 2) for one that is not (0x300C {0x0C01}, then false).
    /// </summary>
    public override bool CanChangeRegion(World.Region from, World.Region to)
    {
        if (to == null)
            return false;
        if (from != null && CosMgr.HasCart && GetJobState() == 2 && (from.Ref?.IsBattleField ?? 0) != 0 && (to.Ref?.IsBattleField ?? 0) == 0)
        {
            if (AllocClientMsg(0x300C) is { } msg)
            {
                msg.WriteUInt16(0x0C01);
                SendClientMsg(msg);
            }
            return false;
        }
        return true;
    }

    /// <summary>
    /// CGObjMobile::MoveToPlace (slot 231): CGObj::MoveToPlace; a move that was not clean (refused or
    /// collided) stops a moving player with the notice.
    /// </summary>
    public override int MoveToPlace(NavPlace place, byte byReason)
    {
        int nResult = base.MoveToPlace(place, byReason);
        if (nResult != 2 && Movement.IsMoving)
            StopMove(Movement.MoveAngle, true);
        return nResult;
    }

    /// <summary>
    /// CGObjChar::StopMove (slot 300): only a moving player stops; the movers stop facing the angle,
    /// the region gets 0xB023 {game ID, position} with <paramref name="bNotify"/>, the place is
    /// kept, a walking / running player stands. CGObjPC::StopMove (0x4EF340): a riding player stops
    /// its ride too (<see cref="CosManager.StopRide"/>).
    /// </summary>
    public override void StopMove(float fAngle, bool bNotify)
    {
        StopMoveChar(fAngle, bNotify);
        if (IsRiding)
            CosMgr.StopRide(fAngle, bNotify);
    }

    // CGObjChar::StopMove (slot 300) of a player.
    private void StopMoveChar(float fAngle, bool bNotify)
    {
        if (!Movement.IsMoving)
            return;
        Movement.StopMovers(fAngle);
        if (bNotify && _state[PlayerStateByte.Riding] != 1)
        {
            Msg msg = new(MsgStopAck);
            msg.WriteUInt32(GameID);
            WritePosition(msg);
            SendToBlock(msg);
        }
        SaveLastPlace();
        if (MotionState_ is MotionStates.Walking or MotionStates.Running)
            SetMotionState(MotionStates.Standing);
    }

    /// <summary>
    /// CGObjPC::SetSpeedMode (slot 303, 0x4EC820): a riding player sets the speed mode of its ride
    /// (<see cref="CosManager.SetRideSpeedMode"/>); otherwise CGObjChar::SetSpeedMode: the move's
    /// speed mode, a moving player walks / runs (motion 2 / 3), then <see cref="UpdateSpeed"/>.
    /// </summary>
    public void SetSpeedMode(byte byMode)
    {
        if (IsRiding)
        {
            CosMgr.SetRideSpeedMode(byMode);
            return;
        }
        Movement.SetSpeedMode(byMode);
        if (Movement.IsMoving)
            SetMotionState(byMode != 0 ? MotionStates.Running : MotionStates.Walking);
        UpdateSpeed();
    }

    /// <summary>CGObjChar::SaveLastPlace.</summary>
    public void SaveLastPlace() => LastPlace = Place;

    /// <summary>
    /// CGObjChar::BroadcastPosition: the place is kept and sent to the region (0x3028: region,
    /// position, angle, game ID).
    /// </summary>
    public void BroadcastPosition()
    {
        SaveLastPlace();
        Msg msg = new(MsgPosition);
        WritePosition(msg);
        msg.WriteUInt32(GameID);
        SendToBlock(msg);
    }

    /// <summary>
    /// CGObjChar::CheckLastPlace (every 5 s): a living player that stands away from its last place
    /// (another region or more than 10) or that moves by command more than 100 from it sends its
    /// position. A riding player is skipped (its COS checks its own place).
    /// </summary>
    public void CheckLastPlace()
    {
        if (IsRiding)
            return;
        if (LifeState != 1)
            return;
        if (!Movement.IsMoving)
        {
            Vector3 offset = LastPlace.Position - Place.Position;
            if (LastPlace.Region != Place.Region || offset.Length() > 10f)
                BroadcastPosition();
        }
        else if (Move.Type == MoveType.ByCommand && IsAwayFromLastPlace(100f))
        {
            BroadcastPosition();
        }
    }

    // CGObjChar::IsAwayFromLastPlace: a field / dungeon mix asserts (the original reads an unset
    // offset then; not away here).
    private bool IsAwayFromLastPlace(float fDistance)
    {
        if (!RegionId.TryOffset(LastPlace.Position, LastPlace.Region, Place.Position, Place.Region, out Vector3 offset))
        {
            Diagnostics.AssertFail("RegionID::GetOffsetChecked: field and dungeon");
            return false;
        }
        return fDistance < offset.Length();
    }

    /// <summary>
    /// CGObjChar::SetMotionState (slot 343): standing becomes the restricting abnormal state when
    /// there is one; then the byte. A next state with a time is set after it
    /// (<paramref name="byNext"/> 0xFF: none; 21 or more asserts). A player's parameters 25 / 26
    /// get the base modifier of key 2: 8 sitting (4), else 0.8.
    /// </summary>
    public override void SetMotionState(byte byState, byte byNext = 0xFF, float fTime = 0f)
    {
        if (_state[PlayerStateByte.Motion] == byState && byNext == 0xFF)
            return;
        if (byState == MotionStates.Standing)
        {
            byte byRestrict = FilterState.RestrictState;
            if (byRestrict != MotionStates.NoRestriction)
                byState = byRestrict;
        }
        _state[PlayerStateByte.Motion] = byState;
        float fValue = byState == MotionStates.Sitting ? 8.0f : 0.8f;
        Params.Set(ParamID.RegenHP, ParamCategory.Base, 2, fValue);
        Params.Set(ParamID.RegenMP, ParamCategory.Base, 2, fValue);
        if (byNext != 0xFF && fTime > 0f)
        {
            if (byNext >= 21)
                Diagnostics.AssertFail("CGObjChar::SetMotionState: next " + byNext);
            AddStateChange(StateChangeKind.Motion, byNext, fTime);
        }
    }

    /// <summary>
    /// CGObjChar::SendStateChange: 0x30BF {game ID, kind, value} to the region (kind 4 value 1 adds
    /// state byte 5); nothing without a command source.
    /// </summary>
    public void SendStateChange(byte byKind, byte byValue)
    {
        if (CommandSource == null)
            return;
        Msg msg = new(MsgStateChange);
        msg.WriteUInt32(GameID).WriteByte(byKind).WriteByte(byValue);
        if (byKind == 4 && byValue == 1)
            msg.WriteByte(_state[5]);
        SendToBlock(msg);
    }

    /// <summary>
    /// CGObjChar::ChangeMotion (sub_4B1480, 0x704F): 2 / 3 walk / run (from standing or moving), 4
    /// sits a standing player down or stands a sitting one up (1.5 s through
    /// <see cref="MotionStates.Changing"/>), 12 sets motion 12; the change goes to the region (kind
    /// 1). Nothing while casting, transformed by an 'msch' 1 buff, changing or riding; the automatic
    /// commands hear of the motion (sitting down ends them) and sitting down stops a move first.
    /// Another motion asserts.
    /// </summary>
    public void ChangeMotion(byte byMotion)
    {
        if (IsCasting)
            return;
        if (SkillBlock.TransformKind == 1)
            return;
        byte byCur = MotionState_;
        if (byCur == MotionStates.Changing)
            return;
        if (byMotion == MotionStates.Sitting && _state[PlayerStateByte.Riding] == 1)
            return;
        AutoCommands.OnMotionChange(byMotion);
        if (byMotion == MotionStates.Sitting && byCur is MotionStates.Walking or MotionStates.Running)
            StopMove(Movement.MoveAngle, true);
        byCur = MotionState_;
        if (byMotion == MotionStates.Sitting && byCur == byMotion)
            byMotion = MotionStates.Standing;
        else if (byMotion == MotionStates.Sitting && byCur == MotionStates.Standing)
            byMotion = MotionStates.Sitting;
        else if (byCur == byMotion)
            return;
        switch (byMotion)
        {
            case MotionStates.Walking:
            case MotionStates.Running:
                if (byCur is not (MotionStates.Standing or MotionStates.Walking or MotionStates.Running))
                    return;
                SetSpeedMode(byMotion != MotionStates.Walking ? (byte)1 : (byte)0);
                break;
            case MotionStates.Standing:
                if (byCur != MotionStates.Sitting)
                    return;
                SetMotionState(MotionStates.Changing, MotionStates.Standing, 1.5f);
                break;
            case MotionStates.Sitting:
                if (byCur != MotionStates.Standing)
                    return;
                SetMotionState(MotionStates.Changing, MotionStates.Sitting, 1.5f);
                break;
            case MotionStates.Motion12:
                SetMotionState(MotionStates.Motion12);
                break;
            default:
                Diagnostics.AssertFail("CGObjChar::ChangeMotion: motion " + byMotion);
                return;
        }
        SendStateChange(1, byMotion);
    }

    private byte MotionState_ => _state[PlayerStateByte.Motion];

    /// <summary>The buffs of the player's skill block (CGCharSkillBlock::WriteToStream).</summary>
    protected override void WriteBuffs(ServerCommon.Util.ByteStream stream, int nMode) => SkillBlock.WriteToStream(stream, nMode);

    /// <summary>
    /// CGObjChar::Update (slot 211) of a player: while a cast holds a moving player (motion 8 / 16)
    /// the player stops (UpdateCast) and nothing else runs; a moving player whose cast has activity 2
    /// stops; a player no database job holds runs the automatic commands and the navigator of
    /// <paramref name="game"/>; then the movers step (CGObjMobile::Update) and the schedules tick
    /// (UpdateStates: the skill block and the abnormal states). <paramref name="dwNow"/> is the tick count of the timed state
    /// changes (CAsyncJobMgr reads GetTickCount).
    /// </summary>
    public void Update(float fElapsed, uint dwNow, Game? game = null)
    {
        if (MotionState_ is MotionStates.Casting8 or MotionStates.Casting16 && Movement.IsMoving)
        {
            SkillEngine.UpdateCast(this);
            return;
        }
        if (Movement.IsMoving && SkillBlock.Casting?.Data.Skill.Ref.BasicActivity == 2)
            StopMove(Movement.MoveAngle, true);
        if (game != null && _state[PlayerStateByte.AsyncQuery] != 1)
        {
            AutoCommands.Update(game, out _);
            Navigator.Update(game);
        }
        UpdateDecay(game, fElapsed);
        Movement.Update(fElapsed);
        for (int i = 0; i < s_schedulePeriods.Length; ++i)
        {
            _scheduleElapsed[i] += fElapsed;
            if (_scheduleElapsed[i] < s_schedulePeriods[i])
                continue;
            _scheduleElapsed[i] -= s_schedulePeriods[i];
            switch (i)
            {
                case 0:
                    RegenerateHPMP();
                    break;
                case 1:
                    CheckLastPlace();
                    break;
                case 2:
                    game?.SkillEngine.UpdateStates(this);
                    break;
                case 3:
                    UpdateStateChanges(dwNow, game);
                    break;
                case 4:
                    OnTick1s(game);
                    break;
                case 5:
                    if (game != null)
                        OnTick60s(game);
                    break;
                case 6:
                    if (game != null)
                        OnTick600s(game);
                    break;
                case 7:
                    if (game != null)
                        OnTick10s(game);
                    break;
            }
        }
        FlushVitalChange();
    }

    // CAsyncJobMgr::AddJob: the clock starts with the first job.
    private void AddStateChange(StateChangeKind kind, byte byValue, float fTime)
    {
        if (_stateChanges.Count == 0)
            _stateChangeTick = _lastTick;
        _stateChanges.Add(new TimedStateChange(kind, byValue, fTime));
    }

    // CAsyncJobMgr::AddJob of a job with its target (StartState13Job).
    private void AddStateChange(StateChangeKind kind, byte byValue, float fTime, int nTarget, byte byTargetTeam)
    {
        AddStateChange(kind, byValue, fTime);
        TimedStateChange change = _stateChanges[^1];
        change.Target = nTarget;
        change.TargetTeam = byTargetTeam;
    }

    private uint _lastTick;

    /// <summary>
    /// The value WriteStateToStream gives the job of the state 0x13 (ASYNC_JOB_STATE13): the timer
    /// left (the float +0x10 of the job), truncated to a byte; 0 without the job.
    /// </summary>
    private byte State13JobValue()
    {
        foreach (TimedStateChange change in _stateChanges)
        {
            if (change.Kind == StateChangeKind.State13)
                return unchecked((byte)(int)change.Timer);
        }
        return 0;
    }

    /// <summary>
    /// CAsyncJobMgr::Update (CGObjChar::UpdateAsyncJobs, every 0.3 s): the elapsed tick count since
    /// the last update; every change whose timer ran out applies and goes.
    /// </summary>
    public void UpdateStateChanges(uint dwNow, Game? game = null)
    {
        _lastTick = dwNow;
        if (_stateChanges.Count == 0)
            return;
        float fElapsed = (float)(unchecked(dwNow - _stateChangeTick) / 1000.0);
        _stateChangeTick = dwNow;
        for (int i = 0; i < _stateChanges.Count;)
        {
            TimedStateChange change = _stateChanges[i];
            change.Timer -= fElapsed;
            if (change.Timer > 0f)
            {
                ++i;
                continue;
            }
            _stateChanges.RemoveAt(i);
            switch (change.Kind)
            {
                case StateChangeKind.Motion:
                    SetMotionState(change.Value);
                    break;
                case StateChangeKind.Teleport:
                    // A job that waits stays where it was (AJStateChanger::Update returned 1).
                    if (UpdateTeleportJob(change, game))
                        _stateChanges.Insert(i++, change);
                    break;
                case StateChangeKind.BodyMode:
                    // A body mode of 4 stays.
                    if (BodyMode != 4)
                        SetBodyMode(change.Value, 0xFF, 0f, 0);
                    break;
                case StateChangeKind.State13:
                    // ApplyJobEquipMove: a job of target 2 sets the free battle team instead.
                    if (change.Target == 2)
                        SetFreeBattleTeam(change.TargetTeam);
                    else
                        ApplyJobEquipMove(game);
                    if (change.Value != 0)
                        Diagnostics.AssertFail("AJStateChanger::Update: state 0x13 value");
                    SetStateByte13(change.Value);
                    break;
                case StateChangeKind.ClearFlags:
                    ClearItemCoolFlags(change.Value);
                    break;
            }
        }
    }
}
