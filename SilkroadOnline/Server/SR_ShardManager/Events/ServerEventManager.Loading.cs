using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;

namespace OpenVSRO.ShardManager.Events;

// The loading of the events and the rewards of the shard DB (ServerEventMgr.cpp). It runs on the
// main process thread during InitGameWorld and reads the DB synchronously, as the original.
public sealed partial class ServerEventManager
{
    /// <summary>CServerEventMgr_TickProcess (0x67d8f0, InitGameWorld): the events, then the rewards; false ends the initialisation.</summary>
    public bool LoadFromDB()
    {
        if (!LoadServerEvents())
            return false;
        return LoadServerEventRewards();
    }

    /// <summary>0x67f020: the rows of _ServerEvent (connection 6), then <see cref="LoadServerEvents(List{InstanceServerEvent})"/>.</summary>
    public bool LoadServerEvents()
    {
        if (_events.Count != 0 || _detectingTargets.Count != 0)
        {
            Log.Printf(LogFlags.FatalToFile, "Already loaded server event data");
            Diagnostics.AssertFail("LoadServerEvents: loaded");
            return false;
        }
        DBTable? table = services.Db.GetTable(ShardTableSlot.ServerEvent);
        if (table == null)
        {
            Diagnostics.AssertFail("LoadServerEvents: no table");
            return false;
        }
        List<InstanceServerEvent> list = [];
        if (table.SelectAll(6, list) == 0)
        {
            table.FreeRecords(list);
            Diagnostics.AssertFail("LoadServerEvents: select");
            return false;
        }
        return LoadServerEvents(list);
    }

    /// <summary>
    /// The loaded rows of 0x67f020: a row without reference is logged and freed; an event that has
    /// not begun waits in a delayed job; the others are registered with their end job and logged
    /// as detecting. On a failure only the rows from the failing one on go back to the table (the
    /// earlier ones are held by events and jobs; the original frees them all).
    /// </summary>
    public bool LoadServerEvents(List<InstanceServerEvent> list)
    {
        DBTable? table = services.Db.GetTable(ShardTableSlot.ServerEvent);
        if (list.Count == 0)
        {
            Log.Printf(LogFlags.FatalToFile, "Not exists ServerEvent Records");
            return true;
        }
        for (int i = 0; i < list.Count; ++i)
        {
            InstanceServerEvent record = list[i];
            RefServerEvent? reference = services.RefData.FindServerEvent((uint)record.ID);
            if (reference == null)
            {
                Log.Printf(LogFlags.FatalToFile, $"Not found RefServerEvent[{record.ID}]. Check service and date value. progress next data");
                table?.FreeRecord(record);
                continue;
            }
            if (SecondsUntil(reference.Begin) > 0)
            {
                if (!AppendDelayJobForWaitRegisterServerEvent(reference, record))
                {
                    Log.Printf(LogFlags.FatalToFile, $"Failed to AppendDelayJobForWaitRegisterServerEvent[{record.ID}]");
                    return FailLoad(list, i, table);
                }
                continue;
            }
            ServerEvent serverEvent = new(this);
            if (!serverEvent.Attach(reference, record))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to initialize ServerEvent[{record.ID}]");
                serverEvent.Release();
                return FailLoad(list, i, table);
            }
            if (!InsertServerEvent(serverEvent, reference))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to InsertServerEvent[{serverEvent.GetID()}]");
                serverEvent.Release();
                // Release returned this record to the table.
                return FailLoad(list, i + 1, table);
            }
            if (!AppendDelayJobForCheckEndServerEvent(serverEvent, false))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to AppendDelayJobForCheckEndServerEvent[{serverEvent.GetID()}]");
                // The registered event owns this record.
                return FailLoad(list, i + 1, table);
            }
            if (!serverEvent.LogDetecting())
                Log.Printf(LogFlags.FatalToFile, $"Failed to append start ServerEvent[{serverEvent.GetID()}] Log");
        }
        list.Clear();
        return true;
    }

    /// <summary>0x67f350: the rows of _ServerEventReward (connection 1), then <see cref="LoadServerEventRewards(List{InstanceServerEventReward})"/>.</summary>
    public bool LoadServerEventRewards()
    {
        DBTable? table = services.Db.GetTable(ShardTableSlot.ServerEventReward);
        if (table == null)
        {
            Diagnostics.AssertFail("LoadServerEventRewards: no table");
            Diagnostics.AssertFail("LoadServerEventRewards: no table");
            return false;
        }
        List<InstanceServerEventReward> list = [];
        if (table.SelectAll(1, list) == 0)
        {
            table.FreeRecords(list);
            Diagnostics.AssertFail("LoadServerEventRewards: select");
            return false;
        }
        return LoadServerEventRewards(list);
    }

    /// <summary>
    /// The loaded rows of 0x67f350: a row without reference is logged and freed; the others become
    /// granted rewards (their remaining time starts with the reward list, <see cref="SendRewardListOnce"/>).
    /// A failure frees the rows from the failing one on, as <see cref="LoadServerEvents(List{InstanceServerEvent})"/>.
    /// </summary>
    public bool LoadServerEventRewards(List<InstanceServerEventReward> list)
    {
        DBTable? table = services.Db.GetTable(ShardTableSlot.ServerEventReward);
        if (list.Count == 0)
            return true;
        for (int i = 0; i < list.Count; ++i)
        {
            InstanceServerEventReward record = list[i];
            RefServerEventReward? reference = services.RefData.FindServerEventReward((uint)record.RewardID);
            if (reference == null)
            {
                Log.Printf(LogFlags.FatalToFile, $"Not found RefServerEventReward[{record.RewardID}]. Check Service and Date Data!! Pass!!");
                table?.FreeRecord(record);
                continue;
            }
            ServerEventReward reward = new(this);
            if (!reward.Link(record, reference))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to Initialize ServerEventReward[{reward.GetRewardID()}]");
                return FailLoad(list, i, table);
            }
            if (!InsertServerEventReward(reward))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to InsertInstanceServerEventReward[{reward.GetRewardID()}]");
                return FailLoad(list, i, table);
            }
        }
        list.Clear();
        return true;
    }

    /// <summary>The failed: label of the loaders: an assert, the rows from <paramref name="nFirst"/> on back to the table.</summary>
    private static bool FailLoad<T>(List<T> list, int nFirst, DBTable? table) where T : DBRecord
    {
        Diagnostics.AssertFail("CServerEventMgr: load failed");
        for (int i = nFirst; i < list.Count; ++i)
            table?.FreeRecord(list[i]);
        list.Clear();
        return false;
    }
}
