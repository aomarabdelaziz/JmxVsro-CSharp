using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Events;

// The periodic updates of the events and rewards (ServerEventMgr.cpp: SyncData,
// SendRewardProgressSync, SendRewardListOnce). The original writes the rows into a 1024-byte
// stream buffer first (BeginStream / EndStream); here they are collected in reused lists.
public sealed partial class ServerEventManager
{
    private readonly List<(int ServerEventID, int Progress)> _syncRows = [];
    private readonly List<(int ServerEventID, int RewardID, int Remain)> _rewardRows = [];

    /// <summary>
    /// CServerEventMgr::SyncData (0x67dc20, every 5 min): every event that changed since its last
    /// update is updated; the progress of the changed progress events (b58 1) goes out in one
    /// message (in event ID order).
    /// </summary>
    public void SyncData()
    {
        if (_events.Count == 0)
            return;
        _syncRows.Clear();
        foreach (ServerEvent serverEvent in _events.Values)
        {
            if (serverEvent.Ref is not { } reference)
            {
                _syncRows.Clear();
                Diagnostics.AssertFail("SyncData: reference");
                return;
            }
            if (!serverEvent.IsDirty())
                continue;
            if (reference.B58 == 1)
            {
                int nProgress = serverEvent.GetProgressCount();
                _syncRows.Add((serverEvent.GetID(), nProgress));
            }
            if (!serverEvent.RequestUpdate())
                Log.Printf(LogFlags.FatalToFile, $"Progressing SyncData!! Failed to UpdateServerEvent[{serverEvent.GetID()}]!!");
        }
        if (_syncRows.Count == 0)
            return;
        Msg msg = ServerEventMessages.SyncProgress(_syncRows);
        _syncRows.Clear();
        Broadcast(msg);
    }

    /// <summary>
    /// CServerEventMgr::SendRewardProgressSync (0x67ded0, every 10 s): every reward whose list went
    /// out takes the elapsed time off its remaining time and posts the update; the rewards whose
    /// update was queued go out in one message (in reward ID order).
    /// </summary>
    public void SendRewardProgressSync()
    {
        if (_rewards.Count == 0)
            return;
        _rewardRows.Clear();
        long now = Now();
        foreach (ServerEventReward reward in _rewards.Values)
        {
            if (reward.LastUpdate != 0 && reward.UpdateRemainTime(now))
            {
                int nRemain = reward.GetRemainRewardTime();
                int nRewardID = reward.GetRewardID();
                _rewardRows.Add((reward.GetServerEventID(), nRewardID, nRemain));
            }
        }
        if (_rewardRows.Count == 0)
            return;
        Msg msg = ServerEventMessages.RewardProgress(_rewardRows);
        _rewardRows.Clear();
        Broadcast(msg);
    }

    /// <summary>
    /// CServerEventMgr::SendRewardListOnce (0x67e130, a game server reached state 5): once, when
    /// rewards are loaded, the begin of the reward list goes out; every reward starts its
    /// remaining time now and ends with a rollback job after it.
    /// </summary>
    public void SendRewardListOnce()
    {
        if (_rewards.Count == 0 || RewardListSent)
            return;
        Broadcast(ServerEventMessages.RewardListBegin());
        RewardListSent = true;
        long now = Now();
        foreach (ServerEventReward reward in _rewards.Values)
        {
            reward.LastUpdate = now;
            int nRewardID = reward.GetRewardID();
            int nRemain = reward.GetRemainRewardTime();
            AppendDelayJobForRollbackReward((uint)reward.GetServerEventID(), nRemain, (uint)nRewardID, false);
        }
    }
}
