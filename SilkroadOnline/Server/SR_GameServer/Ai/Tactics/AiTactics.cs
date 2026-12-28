using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>
/// The command source of a monster or NPC (AI::CTactics, AITactics.cpp 0x53EA60 ..): bound to its
/// owner, its reference tactics and its nest by <see cref="Init"/>; <see cref="Start"/> sets up the
/// skills, the actions and the timers and enters SPAWN; <see cref="Update"/> (every AI pass of
/// <see cref="GameAI"/>) runs the AI message of the pass or the current state, which push the
/// owner's commands (0x7021 move, 0x7022 warp, 0x7023 stop, 0x7070 skill, 0x704F motion) for the
/// owner's pump (<see cref="Game.PumpNpcCommands"/>). <see cref="Reset"/> gives everything back.
/// </summary>
/// <remarks>
/// The tactics belongs to the AI (<see cref="GameAI"/>, which it keeps), not to a game object: its
/// owner keeps no game reference. Deviations: the pool of the original (50000 tactics,
/// AITacticsCount / AITacticsReserve, CanAllocTactics) is not kept, a tactics is made per object
/// and its ID counts up; the commands are BSNet messages in a queue of the tactics (the original's
/// CCmdSource queue of CGameAI's message pool). The reference tactics is not changed by
/// <see cref="Start"/> (the original writes the battle range of a monster that cannot move into the
/// shared row's Dw7C; here <see cref="PursuitRange"/> keeps it per tactics).
/// </remarks>
public sealed partial class AiTactics
{
    private readonly GameAI _ai;
    private readonly Queue<Msg> _commands = new();
    private readonly AiState[] _states = new AiState[AiStateID.Count];
    private readonly AiState?[] _savedStates = new AiState?[AiStateID.Count];
    private readonly ActionKind[] _actions = new ActionKind[16];
    private AiMsg? _msg;
    private AiSkill _skill = new();
    // +A0 m_pSavedSkill: the basic skill while a summoning tactics runs its summon kind.
    private AiSkill? _savedSkill;
    private int _pursuitRange = -1;
    private static int s_nNotPortedNoted;
    private static readonly HashSet<string> s_notPorted = [];

    /// <summary>AI::CTactics::ctor (0x53EA60): the timers, the basic skill, the 16 states.</summary>
    internal AiTactics(GameAI ai, uint dwID)
    {
        _ai = ai;
        ID = dwID;
        _skill.Reset();
        _states[AiStateID.Spawn] = new AiStateSpawn(this);
        _states[AiStateID.Idle] = new AiStateIdle(this);
        _states[AiStateID.Wander] = new AiStateWander(this);
        _states[AiStateID.Battle] = new AiStateBattle(this);
        _states[AiStateID.Flee] = new AiStateFlee(this);
        _states[AiStateID.Homing] = new AiStateHoming(this);
        _states[AiStateID.Moving] = new AiStateMoving(this);
        _states[AiStateID.Emotion] = new AiStateEmotion(this);
        _states[AiStateID.HoldOn] = new AiStateHoldOn(this);
        _states[AiStateID.Follow] = new AiStateFollow(this);
        _states[AiStateID.WatchOut] = new AiStateWatchOut(this);
        _states[AiStateID.Patrol] = new AiStatePatrol(this);
        _states[AiStateID.PickItem] = new AiStatePickItem(this);
        _states[AiStateID.AutoCommand] = new AiStateAutoCommand(this);
        _states[AiStateID.Pending] = new AiStatePending(this);
        _states[AiStateID.Dead] = new AiStateDead(this);
        for (int i = 0; i < 2; i++)
            Targets[i] = new AiTarget();
    }

    /// <summary>The AI the tactics belongs to.</summary>
    public GameAI AI => _ai;
    /// <summary>The game.</summary>
    public Game Game => _ai.Game;
    /// <summary>g_dwAITick: the tick of the AI pass.</summary>
    public uint Tick => _ai.Tick;

