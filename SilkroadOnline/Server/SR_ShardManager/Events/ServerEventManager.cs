using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Admin;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Events;

/// <summary>
/// The server events (CServerEventMgr, ServerEventMgr.cpp; g_pServerEventMgr; SERVER_EVENT_SYSTEM
/// ON): the running events by ID, the detecting targets of the game servers, the granted rewards
/// and the delayed jobs (begin, end, reward and rollback). Owned and called by the main process
/// thread. The topics are in ServerEventManager.Loading.cs, .DelayJobs.cs, .Processing.cs and
/// .Sync.cs.
/// </summary>
public sealed partial class ServerEventManager(ShardServices services)
{
    // +04 m_heapDelayJob (SM-137: the earliest deadline on top). Ties go in insertion order (the
    // std::priority_queue of the original has no defined order for them).
    private readonly PriorityQueue<ServerEventDelayJob, (long Deadline, long Seq)> _delayJobs = new();
    private long _delayJobSeq;
    // +18 m_vecPendingDelayJob: the jobs appended while jobs run, moved into the heap after them.
    private readonly List<ServerEventDelayJob> _pendingDelayJobs = [];
    // +28 m_mapServerEvent: by event ID; iterated in key order by SyncData (the order of the message).
    private readonly SortedDictionary<uint, ServerEvent> _events = [];
    // +34 m_mmapDetectingTarget: target -> event IDs (multimap; insertion order per target, the order of ProcessingEvent).
    private readonly Dictionary<uint, List<uint>> _detectingTargets = [];
    // +40 m_setFinishedTarget: the notifications of these targets are ignored.
    private readonly HashSet<uint> _finishedTargets = [];
    // +4C m_mapServerEventReward: by reward ID; iterated in key order by the reward messages.
    private readonly SortedDictionary<uint, ServerEventReward> _rewards = [];

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>The running events by ID.</summary>
    public IReadOnlyDictionary<uint, ServerEvent> Events => _events;

    /// <summary>The granted rewards by reward ID.</summary>
    public IReadOnlyDictionary<uint, ServerEventReward> Rewards => _rewards;

    /// <summary>The finished targets (their notifications are ignored).</summary>
    public IReadOnlySet<uint> FinishedTargets => _finishedTargets;

    /// <summary>The number of delayed jobs in the heap (the pending ones not counted).</summary>
    public int DelayJobCount => _delayJobs.Count;

    /// <summary>The number of delayed jobs waiting for the heap.</summary>
    public int PendingDelayJobCount => _pendingDelayJobs.Count;

    /// <summary>byte_8A8964: set by the first <see cref="SendRewardListOnce"/> that sends.</summary>
    public bool RewardListSent { get; private set; }

    /// <summary>Every message the server events broadcast. Not in the original: an observer for the tests.</summary>
    internal Action<Msg>? SentMessages { get; set; }

    /// <summary>
    /// Takes the DB jobs (the AQ_ServerEvent changes and the _LogServerEvent jobs) instead of the
    /// shard overlap task; returns whether the job was queued. Not in the original: for the tests.
    /// </summary>
    internal Func<AdminQueryJob, bool>? PostJob { get; set; }

    /// <summary>
    /// Runs the statements of the jobs instead of the shard DB {connection, statement} -&gt;
    /// {exec result, return value}. Not in the original: for the tests.
    /// </summary>
    internal Func<int, string, (int Ret, long Value)>? ExecHook { get; set; }

    /// <summary>CDateTime::GetCurrent: the current time in seconds (_time32). A test may replace it.</summary>
    internal Func<long> Now { get; set; } = static () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>GM_GetLocalTimestamp (0x41b490): the local time of the begin and end delays. A test may replace it.</summary>
    internal Func<DateTime> LocalNow { get; set; } = static () => DateTime.Now;

    /// <summary>CServerEventMgr_Run (0x67e270, CMainProcess::OnTickScheduler): the due jobs, then the pending ones into the heap.</summary>
    public void Run()
    {
        ProcessDelayJobs();
        FlushPendingDelayJobs();
    }

