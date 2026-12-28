using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Triggers;

/// <summary>
/// TriggeredActorCommand (TriggeredActor.h, 0x38 bytes): a command for the actor manager: the
/// trigger name (+00) counted by the actor of the name (+1C). "Initialize" starts an actor.
/// </summary>
public sealed record TriggeredActorCommand(string Trigger, string Actor);

/// <summary>
/// TriggeredActorStep (TriggeredActor.h, 0x1C bytes): the parameters of one trigger data of an
/// actor: the text parameters ("Type", "CodeName", "Pos_X", ...) and the typed values (the message
/// of "MsgPtr").
/// </summary>
public sealed class TriggeredActorStep
{
    private readonly SortedDictionary<string, string> _params = new(StringComparer.Ordinal);
    private Msg? _msg;

    /// <summary>+00: the actor's +48 when the step was added.</summary>
    public uint Dw00 { get; init; }
    /// <summary>+04 the text parameters.</summary>
    public IReadOnlyDictionary<string, string> Params => _params;

    /// <summary>sub_411F90: the parameter <paramref name="key"/> takes the value unless it is there already.</summary>
    public TriggeredActorStep SetParam(string value, string key)
    {
        _params.TryAdd(key, value);
        return this;
    }

    /// <summary>sub_641F40 / sub_641E90: the text of the parameter, null without one.</summary>
    public string? FindParam(string key) => _params.GetValueOrDefault(key);

    /// <summary>
    /// sub_411E50 (SetMsgPtr): the value "MsgPtr" takes the message unless it is there already (the
    /// original stores the CMsg pointer in the 8-byte value).
    /// </summary>
    public void SetMsg(Msg msg) => _msg ??= msg;

    /// <summary>sub_641FA0 (GetMsgPtr): the message of "MsgPtr", null without one.</summary>
    public Msg? GetMsg() => _msg;
}

/// <summary>
/// CTriggeredActor (TriggeredActor.h / .cpp; 0xA0 bytes): a scripted actor of a layer (the temples,
/// the Chin's tomb floors): its steps become trigger data when the actor is initialised; once every
/// condition ("NeededTrigger1..49" of its steps) counted at least once the data are processed in
/// order; each finished data queues a command that triggers the next actor.
/// </summary>
public abstract class TriggeredActor
{
    private readonly List<TriggeredActorStep> _steps = [];
    private readonly Queue<TriggerData> _queueData = new();
    private readonly Queue<TriggeredActorCommand> _queue = new();
    private readonly SortedDictionary<string, int> _conditions = new(StringComparer.Ordinal);

    /// <summary>The state values of +94.</summary>
    public const uint StateNew = 0, StateWaiting = 1, StateTriggered = 2, StateDone = 4;

    /// <summary>+08 the prototype name ("WaveSpawner", ...).</summary>
    public string TypeName { get; private set; } = string.Empty;
    /// <summary>+24 the actor name.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>+40 / +44 the hash of the name (<see cref="TriggeredActorManager.HashName"/>).</summary>
    public ulong NameHash { get; private set; }
    /// <summary>+48.</summary>
    public uint Dw48 { get; set; }
    /// <summary>+90 the world / layer (MAKELONG(1, 1) before CreateActor sets it).</summary>
    public uint WorldLayer { get; set; } = 0x00010001;
    /// <summary>+94 the state: 0 new, 1 waiting, 2 triggered, 4 done.</summary>
    public uint State { get; set; }
    /// <summary>+4C the steps.</summary>
    public IReadOnlyList<TriggeredActorStep> Steps => _steps;
    /// <summary>+84 the trigger names the actor waits for and their counters.</summary>
    public IReadOnlyDictionary<string, int> Conditions => _conditions;
    /// <summary>+5C the trigger data still to process.</summary>
    public int PendingData => _queueData.Count;

    /// <summary>Slot 4 (pure): a new actor of the prototype's type.</summary>
    public abstract TriggeredActor Clone();

    /// <summary>Slot 5 (pure): every step of the actor's type becomes a trigger data; state 1. False on failure.</summary>
    public abstract bool Initialize(Game game);

    /// <summary>Slot 2: one queued trigger data; true when it is done (it is then taken out).</summary>
    protected abstract bool ProcessData(Game game, TriggerData data);

    /// <summary>CTriggeredActor::vf03 (0x63E680): the state is 4.</summary>
    public bool IsDone => State == StateDone;

    /// <summary>sub_63E7D0.</summary>
    internal void SetTypeName(string type) => TypeName = type;