    /// <summary>+28 the tactics ID (CGameAI's key).</summary>
    public uint ID { get; }
    /// <summary>+m_pOwner: the character the tactics commands (null after Reset).</summary>
    public CharacterObject? Owner { get; private set; }
    /// <summary>+2C the reference tactics (null after Reset).</summary>
    public RefTactics? Ref { get; private set; }
    /// <summary>+30 the nest: the owner's (<see cref="NpcObject.Nest"/>, released with <see cref="ReleaseNest"/>).</summary>
    public Nest? Nest => (Owner as NpcObject)?.Nest;
    /// <summary>+34 the timers.</summary>
    public AiTimeManager TimeManager { get; } = new();
    /// <summary>+9C the skills.</summary>
    public AiSkill Skill => _skill;
    /// <summary>+90 the current state.</summary>
    public AiState? CurrentState { get; private set; }
    /// <summary>+94 Start .. Reset (the AI events 30 / 31 switch it).</summary>
    public bool Started;
    /// <summary>+A4 the squad of the target.</summary>
    public Squad? Squad { get; internal set; }
    /// <summary>+A8 the place of the squad (-1: none taken).</summary>
    public int SquadSlot;
    /// <summary>+AC the call for help was made (action 9, AI message 1).</summary>
    public bool CalledHelp;
    /// <summary>+B0 the damage the owner took (action 1).</summary>
    public uint DamageSum;
    /// <summary>+B8 the AI tick BATTLE began.</summary>
    public uint BattleStart;
    /// <summary>+BC the current target, +D0 the one in reserve.</summary>
    public AiTarget[] Targets { get; } = new AiTarget[2];
    /// <summary>+E4 (-1 after Start).</summary>
    public uint DwE4 = uint.MaxValue;
    /// <summary>+148 the stops near the move's start in a row (stuck at 10).</summary>
    public byte StuckCount;
    /// <summary>+14C the game ID of a leader (wander, pending, follow).</summary>
    public uint LeaderID;
    /// <summary>+150 the position check interval (1000 .. 1999 ms).</summary>
    public ushort PosCheckInterval;
    /// <summary>+154 the AI tick of the last position check.</summary>
    public uint PosCheckTime;
    /// <summary>+158 the owner's BC radius.</summary>
    public float BCRadius;
    /// <summary>+15C the BC radius + reference Dw14 (the scan range).</summary>
    public float HomeRange;
    /// <summary>+160 the BC radius + parameter 33, grown by the skill ranges.</summary>
    public float BattleRange;
    /// <summary>+164 the side the free steps turn to (1 or -1).</summary>
    public int TurnSign;
    /// <summary>+168 the scan mode (reference B18; 2 is rolled against Dw1C at Start).</summary>
    public byte ScanMode;
    /// <summary>+16C the place of a move (homing, moving, patrol).</summary>
    public NavPlace Place16C;
    /// <summary>+184 the owner's place where its last move began (Start: its place).</summary>
    public NavPlace SpawnPlace;
    /// <summary>+19C the owner's place at the last move command.</summary>
    public NavPlace Place19C;
    /// <summary>+1B4 the home: the nest's place or the place of Init.</summary>
    public NavPlace HomePlace;
    /// <summary>+1CC the home radius.</summary>
    public float HomeRadius;
    /// <summary>+24 the largest range of the skills.</summary>
    public ushort MaxSkillRange;
    /// <summary>+80 the game IDs of the nearest monsters (CollectNearMonsters).</summary>
    public List<uint> NearMonsters { get; } = [];

    /// <summary>
    /// The pursuit range of the reference (Dw7C, signed), or the battle range a monster that cannot
    /// move took at <see cref="Start"/> (written into the shared row by the original).
    /// </summary>
    public int PursuitRange => _pursuitRange >= 0 ? _pursuitRange : unchecked((int)(Ref?.Dw7C ?? 0));