    // ---- helpers ------------------------------------------------------------------------------

    /// <summary>ServerEventPool_LogDoubleRelease: "why do you about to delete already deleted !!! [class]" and an assert.</summary>
    internal static void LogDoubleRelease(string className)
    {
        Log.Printf(LogFlags.Fatal, $"why do you about to delete already deleted !!! [{className}]");
        Diagnostics.AssertFail("ServerEventPool_Release " + className);
    }

    /// <summary>ServerEvent_Broadcast: CMainProcess::BroadcastToGameServers(msg, NULL).</summary>
    internal void Broadcast(Msg msg)
    {
        SentMessages?.Invoke(msg);
        if (services.HasMain)
            services.Main.BroadcastToGameServers(msg, 0);
        else if (SentMessages == null)
            Diagnostics.AssertFail("CServerEventMgr: no main process");
    }

    /// <summary>
    /// AQ_ServerEvent::PostJob (ServerEvent.cpp) and the posts of the _LogServerEvent jobs: the job
    /// to the shard overlap task; without a main process the job is released (assert).
    /// </summary>
    internal bool PostServerEventJob(AdminQueryJob job)
    {
        if (PostJob != null)
            return PostJob(job);
        if (!services.HasMain)
        {
            Diagnostics.AssertFail("AQ_ServerEvent::PostJob: no main process");
            job.ReturnToPool();
            return false;
        }
        return services.Main.PostShardOverlapJob(job);
    }

    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue of a job on the overlap task: the shard session for
    /// the AQ_ServerEvent changes (DBEXEC_RETURN_INT | DBEXEC_RETURN_BIGINT: the int wins), the
    /// log session for the log inserts (no return value).
    /// </summary>
    internal int ExecDirect(bool bLogSession, int nConn, string sql, bool bReturnValue, out long value)
    {
        if (ExecHook != null)
        {
            (int nRet, long nValue) = ExecHook(nConn, sql);
            value = bReturnValue ? nValue : 0;
            return nRet;
        }
        DBSessionMgr? session = bLogSession ? services.Db.LogSession : services.Db.Session;
        return Database.ExecDirectWithReturnValue(session, nConn, sql, bReturnValue, false, out value);
    }

    /// <summary>ServerEvent_SecondsUntil: the seconds from now (local time) to the local time <paramref name="ts"/> (low 32 bits).</summary>
    internal int SecondsUntil(in DBTimestamp ts) => unchecked((int)-RefTime.DiffSeconds(ts, LocalNow()));

    // ---- containers ---------------------------------------------------------------------------

    /// <summary>0x67d250: the event under its ID and its detecting target; false when the ID is there already.</summary>
    public bool InsertServerEvent(ServerEvent? serverEvent, RefServerEvent reference)
    {
        if (serverEvent == null)
            return false;
        if (FindServerEvent((uint)serverEvent.GetID()) != null)
            return false;
        uint dwID = (uint)serverEvent.GetID();
        if (!_detectingTargets.TryGetValue(reference.Dw0C, out List<uint>? ids))
        {
            ids = [];
            _detectingTargets.Add(reference.Dw0C, ids);
        }
        ids.Add(dwID);
        _events.TryAdd(dwID, serverEvent);
        return true;
    }

    /// <summary>0x67d300: the running event of the ID, null when none.</summary>
    public ServerEvent? FindServerEvent(uint dwServerEventID) => _events.GetValueOrDefault(dwServerEventID);

    /// <summary>The event IDs that detect the target, in insertion order (empty when none).</summary>
    public IReadOnlyList<uint> GetDetectingEvents(uint dwTarget) =>
        _detectingTargets.TryGetValue(dwTarget, out List<uint>? ids) ? ids : [];