    /// <summary>sub_63E740: the name and its hash.</summary>
    internal void SetName(string name)
    {
        Name = name;
        NameHash = TriggeredActorManager.HashName(name);
    }

    /// <summary>sub_640F10 (AddStep): a new step (with +00 the actor's +48) at the back.</summary>
    public TriggeredActorStep AddStep()
    {
        TriggeredActorStep step = new() { Dw00 = Dw48 };
        _steps.Add(step);
        return step;
    }

    /// <summary>A step of the type "MobShower": the monster, the count and the place (the Chin's floors' helper, GameWorld.cpp).</summary>
    public TriggeredActorStep AddMobShowerStep(string codeName, string count, string region, string x, string y, string z) =>
        AddStep().SetParam("MobShower", "Type").SetParam(codeName, "CodeName").SetParam(count, "Count")
                 .SetParam(region, "Pos_RegionID").SetParam(x, "Pos_X").SetParam(y, "Pos_Y").SetParam(z, "Pos_Z");

    /// <summary>A step of the type "RuntimePortal": the target instance, the place and the target place (GameWorld.cpp).</summary>
    public TriggeredActorStep AddRuntimePortalStep(string target, string region, string x, string y, string z,
                                                   string destRegion, string destX, string destY, string destZ) =>
        AddStep().SetParam("RuntimePortal", "Type").SetParam(target, "CodeName").SetParam("1", "Count")
                 .SetParam(region, "Pos_RegionID").SetParam(x, "Pos_X").SetParam(y, "Pos_Y").SetParam(z, "Pos_Z")
                 .SetParam(destRegion, "DestPos_RegionID").SetParam(destX, "DestPos_X").SetParam(destY, "DestPos_Y")
                 .SetParam(destZ, "DestPos_Z");

    /// <summary>sub_640FF0: the name joins the conditions with 0; a name there already asserts.</summary>
    internal void AddCondition(string name)
    {
        if (!_conditions.TryAdd(name, 0))
            Diagnostics.AssertFail("CTriggeredActor::AddCondition: " + name);
    }

    /// <summary>
    /// sub_640D50 (Trigger): a new actor is initialised first (a failure asserts, state 4); the
    /// counter of the name goes up (an unknown name is skipped). Only in state 1: once every
    /// condition counted the actor is triggered (state 2); another state is logged and asserted.
    /// </summary>
    public void Trigger(Game game, string name)
    {
        if (State == StateNew && !Initialize(game))
        {
            Diagnostics.AssertFail("CTriggeredActor::Trigger: Initialize");
            State = StateDone;
        }
        if (_conditions.TryGetValue(name, out int nCount))
            _conditions[name] = nCount + 1;
        if (State != StateWaiting)
        {
            Diagnostics.Log(0x2000000, "CTriggeredActor::Trigger -> Trigger status is invalid!!");
            Diagnostics.AssertFail("CTriggeredActor::Trigger: state " + State);
            return;
        }
        foreach (int nCounted in _conditions.Values)
        {
            if (nCounted == 0)
                return;
        }
        State = StateTriggered;
    }

    /// <summary>
    /// sub_640E50 (ProcessQueue): in state 2 the queued data in order, each done one taken out;
    /// an empty queue gives state 4.
    /// </summary>
    public void ProcessQueue(Game game)
    {
        if (State != StateTriggered)
            return;
        while (_queueData.Count > 0)
        {
            if (!ProcessData(game, _queueData.Peek()))
                break;
            _queueData.Dequeue().Release();
        }
        if (_queueData.Count == 0)
            State = StateDone;
    }

    /// <summary>sub_6410B0: a command {first, second} for the manager.</summary>
    protected void QueueCommand(string first, string second) => _queue.Enqueue(new TriggeredActorCommand(first, second));

    /// <summary>sub_641160: the first queued command, null without one.</summary>
    internal TriggeredActorCommand? PopQueued() => _queue.Count > 0 ? _queue.Dequeue() : null;

    /// <summary>
    /// The slot 5 of the three actor types (0x6427A0 / 0x643300 / 0x643C50): every step of the type
    /// becomes a trigger data; a step without "Type" asserts (false); state 1.
    /// </summary>
    protected bool InitializeSteps(string type, Func<TriggeredActorStep, bool> add)
    {
        foreach (TriggeredActorStep step in _steps)
        {
            if (step.FindParam("Type") is not { } stepType)
            {
                Diagnostics.AssertFail("CTriggeredActor::Initialize: no Type");
                return false;
            }
            if (TriggerText.Equals(stepType, type) && !add(step))
                return false;
        }
        State = StateWaiting;
        return true;
    }

