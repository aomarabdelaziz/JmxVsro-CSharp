using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>The AI states (AI_STATE_*, AIState.h): the index of a tactics' state table.</summary>
public static class AiStateID
{
    public const int Spawn = 0;
    public const int Idle = 1;
    public const int Wander = 2;
    public const int Battle = 3;
    public const int Flee = 4;
    public const int Homing = 5;
    public const int Moving = 6;
    public const int Emotion = 7;
    public const int HoldOn = 8;
    public const int Follow = 9;
    public const int WatchOut = 10;
    public const int Patrol = 11;
    public const int AutoCommand = 12;
    public const int PickItem = 13;
    public const int Pending = 14;
    public const int Dead = 15;
    /// <summary>AI_STATE_COUNT: the size of the state tables.</summary>
    public const int Count = 16;
    /// <summary>AI_STATE_CUSTOM_SPAWN_SUMMON_SHYTAN (the custom state's own ID).</summary>
    public const int CustomSpawnSummonShytan = 17;
}

/// <summary>
/// A state of a tactics (CAIState, AIState.cpp; the kinds in AIState_BATTLE.cpp,
/// AIState_PICKITEM.cpp and AISTATE_CUSTOM_SPAWN_SUMMON_SHYTAN.cpp): Enter / Update / Leave, the
/// command source events (OnEvent 0 .. 31, OnCSNM*) and the AI events of the states (33 .. 43,
/// OnAIEvent*). An event answers 1 when it was handled; an AI event 2 when it changed the state.
/// </summary>
public class AiState(AiTactics tactics, int nStateID)
{
    /// <summary>+04 the tactics.</summary>
    protected AiTactics Tactics { get; } = tactics;
    /// <summary>+08 m_wStateID.</summary>
    public int StateID { get; } = nStateID;
    /// <summary>+10 the AI tick of Enter.</summary>
    public uint StartTime;
    /// <summary>+14 the time the state lasts (0: no limit).</summary>
    public uint Duration;
    /// <summary>+18 the state that follows (IDLE by default).</summary>
    public int NextState = AiStateID.Idle;

    /// <summary>GetStateID (slot 1): the ID the tactics sees (the custom state answers SPAWN's).</summary>
    public virtual int GetStateID() => StateID;

    /// <summary>CAIState::Enter (slot 2): the start time, no duration; 0 (below 0: the state refuses).</summary>
    public virtual int Enter(uint dwParam1, uint dwParam2)
    {
        StartTime = Tactics.Tick;
        Duration = 0;
        return 0;
    }

    /// <summary>CAIState::Update (slot 3): -1 when the duration is over.</summary>
    public virtual int Update()
    {
        uint dwDuration = Duration;
        if (dwDuration != 0 && unchecked(Tactics.Tick - StartTime) > dwDuration)
            return -1;
        return 0;
    }

    /// <summary>CAIState::Leave (slot 4, ReturnConst_0_6).</summary>
    public virtual int Leave() => 0;

