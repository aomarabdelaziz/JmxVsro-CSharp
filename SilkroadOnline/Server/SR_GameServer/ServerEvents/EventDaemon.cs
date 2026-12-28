using System.Collections.Concurrent;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.ServerEvents;

/// <summary>
/// CEventDaemon_Action (EventDaemon_Action.cpp): what a daemon does at each tick for one action of
/// its job. Init keeps the daemon and the action's data (m_dwParam1 / m_dwParam2).
/// </summary>
/// <remarks>The pools of the original (CEDA_MessageShower / CEDA_ObjSpawner, 500 per block) are not kept.</remarks>
public abstract class EventDaemonAction
{
    private static readonly ConcurrentDictionary<string, bool> s_noted = new(StringComparer.Ordinal);

    /// <summary>m_dwParam1: the daemon.</summary>
    public EventDaemon? Daemon { get; private set; }
    /// <summary>m_dwParam2: the action's data of the job.</summary>
    public EventDaemonActionData? Data { get; private set; }

    /// <summary>CEventDaemon_Action::vf01: keeps both; true.</summary>
    public virtual bool Init(EventDaemon daemon, EventDaemonActionData data)
    {
        Daemon = daemon;
        Data = data;
        return true;
    }

    /// <summary>CEventDaemon_Action::vf02: both cleared; false.</summary>
    public virtual bool Reset()
    {
        Daemon = null;
        Data = null;
        return false;
    }

    /// <summary>vf03: the tick <paramref name="dwTick"/> of <paramref name="dwTickCount"/>.</summary>
    public abstract void OnTick(Game game, uint dwTick, uint dwTickCount);

    /// <summary>vf04: the action goes back to its pool (here: <see cref="Reset"/>).</summary>
    public virtual void Release() => Reset();

    /// <summary>"Not ported yet: ..." once per text.</summary>
    protected static void NoteNotPorted(string text)
    {
        if (s_noted.TryAdd(text, true))
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}

/// <summary>CEDA_MessageShower (EventDaemon_Action.cpp): the texts of an <see cref="EventDaemonShowMsgData"/> in turn to every player.</summary>
public sealed class EventDaemonMessageShower : EventDaemonAction
{
    /// <summary>The notice kind of the text (WORD 0x0C0B of 0x300C).</summary>
    public const ushort NoticeKind = 0x0C0B;

    /// <summary>
    /// CEDA_MessageShower::vf03 (0x60EC90): the text (tick - 1) % count (signed) goes to every
    /// player as 0x300C {WORD 0x0C0B, text} (CGameWorldMgr::Broadcast). Without texts: asserted, nothing.
    /// </summary>
    public override void OnTick(Game game, uint dwTick, uint dwTickCount)
    {
        if (Data is not EventDaemonShowMsgData show || show.Texts.Count <= 0)
        {
            Diagnostics.AssertFail("CEDA_MessageShower::OnTick: no text");
            return;
        }
        int nIndex = unchecked((int)dwTick - 1) % show.Texts.Count;
        if (nIndex < 0)
        {
            // std::vector::at of a negative index (tick 0) throws in the original.
            Diagnostics.AssertFail("CEDA_MessageShower::OnTick: tick 0");
            return;
        }
        Msg msg = new(0x300C);
        msg.WriteUInt16(NoticeKind);
        msg.WriteString(show.Texts[nIndex]);
        game.Worlds.Broadcast(game.Map.Multicast, msg);
    }
}

/// <summary>
/// CEDA_ObjSpawner (EventDaemon_Action.cpp): the monsters (kind 0: by level or from a list, the
/// pandora box of Dw270 1) and items (kind 1) of an <see cref="EventDaemonSpawnData"/>.
/// </summary>
/// <remarks>
/// Not ported yet: the spawns themselves (DecideMonsterToSpawn, GetRandomPlace, SpawnMonsters, the
/// pandora box: RegisterPandora / UpdatePandoraHP / FinishPandora / CastPandoraSkill, SpawnItems /
/// SpawnItem / SpawnEquipItem). They wait for the quest system: the only creator of an event daemon
/// is the pandora box quest event (QEV_WINTER_EVENT_2009.cpp CQEV_PANDORA_BOX_100LV::OnUseBox calls
/// CEventDaemonMgr::GenerateEventDaemon and sets the box m_dw278 the spawns work on).
/// <see cref="OnTick"/> keeps the dispatch by kind and logs once.
/// </remarks>
public sealed class EventDaemonObjSpawner : EventDaemonAction
{
    /// <summary>m_nLevel: the level of a mode 0 spawn with By20 (-1 before the first).</summary>
    public int Level { get; private set; } = -1;