    /// <summary>A trigger data at the back of the queue.</summary>
    protected void Enqueue(TriggerData data) => _queueData.Enqueue(data);

    /// <summary>The destructor's part: the queued data are released (their messages and handlers).</summary>
    internal void Release()
    {
        while (_queueData.Count > 0)
            _queueData.Dequeue().Release();
        _queue.Clear();
    }

    /// <summary>
    /// CTriggeredActor::CTriggerDataPrototype: one step of an actor ready to process. The base
    /// Load reads "NeededTrigger1" .. "NeededTrigger49" (up to the first missing one) into the
    /// actor's conditions.
    /// </summary>
    public abstract class TriggerData(TriggeredActor actor, TriggeredActorStep step)
    {
        /// <summary>m_pActor.</summary>
        public TriggeredActor Actor { get; } = actor;
        /// <summary>m_pStep.</summary>
        public TriggeredActorStep Step { get; } = step;
        /// <summary>The trigger name the data fires when done ("Trigger").</summary>
        public string TriggerName { get; protected set; } = string.Empty;
        /// <summary>The delay ("Delay"; unused by the original).</summary>
        public uint Delay { get; protected set; }

        /// <summary>vf01 (Load).</summary>
        public virtual bool Load(Game game)
        {
            for (int i = 1; i < 50; ++i)
            {
                if (Step.FindParam("NeededTrigger" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)) is not { } name)
                    break;
                Actor.AddCondition(name);
            }
            return true;
        }

        /// <summary>The release of the data (its destructor).</summary>
        internal virtual void Release()
        {
        }

        /// <summary>sub_6421A0: _atoi64 of the parameter; false without it or out of range.</summary>
        protected bool GetParamInt64(string key, out long nValue)
        {
            nValue = 0;
            if (Step.FindParam(key) is not { } text)
                return false;
            return TriggerText.TryAtoi64(text, out nValue);
        }

        /// <summary>sub_642CE0.</summary>
        protected bool GetParamDword(string key, ref uint dwValue)
        {
            if (!GetParamInt64(key, out long n))
                return false;
            dwValue = unchecked((uint)n);
            return true;
        }

        /// <summary>sub_643920.</summary>
        protected bool GetParamWord(string key, ref ushort wValue)
        {
            if (!GetParamInt64(key, out long n))
                return false;
            wValue = unchecked((ushort)n);
            return true;
        }

        /// <summary>sub_642D20: atof of the parameter (the original answers 0 either way; the callers ignore it).</summary>
        protected void GetParamFloat(string key, ref float fValue)
        {
            if (Step.FindParam(key) is { } text)
                fValue = (float)TriggerText.Atof(text);
        }

        /// <summary>The "Delay" (0 without one).</summary>
        protected void LoadDelay()
        {
            if (Step.FindParam("Delay") != null)
            {
                if (GetParamInt64("Delay", out long n))
                    Delay = unchecked((uint)n);
            }
            else
            {
                Delay = 0;
            }
        }

        /// <summary>The "Trigger".</summary>
        protected void LoadTrigger()
        {
            if (Step.FindParam("Trigger") is { } name)
                TriggerName = name;
        }

        /// <summary>The region of the reference data (sub_404CC0).</summary>
        protected static bool IsKnownRegion(Game game, ushort wRegionID) => game.RefData.FindRegion(wRegionID) != null;
    }
}

/// <summary>
/// CTriggeredWaveSpawner: each "MobShower" step spawns its monsters (Count of CodeName at the place,
/// within 20); once they are all dead the step is done and its "Trigger" is queued.
/// </summary>
public sealed class TriggeredWaveSpawner : TriggeredActor
{
    private readonly SortedDictionary<uint, GameObject> _monsters = [];

    /// <summary>m_mapMonster: the monsters alive by game ID.</summary>
    public IReadOnlyDictionary<uint, GameObject> Monsters => _monsters;

    /// <inheritdoc/>
    public override TriggeredActor Clone() => new TriggeredWaveSpawner();

    /// <summary>0x643C50: the "MobShower" steps.</summary>
    public override bool Initialize(Game game) => InitializeSteps("MobShower", step => AddWaveData(game, step));

    // sub_643D70: the step needs a known CodeName and the place; the data's Load result is not checked.
    private bool AddWaveData(Game game, TriggeredActorStep step)
    {
        if (step.FindParam("CodeName") is not { } code || !CheckRefObjCodeName(game, code)
            || step.FindParam("Pos_RegionID") == null || step.FindParam("Pos_X") == null
            || step.FindParam("Pos_Y") == null || step.FindParam("Pos_Z") == null)
        {
            return false;
        }
        WaveData data = new(this, step);
        data.Load(game);
        Enqueue(data);
        return true;
    }