    /// <summary>
    /// 0x67f5c0: the event leaves the map and its detecting target; the end goes out (with the
    /// target, then finished, when b08 is 0), the record is updated and the event released. The
    /// failures release the event that left the map (the original loses it).
    /// </summary>
    public bool DeleteServerEvent(uint dwServerEventID)
    {
        if (!_events.Remove(dwServerEventID, out ServerEvent? serverEvent))
            return false;
        RefServerEvent? reference = serverEvent.Ref;
        if (reference == null)
        {
            serverEvent.Release();
            return false;
        }
        if (_detectingTargets.TryGetValue(reference.Dw0C, out List<uint>? ids))
        {
            int nIndex = ids.IndexOf(dwServerEventID);
            if (nIndex >= 0)
            {
                ids.RemoveAt(nIndex);
                if (ids.Count == 0)
                    _detectingTargets.Remove(reference.Dw0C);
            }
        }
        Msg msg = ServerEventMessages.End(dwServerEventID, reference.B08, reference.Dw0C);
        if (reference.B08 == 0)
            AddFinishedTarget(reference.Dw0C);
        Broadcast(msg);
        serverEvent.RequestUpdate();
        serverEvent.Release();
        return true;
    }

    /// <summary>0x67d350: the notifications of the target are ignored from now on; false when it was finished already.</summary>
    public bool AddFinishedTarget(uint dwTarget) => _finishedTargets.Add(dwTarget);

    /// <summary>0x67d3b0: the reward under its reward ID; false (null asserts) when the ID is there already.</summary>
    public bool InsertServerEventReward(ServerEventReward? reward)
    {
        if (reward == null)
        {
            Diagnostics.AssertFail("CServerEventMgr::InsertServerEventReward");
            return false;
        }
        uint dwRewardID = (uint)reward.GetRewardID();
        if (HasServerEventReward(dwRewardID))
            return false;
        _rewards.Add(dwRewardID, reward);
        return true;
    }

    /// <summary>
    /// 0x67d420: posts the delete of the reward (the job copies the IDs), takes it out of the map
    /// and releases it; false (assert) when unknown.
    /// </summary>
    public bool DeleteServerEventReward(uint dwRewardID)
    {
        if (!_rewards.TryGetValue(dwRewardID, out ServerEventReward? reward))
        {
            Diagnostics.AssertFail("CServerEventMgr::DeleteServerEventReward");
            return false;
        }
        reward.RequestDelete();
        _rewards.Remove(dwRewardID);
        reward.Release();
        return true;
    }

    /// <summary>0x67d4a0: the reward of the ID, null when none.</summary>
    public ServerEventReward? FindServerEventReward(uint dwRewardID) => _rewards.GetValueOrDefault(dwRewardID);

    /// <summary>0x67d500: a reward of the ID is granted.</summary>
    public bool HasServerEventReward(uint dwRewardID) => _rewards.ContainsKey(dwRewardID);

    /// <summary>
    /// 0x681430: a new reward with a new _ServerEventReward record {event, reward, remaining
    /// time}; null (assert) on failure. The failures free the new record (the original leaks it).
    /// </summary>
    public ServerEventReward? AllocNewServerEventReward(uint dwServerEventID, uint dwRewardID, int nRemainRewardTime)
    {
        DBTable? table = services.Db.GetTable(ShardTableSlot.ServerEventReward);
        if (table == null)
        {
            Diagnostics.AssertFail("AllocNewServerEventReward: no table");
            return null;
        }
        InstanceServerEventReward record = table.CreateRecord<InstanceServerEventReward>();
        ServerEventReward reward = new(this);
        RefServerEventReward? reference = services.RefData.FindServerEventReward(dwRewardID);
        if (reference == null)
        {
            Diagnostics.AssertFail("AllocNewServerEventReward: no reference");
            table.FreeRecord(record);
            reward.Release();
            return null;
        }
        record.ServerEventID = (int)dwServerEventID;
        record.RewardID = (int)dwRewardID;
        record.RemainRewardTime = nRemainRewardTime;
        reward.Link(record, reference);
        return reward;
    }
}