    /// <summary>CEDA_ObjSpawner::vf02: both parameters cleared, the level -1; false.</summary>
    public override bool Reset()
    {
        base.Reset();
        Level = -1;
        return false;
    }

    /// <summary>CEDA_ObjSpawner::vf03 (0x60EDD0): by the kind of the spawn data (another kind asserts).</summary>
    public override void OnTick(Game game, uint dwTick, uint dwTickCount)
    {
        switch ((Data as EventDaemonSpawnData)?.Kind)
        {
            case 0:
                NoteNotPorted("the monster spawns of the event daemons (CEDA_ObjSpawner::SpawnMonsters, the pandora box)");
                break;
            case 1:
                NoteNotPorted("the item spawns of the event daemons (CEDA_ObjSpawner::SpawnItems)");
                break;
            default:
                Diagnostics.AssertFail("CEDA_ObjSpawner::OnTick: kind");
                break;
        }
    }
}

/// <summary>
/// CGEventDaemon (GEventDaemon.cpp; TypeID 5-3, pool 0xD15588): runs the actions of a job every
/// Dw28 seconds until its tick count is passed, then dies (life state 3).
/// </summary>
/// <remarks>
/// Deviation: the daemon is not a game object here. The original makes it with
/// CGObjFactory::CreateNPC from a record of table 0x1D (CEventDaemonMgr::GenerateEventDaemon); the
/// port keeps it in <see cref="EventDaemonManager.Daemons"/> (the CClassLink list of the original),
/// and <see cref="EventDaemonManager.Update"/> stands for the object update (vf211) and the removal
/// of a dead daemon (its Release, vf214). The scheduler entry is an elapsed-time counter with the
/// same rule as CScheduledCallbacker (once per update, the remainder kept).
/// </remarks>
public sealed class EventDaemon
{
    private readonly List<EventDaemonAction> _actions = [];
    private uint _dwPeriod;
    private uint _dwElapsed;
    private bool _bScheduled;

    /// <summary>m_pJob: the job, null before <see cref="Initialize"/> succeeded.</summary>
    public EventDaemonJob? Job { get; private set; }
    /// <summary>m_dwTick: the ticks done.</summary>
    public uint Tick { get; private set; }
    /// <summary>m_dwTickCount.</summary>
    public uint TickCount { get; private set; }
    /// <summary>m_byLifeState: 3 once the daemon is dead.</summary>
    public byte LifeState { get; private set; }
    /// <summary>m_vecAction.</summary>
    public IReadOnlyList<EventDaemonAction> Actions => _actions;

    /// <summary>
    /// CGEventDaemon::vf212 (0x611C40): an action per action of the job (type 0
    /// <see cref="EventDaemonObjSpawner"/>, 1 <see cref="EventDaemonMessageShower"/>; another type
    /// asserts, logs "CGEventDaemon::Create() - unsupported action type[%d]" and is skipped; a
    /// failed Init releases the action); false without ticks (the actions made stay); else the
    /// period 1000 * Dw28 ms is scheduled and the job kept.
    /// </summary>
    public bool Initialize(EventDaemonJob job)
    {
        if (Job != null)
            Diagnostics.AssertFail("CGEventDaemon::Initialize: job present");
        foreach (EventDaemonActionData data in job.Actions)
        {
            EventDaemonAction action;
            if (data.Type == EventDaemonActionData.SpawnGObj)
                action = new EventDaemonObjSpawner();
            else if (data.Type == EventDaemonActionData.ShowMsg)
                action = new EventDaemonMessageShower();
            else
            {
                Diagnostics.AssertFail("CGEventDaemon::Initialize: action type");
                Diagnostics.Log(LogFlags.Fatal, $"CGEventDaemon::Create() - unsupported action type[{data.Type}]");
                continue;
            }
            if (action.Init(this, data))
                _actions.Add(action);
            else
                action.Release();
        }
        if (InitTickCount(job) <= 0)
            return false;
        _dwPeriod = unchecked(1000 * job.Dw28);
        _dwElapsed = 0;
        _bScheduled = true;
        Job = job;
        return true;
    }