    // sub_640F90.
    private static bool CheckRefObjCodeName(Game game, string codeName)
    {
        if (codeName.Length == 0)
            return false;
        if (game.RefData.FindRefObjByCodeName(codeName) == null)
        {
            Diagnostics.Log(0x2000000, "TriggeredActor(validate): Reference data not exists! " + codeName);
            Diagnostics.AssertFail("CTriggeredWaveSpawner::CheckRefObjCodeName");
            return false;
        }
        return true;
    }

    /// <summary>
    /// 0x643FB0: state 0 spawns the wave (a failure: done, the data dropped) and waits; state 1
    /// waits until no monster is alive, then queues {name, Trigger} (nothing without a name or a
    /// trigger) and is done.
    /// </summary>
    protected override bool ProcessData(Game game, TriggerData data)
    {
        WaveData wave = (WaveData)data;
        if (wave.State == 0)
        {
            if (!SpawnWave(game, wave))
                return true;
            wave.State = 1;
            return false;
        }
        if (wave.State != 1 || _monsters.Count != 0)
            return false;
        if (Name.Length == 0 || wave.TriggerName.Length == 0)
            return true;
        QueueCommand(Name, wave.TriggerName);
        return true;
    }

    // sub_644020: Count monsters of the reference at the place; each one's kill event (kind 0, event 2) takes it out.
    private bool SpawnWave(Game game, WaveData data)
    {
        if (game.RefData.FindRefObj(data.RefObjID) is not { } refObj)
        {
            Diagnostics.AssertFail("CTriggeredWaveSpawner::SpawnWave: no reference " + data.RefObjID);
            return false;
        }
        for (uint i = 0; i < data.Count; ++i)
        {
            NavPlace place = new(new RegionId(data.RegionID), data.Position);
            NpcObject? monster = SpawnMonster(game, WorldLayer, refObj.ID, 20.0f, place);
            if (monster == null)
                return false;
            _monsters.TryAdd(monster.GameID, monster);
            monster.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, new OnDead(this), data.Links);
        }
        return true;
    }

    /// <summary>
    /// sub_644230: a monster (1-1-2-1) of the reference at the place of a loaded, enterable region
    /// of the world (the cell resolved when none), a random angle, the tactics of its rarity, the
    /// kind its rarity's low nibble, the unique notice on.
    /// </summary>
    public static NpcObject? SpawnMonster(Game game, uint dwWorldLayer, int nRefObjID, float fRadius, NavPlace place)
    {
        if (game.RefData.FindRefObj(nRefObjID) is not RefObjChar refChar)
            return null;
        if (!RefTypeID.Is(refChar.TypeID, 1, 1, 2, 1))
            return null;
        ushort wWorldID = (ushort)dwWorldLayer;
        GameWorld? world = game.Worlds.FindWorld(wWorldID);
        if (world?.WorldMap?.FindRegion(place.Region.Value) is not { CanEnterFlag: true })
            return null;
        if (place.Cell == null)
        {
            game.Map.Navigation.ResolveCell(ref place);
            if (place.Cell == null)
                return null;
        }
        float fRandom = (float)(Random.Shared.Next(0x8000) / 32767.0);
        byte byRarity = refChar.Rarity;
        float fAngle = (float)((fRandom * 360.0 + 0.0) * RadiansPerDegree);
        RefTactics? tactics = game.AI.FindForRef(refChar, byRarity != 0);
        return game.SpawnMonster(place, wWorldID, (ushort)(dwWorldLayer >> 16), refChar, null, tactics, fAngle, fRadius,
                                 (byte)(byRarity & 0x0F), out _, true);
    }

    private const double RadiansPerDegree = (double)(float)(Math.PI / 180.0);

    /// <summary>sub_6441D0: the monster leaves the spawner's list; false when it was not there.</summary>
    public bool RemoveMonster(uint dwGameID) => _monsters.Remove(dwGameID);

    /// <summary>
    /// WaveSpawnerEventHandler::OnDead (kind 0, event 2 of a spawned monster): the victim leaves the
    /// spawner's monsters, then the handler unlinks itself. 0.
    /// </summary>
    private sealed class OnDead(TriggeredWaveSpawner spawner) : GameEventHandler
    {
        public override int Handle(GameEventArg arg)
        {
            object? victim = arg.ReadObject();
            arg.ReadObject();
            if (victim is GameObject obj)
                spawner.RemoveMonster(obj.GameID);
            Unlink();
            return 0;
        }
    }

    /// <summary>CTriggeredWaveSpawner::CTriggerData: one wave.</summary>
    public sealed class WaveData(TriggeredActor actor, TriggeredActorStep step) : TriggerData(actor, step)
    {
        private uint _delay, _count;
        private ushort _regionID;
        private Vector3 _position;

        /// <summary>The reference of "CodeName".</summary>
        public int RefObjID { get; private set; }
        /// <summary>"Pos_RegionID".</summary>
        public ushort RegionID => _regionID;
        /// <summary>"Pos_X/Y/Z".</summary>
        public Vector3 Position => _position;
        /// <summary>"Count".</summary>
        public uint Count => _count;
        /// <summary>0 not spawned, 1 spawned.</summary>
        public uint State { get; set; }
        /// <summary>m_Links: the handlers of the wave's monsters.</summary>
        public EventHandlerLinks Links { get; } = new();

        /// <summary>vf01: Delay, CodeName (a known object), the place (a known region) and Count; each missing one asserts.</summary>
        public override bool Load(Game game)
        {
            if (!base.Load(game))
                return false;
            if (Step.FindParam("Delay") != null)
                GetParamDword("Delay", ref _delay);
            else
                _delay = 0;
            Delay = _delay;
            if (Step.FindParam("CodeName") is not { } code)
            {
                Diagnostics.AssertFail("CTriggeredWaveSpawner::CTriggerData::Load: CodeName");
                return false;
            }
            if (game.RefData.FindRefObjByCodeName(code) is not { } refObj)
            {
                Diagnostics.Log(0x2000000, "CTriggerData(CTriggeredWaveSpawner): Reference data not exists! " + code);
                Diagnostics.AssertFail("CTriggeredWaveSpawner::CTriggerData::Load: reference");
                return false;
            }
            RefObjID = refObj.ID;
            if (Step.FindParam("Pos_RegionID") == null)
            {
                Diagnostics.AssertFail("CTriggeredWaveSpawner::CTriggerData::Load: Pos_RegionID");
                return false;
            }
            GetParamWord("Pos_RegionID", ref _regionID);
            if (!IsKnownRegion(game, _regionID) || Step.FindParam("Pos_X") == null)
            {
                Diagnostics.AssertFail("CTriggeredWaveSpawner::CTriggerData::Load: Pos_X");
                return false;
            }
            GetParamFloat("Pos_X", ref _position.X);
            if (Step.FindParam("Pos_Y") == null)
            {
                Diagnostics.AssertFail("CTriggeredWaveSpawner::CTriggerData::Load: Pos_Y");
                return false;
            }
            GetParamFloat("Pos_Y", ref _position.Y);
            if (Step.FindParam("Pos_Z") == null)
            {
                Diagnostics.AssertFail("CTriggeredWaveSpawner::CTriggerData::Load: Pos_Z");
                return false;
            }
            GetParamFloat("Pos_Z", ref _position.Z);
            if (Step.FindParam("Count") == null)
            {
                Diagnostics.AssertFail("CTriggeredWaveSpawner::CTriggerData::Load: Count");
                return false;
            }
            GetParamDword("Count", ref _count);
            LoadTrigger();
            return true;
        }

        /// <summary>The destructor: the handlers of the monsters still alive are unlinked.</summary>
        internal override void Release() => Links.RemoveAll();
    }
}

