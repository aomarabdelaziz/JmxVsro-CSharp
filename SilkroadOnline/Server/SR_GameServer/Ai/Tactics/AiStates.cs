using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>SPAWN (CAIState_SPAWN, AIState.cpp): the self skills go out; after 3 s AI event 33 (IDLE).</summary>
public class AiStateSpawn(AiTactics tactics) : AiState(tactics, AiStateID.Spawn)
{
    /// <summary>CAIState_SPAWN::Enter: refused (-1) without a reference or with flag 8; the self skill commands.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        if (Tactics.Ref == null || (Tactics.Ref.Dw90 & 8) != 0)
            return -1;
        BaseEnter();
        Tactics.SendSkillCmds();
        return 0;
    }

    /// <summary>CAIState_SPAWN::Update: 3 s after Enter, AI event 33.</summary>
    public override int Update()
    {
        if (unchecked(Tactics.Tick - StartTime) > 3000)
            OnAIEvent(33, 0, 0);
        return 0;
    }
}

/// <summary>
/// CAISTATE_CUSTOM_SPAWN_SUMMON_SHYTAN (AISTATE_CUSTOM_SPAWN_SUMMON_SHYTAN.cpp): SPAWN that waits
/// for the activation of the AI (event 15: IDLE) instead of the 3 s. Its own ID is 17, but the
/// state ID it answers is SPAWN's (the original's GetStateID slot is SPAWN's).
/// </summary>
public sealed class AiStateCustomSpawnSummonShytan(AiTactics tactics) : AiStateSpawn(tactics)
{
    /// <summary>The custom state's own ID (m_wStateID 17).</summary>
    public static int OwnID => AiStateID.CustomSpawnSummonShytan;

    /// <summary>ReturnConst_0_6: nothing.</summary>
    public override int Update() => 0;

    /// <summary>vf30 (0x55B010): IDLE; 1.</summary>
    protected override int OnCSNM15(uint dwParam1, uint dwParam2)
    {
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 1;
    }
}

/// <summary>IDLE (CAIState_IDLE, AIState_BATTLE.cpp): a random time standing, the scans, then IDLE again or WANDER.</summary>
public sealed class AiStateIdle(AiTactics tactics) : AiState(tactics, AiStateID.Idle)
{
    /// <summary>
    /// CAIState_IDLE::Enter: the duration of kind 1 (2 .. 6 s), no target; a mover out of its home
    /// radius goes home (AI event 38).
    /// </summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Duration = unchecked((uint)AiTactics.GetRandomDelay(GetStateID()));
        Tactics.SetTarget(0, 0);
        CharacterObject owner = Tactics.Owner!;
        if (0.0f < owner.RunSpeed && !Tactics.IsInHomeRadius(owner.Place))
            OnAIEvent(38, 0, 0);
        return 0;
    }

    /// <summary>CAIState_IDLE::Update (sub_55A8B0).</summary>
    public override int Update() => UpdateIdle();

    /// <summary>
    /// CAIState_IDLE::OnAIEvent37: the time is over: WANDER when abs(rand) % 100 + 1 reaches the
    /// limit (25; 101 never: a mercenary, a COS 2-1-2-3-8, a ridden COS, a siege object 4), else
    /// IDLE again.
    /// </summary>
    protected override int OnAIEvent37(uint dwParam1, uint dwParam2)
    {
        int nLimit = 25;
        CharacterObject owner = Tactics.Owner!;
        ushort wTID = owner.TypeID;
        if ((wTID & 2) != 0 && (wTID & 0x1C) == 4 && (wTID & 0x60) == 0x40 && (wTID & 0x780) == 0x180 && (wTID & 0xF800) == 0x4000)
            nLimit = 101;
        int nRandom = AiRandom.Rand();
        if (Math.Abs(nRandom) % 100 + 1 >= nLimit)
            Tactics.ChangeState(AiStateID.Wander, 0, 0);
        else
            Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 2;
    }
}