    /// <summary>
    /// sub_611DB0: the tick 0; with By20 the count is Dw2C; else the seconds from the packed start
    /// Dw24 to the packed end Dw2C divided by the period Dw28 (a negative span or one shorter than
    /// the period asserts: 0).
    /// </summary>
    /// <remarks>Deviation: a packed time that makes no date (or a period of 0) counts as a failed span (asserted, 0).</remarks>
    public int InitTickCount(EventDaemonJob job)
    {
        Tick = 0;
        if (job.By20 != 0)
        {
            TickCount = job.Dw2C;
            return unchecked((int)job.Dw2C);
        }
        DateTime? start = EventDaemonJob.UnpackTime(job.Dw24);
        DateTime? end = EventDaemonJob.UnpackTime(job.Dw2C);
        int nPeriod = unchecked((int)job.Dw28);
        if (start == null || end == null || nPeriod <= 0)
        {
            Diagnostics.AssertFail("CGEventDaemon::InitTickCount: bad times");
            return 0;
        }
        int nSeconds = (int)(end.Value - start.Value).TotalSeconds;
        if (nSeconds < 0 || nSeconds < nPeriod)
        {
            Diagnostics.AssertFail("CGEventDaemon::InitTickCount: span");
            return 0;
        }
        int nCount = nSeconds / nPeriod;
        TickCount = (uint)nCount;
        return nCount;
    }

    /// <summary>
    /// sub_611F10: past the tick count (signed) the daemon dies (life state 3); otherwise every
    /// action's tick.
    /// </summary>
    public void OnTick(Game game)
    {
        if (unchecked((int)++Tick) > unchecked((int)TickCount))
        {
            LifeState = 3;
            return;
        }
        foreach (EventDaemonAction action in _actions.ToArray())
            action.OnTick(game, Tick, TickCount);
    }

    /// <summary>
    /// CGEventDaemon::vf211 (0x611EB0): the first tick at once (tick 0), then the scheduler with
    /// the elapsed milliseconds.
    /// </summary>
    public void Update(Game game, uint dwElapsedMs)
    {
        if (Tick == 0)
            OnTick(game);
        if (!_bScheduled || dwElapsedMs == 0)
            return;
        _dwElapsed += dwElapsedMs;
        if (_dwElapsed >= _dwPeriod)
        {
            _dwElapsed -= _dwPeriod;
            OnTick(game);
        }
    }

    /// <summary>
    /// CGEventDaemon::vf214 (0x611AA0): a daemon with a job unregisters its name at the manager; the
    /// tick 0, every action released, the job and the schedule dropped, the life state 0.
    /// </summary>
    public void Release(EventDaemonManager manager)
    {
        if (Job != null)
            manager.UnregisterJob(Job.Name);
        Tick = 0;
        foreach (EventDaemonAction action in _actions)
            action.Release();
        _actions.Clear();
        Job = null;
        LifeState = 0;
        _bScheduled = false;
        _dwElapsed = 0;
    }

    /// <summary>SetLifeState(3): the daemon dies (removed at the next update of the manager).</summary>
    public void Kill() => LifeState = 3;

    /// <summary>sub_611FB0: the job's name, null without a job.</summary>
    public string? JobName => Job?.Name;
}

/// <summary>
/// CEventDaemonMgr (g_EventDaemonMgr 0xD15574; GEventDaemon.cpp, EventDaemonMgr.cpp): the
/// registered jobs by name and the running daemons.
/// </summary>
/// <remarks>
/// As in the original nothing ported inserts into the job map (the GM command 21 only checks a job,
/// CEventDaemonMgr::GenerateEventDaemon does not register it): <see cref="CheckEventJobValidity"/>
/// tests the name against it all the same; the GM commands 21 / 22 of 0x7010 are
/// GmCommands.World.cs. Not ported yet: GenerateEventDaemon (the daemon object from table 0x1D
/// through CreateNPC; its only caller is the pandora box quest event, Phase 8).
/// </remarks>
public sealed class EventDaemonManager
{
    private readonly SortedDictionary<string, EventDaemon> _jobs = new(StringComparer.Ordinal);
    private readonly List<EventDaemon> _daemons = [];