    /// <summary>The queued commands of the owner (the CCmdSource queue).</summary>
    public int CommandCount => _commands.Count;

    /// <summary>The state of the table (the custom one when installed).</summary>
    public AiState GetState(int nState) => _states[nState];

    /// <summary>The action of a slot (+E8).</summary>
    public ActionKind GetAction(int nSlot) => _actions[nSlot];

    // ------------------------------------------------------------------------------------------
    // The command source

    /// <summary>CCmdSource::PushCmd: the command goes to the owner's queue (read from its start).</summary>
    public bool PushCmd(Msg msg)
    {
        msg.ReadPos = Msg.HeaderSize;
        _commands.Enqueue(msg);
        return true;
    }

    /// <summary>CCmdSource's queue Pop: the next command of the owner.</summary>
    public bool TryPopCommand(out Msg msg) => _commands.TryDequeue(out msg!);

    /// <summary>CCmdSource::ProcessCmds: the queued commands are dropped.</summary>
    public void ProcessCmds() => _commands.Clear();

    /// <summary>PushByteCmd (AITactics.cpp): a command with one BYTE (0x704F, 0x3091).</summary>
    public void PushByteCmd(ushort wOpcode, byte byValue)
    {
        Msg msg = new(wOpcode);
        msg.WriteByte(byValue);
        PushCmd(msg);
    }

    /// <summary>The 0x7070 command: {skill ID, flag, [target]} (SendSkillCmd with flag 1, CAISkill::SendSkillCmds with 0).</summary>
    public void PushSkillCmd(uint dwSkillID, byte byFlag, uint dwTarget)
    {
        Msg msg = new(0x7070);
        msg.WriteUInt32(dwSkillID).WriteByte(byFlag);
        if (byFlag == 1)
            msg.WriteUInt32(dwTarget);
        PushCmd(msg);
    }

    /// <summary>
    /// AI::CTactics::OnEvent (vf07): the event goes to the current state (asserted and 1 without
    /// one). <paramref name="arg"/> carries what the original passes as a pointer (the attack of
    /// events 2 / 14, the place of 22 / 27, the block of 13).
    /// </summary>
    public int OnEvent(int nEvent, uint dwParam1, uint dwParam2, object? arg = null)
    {
        if (CurrentState == null)
        {
            Diagnostics.AssertFail("AI::CTactics::OnEvent: no state");
            return 1;
        }
        return CurrentState.OnEvent(nEvent, dwParam1, dwParam2, arg);
    }

    /// <summary>AI::CTactics::Destroy (vf08): Reset, then the AI deletes the tactics after the pass.</summary>
    public void Destroy()
    {
        Reset();
        _ai.ReserveDeleteTactics(ID);
    }

    // ------------------------------------------------------------------------------------------
    // Init / Start / Reset / Update

    /// <summary>
    /// AI::CTactics::Init (vf12, 0x53F2A0): the owner (no player), the reference tactics, the home
    /// (the nest's place, else <paramref name="place"/>) and its radius (a siege object of type 4:
    /// 5; the nest's radius; <paramref name="fRadius"/>; reference Dw84, 200 when not above 0).
    /// False (asserted, the tactics deleted) for a player or without a reference.
    /// </summary>
    public bool Init(CharacterObject owner, RefTactics? refTactics, NavPlace place, float fRadius)
    {
        if (owner.IsPlayer || refTactics == null)
        {
            Diagnostics.AssertFail("AI::CTactics::Init: a player or no reference");
            _ai.ReserveDeleteTactics(ID);
            return false;
        }
        Ref = refTactics;
        Owner = owner;
        Nest? nest = Nest;
        HomePlace = nest != null ? nest.Place : place;
        float fHomeRadius;
        if (nest != null)
            fHomeRadius = (int)nest.Ref.Radius;
        else if (fRadius > 0.0f)
            fHomeRadius = fRadius;
        else if ((int)Ref.Dw84 <= 0)
            fHomeRadius = 200.0f;
        else
            fHomeRadius = (int)Ref.Dw84;
        HomeRadius = fHomeRadius;
        TimeManager.Initialize();
        return true;
    }