/// <summary>
/// CTriggeredPortalSpawner: each "RuntimePortal" step opens a portal (INS_QUEST_TELEPORT) at its
/// place to the public instance linked by CodeName, then its "Trigger" is queued.
/// </summary>
/// <remarks>
/// The target layer is the public instance (CPublicInstanceWorldMgr::Find of the actor's layer)
/// linked by CodeName; the portal is <see cref="Game.CreatePortal"/>.
/// </remarks>
public sealed class TriggeredPortalSpawner : TriggeredActor
{

    /// <inheritdoc/>
    public override TriggeredActor Clone() => new TriggeredPortalSpawner();

    /// <summary>0x643300: the "RuntimePortal" steps.</summary>
    public override bool Initialize(Game game) => InitializeSteps("RuntimePortal", step => AddPortalData(game, step));

    // sub_643420: the step needs both places; the data's Load result is not checked.
    private bool AddPortalData(Game game, TriggeredActorStep step)
    {
        if (step.FindParam("Pos_RegionID") == null || step.FindParam("Pos_X") == null || step.FindParam("Pos_Y") == null
            || step.FindParam("Pos_Z") == null || step.FindParam("DestPos_RegionID") == null || step.FindParam("DestPos_X") == null
            || step.FindParam("DestPos_Y") == null || step.FindParam("DestPos_Z") == null)
        {
            return false;
        }
        PortalData data = new(this, step);
        data.Load(game);
        Enqueue(data);
        return true;
    }