    /// <summary>CAIState::OnEvent (slot 5): the handler of the command source event; an unknown event asserts.</summary>
    public int OnEvent(int nEvent, uint dwParam1, uint dwParam2, object? arg)
    {
        switch (nEvent)
        {
            case 0: return OnCSNM00(dwParam1, dwParam2);
            case 2: return OnCSNM02((AiDamageEvent)arg!);
            case 4: return OnCSNM04(dwParam1, dwParam2);
            case 5: return 0;
            case 6: return 0;
            case 8: return OnCSNM08(dwParam1, dwParam2);
            case 9: return OnCSNM09(dwParam1, dwParam2);
            case 10: return OnCSNM10(dwParam1, dwParam2);
            case 11: return OnCSNM11((AiLeaderEvent)arg!);
            case 12: return OnCSNM12(dwParam1, dwParam2);
            case 13: return OnCSNM13(arg);
            case 14: return OnCSNM14((AiDamageEvent)arg!);
            case 15: return OnCSNM15(dwParam1, dwParam2);
            case 16: return OnCSNM16(arg as Skills.AutoCommand, dwParam2);
            case 17: return OnCSNM17(dwParam1, dwParam2);
            case 18: return OnCSNM18(dwParam1, dwParam2);
            case 19: return OnCSNM19(dwParam1, dwParam2);
            case 20: return OnCSNM20(dwParam1, dwParam2);
            case 21: return OnCSNM21(dwParam1, dwParam2);
            case 22: return OnCSNM22((NavPlace)arg!);
            case 23: return OnCSNM23(dwParam1, dwParam2);
            case 24: return OnCSNM24(dwParam1, dwParam2);
            case 25: return OnCSNM25(dwParam1, dwParam2);
            case 26: return OnCSNM26(dwParam1, dwParam2);
            case 27: return OnCSNM27((NavPlace)arg!);
            case 28: return OnCSNM28(dwParam1, dwParam2);
            case 29: return OnCSNM29(dwParam1, dwParam2);
            case 30: return OnCSNM30(dwParam1, dwParam2);
            case 31: return OnCSNM31(dwParam1, dwParam2);
            default:
                Diagnostics.AssertFail("CAIState::OnEvent: event " + nEvent);
                return 0;
        }
    }

    /// <summary>
    /// CAIState::OnCSNM00: the owner died. A kill of two or more shares makes the nest's next
    /// spawn a party monster chance (m_dw30); without an owner the tactics resets, else DEAD.
    /// </summary>
    protected virtual int OnCSNM00(uint dwParam1, uint dwParam2)
    {
        if (dwParam2 >= 2 && Tactics.Nest != null)
            Tactics.Nest.UniqueChance = 1;
        if (Tactics.Owner == null)
        {
            Tactics.Reset();
            return 1;
        }
        Tactics.ChangeState(AiStateID.Dead, 0, 0);
        return 1;
    }

    /// <summary>
    /// CAIState::OnCSNM02: an attack. Action 2 (the party's aggro) with the aggro grown by the
    /// double of 1.15f afterwards; then action 1 (the aggro); a kept attack and a target the squad
    /// takes go to BATTLE.
    /// </summary>
    protected virtual int OnCSNM02(AiDamageEvent ev)
    {
        int nAggro = ev.Aggro;
        Tactics.Act(2, ev, 0);
        ev.Aggro = (int)(nAggro * 1.149999976158142);
        if (Tactics.Act(1, ev, 0) != 0 || !Tactics.SetTarget(ev.SourceID, 1))
            return 0;
        Tactics.ChangeState(AiStateID.Battle, 0, 0);
        return 1;
    }

    /// <summary>
    /// CAIState::OnCSNM04: the cast delay of a skill. -1 (refused): timer 5 is due at the next
    /// check; else the stuck count is reset and timer 10 waits the delay (current). Then no
    /// current skill.
    /// </summary>
    protected virtual int OnCSNM04(uint dwParam1, uint dwParam2)
    {
        if (dwParam1 == uint.MaxValue)
        {
            Tactics.TimeManager.GetTimer(5).Time = 0;
            Tactics.Skill.Slot06(Tactics);
            return 1;
        }
        Tactics.StuckCount = 0;
        Tactics.TimeManager.SetTimer(dwParam1, 10, 0, Tactics.Tick, true);
        Tactics.Skill.Slot06(Tactics);
        return 1;
    }

    /// <summary>
    /// CAIState::OnCSNM08: the owner stopped. Less than 20 from where its move began, ten times in a
    /// row, it is stuck (AI event 40).
    /// </summary>
    protected virtual int OnCSNM08(uint dwParam1, uint dwParam2)
    {
        CharacterObject owner = Tactics.Owner!;
        NavPlace last = Tactics.SpawnPlace;
        float fDist = RegionId.OffsetXZ(last.Position, last.Region, owner.Place.Position, owner.Place.Region).Length();
        if (fDist < 20.0f && ++Tactics.StuckCount >= 10 && OnAIEvent(40, 0, 0) == 2)
            return 1;
        return 0;
    }