    /// <summary>
    /// AI::CTactics::Reset (vf13, 0x53F3E0): the queued commands, the message and the summon skill
    /// go; with an owner the nest, the custom states, the squad, the reference and the timers are
    /// released and the targets cleared.
    /// </summary>
    public void Reset()
    {
        ProcessCmds();
        Started = false;
        _msg = null;
        if (Owner != null)
        {
            ReleaseNest();
            _ai.StateManager.RestoreStates(this, _states, _savedStates);
            Owner = null;
            LeaveSquad();
            Ref = null;
            TimeManager.Reset();
            Targets[0].Clear();
            Targets[1].Clear();
        }
    }

    /// <summary>
    /// AI::CTactics::Update (vf14, 0x53FEA0): without an owner logged ("Tactics[ %d ] Char null
    /// pointer "). A started tactics of an owner that is no town NPC: a nest on the other side of
    /// the field / dungeon border is released (nothing more this pass); then the pending check, the
    /// AI message or the current state.
    /// </summary>
    public bool Update()
    {
        CharacterObject? owner = Owner;
        if (owner == null)
        {
            Diagnostics.Log(0x2000001, $"Tactics[ {ID} ] Char null pointer ");
            return true;
        }
        if (!owner.IsNpcNpc && Started)
        {
            Nest? nest = Nest;
            if (nest != null && ((nest.Place.Region.Value ^ owner.Place.Region.Value) & 0x8000) != 0)
            {
                ReleaseNest();
                return true;
            }
            if (!CheckPending() && !ProcessMsg())
                CurrentState!.Update();
        }
        return true;
    }

    /// <summary>
    /// AI::CTactics::Start (vf15, 0x53F4D0): the skills, the squad reset, the custom states; a
    /// monster that cannot move with a scan range keeps its battle range as its pursuit range
    /// (B79 asserted 1); the monster asserts of the reference (B80 2 with B79 1, B18 0 with B89 1);
    /// the actions; the scan mode (B18, 2 rolled: rand % 100 &gt;= Dw1C), the turn side, the
    /// position check interval (1000 .. 1999), the places; timers 0 (300 ms), 6 (1.5 s), 7 (30 ms),
    /// 1 (the scans: 200 + 10 .. 50 ms with the flags 4 / 0x80, else 1000 + 10 .. 500 ms); SPAWN.
    /// </summary>
    public AiState? Start()
    {
        if (Ref == null || Owner == null)
        {
            Diagnostics.AssertFail("AI::CTactics::Start: no reference");
            return null;
        }
        CharacterObject owner = Owner;
        SetupSkills();
        ResetSquad();
        _ai.StateManager.InstallCustomStates(this, _states, _savedStates);
        _pursuitRange = -1;
        if (Ref.Dw14 != 0 && owner.IsMonster && !(0.0f < owner.RunSpeed))
        {
            _pursuitRange = (int)BattleRange;
            if (Ref.B79 != 1)
                Diagnostics.AssertFail("AI::CTactics::Start: B79");
        }
        if (owner.IsMonster)
        {
            if (Ref.B80 == 2 && Ref.B79 == 1)
                Diagnostics.AssertFail("AI::CTactics::Start: B80 2 with B79 1");
            if (Ref.B18 == 0 && Ref.B89 == 1)
                Diagnostics.AssertFail("AI::CTactics::Start: B18 0 with B89 1");
        }
        SetupActions();
        CurrentState = null;
        LeaderID = 0;
        _msg = null;
        DwE4 = uint.MaxValue;
        ScanMode = Ref.B18;
        if (ScanMode == 2)
            ScanMode = AiRandom.Rand() % 100 >= (int)Ref.Dw1C ? (byte)1 : (byte)0;
        StuckCount = 0;
        TurnSign = AiRandom.Rand() % 2 != 0 ? 1 : -1;
        PosCheckTime = Tick;
        PosCheckInterval = (ushort)(AiRandom.Rand() % 1000 + 1000);
        Place19C = owner.Place;
        SpawnPlace = owner.Place;
        Started = true;
        TimeManager.SetTimer(300, 0, 0, Tick, false);
        TimeManager.SetTimer(1500, 6, 0, Tick, false);
        TimeManager.SetTimer(30, 7, 0, Tick, false);
        uint dwInterval;
        int nRandom;
        if ((Ref.Dw90 & 4) != 0 || (Ref.Dw90 & 0x80) != 0)
        {
            nRandom = AiRandom.Abs() % 41;
            dwInterval = 200;
        }
        else
        {
            nRandom = AiRandom.Abs() % 491;
            dwInterval = 1000;
        }
        TimeManager.SetTimer(dwInterval, 1, (uint)(nRandom + 10), Tick, false);
        return ChangeState(AiStateID.Spawn, 0, 0);
    }