/// <summary>EMOTION (CAIState_EMOTION): IDLE's update for the time of kind 7.</summary>
public sealed class AiStateEmotion(AiTactics tactics) : AiState(tactics, AiStateID.Emotion)
{
    /// <summary>CAIState_EMOTION::Enter: the duration of kind 7 (3 .. 5 s).</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Duration = unchecked((uint)AiTactics.GetRandomDelay(StateID));
        return 0;
    }

    /// <summary>sub_55A8B0.</summary>
    public override int Update() => UpdateIdle();
}

/// <summary>WANDER (CAIState_WANDER): a random walk around, then IDLE.</summary>
public sealed class AiStateWander(AiTactics tactics) : AiState(tactics, AiStateID.Wander)
{
    /// <summary>
    /// CAIState_WANDER::Enter: refused without a run speed (and for a COS that is no mercenary);
    /// no target; with a wander direction the move (walking) for the time of kind 2, else 1 s.
    /// </summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        CharacterObject owner = Tactics.Owner!;
        if (!(0.0f < owner.RunSpeed))
            return -1;
        if (owner.IsCos)
            return -1;
        BaseEnter();
        Tactics.SetTarget(0, 0);
        uint dwDuration = 1000;
        if (Tactics.GetWanderDirection(out Vector3 dir, out float fDist))
        {
            dwDuration = unchecked((uint)AiTactics.GetRandomDelay(2));
            Tactics.UpdateRunMode(0f);
            Tactics.MoveTo(dir, fDist);
        }
        Duration = dwDuration;
        return 0;
    }

    /// <summary>
    /// CAIState_WANDER::Update: the time over (AI event 37); a target found (BATTLE); the leader;
    /// out of the home radius HOMING.
    /// </summary>
    public override int Update()
    {
        if ((BaseUpdate() >= 0 || OnAIEvent(37, 2, 0) != 2)
            && (Tactics.Act(4, null, 0) != 2 || OnAIEvent(34, 0, 0) != 2))
        {
            byte byValue = 0xFF;
            if ((Tactics.Act8(ref byValue) != 2 || OnAIEvent(43, byValue, 0) != 2)
                && 0.0f < Tactics.Owner!.RunSpeed
                && !Tactics.IsInHomeRadius(Tactics.Owner.Place))
            {
                OnAIEvent(38, 0, 0);
            }
        }
        return 0;
    }

    /// <summary>CAIState_WANDER::OnCSNM08: the stop check, then IDLE.</summary>
    protected override int OnCSNM08(uint dwParam1, uint dwParam2)
    {
        int nResult = base.OnCSNM08(dwParam1, dwParam2);
        if (nResult != 0)
            return nResult;
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 1;
    }
}

