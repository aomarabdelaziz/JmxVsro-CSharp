using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Admin;
using OpenVSRO.ShardManager.Jobs;

namespace OpenVSRO.ShardManager.Events;

/// <summary>
/// A running server event (CServerEvent, ServerEvent.cpp; 24 bytes, vftable 0x796d94): a row of
/// _ServerEvent and its _RefServerEvent. The C++ object pool (CChunkAllocatorST) is gone; the
/// in-use flag of the pool stays because <see cref="Release"/> hands the record back to its table,
/// so a second release is still caught and logged as in the original.
/// </summary>
public sealed class ServerEvent(ServerEventManager manager)
{
    /// <summary>+04 the _ServerEvent record.</summary>
    public InstanceServerEvent? Record { get; private set; }
    /// <summary>+08 the reference of the event.</summary>
    public RefServerEvent? Ref { get; private set; }
    /// <summary>+0C ProgressCount at the last update.</summary>
    public int SyncedProgress { get; private set; } = -1;
    /// <summary>+10 CompletionValue at the last update.</summary>
    public int SyncedCompletion { get; private set; } = -1;
    /// <summary>+14 the in-use byte of the pool.</summary>
    public bool InUse { get; private set; } = true;

    /// <summary>The manager of the event.</summary>
    public ServerEventManager Manager => manager;

    /// <summary>
    /// 0x678b60 (ServerEventPool_Release): back to the pool (<see cref="ResetAndDetach"/>); a second
    /// release logs "why do you about to delete already deleted !!! [CServerEvent]" and asserts.
    /// </summary>
    public void Release()
    {
        if (!InUse)
        {
            ServerEventManager.LogDoubleRelease("CServerEvent");
            return;
        }
        InUse = false;
        ResetAndDetach();
    }

    /// <summary>
    /// 0x678bd0: binds the record and its reference once and takes the synced values of the
    /// record. False (assert) when one is missing or the object is bound already.
    /// </summary>
    public bool Attach(RefServerEvent? reference, InstanceServerEvent? record)
    {
        if (record == null || reference == null || Record != null || Ref != null)
        {
            Diagnostics.AssertFail("CServerEvent::Attach");
            return false;
        }
        Record = record;
        Ref = reference;
        SyncedCompletion = record.CompletionValue;
        SyncedProgress = record.ProgressCount;
        return true;
    }

    /// <summary>0x678c10: unbinds the reference and hands the record back to the _ServerEvent table.</summary>
    public bool ResetAndDetach()
    {
        SyncedProgress = -1;
        SyncedCompletion = -1;
        Ref = null;
        InstanceServerEvent? record = Record;
        Record = null;
        if (record == null)
            return true;
        record.InitData();
        OpenVSRO.BSLib.DB.DBTable? table = manager.Services.Db.GetTable(ShardTableSlot.ServerEvent);
        if (table == null)
        {
            Diagnostics.AssertFail("CServerEvent::ResetAndDetach: no table");
            return false;
        }
        table.FreeRecord(record);
        return true;
    }

    /// <summary>0x678ca0: posts the update of the record; the values count as synced only once the job is queued.</summary>
    public bool RequestUpdate()
    {
        ServerEventQuery job = AdminQueryJob.Create<ServerEventQuery>(manager.Services);
        if (!job.InitUpdate(this))
        {
            job.ReturnToPool();
            return false;
        }
        if (!manager.PostServerEventJob(job))
            return false;
        SyncedCompletion = GetCompletionValue();
        SyncedProgress = GetProgressCount();
        return true;
    }

    /// <summary>0x67d070: the progress or the completion count changed since the last update.</summary>
    public bool IsDirty() => GetProgressCount() != SyncedProgress || GetCompletionValue() != SyncedCompletion;

    /// <summary>
    /// 0x67d0b0: the full rounds of the progress go to the completion count, the rest stays (both
    /// unsigned; a condition of 0 divides by zero as in the original).
    /// </summary>
    public void ApplyCompletionCount()
    {
        uint dwProgress = (uint)GetProgressCount();
        uint dwCondition = (uint)GetAchievementCondition();
        AddCompletionCount((int)(dwProgress / dwCondition));
        int nRest = (int)((uint)GetProgressCount() % (uint)GetAchievementCondition());
        if (Record == null)
        {
            Diagnostics.AssertFail("CServerEvent::ApplyCompletionCount");
            return;
        }
        Record.ProgressCount = nRest;
    }

    /// <summary>0x67d150: the achievement condition becomes nCount * the reference step (w4E, signed) + 100; returns it (-1 without record).</summary>
    public int SetRequiredValue(int nCount)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CServerEvent::SetRequiredValue");
            return -1;
        }
        Record.AchievementCondition = unchecked(nCount * (short)Ref!.W4E + 100);
        return Record.AchievementCondition;
    }

    /// <summary>0x67d1b0: adds to the progress; returns the new value (-1 without record).</summary>
    public int AddCurrentValue(int nValue)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CServerEvent::AddCurrentValue");
            return -1;
        }
        Record.ProgressCount = unchecked(nValue + Record.ProgressCount);
        return Record.ProgressCount;
    }

    /// <summary>0x67d200: adds to the completion count; returns the new value (-1 without record).</summary>
    public int AddCompletionCount(int nCount)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CServerEvent::AddCompletionCount");
            return -1;
        }
        Record.CompletionValue = unchecked(nCount + Record.CompletionValue);
        return Record.CompletionValue;
    }

    /// <summary>ServerEvent_GetField18 (0x47a830): the ID, -1 (assert) without record.</summary>
    public int GetID() => Record?.ID ?? AssertMissing();
    /// <summary>The completion count, -1 (assert) without record.</summary>
    public int GetCompletionValue() => Record?.CompletionValue ?? AssertMissing();
    /// <summary>The achievement condition (0x47a850), -1 (assert) without record.</summary>
    public int GetAchievementCondition() => Record?.AchievementCondition ?? AssertMissing();
    /// <summary>The progress (0x47a870), -1 (assert) without record.</summary>
    public int GetProgressCount() => Record?.ProgressCount ?? AssertMissing();

    private static int AssertMissing()
    {
        Diagnostics.AssertFail("CServerEvent: no record");
        return -1;
    }

    /// <summary>ServerEventLog_LogDetecting (0x47b600): the start row of _LogServerEvent (<see cref="ShardLogJobs.LogServerEventDetecting"/>).</summary>
    public bool LogDetecting() => ShardLogJobs.LogServerEventDetecting(this);

    /// <summary>ServerEventLog_LogCompletion (0x47b7f0): the values of the event when it ends.</summary>
    public bool LogCompletion() => ShardLogJobs.LogServerEventCompletion(this);

    /// <summary>ServerEventLog_LogReward (0x47b980): a reward of the event, to the character of the JID or, with 0, to everybody.</summary>
    public bool LogReward(uint dwJID) => ShardLogJobs.LogServerEventReward(this, dwJID);
}