    /// <summary>0x643540: the portal of the data (sub_643580: a failure asserts); done then, with {name, Trigger} queued.</summary>
    protected override bool ProcessData(Game game, TriggerData data)
    {
        if (!SpawnPortal(game, (PortalData)data))
            return false;
        QueueCommand(Name, data.TriggerName);
        return true;
    }

    // sub_643580: the portal (Game.CreatePortal) from the actor's layer to the target layer; a failure asserts.
    private bool SpawnPortal(Game game, PortalData data)
    {
        if (game.CreatePortal(WorldLayer, data.RegionID, data.Position, data.TargetWorldLayer, data.TargetRegionID, data.TargetPosition) != null)
            return true;
        Diagnostics.AssertFail("CTriggeredPortalSpawner::SpawnPortal");
        return false;
    }

    /// <summary>CTriggeredPortalSpawner::CTriggerData: one portal.</summary>
    public sealed class PortalData(TriggeredActor actor, TriggeredActorStep step) : TriggerData(actor, step)
    {
        private ushort _regionID, _targetRegionID;
        private Vector3 _position, _targetPosition;

        /// <summary>"Pos_RegionID".</summary>
        public ushort RegionID => _regionID;
        /// <summary>"Pos_X/Y/Z".</summary>
        public Vector3 Position => _position;
        /// <summary>"DestPos_RegionID".</summary>
        public ushort TargetRegionID => _targetRegionID;
        /// <summary>"DestPos_X/Y/Z".</summary>
        public Vector3 TargetPosition => _targetPosition;
        /// <summary>The code name of the linked public instance.</summary>
        public string CodeName { get; private set; } = string.Empty;
        /// <summary>m_dwTargetWorldLayer: the key of the linked public instance.</summary>
        public uint TargetWorldLayer { get; private set; }

        /// <summary>
        /// vf01: Delay, CodeName, both places (known regions), Trigger; then the target layer is the
        /// key of the public instance of the actor's layer linked by CodeName. Each missing one asserts.
        /// </summary>
        public override bool Load(Game game)
        {
            if (!base.Load(game))
                return false;
            LoadDelay();
            if (Step.FindParam("CodeName") is not { } code)
            {
                Diagnostics.AssertFail("CTriggeredPortalSpawner::CTriggerData::Load: CodeName");
                return false;
            }
            CodeName = code;
            if (!LoadPlace(game, "Pos_", ref _regionID, ref _position) || !LoadPlace(game, "DestPos_", ref _targetRegionID, ref _targetPosition))
                return false;
            LoadTrigger();
            if (game.Worlds.PublicInstances.Find(Actor.WorldLayer) is not { } instance)
            {
                Diagnostics.AssertFail("CTriggeredPortalSpawner::CTriggerData::Load: no public instance");
                return false;
            }
            if (instance.FindLinked(CodeName) is not { } target)
            {
                Diagnostics.AssertFail("CTriggeredPortalSpawner::CTriggerData::Load: no link " + CodeName);
                return false;
            }
            TargetWorldLayer = target.Key;
            return true;
        }

        private bool LoadPlace(Game game, string prefix, ref ushort wRegionID, ref Vector3 pos)
        {
            if (Step.FindParam(prefix + "RegionID") == null)
            {
                Diagnostics.AssertFail("CTriggeredPortalSpawner::CTriggerData::Load: " + prefix + "RegionID");
                return false;
            }
            GetParamWord(prefix + "RegionID", ref wRegionID);
            if (!IsKnownRegion(game, wRegionID) || Step.FindParam(prefix + "X") == null)
            {
                Diagnostics.AssertFail("CTriggeredPortalSpawner::CTriggerData::Load: " + prefix + "X");
                return false;
            }
            GetParamFloat(prefix + "X", ref pos.X);
            if (Step.FindParam(prefix + "Y") == null)
            {
                Diagnostics.AssertFail("CTriggeredPortalSpawner::CTriggerData::Load: " + prefix + "Y");
                return false;
            }
            GetParamFloat(prefix + "Y", ref pos.Y);
            if (Step.FindParam(prefix + "Z") == null)
            {
                Diagnostics.AssertFail("CTriggeredPortalSpawner::CTriggerData::Load: " + prefix + "Z");
                return false;
            }
            GetParamFloat(prefix + "Z", ref pos.Z);
            return true;
        }
    }
}