/// <summary>BATTLE (CAIState_BATTLE, AIState_BATTLE.cpp): the chase and the skills against the target.</summary>
public sealed class AiStateBattle(AiTactics tactics) : AiState(tactics, AiStateID.Battle)
{
    /// <summary>
    /// CAIState_BATTLE::Enter: timers 3 and 4 every 100 ms, timer 5 the delay of the current skill
    /// (GetSkillRanges' second value), a new turn side, the run mode, the monsters around the
    /// target, the battle start (+B8) and the conditioned skills synced again.
    /// </summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Tactics.TimeManager.SetTimer(100, 3, 0, Tactics.Tick, false);
        Tactics.TimeManager.SetTimer(100, 4, 0, Tactics.Tick, false);
        Tactics.GetSkillRanges(out _, out uint dwDelay);
        Tactics.TimeManager.SetTimer(dwDelay, 5, 0, Tactics.Tick, false);
        Tactics.TurnSign = AiRandom.Rand() % 2 != 0 ? 1 : -1;
        Tactics.UpdateRunMode(0f);
        CharacterObject? target = Tactics.FindTarget();
        Tactics.CollectNearMonsters(target);
        Tactics.BattleStart = Tactics.Tick;
        Tactics.Skill.Slot11();
        return 0;
    }

    /// <summary>
    /// CAIState_BATTLE::Update: nothing while the time is over or the skill waits; an invalid
    /// target, no squad or a target the owner may not attack: AI event 35 (IDLE). Then the call for
    /// help (action 9), the leader (action 8), the give-up (action 6: 1 is AI event 39), the run
    /// mode (action 7, AI event 42) and the skill (action 0): a skill out of range makes the owner
    /// warp (B79 2) or chase (action 11; a failed chase is AI event 41).
    /// </summary>
    /// <remarks>
    /// The original passes an uninitialised byte to action 8 (the monster's action leaves it), so
    /// AI event 43 reads garbage when action 8 answers 2; here it starts at 0xFF.
    /// </remarks>
    public override int Update()
    {
        if (BaseUpdate() < 0 || !Tactics.CheckSkillWait())
            return 0;
        CharacterObject? target = Tactics.FindTarget();
        if (Tactics.CheckValidTarget(target) == null || Tactics.Squad == null
            || !Tactics.Owner!.CheckAttackable(target, 0, out _))
        {
            if (OnAIEvent(35, 0, 0) == 2)
                return 0;
        }
        Tactics.Act(9, null, 0);
        byte bySkill = 0xFF;
        if (Tactics.Act8(ref bySkill) != 0)
        {
            if (OnAIEvent(43, bySkill, 0) == 2)
                return 0;
        }
        byte byAct = (byte)Tactics.Act(6, target, 0);
        if (byAct != 0)
        {
            if (byAct == 1)
                OnAIEvent(39, 0, 0);
            return 0;
        }
        byte byValue = 0;
        if ((Tactics.Act7(target, ref byValue) != 2 || OnAIEvent(42, byValue, 0) != 2)
            && Tactics.Act(0, target, 0) == 1)
        {
            if (Tactics.Ref!.B79 == 2)
            {
                Tactics.SendWarpCmd(target!.Place);
                return 0;
            }
            int nResult = Tactics.Act(11, target, 0);
            if (nResult != 0)
                OnAIEvent(41, (uint)nResult, 0);
        }
        return 0;
    }

    /// <summary>CAIState_BATTLE::Leave: the squad is reset.</summary>
    public override int Leave()
    {
        Tactics.ResetSquad();
        return 0;
    }

    /// <summary>CAIState_BATTLE::OnCSNM02: the attack (action 5); a dropped attack goes to IDLE.</summary>
    protected override int OnCSNM02(AiDamageEvent ev)
    {
        if (Tactics.Act(5, ev, 0) != 0)
            Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 0;
    }

    /// <summary>CAIState_BATTLE::OnCSNM14: the aggro (action 1); a dropped one goes to IDLE.</summary>
    protected override int OnCSNM14(AiDamageEvent ev)
    {
        if (Tactics.Act(1, ev, 0) != 0)
            Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 0;
    }

    /// <summary>CAIState_BATTLE::OnCSNM25: another target (not forced).</summary>
    protected override int OnCSNM25(uint dwParam1, uint dwParam2)
    {
        if (Tactics.Targets[0].ID == dwParam1)
            return 0;
        Tactics.SetTarget(dwParam1, 0);
        return 1;
    }

    /// <summary>
    /// CAIState_BATTLE::OnCSNM20: a monster of a class: 1. Kind 9 of the target's status: IDLE.
    /// Kind 16: Slot21, and IDLE unless the target is a monster.
    /// </summary>
    protected override int OnCSNM20(uint dwParam1, uint dwParam2)
    {
        if (Tactics.Owner is MonsterObject { Class: not 0 })
            return 1;
        if (dwParam1 == 9)
        {
            if (dwParam2 != Tactics.Targets[0].ID)
                return 0;
            Tactics.ChangeState(AiStateID.Idle, 0, 0);
            return 1;
        }
        if (dwParam1 != 16)
        {
            Diagnostics.AssertFail("CAIState_BATTLE::OnCSNM20: kind " + dwParam1);
            return 0;
        }
        Tactics.Slot21(16);
        if (Tactics.Targets[0].ID != 0)
        {
            CharacterObject? target = Tactics.FindChar(Tactics.Targets[0].ID);
            if (target != null && !target.IsPlayer && !target.IsCos)
                return 0;
        }
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 1;
    }

    /// <summary>CAIState_BATTLE::OnAIEvent40 (stuck): B79 2 warps to the target; 2.</summary>
    protected override int OnAIEvent40(uint dwParam1, uint dwParam2)
    {
        if (Tactics.Ref!.B79 == 2)
        {
            CharacterObject? target = Tactics.FindChar(Tactics.Targets[0].ID);
            if (target != null)
                Tactics.SendWarpCmd(target.Place);
        }
        return 2;
    }
}