    /// <summary>m_mapDaemon: the registered jobs by name.</summary>
    public IReadOnlyDictionary<string, EventDaemon> Jobs => _jobs;
    /// <summary>The CClassLink list of the daemons (KillByName / FindFirstActionByName walk it).</summary>
    public IReadOnlyList<EventDaemon> Daemons => _daemons;

    /// <summary>
    /// CEventDaemonMgr::CheckEventJobValidity (0x612410): a registered name logs "CEventDaemonMgr::
    /// CheckEventJobValidity() - Already Registered Job! [%s]" (false); the actions must all be
    /// type 1 (show message) or none of them.
    /// </summary>
    public bool CheckEventJobValidity(EventDaemonJob job)
    {
        if (_jobs.ContainsKey(job.Name))
        {
            Diagnostics.Log(LogFlags.Fatal, $"CEventDaemonMgr::CheckEventJobValidity() - Already Registered Job! [{job.Name}]");
            return false;
        }
        uint dwKind = 0xFFFF;
        foreach (EventDaemonActionData action in job.Actions)
        {
            uint dwActionKind = (uint)action.Type;
            if (dwKind != 0xFFFF)
            {
                if (dwKind == 1)
                {
                    if (dwActionKind != 1)
                        return false;
                }
                else if (dwActionKind == 1)
                {
                    return false;
                }
            }
            dwKind = dwActionKind;
        }
        return true;
    }

    /// <summary>CEventDaemonMgr::CheckEventJobValidity_wrap (0x6120B0): the world / layer is not used.</summary>
    public bool CheckEventJobValidityWrap(EventDaemonJob job, uint dwWorldLayer) => CheckEventJobValidity(job);

    /// <summary>sub_6120D0: the job of the name leaves the map (nothing without it).</summary>
    public void UnregisterJob(string name) => _jobs.Remove(name);

    /// <summary>
    /// The daemon joins the list (the CClassLink of CGEventDaemon::Reset). The port's stand-in for
    /// the object creation of GenerateEventDaemon (Phase 8).
    /// </summary>
    public void Add(EventDaemon daemon)
    {
        if (!_daemons.Contains(daemon))
            _daemons.Add(daemon);
    }

    /// <summary>
    /// The object updates of the daemons (vf211) and the removal of the dead ones (Game_RemoveObject
    /// then vf214). See <see cref="EventDaemon"/>.
    /// </summary>
    public void Update(Game game, uint dwElapsedMs)
    {
        foreach (EventDaemon daemon in _daemons.ToArray())
        {
            if (daemon.LifeState != 3)
                daemon.Update(game, dwElapsedMs);
            if (daemon.LifeState == 3)
            {
                _daemons.Remove(daemon);
                daemon.Release(this);
            }
        }
    }

    /// <summary>sub_612020: every daemon of the map leaves the game, then the map is emptied.</summary>
    public void RemoveAllDaemons()
    {
        foreach (EventDaemon daemon in _jobs.Values.ToArray())
        {
            _daemons.Remove(daemon);
            daemon.Release(this);
        }
        _jobs.Clear();
    }

    /// <summary>sub_612240: the first daemon whose job has the name (CompareStringA, case-sensitive) dies.</summary>
    public void KillByName(string name)
    {
        foreach (EventDaemon daemon in _daemons)
        {
            if (string.Equals(daemon.JobName ?? string.Empty, name, StringComparison.Ordinal))
            {
                daemon.Kill();
                return;
            }
        }
    }

    /// <summary>sub_6121A0: the first action of the first daemon whose job has the name; null without one.</summary>
    public EventDaemonAction? FindFirstActionByName(string name)
    {
        foreach (EventDaemon daemon in _daemons)
        {
            if (string.Equals(daemon.JobName ?? string.Empty, name, StringComparison.Ordinal))
                return daemon.Actions.Count > 0 ? daemon.Actions[0] : null;
        }
        return null;
    }
}