    // The summon kind of a summoning tactics (SetupSkills): A 0x21, 0x3F, 229, 26600, 32900 ..
    // 33500; B 0x71, 0x9A, 0xB9; C 38670, 38690; null for the others.
    private static AiSkill? CreateSummonSkill(uint dwTacticsID) => dwTacticsID switch
    {
        0x21 or 0x3F or 229 or 26600 or 32900 or 33000 or 33100 or 33200 or 33300 or 33500 => new AiSkillSummonA(),
        0x71 or 0x9A or 0xB9 => new AiSkillSummonB(),
        38670 or 38690 => new AiSkillSummonC(),
        _ => null,
    };

    /// <summary>
    /// sub_53F780 (SetupSkills): a summoning tactics keeps the basic skill aside and runs its summon
    /// kind (<see cref="AiSkillSummonA"/> / <see cref="AiSkillSummonB"/> / <see cref="AiSkillSummonC"/>;
    /// a basic skill already kept aside asserts); the skill is reset. The skills of the owner's
    /// reference (DefaultSkill 1 .. 10) and of _RefObjCharExtraSkill (20) the owner may use
    /// (<see cref="SkillEngine.FindUsableSkill"/>) go to the AI skill (<see cref="AddSkill"/>); the
    /// battle range starts at the old BC radius + parameter 33; then the BC radius and the home
    /// range (+ reference Dw14).
    /// </summary>
    public void SetupSkills()
    {
        CharacterObject owner = Owner!;
        if (_savedSkill != null)
            Diagnostics.AssertFail("AI::CTactics::SetupSkills: a saved skill");
        if (CreateSummonSkill(Ref!.TacticsID) is { } summon)
        {
            _savedSkill = _skill;
            _skill = summon;
        }
        _skill.Reset();
        HomeRange = 0f;
        ushort wParam = unchecked((ushort)(int)owner.GetParam(ParamID.AttackRange));
        BattleRange = (float)(BCRadius + (double)wParam);
        SkillEngine engine = Game.SkillEngine;
        if (owner.Ref is RefObjChar refObj)
        {
            for (int i = 0; i < 10; ++i)
            {
                if (engine.FindUsableSkill(owner, unchecked((uint)refObj.DefaultSkill[i])) is { } skill)
                    AddSkill(skill);
            }
            if (Game.RefData.ObjCharExtraSkills.TryGetValue(refObj.ID, out RefObjCharExtraSkill? extra))
            {
                for (int i = 0; i < 20; ++i)
                {
                    if (engine.FindUsableSkill(owner, unchecked((uint)extra.SkillIDs[i])) is { } skill)
                        AddSkill(skill);
                }
            }
        }
        BCRadius = owner.BCRadius;
        HomeRange = (float)(BCRadius + (double)(int)Ref.Dw14);
    }