/// <summary>FLEE (CAIState_FLEE, AIState_PICKITEM.cpp): away from the target for a time.</summary>
public sealed class AiStateFlee(AiTactics tactics) : AiState(tactics, AiStateID.Flee)
{
    /// <summary>CAIState_FLEE::Enter: the time of kind 4 (3 .. 5 s), timer 4 every 100 ms, the run mode.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Duration = unchecked((uint)AiTactics.GetRandomDelay(4));
        Tactics.TimeManager.SetTimer(100, 4, 0, Tactics.Tick, false);
        Tactics.UpdateRunMode(0f);
        return 0;
    }

    /// <summary>CAIState_FLEE::Update: the time over: the next state; else away (action 14; 1 ends the time).</summary>
    public override int Update()
    {
        if (BaseUpdate() < 0)
        {
            Tactics.ChangeState(NextState, 0, 0);
            return 0;
        }
        CharacterObject? target = Tactics.FindTarget();
        if ((Tactics.CheckValidTarget(target) != null || OnAIEvent(35, 0, 0) != 2)
            && Tactics.Act(14, target, 0) == 1)
        {
            Duration = 1;
        }
        return 0;
    }

    /// <summary>CAIState_FLEE::Leave: no target.</summary>
    public override int Leave()
    {
        Tactics.SetTarget(0, 0);
        return 0;
    }
}

/// <summary>HOMING (CAIState_HOMING): back to a place near the home.</summary>
public sealed class AiStateHoming(AiTactics tactics) : AiState(tactics, AiStateID.Homing)
{
    private uint _homingTime;

    /// <summary>
    /// CAIState_HOMING::Enter: without a nest and a home region it asserts (IDLE). Timer 2 every
    /// 500 ms (+ a random part), the time of kind 5 (50 s), the homing place, the homing time (the
    /// home range at the run speed), the run mode, a new turn side, no target.
    /// </summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        if (Tactics.Nest == null && Tactics.HomePlace.Region.Value == 0)
        {
            Diagnostics.AssertFail("CAIState_HOMING::Enter: no home");
            Tactics.ChangeState(AiStateID.Idle, 0, 0);
            return 0;
        }
        int nRandom = AiRandom.Rand();
        Tactics.TimeManager.SetTimer(500, 2, (uint)(Math.Abs(nRandom) % 491 + 10), Tactics.Tick, false);
        Duration = unchecked((uint)AiTactics.GetRandomDelay(GetStateID()));
        Tactics.SetHomingPlace(Tactics.Owner!.Place);
        _homingTime = unchecked((uint)(long)(Tactics.HomeRange / (double)Tactics.Owner.RunSpeed * 1000.0));
        Tactics.UpdateRunMode(0f);
        Tactics.TurnSign = AiRandom.Rand() % 2 != 0 ? 1 : -1;
        Tactics.SetTarget(0, 0);
        return 0;
    }

    /// <summary>
    /// CAIState_HOMING::Update: the time over is AI event 37; after the homing time a target found
    /// (BATTLE); the place reached (action 12) is AI event 36 (IDLE).
    /// </summary>
    public override int Update()
    {
        if (BaseUpdate() < 0)
        {
            OnAIEvent(37, 5, 0);
            return 0;
        }
        if ((!IsHomingTimeOver() || Tactics.Act(4, null, 0) != 2 || OnAIEvent(34, 0, 0) != 2)
            && Tactics.Act(12, null, 0) == 2)
        {
            OnAIEvent(36, 0, 0);
        }
        return 0;
    }

    // CAIState_HOMING::IsHomingTimeOver.
    private bool IsHomingTimeOver() => unchecked(Tactics.Tick - StartTime) > _homingTime;
}

