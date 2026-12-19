namespace OpenVSRO.ShardManager;

// The scheduler tick after every loop pass and the timer callbacks of InitGameWorld.
public sealed partial class ShardMainProcess
{
    /// <summary>
    /// CMainProcess::OnTickScheduler (0x40d9a0): the timers, the schedules (loaded once the
    /// server body is ready), the schedule jobs and, with the server event system, the events.
    /// </summary>
    public void OnTickScheduler(uint dwElapsed)
    {
        Timers.Tick(dwElapsed);
        if (_services.Schedules.IsServerBodyReady())
        {
            if (_services.Schedules.Running)
            {
                _services.Schedules.ProcessDueEvents();
            }
            else
            {
                _services.Schedules.LoadFromDB();
                _services.Schedules.RebuildEventList();
            }
        }
        _services.ScheduleExecutor.TickAllJobs();
        if (ShardInfo.ServerEventSystem == 1)
            _services.ServerEvents.Run();
    }

    /// <summary>CMainProcess::TickUserTimeouts (0x40da20, every 5 s).</summary>
    public void TickUserTimeouts() => Users.TickUserTimeouts();

    /// <summary>CMainProcess::TickVoteManager (0x40dc70, every 10 s).</summary>
    public void TickVoteManager() => _services.Votes.Update();

    /// <summary>CMainProcess::TickOverlappedJobMgr (0x40dcd0, every second): the transaction timeouts.</summary>
    public void TickOverlappedJobMgr() => _services.Transactions.Tick();

    /// <summary>CMainProcess::TickPartyMatchExpiry (0x40dd10, every minute).</summary>
    public void TickPartyMatchExpiry() => _services.Parties.ExpireMatchEntries();

    /// <summary>MainTimer_GuildWarTimeouts (0x40dc90, every second).</summary>
    public void TickGuildWarTimeouts() => _services.Guilds.CheckGuildWarTimeouts();

    /// <summary>MainTimer_BroadcastGuildWarState (0x40dcb0, every minute).</summary>
    public void BroadcastGuildWarState() => _services.Guilds.BroadcastGuildWarState();

    /// <summary>MainTimer_GameWorldMgrTick (0x40dcf0, every 10 s).</summary>
    public void TickGameWorldMgr() => _services.GameWorlds.TickAll();

    /// <summary>MainTimer_AssociationReputationFlush (0x40dd30, every 10 s).</summary>
    public void FlushAssociationReputation() => _services.Reputation.FlushIfChanged();

    /// <summary>MainTimer_ServerEventRewardProgressSync (0x417160, every 10 s with the server event system).</summary>
    public void SyncServerEventRewardProgress() => _services.ServerEvents.SendRewardProgressSync();

    /// <summary>CMainProcess_TickServerEventMgr (0x417140, every 5 min with the server event system).</summary>
    public void TickServerEventMgr() => _services.ServerEvents.SyncData();

    /// <summary>CMainProcess::OnTickUserPlayTime (0x40dd50, every minute): the seconds since the last call to every user's play time.</summary>
    public void OnTickUserPlayTime()
    {
        uint dwNow = TickNow();
        Users.AddPlayTime((byte)((dwNow - PlayTimeTick) / 1000));
        PlayTimeTick = TickNow();
    }
}