    // g_adwAISkillUserBit (0xC64060 / 0xC64068): the bits of the monster types and classes.
    private static readonly uint[] s_aiSkillUserBit = [1, 2, 1, 2, 4, 8, 16, 32, 64, 128, 256];

    /// <summary>
    /// sub_53FA70 (AddSkill): a skill with a type mask ('mstc', +4BC) or a class mask ('mscc') the
    /// owner's type / class bit is not in is skipped; the largest range and, with a scan range, the
    /// battle range grow with the skill's range; the AI skill takes it with its _RefAISkill row.
    /// </summary>
    public void AddSkill(SkillData skill)
    {
        MonsterObject? mob = Owner as MonsterObject;
        if (skill.Params.Has(SkillSlot.Mstc))
        {
            int nType = mob?.Type ?? 0;
            if (nType >= s_aiSkillUserBit.Length || (s_aiSkillUserBit[nType] & skill.Params.GetU(SkillSlot.Mstc)) == 0)
                return;
        }
        if (skill.Params.Has(SkillSlot.Mscc))
        {
            int nClass = 2 + (mob?.Class ?? 0);
            if (nClass >= s_aiSkillUserBit.Length || (s_aiSkillUserBit[nClass] & skill.Params.GetU(SkillSlot.Mscc)) == 0)
                return;
        }
        ushort wRange = unchecked((ushort)skill.Ref.ActionRange);
        if (MaxSkillRange < wRange)
            MaxSkillRange = wRange;
        if (Ref!.Dw14 != 0 && wRange > BattleRange)
            BattleRange = wRange;
        _skill.AddSkill(skill, Ref.FindAISkill(skill.ID));
    }

    /// <summary>sub_53FB20 (ResetSquad): out of the squad, the squad data cleared, no current skill.</summary>
    public void ResetSquad()
    {
        LeaveSquad();
        CalledHelp = false;
        Targets[0].Clear();
        Targets[1].Clear();
        Squad = null;
        SquadSlot = 0;
        _skill.Current = null;
    }

    /// <summary>sub_53FBA0: no current skill.</summary>
    public void ClearSkillTarget() => _skill.Current = null;

    /// <summary>sub_53FBC0 (CAIState_SPAWN::Enter): the self skill commands.</summary>
    public void SendSkillCmds()
    {
        if (Owner != null)
            _skill.SendSkillCmds(this);
    }

    /// <summary>sub_53FBE0 (CAIState_DEAD::Update): the dead skill.</summary>
    public void UseDeadSkill()
    {
        if (Owner != null)
            _skill.UseDeadSkill(Game, Owner);
    }

    /// <summary>
    /// sub_53FD40 (ReleaseNest): the nest is told the owner left it; no nest any more; the stuck
    /// count is reset. The nest's answer (false without one).
    /// </summary>
    public bool ReleaseNest()
    {
        bool bResult = false;
        if (Owner is NpcObject npc)
            bResult = Game.ReleaseNest(npc);
        StuckCount = 0;
        return bResult;
    }

    /// <summary>AI::CTactics::SetMsg (vf24): the AI message of the next pass (the previous one dropped); null changes nothing.</summary>
    public void SetMsg(AiMsg? msg)
    {
        if (msg != null)
            _msg = msg;
    }

    /// <summary>The AI message of the next pass.</summary>
    public AiMsg? PendingMsg => _msg;

    /// <summary>sub_53FE30 (ProcessMsg): the handler of the message's type; true when there was one.</summary>
    public bool ProcessMsg()
    {
        AiMsg? msg = _msg;
        if (msg == null)
            return false;
        switch (msg.Type)
        {
            case 1:
                OnMsg1(msg);
                break;
            case 2:
                OnMsg2(msg);
                break;
            case 3:
                OnMsg3(msg);
                break;
            case 4:
                OnMsg4(msg);
                break;
        }
        _msg = null;
        return true;
    }