/// <summary>MOVING (CAIState_MOVING): to the place +16C; ahead of it AI event 36.</summary>
public sealed class AiStateMoving(AiTactics tactics) : AiState(tactics, AiStateID.Moving)
{
    /// <summary>CAIState_MOVING::Enter: the move to the place.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        NavPlace dest = Tactics.Place16C;
        CharacterObject owner = Tactics.Owner!;
        RegionId.TryOffset(owner.Place.Position, owner.Place.Region, dest.Position, dest.Region, out Vector3 dir);
        float fDist = dir.Length();
        dir = AiTactics.Normalize(dir);
        Tactics.MoveTo(dir, fDist);
        return 0;
    }

    /// <summary>CAIState_MOVING::Update.</summary>
    public override int Update()
    {
        if (Tactics.IsAhead(Tactics.Place16C))
            OnAIEvent(36, 0, 0);
        return 0;
    }
}

/// <summary>FOLLOW (CAIState_FOLLOW): keeps near the leader (action 13).</summary>
public sealed class AiStateFollow(AiTactics tactics) : AiState(tactics, AiStateID.Follow)
{
    /// <summary>CAIState_FOLLOW::Enter: timer 0 every 100 ms.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Tactics.TimeManager.SetTimer(100, 0, 0, Tactics.Tick, false);
        return 0;
    }

    /// <summary>CAIState_FOLLOW::Update: a living leader the owner keeps the distance to (action 13) is AI event 36.</summary>
    public override int Update()
    {
        if (Tactics.TimeManager.CheckTimer(0, Tactics.Tick))
        {
            CharacterObject? leader = Tactics.FindChar(Tactics.LeaderID);
            if (leader != null && leader.LifeState == 1 && Tactics.Act(13, leader, 0) != 0)
                OnAIEvent(36, 0, 0);
        }
        return 0;
    }

    /// <summary>CAIState_FOLLOW::OnCSNM28: PICKITEM when the owner stands.</summary>
    protected override int OnCSNM28(uint dwParam1, uint dwParam2)
    {
        if (Tactics.Owner!.Movement.IsMoving)
            return 0;
        Tactics.ChangeState(AiStateID.PickItem, dwParam1, dwParam2);
        return 1;
    }
}

/// <summary>WATCHOUT (CAIState_WATCHOUT): stands and scans.</summary>
public sealed class AiStateWatchOut(AiTactics tactics) : AiState(tactics, AiStateID.WatchOut)
{
    /// <summary>+1C the place of Enter.</summary>
    public NavPlace Place;

    /// <summary>CAIState_WATCHOUT::Enter: the owner's place.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Place = Tactics.Owner!.Place;
        return 0;
    }

    /// <summary>CAIState_WATCHOUT::Update: a target found is AI event 34.</summary>
    public override int Update()
    {
        if (Tactics.Act(4, null, 0) == 2)
            OnAIEvent(34, 0, 0);
        return 0;
    }
}

/// <summary>PATROL (CAIState_PATROL): between the place of Enter and the place +16C.</summary>
public sealed class AiStatePatrol(AiTactics tactics) : AiState(tactics, AiStateID.Patrol)
{
    private readonly NavPlace[] _places = new NavPlace[2];
    private int _place;

    /// <summary>CAIState_PATROL::Enter: the owner's place and +16C; to the second one.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        _place = 1;
        _places[0] = Tactics.Owner!.Place;
        _places[1] = Tactics.Place16C;
        return 0;
    }

    /// <summary>CAIState_PATROL::Update: a place reached (action 15) turns to the other one.</summary>
    public override int Update()
    {
        if (Tactics.Act15(_places[_place]) == 2)
            _place = (_place + 1) % 2;
        return 0;
    }
}