/// <summary>
/// CTriggeredMsgSender: each "SendMsg" step sends its message (to the shard manager, or to the
/// client of a player), then its "Trigger" is queued.
/// </summary>
public sealed class TriggeredMsgSender : TriggeredActor
{
    /// <inheritdoc/>
    public override TriggeredActor Clone() => new TriggeredMsgSender();

    /// <summary>0x6427A0: the "SendMsg" steps.</summary>
    public override bool Initialize(Game game) => InitializeSteps("SendMsg", step => AddMsgData(game, step));

    // sub_6428C0: the step needs a Target and a message; the data's Load result is not checked.
    private bool AddMsgData(Game game, TriggeredActorStep step)
    {
        if (step.FindParam("Target") == null || step.GetMsg() == null)
            return false;
        MsgData data = new(this, step);
        data.Load(game);
        Enqueue(data);
        return true;
    }

    /// <summary>vf02: the message sent (else not done), then {name, Trigger} queued.</summary>
    protected override bool ProcessData(Game game, TriggerData data)
    {
        MsgData msgData = (MsgData)data;
        if (!msgData.Send(game))
            return false;
        QueueCommand(Name, msgData.TriggerName);
        return true;
    }

    /// <summary>CTriggeredMsgSender::CTriggerData: one message.</summary>
    public sealed class MsgData(TriggeredActor actor, TriggeredActorStep step) : TriggerData(actor, step)
    {
        private uint _jid;

        /// <summary>"Target": "ShardManager" or "Client".</summary>
        public string Target { get; private set; } = string.Empty;
        /// <summary>"UserJID" (a client target).</summary>
        public uint JID => _jid;
        /// <summary>The message, null once sent.</summary>
        public Msg? Message { get; private set; }

        /// <summary>
        /// vf01: Delay; Target "ShardManager" / "Client" (case sensitive); UserJID only (and always)
        /// for a client; the message (a client's must be 0x2209); every failure asserts.
        /// </summary>
        public override bool Load(Game game)
        {
            if (!base.Load(game))
                return false;
            LoadDelay();
            if (Step.FindParam("Target") is not { } target)
            {
                Diagnostics.AssertFail("CTriggeredMsgSender::CTriggerData::Load: Target");
                return false;
            }
            bool bClient = TriggerText.Equals(target, "Client");
            if (!bClient && !TriggerText.Equals(target, "ShardManager"))
            {
                Diagnostics.AssertFail("CTriggeredMsgSender::CTriggerData::Load: Target " + target);
                return false;
            }
            Target = target;
            if (Step.FindParam("UserJID") != null)
            {
                if (!bClient)
                {
                    Diagnostics.AssertFail("CTriggeredMsgSender::CTriggerData::Load: UserJID");
                    return false;
                }
                GetParamDword("UserJID", ref _jid);
            }
            else if (bClient)
            {
                Diagnostics.AssertFail("CTriggeredMsgSender::CTriggerData::Load: no UserJID");
                return false;
            }
            if (Step.GetMsg() is not { } msg)
            {
                Diagnostics.AssertFail("CTriggeredMsgSender::CTriggerData::Load: MsgPtr");
                return false;
            }
            if ((!bClient || msg.Opcode != 0x2209) && !TriggerText.Equals(target, "ShardManager"))
            {
                Diagnostics.AssertFail("CTriggeredMsgSender::CTriggerData::Load: message");
                return false;
            }
            Message = msg;
            LoadTrigger();
            return true;
        }

        /// <summary>
        /// sub_6429D0 (Send): to the shard manager, or to the client of the player of the JID (a
        /// player not online keeps the message for the next try). True once sent.
        /// </summary>
        public bool Send(Game game)
        {
            Msg? msg = Message;
            if (TriggerText.Equals(Target, "ShardManager") && msg != null)
            {
                game.ShardManagerSender(msg);
                _jid = 0;
                Message = null;
                return true;
            }
            if (!TriggerText.Equals(Target, "Client") || msg == null)
                return false;
            if (game.FindPlayerByJID(_jid) is not { } player)
                return false;
            player.SendClientMsg(msg);
            _jid = 0;
            Message = null;
            return true;
        }
    }
}