    /// <summary>
    /// sub_53FF30 (ChangeState): Leave of the current state, Enter of the new one (IDLE when it
    /// refuses). Nothing changes while DEAD (null). The stuck count is reset.
    /// </summary>
    public AiState? ChangeState(int nState, uint dwParam1, uint dwParam2)
    {
        if (nState < 0 || nState >= AiStateID.Count)
            Diagnostics.AssertFail("AI::CTactics::ChangeState: state " + nState);
        if (CurrentState != null && CurrentState.GetStateID() == AiStateID.Dead)
            return null;
        StuckCount = 0;
        CurrentState?.Leave();
        CurrentState = _states[nState];
        if (CurrentState.Enter(dwParam1, dwParam2) < 0)
        {
            CurrentState = _states[AiStateID.Idle];
            CurrentState.Enter(dwParam1, dwParam2);
        }
        return CurrentState;
    }

    /// <summary>The "Not ported yet: ..." log of a part, once per process; 0.</summary>
    public int NoteNotPorted(string strWhat)
    {
        lock (s_notPorted)
        {
            if (!s_notPorted.Add(strWhat))
                return 0;
        }
        Interlocked.Increment(ref s_nNotPortedNoted);
        Diagnostics.Log(0x2000001, "Not ported yet: " + strWhat);
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // The helpers

    /// <summary>CGame::FindObjectByID as a character (null for another object).</summary>
    public CharacterObject? FindChar(uint dwID) => dwID == 0 ? null : Game.FindObject(dwID) as CharacterObject;

    /// <summary>The current target (null without one).</summary>
    public CharacterObject? FindTarget() => FindChar(Targets[0].ID);

    /// <summary>CGObj::GetPlaceDistance: the distance of the places across their regions.</summary>
    public static float PlaceDistance(GameObject from, GameObject to)
    {
        Vector3 offset = RegionId.Offset(from.Place.Position, from.Place.Region, to.Place.Position, to.Place.Region);
        return (float)Math.Sqrt(offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z);
    }

    /// <summary>Vector3::Normalize (a zero vector stays zero).</summary>
    public static Vector3 Normalize(Vector3 v)
    {
        float fLength = v.Length();
        return fLength > 0f ? v / fLength : v;
    }

    /// <summary>AI_GetOwnerHPPercent (sub_5610B0): the owner's HP percent (0 without an owner).</summary>
    public float OwnerHPPercent()
    {
        if (Owner == null)
            return 0f;
        float fCur = (float)(Owner.CurHP * 100.0);
        return (float)(fCur / (double)Owner.MaxHP);
    }

    /// <summary>sub_541D70 (GetHPGrade): the owner's HP ratio grade (0 below 0.2 .. 4 from 0.8).</summary>
    public int GetHPGrade()
    {
        float fRatio = 1.0f;
        int nMaxHP = Owner!.MaxHP;
        if (nMaxHP > 0)
            fRatio = (float)(Owner.CurHP / (double)nMaxHP);
        if (fRatio < 0.2)
            return 0;
        if (fRatio < 0.4)
            return 1;
        if (fRatio < 0.6)
            return 2;
        return fRatio < 0.8 ? 3 : 4;
    }

    /// <summary>vf25 (Slot25): the battle range in BATTLE, three times the BC radius otherwise.</summary>
    public float Slot25()
    {
        if (CurrentState!.GetStateID() != AiStateID.Battle)
            return (float)(BCRadius * 3.0);
        return BattleRange;
    }

    /// <summary>
    /// sub_540D80 (GetSkillRanges): the delay of the current skill twice; the first one is the
    /// current skill's +78 (its action duration) when there is one.
    /// </summary>
    public void GetSkillRanges(out uint dwRange, out uint dwDefault)
    {
        dwDefault = _skill.Delay;
        dwRange = _skill.Current != null ? unchecked((uint)_skill.Current.Ref.ActionActionDuration) : dwDefault;
    }

    /// <summary>
    /// sub_542670 (CheckSkillWait): while bit 0 of the skill's wait flags is set, false until timer
    /// 5 is due (then it is set again with 0 and the bit flipped); true otherwise.
    /// </summary>
    public bool CheckSkillWait()
    {
        byte byFlags = _skill.WaitFlags;
        if ((byFlags & 1) != 0)
        {
            if (!TimeManager.CheckTimer(5, Tick))
                return false;
            TimeManager.SetTimer(0, 5, 0, Tick, false);
            _skill.WaitFlags = (byte)(byFlags ^ 1);
        }
        return true;
    }

    /// <summary>
    /// sub_540D20 (CheckPending): a wandering owner without the flags 4 / 0x80 and without a leader
    /// whose position check finds no player goes to PENDING (then back to WANDER).
    /// </summary>
    public bool CheckPending()
    {
        if (((byte)Ref!.Dw90 & 0x84) != 0 || LeaderID != 0
            || CurrentState!.GetStateID() != AiStateID.Wander || CheckPositionTimer() != 0)
        {
            return false;
        }
        ChangeState(AiStateID.Pending, 0, 0);
        CurrentState!.NextState = AiStateID.Wander;
        return true;
    }

    /// <summary>sub_53D860 (CheckPositionTimer): -1 between two checks, else 1 when the check finds a player, 0 otherwise.</summary>
    public int CheckPositionTimer()
    {
        uint dwNow = Tick;
        if (unchecked(dwNow - PosCheckTime) <= PosCheckInterval)
            return -1;
        PosCheckTime = dwNow;
        return CheckPosition() ? 1 : 0;
    }

    /// <summary>sub_540E60 (CheckPosition): a player in the owner's block of its layer (true without a region).</summary>
    public bool CheckPosition()
    {
        CharacterObject? owner = Owner;
        if (owner == null)
            return false;
        if (owner.Region == null)
        {
            Diagnostics.AssertFail("AI::CTactics::CheckPosition: no region");
            return true;
        }
        return owner.Region.GetPlayerCountAt(owner.LayerID, owner.Place) != 0;
    }

    /// <summary>sub_541DC0 (SetSkillBattleRange): the battle range becomes the target's BC radius + the owner's + the skill range.</summary>
    public bool SetSkillBattleRange(CharacterObject? target, SkillData? skill)
    {
        if (skill == null || target == null)
            return false;
        ushort wSkillRange = unchecked((ushort)skill.Ref.ActionRange);
        BattleRange = (float)(target.BCRadius + (BCRadius + (double)wSkillRange));
        return true;
    }

    /// <summary>sub_545B70 (AI_GetRandomDelay): a random time of the kind (1 2 .. 6 s, 2 5 .. 6 s, 4 3 .. 5 s, 7 3 .. 5 s, else 50 s).</summary>
    public static int GetRandomDelay(int nKind)
    {
        switch (nKind)
        {
            case 1:
            {
                int nSign = AiRandom.Rand() % 2 != 0 ? 1 : -1;
                return nSign * (AiRandom.Rand() % 2000) + 4000;
            }
            case 2:
                return AiRandom.Rand() % 1000 + 5000;
            case 4:
                return AiRandom.Abs() % 2001 + 3000;
            case 7:
            {
                int nSign = AiRandom.Rand() % 2 != 0 ? 1 : -1;
                return nSign * (AiRandom.Rand() % 1000) + 4000;
            }
            default:
                return 50000;
        }
    }

    /// <summary>
    /// The state tables of the custom states (CAIStateManager::InstallCustomStates / RestoreStates):
    /// the table of the tactics.
    /// </summary>
    internal AiState[] States => _states;
}