/// <summary>HOLDON (CAIState_HOLDON): stands (no update).</summary>
public sealed class AiStateHoldOn(AiTactics tactics) : AiState(tactics, AiStateID.HoldOn)
{
    /// <summary>CAIState_HOLDON::Enter.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        return 0;
    }

    /// <summary>ReturnConst_0_6.</summary>
    public override int Update() => 0;
}

/// <summary>AUTOCOMMAND (CAIState_AUTOCOMMAND): no time limit; a limit set by the events ends it (AI event 37).</summary>
public sealed class AiStateAutoCommand(AiTactics tactics) : AiState(tactics, AiStateID.AutoCommand)
{
    /// <summary>CAIState_AUTOCOMMAND::Enter.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Duration = 0;
        return 0;
    }

    /// <summary>CAIState_AUTOCOMMAND::Update.</summary>
    public override int Update()
    {
        if (BaseUpdate() < 0)
            OnAIEvent(37, 0, 0);
        return 0;
    }
}

/// <summary>
/// PICKITEM (CAIState_PICKITEM, AIState_PICKITEM.cpp): a pet walks to an item (its navigator, 2 .. 10)
/// and, within 10 of it, pushes the 0x7034 command {0x11, the pet, the item}
/// (<see cref="Objects.Cos.PetObject.StorageOperation"/>); the state then waits 3 s.
/// </summary>
public sealed class AiStatePickItem(AiTactics tactics) : AiState(tactics, AiStateID.PickItem)
{
    private uint _itemID;

