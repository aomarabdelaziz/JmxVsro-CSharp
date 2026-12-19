using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Events;

// The delayed jobs of the server event manager and their work (ServerEventMgr.cpp).
public sealed partial class ServerEventManager
{
    /// <summary>Values of RefServerEvent b50 (the reward target).</summary>
    public const byte TargetAll = 1;
    /// <summary>The reward goes to the user of the completion.</summary>
    public const byte TargetUser = 2;

    /// <summary>The jobs in the heap in the order they run (earliest deadline first; for the tests).</summary>
    internal IEnumerable<ServerEventDelayJob> DelayJobsInOrder() =>
        _delayJobs.UnorderedItems.OrderBy(static e => e.Priority).Select(static e => e.Element);

    /// <summary>
    /// 0x67da50: runs and drops the jobs on top of the heap that are due, at most as many as the
    /// heap held at the start; stops at the first job that is not due (SM-137). A job is removed
    /// before it runs; a job it appends to the heap directly may run in the same pass.
    /// </summary>
    public void ProcessDelayJobs()
    {
        if (_delayJobs.Count == 0)
            return;
        long now = Now();
        int nCount = _delayJobs.Count;
        for (int i = 0; i < nCount; ++i)
        {
            if (!_delayJobs.TryPeek(out ServerEventDelayJob? job, out _))
                return;
            if (!job.IsDue(now))
                return;
            _delayJobs.Dequeue();
            if (!job.Execute(this))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to Processing DelayJob[{job.Type}]. ServerEventID[{(int)job.ServerEventID}]");
                Diagnostics.AssertFail("ProcessDelayJobs");
            }
        }
    }

    /// <summary>0x67db40: moves the jobs appended while jobs ran into the heap.</summary>
    public void FlushPendingDelayJobs()
    {
        if (_pendingDelayJobs.Count == 0)
            return;
        foreach (ServerEventDelayJob job in _pendingDelayJobs)
            EnqueueDelayJob(job);
        _pendingDelayJobs.Clear();
    }

    private void EnqueueDelayJob(ServerEventDelayJob job) => _delayJobs.Enqueue(job, (job.Deadline, ++_delayJobSeq));

    /// <summary>PushDelayJob: into the pending list (<paramref name="bPending"/>) or the heap.</summary>
    private void PushDelayJob(ServerEventDelayJob job, bool bPending)
    {
        if (bPending)
            _pendingDelayJobs.Add(job);
        else
            EnqueueDelayJob(job);
    }

    /// <summary>
    /// 0x67ec30: the reward of a completed event after the reference delay (dw54 seconds), into
    /// the heap. A user reward (b50 2) without user is logged and fails; targets 3 and 4 assert.
    /// </summary>
    public bool AppendDelayJobForCompletionAndReward(ServerEvent serverEvent, uint dwUserJID)
    {
        RefServerEvent reference = serverEvent.Ref!;
        byte byTarget = reference.B50;
        if (byTarget == TargetUser)
        {
            if (dwUserJID == 0)
            {
                Log.Printf(LogFlags.FatalToFile, $"Abnormal UserJID!! Failed to completion_N_Reward delayjob!! ServerEventId[{serverEvent.GetID()}]");
                Diagnostics.AssertFail("AppendDelayJobForCompletionAndReward");
                return false;
            }
        }
        else if (unchecked((byte)(byTarget - 3)) <= 1)
        {
            Diagnostics.AssertFail("AppendDelayJobForCompletionAndReward: target");
        }
        EnqueueDelayJob(new ServerEventCompletionAndRewardJob((int)reference.Dw54, (uint)serverEvent.GetID(), reference.B50, dwUserJID, Now()));
        return true;
    }

    /// <summary>0x67ed10: the end of a granted reward after <paramref name="lDelay"/> seconds.</summary>
    public bool AppendDelayJobForRollbackReward(uint dwServerEventID, long lDelay, uint dwRewardID, bool bPending)
    {
        PushDelayJob(new ServerEventRollbackRewardJob(lDelay, dwServerEventID, dwRewardID, Now()), bPending);
        return true;
    }

    /// <summary>0x67ed80: the end of the event at the end time of its reference; false (assert) without event or reference.</summary>
    public bool AppendDelayJobForCheckEndServerEvent(ServerEvent? serverEvent, bool bPending)
    {
        RefServerEvent? reference = serverEvent?.Ref;
        if (serverEvent == null || reference == null)
        {
            Diagnostics.AssertFail("AppendDelayJobForCheckEndServerEvent");
            return false;
        }
        int nDelay = SecondsUntil(reference.End);
        PushDelayJob(new ServerEventCheckEndJob(nDelay, (uint)serverEvent.GetID(), Now()), bPending);
        return true;
    }

    /// <summary>
    /// 0x67ee50: an event bound to the record that registers itself at the begin time of its
    /// reference; false (assert) without record or reference or when the binding fails.
    /// </summary>
    public bool AppendDelayJobForWaitRegisterServerEvent(RefServerEvent? reference, InstanceServerEvent? record)
    {
        if (record == null || reference == null)
        {
            Diagnostics.AssertFail("AppendDelayJobForWaitRegisterServerEvent");
            return false;
        }
        ServerEvent serverEvent = new(this);
        if (!serverEvent.Attach(reference, record))
        {
            serverEvent.Release();
            Diagnostics.AssertFail("AppendDelayJobForWaitRegisterServerEvent: attach");
            return false;
        }
        int nDelay = SecondsUntil(reference.Begin);
        EnqueueDelayJob(new ServerEventWaitRegisterJob(serverEvent, (uint)record.ID, nDelay, Now()));
        return true;
    }

    // ---- the work of the jobs -----------------------------------------------------------------

    /// <summary>
    /// CServerEventMgr::ProcessingDelayJob_CompletionAndReward (0x67e280): the completion with its
    /// reward goes out; with target 1 (everybody) every exp-up reward of the event that is not
    /// granted yet is created, inserted and ended after its duration (pending job). The error
    /// returns send nothing.
    /// </summary>
    public bool ProcessCompletionAndReward(uint dwServerEventID, byte byRewardTarget, uint dwUserJID)
    {
        ServerEvent? serverEvent = FindServerEvent(dwServerEventID);
        if (serverEvent == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"Not found ServerEvent[{(int)dwServerEventID}]!! Failed to notify completion and reward msg");
            Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward");
            return false;
        }
        string? charName = null;
        if (byRewardTarget == TargetUser)
        {
            User? user = services.Users.FindUserByJID(dwUserJID);
            if (user == null)
            {
                Log.Printf(LogFlags.FatalToFile, $"ProcessingDelayJob_CompletionAndReward()!! Not found User[{(int)dwUserJID}]!!. ServerEventID[{(int)dwServerEventID}]");
                Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward: user");
                return false;
            }
            charName = user.CharName;
        }
        else if (byRewardTarget > 2 && byRewardTarget <= 4)
        {
            Log.Printf(LogFlags.FatalToFile, $"NotifyCompletionAndRewardMsg()!!! Not supported RewardTarget[{byRewardTarget}] of ServerEvent[{(int)dwServerEventID}]");
            Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward: target");
            return false;
        }
        RefServerEvent? reference = serverEvent.Ref;
        if (reference == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"NotifyCompletionAndRewardMsg()!!!! pRefServerEvent[{(int)dwServerEventID}] == NULL");
            Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward: reference");
            return false;
        }
        int nProgress = 0, nCondition = 0;
        if (reference.B58 == 1)
        {
            if (reference.B4D == 0)
                nCondition = serverEvent.GetAchievementCondition();
            nProgress = serverEvent.GetProgressCount();
        }
        Broadcast(ServerEventMessages.CompletionAndReward(dwServerEventID, byRewardTarget, dwUserJID, charName,
                                                          reference.B58, reference.B4D, nProgress, nCondition));

        if (reference.B50 != TargetAll)
            return true;

        long now = Now();
        foreach (uint dwRewardID in services.RefData.GetServerEventRewardIDs(dwServerEventID))
        {
            RefServerEventReward? refReward = services.RefData.FindServerEventReward(dwRewardID);
            if (refReward == null)
            {
                Log.Printf(LogFlags.FatalToFile, $"Not found reference reward. ServerEventID[{(int)dwServerEventID}], RewardID[{(int)dwRewardID}]");
                Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward: reward");
                continue;
            }
            byte byType = refReward.Type;
            if (byType == RefServerEventReward.TypeSpawnMonster)
                continue;
            if (byType != RefServerEventReward.TypeExpUpForPlayers || refReward is not RefServerEventRewardExpUpForPlayers expUp)
            {
                Log.Printf(LogFlags.FatalToFile, $"ProcessingDelayJob_CompletionAndReward()!! Not support RewardClass[{byType}] ServerEventID[{(int)dwServerEventID}] RewardID[{(int)dwRewardID}]");
                Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward: class");
                continue;
            }
            if (FindServerEventReward(dwRewardID) != null)
                continue;
            int nDuration = (int)expUp.Dw18;
            ServerEventReward? reward = AllocNewServerEventReward(dwServerEventID, dwRewardID, nDuration);
            if (reward == null)
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to AllocNewServerEventReward[{(int)dwRewardID}]. ServerEventID[{(int)dwServerEventID}]");
                Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward: alloc");
                continue;
            }
            if (InsertServerEventReward(reward))
                reward.RequestInsert(now);
            if (!AppendDelayJobForRollbackReward(dwServerEventID, nDuration, dwRewardID, true))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to append delay job for rollback reward[{(int)dwRewardID}]. ServerEventID[{(int)dwServerEventID}]");
                Diagnostics.AssertFail("ProcessingDelayJob_CompletionAndReward: rollback");
            }
        }
        return true;
    }

    /// <summary>
    /// CServerEventMgr::ProcessingDelayJob_CheckEndServerEvent (0x67e610): the completion log row,
    /// then the event is deleted (the end goes out) and the end is logged.
    /// </summary>
    public bool ProcessCheckEndServerEvent(uint dwServerEventID)
    {
        ServerEvent? serverEvent = FindServerEvent(dwServerEventID);
        if (serverEvent == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to append end sever event log!! Why not found ServerEvent[{(int)dwServerEventID}]");
            return false;
        }
        if (!serverEvent.LogCompletion())
            Log.Printf(LogFlags.FatalToFile, $"Failed to append end sever event log!! ServerEventID[{(int)dwServerEventID}]");
        if (!DeleteServerEvent(dwServerEventID))
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to DeleteServerEvent[{(int)dwServerEventID}]");
            Diagnostics.AssertFail("ProcessingDelayJob_CheckEndServerEvent");
            return false;
        }
        Log.Printf(LogFlags.FatalToFile, $"End ServerEvent[{(int)dwServerEventID}]!!!. delete server event");
        return true;
    }

    /// <summary>
    /// CServerEventMgr::ProcessingDelayJob_RollbackReward (0x67e6a0): the reward is deleted (its
    /// delete posted) and the rollback goes out; false when the reward is unknown.
    /// </summary>
    public bool ProcessRollbackReward(uint dwServerEventID, uint dwRewardID)
    {
        if (!DeleteServerEventReward(dwRewardID))
            return false;
        Broadcast(ServerEventMessages.RollbackReward(dwServerEventID, dwRewardID));
        return true;
    }

    /// <summary>
    /// CServerEventMgr::ProcessingDelayJob_WaitRegisterServerEvent (0x67e740): the event that
    /// begins is registered with its end job (pending), the register message goes out and the
    /// event is logged as detecting.
    /// </summary>
    public bool ProcessWaitRegisterServerEvent(ServerEvent? serverEvent)
    {
        RefServerEvent? reference = serverEvent?.Ref;
        if (serverEvent == null || reference == null)
        {
            Diagnostics.AssertFail("ProcessingDelayJob_WaitRegisterServerEvent");
            return false;
        }
        if (!InsertServerEvent(serverEvent, reference))
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to InsertServerEvent[{serverEvent.GetID()}]");
            Diagnostics.AssertFail("ProcessingDelayJob_WaitRegisterServerEvent: insert");
            return false;
        }
        if (!AppendDelayJobForCheckEndServerEvent(serverEvent, true))
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to AppendDelayJobForCheckEndServerEvent[{serverEvent.GetID()}]");
            Diagnostics.AssertFail("ProcessingDelayJob_WaitRegisterServerEvent: end job");
            return false;
        }
        int nCondition = reference.B58 == 1 ? serverEvent.GetAchievementCondition() : 0;
        Broadcast(ServerEventMessages.Register(serverEvent.GetID(), reference.B58, nCondition));
        if (!serverEvent.LogDetecting())
            Log.Printf(LogFlags.FatalToFile, $"Failed to append start ServerEvent[{serverEvent.GetID()}] Log");
        return true;
    }
}