    /// <summary>CAIState::OnCSNM09: the squad is reset; an owner that is no attackable COS stops.</summary>
    protected virtual int OnCSNM09(uint dwParam1, uint dwParam2)
    {
        if ((Tactics.Ref!.Dw90 & 4) != 0)
            Diagnostics.AssertFail("CAIState::OnCSNM09: flag 4");
        Tactics.ResetSquad();
        if (Tactics.Owner?.IsAttackableCos != true)
            Tactics.Started = false;
        return 1;
    }

    /// <summary>CAIState::OnCSNM10: started again.</summary>
    protected virtual int OnCSNM10(uint dwParam1, uint dwParam2)
    {
        Tactics.Started = true;
        return 1;
    }

    /// <summary>
    /// CAIState::OnCSNM11: a leader (a living character) to follow: its game ID, the actions of the
    /// kind (1 <see cref="AiTactics.Slot18"/>, 2 <see cref="AiTactics.Slot19"/>, 3
    /// <see cref="AiTactics.Slot20"/> and the nest released; another kind asserts), IDLE. 0 without
    /// a living leader.
    /// </summary>
    protected virtual int OnCSNM11(AiLeaderEvent ev)
    {
        CharacterObject? leader = Tactics.FindChar(ev.LeaderID);
        if (leader == null || leader.LifeState != 1)
            return 0;
        Tactics.LeaderID = leader.GameID;
        switch (ev.Kind)
        {
            case 1:
                Tactics.Slot18();
                break;
            case 2:
                Tactics.Slot19();
                break;
            case 3:
                Tactics.Slot20();
                Tactics.ReleaseNest();
                break;
            default:
                Diagnostics.AssertFail("CAIState::OnCSNM11: kind " + ev.Kind);
                break;
        }
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM12: the leader (its game ID) left: the actions again, IDLE.</summary>
    protected virtual int OnCSNM12(uint dwParam1, uint dwParam2)
    {
        if (dwParam1 != Tactics.LeaderID)
            return 0;
        Tactics.LeaderID = 0;
        Tactics.SetupActions();
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM13: the owner's block linked another one: the monsters around gather (CallMonstersAround).</summary>
    protected virtual int OnCSNM13(object? block)
    {
        if (block is World.MessageBlock linked)
            Tactics.CallMonstersAround(linked);
        return 0;
    }

    /// <summary>CAIState::OnCSNM14: the aggro of another monster's attacker (action 1); a target the squad takes goes to BATTLE.</summary>
    protected virtual int OnCSNM14(AiDamageEvent ev)
    {
        if (Tactics.Act(1, ev, 0) == 0)
        {
            if (!Tactics.SetTarget(ev.SourceID, 1))
                return 1;
            Tactics.ChangeState(AiStateID.Battle, 0, 0);
        }
        return 0;
    }

    /// <summary>CAIState::OnCSNM15 (the activation of the AI): logged.</summary>
    protected virtual int OnCSNM15(uint dwParam1, uint dwParam2)
    {
        var refTactics = Tactics.Ref;
        uint dwTacticsID = refTactics?.TacticsID ?? 0;
        uint dwRefObjID = refTactics?.Dw04 ?? 0;
        Diagnostics.Log(0x2000001,
            $"CAIState::OnCSNM_Activate_AI( param : {(int)dwParam1}, param2 : {(int)dwParam2}, TacticsID : {(int)dwTacticsID}, AIStateID : {StateID}, RefObjID : {(int)dwRefObjID}, pRefTactics : 0x{(refTactics == null ? 0 : 1):X} )");
        return 0;
    }

    /// <summary>
    /// CAIState::OnCSNM16 (vf17, 0x559310): an automatic command failed (<paramref name="cmd"/>,
    /// the error <paramref name="dwError"/>): the state lasts 3 s more from now; 0 without a
    /// command; 1 for an owner that is no pet. A pet's owner gets 0xB0C5 {2, 8, BYTE error, the
    /// pet, the command's target}; a command that is no pick up asserts (0).
    /// </summary>
    /// <remarks>The original allocates the message first and releases it unsent for a command that is no pick up.</remarks>
    protected virtual int OnCSNM16(Skills.AutoCommand? cmd, uint dwError)
    {
        Duration = unchecked(Tactics.Tick - StartTime + 3000);
        if (cmd == null)
            return 0;
        CharacterObject owner = Tactics.Owner!;
        if (!owner.IsPet)
            return 1;
        if (cmd.Type != Skills.AutoCommandType.Pickup)
        {
            Diagnostics.AssertFail("CAIState::OnCSNM16: not a pick up");
            return 0;
        }
        if ((owner as Objects.Cos.CosObject)?.Owner is not { } pc)
            return 1;
        uint dwTarget = cmd.Target?.TargetID ?? 0;
        if (pc.AllocClientMsg(Objects.Cos.PetObject.MsgCommandAck) is { } msg)
        {
            msg.WriteByte(2).WriteByte(8).WriteByte(unchecked((byte)dwError)).WriteUInt32(owner.GameID).WriteUInt32(dwTarget);
            pc.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>CAIState::OnCSNM17: the state lasts 3 s more from now.</summary>
    protected virtual int OnCSNM17(uint dwParam1, uint dwParam2)
    {
        Duration = unchecked(Tactics.Tick - StartTime + 3000);
        return 0;
    }

    /// <summary>CAIState::OnCSNM18: a gold pet takes the target and goes to BATTLE.</summary>
    protected virtual int OnCSNM18(uint dwParam1, uint dwParam2)
    {
        if (!Tactics.Owner!.IsGoldPet || !Tactics.SetTarget(dwParam1, 0))
            return 0;
        Tactics.ChangeState(AiStateID.Battle, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM19: an attack was refused: IDLE when there is a target.</summary>
    protected virtual int OnCSNM19(uint dwParam1, uint dwParam2)
    {
        if (Tactics.Targets[0].ID == 0)
            return 0;
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 1;
    }

    /// <summary>
    /// CAIState::OnCSNM20: an abnormal state began. A monster of a class: 1; kind 9 nothing; kind
    /// 16 action 4 scans the monsters (Slot21); another kind asserts.
    /// </summary>
    protected virtual int OnCSNM20(uint dwParam1, uint dwParam2)
    {
        if (Tactics.Owner is MonsterObject { Class: not 0 })
            return 1;
        if (dwParam1 == 9)
            return 0;
        if (dwParam1 != 16)
        {
            Diagnostics.AssertFail("CAIState::OnCSNM20: kind " + dwParam1);
            return 0;
        }
        Tactics.Slot21(16);
        return 0;
    }

    /// <summary>CAIState::OnCSNM21: an abnormal state ended: the actions again.</summary>
    protected virtual int OnCSNM21(uint dwParam1, uint dwParam2)
    {
        Tactics.SetupActions();
        return 0;
    }

    /// <summary>CAIState::OnCSNM22: a move to a place of a near region: MOVING.</summary>
    protected virtual int OnCSNM22(NavPlace place)
    {
        if (!RegionId.IsNear(Tactics.Owner!.Place.Region, place.Region))
            return 0;
        Tactics.Place16C = place;
        Tactics.ChangeState(AiStateID.Moving, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM23: FOLLOW.</summary>
    protected virtual int OnCSNM23(uint dwParam1, uint dwParam2)
    {
        Tactics.ChangeState(AiStateID.Follow, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM24: WATCHOUT.</summary>
    protected virtual int OnCSNM24(uint dwParam1, uint dwParam2)
    {
        Tactics.ChangeState(AiStateID.WatchOut, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM25: the target (forced); BATTLE.</summary>
    protected virtual int OnCSNM25(uint dwParam1, uint dwParam2)
    {
        if (!Tactics.SetTarget(dwParam1, 1))
            return 0;
        Tactics.ChangeState(AiStateID.Battle, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM26: HOLDON (0).</summary>
    protected virtual int OnCSNM26(uint dwParam1, uint dwParam2)
    {
        Tactics.ChangeState(AiStateID.HoldOn, 0, 0);
        return 0;
    }

    /// <summary>CAIState::OnCSNM27: the place to patrol to: PATROL.</summary>
    protected virtual int OnCSNM27(NavPlace place)
    {
        Tactics.Place16C = place;
        Tactics.ChangeState(AiStateID.Patrol, 0, 0);
        return 1;
    }

    /// <summary>CAIState::OnCSNM28: PICKITEM with the item.</summary>
    protected virtual int OnCSNM28(uint dwParam1, uint dwParam2)
    {
        Tactics.ChangeState(AiStateID.PickItem, dwParam1, dwParam2);
        return 1;
    }

    /// <summary>CAIState::OnCSNM29: the 0x3091 command {1}.</summary>
    protected virtual int OnCSNM29(uint dwParam1, uint dwParam2)
    {
        Tactics.PushByteCmd(0x3091, 1);
        return 1;
    }

    /// <summary>CAIState::OnCSNM30: the AI is activated (started).</summary>
    protected virtual int OnCSNM30(uint dwParam1, uint dwParam2)
    {
        Tactics.Started = true;
        return 0;
    }

    /// <summary>CAIState::OnCSNM31: the AI is deactivated.</summary>
    protected virtual int OnCSNM31(uint dwParam1, uint dwParam2)
    {
        Tactics.Started = false;
        return 0;
    }

    /// <summary>CAIState::OnAIEvent: the AI events 33 .. 43 of the states; another one asserts.</summary>
    public int OnAIEvent(int nEvent, uint dwParam1, uint dwParam2)
    {
        switch (nEvent)
        {
            case 33: return OnAIEvent33(dwParam1, dwParam2);
            case 34: return OnAIEvent34(dwParam1, dwParam2);
            case 35: return OnAIEvent35(dwParam1, dwParam2);
            case 36: return OnAIEvent36(dwParam1, dwParam2);
            case 37: return OnAIEvent37(dwParam1, dwParam2);
            case 38: return OnAIEvent38(dwParam1, dwParam2);
            case 39: return OnAIEvent39(dwParam1, dwParam2);
            case 40: return OnAIEvent40(dwParam1, dwParam2);
            case 41: return OnAIEvent41(dwParam1, dwParam2);
            case 42: return OnAIEvent42(dwParam1, dwParam2);
            case 43: return OnAIEvent43(dwParam1, dwParam2);
            default:
                Diagnostics.AssertFail("CAIState::OnAIEvent: event " + nEvent);
                return 0;
        }
    }

    // 0x5599A0: the five events that go to IDLE.
    private int ToIdle()
    {
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 2;
    }

    /// <summary>OnAIEvent33 (the spawn is over): IDLE.</summary>
    protected virtual int OnAIEvent33(uint dwParam1, uint dwParam2) => ToIdle();
    /// <summary>OnAIEvent35 (the target is gone): IDLE.</summary>
    protected virtual int OnAIEvent35(uint dwParam1, uint dwParam2) => ToIdle();
    /// <summary>OnAIEvent36 (the place is reached): IDLE.</summary>
    protected virtual int OnAIEvent36(uint dwParam1, uint dwParam2) => ToIdle();
    /// <summary>OnAIEvent37 (the time is over): IDLE.</summary>
    protected virtual int OnAIEvent37(uint dwParam1, uint dwParam2) => ToIdle();
    /// <summary>OnAIEvent39 (the target is given up): IDLE.</summary>
    protected virtual int OnAIEvent39(uint dwParam1, uint dwParam2) => ToIdle();

    /// <summary>OnAIEvent34 (a target was found): a valid target within the pursuit range: BATTLE.</summary>
    protected virtual int OnAIEvent34(uint dwParam1, uint dwParam2)
    {
        CharacterObject? target = Tactics.CheckValidTarget(Tactics.FindChar(Tactics.Targets[0].ID));
        if (target == null)
            return 0;
        if (!Tactics.IsInPursuitRange(AiTactics.PlaceDistance(Tactics.Owner!, target)))
            return 0;
        Tactics.ChangeState(AiStateID.Battle, 0, 0);
        return 2;
    }

    /// <summary>OnAIEvent38 (out of the home radius): HOMING.</summary>
    protected virtual int OnAIEvent38(uint dwParam1, uint dwParam2)
    {
        Tactics.ChangeState(AiStateID.Homing, 0, 0);
        return 2;
    }

    /// <summary>
    /// OnAIEvent40 (stuck): a pet or mercenary warps to its leader (when it is found), any other
    /// owner leaves its nest; IDLE.
    /// </summary>
    protected virtual int OnAIEvent40(uint dwParam1, uint dwParam2)
    {
        CharacterObject owner = Tactics.Owner!;
        if (owner.IsPet || owner.IsMercenary)
        {
            if (Tactics.FindChar(Tactics.LeaderID) is { } leader)
                Tactics.SendWarpCmd(leader.Place);
        }
        else
        {
            Tactics.ReleaseNest();
        }
        Tactics.ChangeState(AiStateID.Idle, 0, 0);
        return 2;
    }

    /// <summary>OnAIEvent41 (the chase failed): an owner that cannot run forgets its current skill.</summary>
    protected virtual int OnAIEvent41(uint dwParam1, uint dwParam2)
    {
        if (!(0.0f < Tactics.Owner!.RunSpeed))
            Tactics.ClearSkillTarget();
        return 2;
    }

    /// <summary>
    /// OnAIEvent42 (the run mode against the target): 1 IDLE; 2 a walking owner runs (0x704F 3);
    /// 3 a running owner walks (0x704F 2).
    /// </summary>
    protected virtual int OnAIEvent42(uint dwParam1, uint dwParam2)
    {
        byte byMode = (byte)dwParam1;
        if (byMode == 1)
        {
            Tactics.ChangeState(AiStateID.Idle, 0, 0);
            return 2;
        }
        if (byMode == 2)
        {
            if (Tactics.Owner!.MotionState != 2)
                return 0;
            Tactics.PushByteCmd(0x704F, 3);
            return 0;
        }
        if (byMode != 3 || Tactics.Owner!.MotionState != 3)
            return 0;
        Tactics.PushByteCmd(0x704F, 2);
        return 0;
    }

    /// <summary>OnAIEvent43 (the leader): 0 FOLLOW.</summary>
    protected virtual int OnAIEvent43(uint dwParam1, uint dwParam2)
    {
        if ((byte)dwParam1 == 0)
            Tactics.ChangeState(AiStateID.Follow, 0, 0);
        return 2;
    }

    /// <summary>
    /// sub_55A8B0 (Update of IDLE and EMOTION): the time over is AI event 37; a target found
    /// (action 4) in the pursuit range BATTLE; else the leader (action 8, AI event 43).
    /// </summary>
    protected int UpdateIdle()
    {
        if (BaseUpdate() < 0)
        {
            OnAIEvent(37, 0, 0);
            return 0;
        }
        if (Tactics.Act(4, null, 0) != 2 || OnAIEvent(34, 0, 0) != 2)
        {
            byte byValue = 0xFF;
            if (Tactics.Act8(ref byValue) == 2)
                OnAIEvent(43, byValue, 0);
        }
        return 0;
    }

    /// <summary>CAIState::Update (the base, also called by the kinds that override it).</summary>
    protected int BaseUpdate()
    {
        uint dwDuration = Duration;
        if (dwDuration != 0 && unchecked(Tactics.Tick - StartTime) > dwDuration)
            return -1;
        return 0;
    }

    /// <summary>The base Enter (called by the kinds that override it).</summary>
    protected void BaseEnter()
    {
        StartTime = Tactics.Tick;
        Duration = 0;
    }
}