    /// <summary>
    /// CAIState_PICKITEM::Enter: no time limit; an owner that is no pet asserts. The pet's check
    /// (<see cref="Objects.Cos.PetObject.CheckPickItem"/>) failed: its result to the owner and -1.
    /// Otherwise the item, the run mode, the navigator to the item (2 .. 10) and timer 8 every
    /// 500 ms.
    /// </summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Duration = 0;
        if (Tactics.Owner is not Objects.Cos.PetObject pet)
        {
            Diagnostics.AssertFail("CAIState_PICKITEM::Enter: not a pet");
            return -1;
        }
        ushort wResult = pet.CheckPickItem(Tactics.Game, dwParam1);
        if (wResult != 1)
        {
            SendPickResult(dwParam1, wResult);
            return -1;
        }
        _itemID = dwParam1;
        Tactics.UpdateRunMode(0f);
        pet.Navigator.SetTarget(Tactics.Game, _itemID, 2, 10);
        Tactics.TimeManager.SetTimer(500, 8, 0, Tactics.Tick, false);
        return 0;
    }

    /// <summary>
    /// CAIState_PICKITEM::Update: a time limit that ran out is AI event 37. Waiting after a pick
    /// does nothing. A missing or owned item sends its error (3 / 0x1812) and is AI event 37;
    /// farther than 10 the navigator walks on; within 10 the 0x7034 command {0x11, pet, item} is
    /// pushed and the state waits 3 s.
    /// </summary>
    /// <remarks>
    /// The original goes on with the missing item when AI event 37 does not change the state (the
    /// distance of a null object); the port stops there (0).
    /// </remarks>
    public override int Update()
    {
        if (BaseUpdate() < 0)
        {
            OnAIEvent(37, 0, 0);
            return 0;
        }
        if (_itemID == 0 && Duration != 0)
            return 0;
        GameObject? item = FindItem(_itemID, out ushort wError);
        if (item == null || wError != 1)
        {
            SendPickResult(_itemID, wError);
            _itemID = 0;
            if (OnAIEvent(37, 0, 0) == 2)
                return -1;
            if (item == null)
                return 0;
        }
        CharacterObject owner = Tactics.Owner!;
        if (!(AiTactics.PlaceDistance(owner, item) <= 10.0f))
        {
            owner.Navigator.Update(Tactics.Game);
            return 0;
        }
        Msg msg = new(Commands.StorageCommands.MsgStorageReq);
        msg.WriteByte(Items.StorageOp.PetPick).WriteUInt32(owner.GameID).WriteUInt32(_itemID);
        Tactics.PushCmd(msg);
        _itemID = 0;
        Duration = unchecked(Tactics.Tick - StartTime + 3000);
        return 0;
    }

    /// <summary>CAIState_PICKITEM::Leave: a moving owner stops (its navigator); an item still sought gets 0x189C.</summary>
    public override int Leave()
    {
        CharacterObject owner = Tactics.Owner!;
        if (owner.Movement.IsMoving)
            owner.Navigator.Stop(true);
        if (_itemID != 0)
            SendPickResult(_itemID, 0x189C);
        _itemID = 0;
        return 0;
    }

    /// <summary>CAIState_PICKITEM::OnCSNM28: only while waiting after a pick (no item sought) the next item.</summary>
    protected override int OnCSNM28(uint dwParam1, uint dwParam2)
    {
        if (Duration == 0 || _itemID != 0)
            return 0;
        Tactics.ChangeState(AiStateID.PickItem, dwParam1, dwParam2);
        return 1;
    }

    // CAIState_PICKITEM::FindItem: not an item 3, an owned one 0x1812.
    private GameObject? FindItem(uint dwItemID, out ushort wError)
    {
        wError = 1;
        if (Tactics.Game.FindObject(dwItemID) is not Items.Ground.GroundItem item)
        {
            wError = 3;
            return null;
        }
        if (item.Owner != null)
        {
            wError = 0x1812;
            return null;
        }
        return item;
    }

    // CAIState_PICKITEM::SendPickResult: 0xB0C5 {2, 8, error, pet, item} to the pet's owner (nothing without an item).
    private void SendPickResult(uint dwItemID, ushort wError)
    {
        if (dwItemID == 0)
            return;
        if (Tactics.Owner is not Objects.Cos.CosObject { Owner: { } pc } pet)
            return;
        Objects.Cos.PetObject.SendPickError(pc, wError, pet.GameID, dwItemID);
    }
}

/// <summary>PENDING (CAIState_PENDING): no player around; the position check decides when the next state follows.</summary>
public sealed class AiStatePending(AiTactics tactics) : AiState(tactics, AiStateID.Pending)
{
    /// <summary>CAIState_PENDING::Enter: out of the squad.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Tactics.LeaveSquad();
        return 0;
    }

    /// <summary>CAIState_PENDING::Update: every position check interval, a player at the place brings the next state.</summary>
    public override int Update()
    {
        if (unchecked(Tactics.Tick - Tactics.PosCheckTime) > Tactics.PosCheckInterval)
        {
            Tactics.PosCheckTime = Tactics.Tick;
            if (Tactics.CheckPosition())
            {
                if (NextState < 1 || NextState >= AiStateID.Count)
                    Diagnostics.AssertFail("CAIState_PENDING::Update: next " + NextState);
                Tactics.ChangeState(NextState, 0, 0);
            }
        }
        return 0;
    }
}

/// <summary>DEAD (CAIState_DEAD): no target; the dead skill once.</summary>
public sealed class AiStateDead(AiTactics tactics) : AiState(tactics, AiStateID.Dead)
{
    private bool _deadSkillUsed;

    /// <summary>CAIState_DEAD::Enter.</summary>
    public override int Enter(uint dwParam1, uint dwParam2)
    {
        BaseEnter();
        Tactics.SetTarget(0, 0);
        _deadSkillUsed = false;
        return 0;
    }

    /// <summary>CAIState_DEAD::Update: the dead skill (once).</summary>
    public override int Update()
    {
        if (!_deadSkillUsed)
        {
            Tactics.UseDeadSkill();
            _deadSkillUsed = true;
        }
        return 0;
    }
}