/// <summary>
/// CTriggeredActorMgr (+m_ActorMgr of a layer): the three prototypes, the actors by the hash of
/// their names and the command queue.
/// </summary>
public sealed class TriggeredActorManager
{
    private readonly SortedDictionary<ulong, TriggeredActor> _prototypes = [];
    private readonly SortedDictionary<ulong, TriggeredActor> _actors = [];
    private readonly Queue<TriggeredActorCommand> _commands = new();

    /// <summary>A manager with its prototypes (the layer's constructor runs Reset).</summary>
    public TriggeredActorManager() => Reset();

    /// <summary>The actors by name hash.</summary>
    public IReadOnlyDictionary<ulong, TriggeredActor> Actors => _actors;
    /// <summary>The commands still queued.</summary>
    public int PendingCommands => _commands.Count;

    /// <summary>sub_63EC40: the djb2 hash of the name (5381, h * 33 + the signed char), 64-bit.</summary>
    public static ulong HashName(string name)
    {
        ulong nHash = 5381;
        foreach (char c in name)
            nHash = unchecked(nHash * 33 + (ulong)(long)(sbyte)(byte)c);
        return nHash;
    }

    /// <summary>sub_63F1A0: the actors dropped, the prototypes registered again.</summary>
    public void Reset()
    {
        foreach (TriggeredActor actor in _actors.Values)
            actor.Release();
        _prototypes.Clear();
        _actors.Clear();
        // sub_63EE90: an existing key keeps its entry.
        _prototypes.TryAdd(HashName("WaveSpawner"), new TriggeredWaveSpawner());
        _prototypes.TryAdd(HashName("PortalSpawner"), new TriggeredPortalSpawner());
        _prototypes.TryAdd(HashName("MsgSender"), new TriggeredMsgSender());
    }

    /// <summary>sub_63F2E0: a command at the back of the queue.</summary>
    public void PushCommand(TriggeredActorCommand command) => _commands.Enqueue(command);

    /// <summary>The "Initialize" command of each actor name, in order.</summary>
    public void PushInitialize(params string[] actors)
    {
        foreach (string actor in actors)
            PushCommand(new TriggeredActorCommand("Initialize", actor));
    }

    /// <summary>
    /// sub_63F1B0 (CreateActor): a clone of the prototype of the type (null for an unknown type)
    /// for the world / layer, with its name; an actor of the same name hash already there keeps its
    /// place (the new one is returned but not kept, as the original's insert).
    /// </summary>
    public TriggeredActor? CreateActor(uint dwWorldLayer, string type, string name)
    {
        if (!_prototypes.TryGetValue(HashName(type), out TriggeredActor? prototype))
            return null;
        TriggeredActor actor = prototype.Clone();
        actor.WorldLayer = dwWorldLayer;
        actor.SetTypeName(type);
        actor.SetName(name);
        _actors.TryAdd(actor.NameHash, actor);
        return actor;
    }

    /// <summary>The actor of the name, null for none.</summary>
    public TriggeredActor? FindActor(string name) => _actors.GetValueOrDefault(HashName(name));

    /// <summary>
    /// sub_63F300 (Update): every queued command triggers its actor; then each actor in turn is
    /// initialised when new (a failure asserts, state 4), processes its queue and hands its
    /// commands to the manager; the first done actor is removed and the update ends there.
    /// </summary>
    public void Update(Game game)
    {
        while (_commands.Count > 0)
        {
            TriggeredActorCommand command = _commands.Dequeue();
            Trigger(game, command.Trigger, command.Actor);
        }
        foreach (TriggeredActor actor in _actors.Values.ToArray())
        {
            if (actor.State == TriggeredActor.StateNew && !actor.Initialize(game))
            {
                Diagnostics.AssertFail("CTriggeredActorMgr::Update: Initialize");
                actor.State = TriggeredActor.StateDone;
            }
            actor.ProcessQueue(game);
            for (TriggeredActorCommand? queued = actor.PopQueued(); queued != null; queued = actor.PopQueued())
                _commands.Enqueue(queued);
            if (actor.IsDone)
            {
                if (!_actors.Remove(actor.NameHash))
                {
                    Diagnostics.AssertFail("CTriggeredActorMgr::Update: actor not found");
                    return;
                }
                actor.Release();
                return;
            }
        }
    }

    /// <summary>sub_63F650 (Trigger): the actor of the name counts the trigger (nothing without one).</summary>
    public void Trigger(Game game, string trigger, string actor)
    {
        if (_actors.TryGetValue(HashName(actor), out TriggeredActor? target))
            target.Trigger(game, trigger);
    }
}
