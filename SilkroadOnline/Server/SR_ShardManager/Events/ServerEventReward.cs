using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Admin;

namespace OpenVSRO.ShardManager.Events;

/// <summary>
/// A granted server event reward (CServerEventReward, ServerEvent.cpp; 56 bytes, vftable
/// 0x797860): a row of _ServerEventReward and its _RefServerEventReward. As
/// <see cref="ServerEvent"/>, the pool is gone but the in-use flag stays for the double-release
/// line of <see cref="Release"/>.
/// </summary>
public sealed class ServerEventReward(ServerEventManager manager)
{
    /// <summary>+04 the _ServerEventReward record.</summary>
    public InstanceServerEventReward? Record { get; private set; }
    /// <summary>+08 the reference of the reward.</summary>
    public RefServerEventReward? Ref { get; private set; }
    /// <summary>+0C the time (CDateTime seconds) of the last remaining-time update; 0 until the reward list went out.</summary>
    public long LastUpdate { get; set; }
    /// <summary>+34 the in-use byte of the pool.</summary>
    public bool InUse { get; private set; } = true;

    /// <summary>0x6813c0: back to the pool (<see cref="ResetAndDetach"/>); a second release is logged and asserted.</summary>
    public void Release()
    {
        if (!InUse)
        {
            ServerEventManager.LogDoubleRelease("CServerEventReward");
            return;
        }
        InUse = false;
        ResetAndDetach();
    }

    /// <summary>ServerEventReward_Link (0x681510): binds the record and its reference. False (assert) when one is missing.</summary>
    public bool Link(InstanceServerEventReward? record, RefServerEventReward? reference)
    {
        if (record == null || reference == null)
        {
            Diagnostics.AssertFail("CServerEventReward::Link");
            return false;
        }
        Record = record;
        Ref = reference;
        return true;
    }

    /// <summary>0x6817c0: clears the time, unbinds the reference and hands the record back to the _ServerEventReward table.</summary>
    public bool ResetAndDetach()
    {
        LastUpdate = 0;
        Ref = null;
        InstanceServerEventReward? record = Record;
        Record = null;
        if (record == null)
            return true;
        record.InitData();
        OpenVSRO.BSLib.DB.DBTable? table = manager.Services.Db.GetTable(ShardTableSlot.ServerEventReward);
        if (table == null)
        {
            Diagnostics.AssertFail("CServerEventReward::ResetAndDetach: no table");
            return false;
        }
        table.FreeRecord(record);
        return true;
    }

    /// <summary>
    /// The job of a reward change (kind 2 insert, 3 delete, 4 update); false when it cannot be
    /// built or posted. The allocation failure log of the original ("Failed to Insert/Update
    /// ServerEventReward[%d] ServerEventID[%d]") cannot happen any more.
    /// </summary>
    private bool PostJob(int nKind)
    {
        ServerEventQuery job = AdminQueryJob.Create<ServerEventQuery>(manager.Services);
        if (!job.InitReward(this, nKind))
        {
            job.ReturnToPool();
            return false;
        }
        return manager.PostServerEventJob(job);
    }

    /// <summary>0x681530: posts the insert of the record, with now as the last update.</summary>
    public bool RequestInsert(long now)
    {
        LastUpdate = now;
        return PostJob(ServerEventQuery.TypeInsertReward);
    }

    /// <summary>0x6815f0: posts the delete of the record.</summary>
    public bool RequestDelete() => PostJob(ServerEventQuery.TypeDeleteReward);

    /// <summary>0x6816a0: takes the time since the last update off the remaining reward time and posts the update.</summary>
    public bool UpdateRemainTime(long now)
    {
        int nRemain = unchecked(GetRemainRewardTime() - (int)(now - LastUpdate));
        if (Record != null)
            Record.RemainRewardTime = nRemain;
        else
            Diagnostics.AssertFail("CServerEventReward::UpdateRemainTime");
        LastUpdate = now;
        return PostJob(ServerEventQuery.TypeUpdateReward);
    }

    /// <summary>ServerEvent_GetField1C (0x47a890): the event ID, -1 (assert) without record.</summary>
    public int GetServerEventID() => Record?.ServerEventID ?? AssertMissing();
    /// <summary>The reward ID, -1 (assert) without record.</summary>
    public int GetRewardID() => Record?.RewardID ?? AssertMissing();
    /// <summary>The remaining reward time in seconds, -1 (assert) without record.</summary>
    public int GetRemainRewardTime() => Record?.RemainRewardTime ?? AssertMissing();

    private static int AssertMissing()
    {
        Diagnostics.AssertFail("CServerEventReward: no record");
        return -1;
    }
}
