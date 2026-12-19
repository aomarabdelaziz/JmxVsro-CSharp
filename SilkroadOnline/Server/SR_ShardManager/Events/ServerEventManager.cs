namespace OpenVSRO.ShardManager.Events;

/// <summary>The server events (CServerEventMgr, ServerEventMgr.cpp; g_pServerEventMgr; SERVER_EVENT_SYSTEM ON). Placeholder of wave 2.</summary>
public sealed class ServerEventManager(ShardServices services)
{
    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>CServerEventMgr::Run (OnTickScheduler, every loop pass).</summary>
    public void Run()
    {
        // TODO(wave 3: ServerEventMgr.cpp::CServerEventMgr::Run)
    }

    /// <summary>CServerEventMgr::LoadFromDB (InitGameWorld): false ends the initialisation.</summary>
    public bool LoadFromDB()
    {
        // TODO(wave 3: ServerEventMgr.cpp::CServerEventMgr::LoadFromDB)
        return true;
    }

    /// <summary>CServerEventMgr::SendRewardProgressSync (MainTimer_ServerEventRewardProgressSync 0x417160, every 10 s).</summary>
    public void SendRewardProgressSync()
    {
        // TODO(wave 3: ServerEventMgr.cpp::CServerEventMgr::SendRewardProgressSync)
    }

    /// <summary>CServerEventMgr::SendRewardListOnce (a game server reached state 5).</summary>
    public void SendRewardListOnce()
    {
        // TODO(wave 3: ServerEventMgr.cpp::CServerEventMgr::SendRewardListOnce)
    }

    /// <summary>CServerEventMgr::SyncData (CMainProcess_TickServerEventMgr 0x417140, every 5 min).</summary>
    public void SyncData()
    {
        // TODO(wave 3: ServerEventMgr.cpp::CServerEventMgr::SyncData)
    }

    /// <summary>CServerEventMgr::OnDetectingNotify (0x3CF1).</summary>
    public void OnDetectingNotify(Msg msg)
    {
        // TODO(wave 3: ServerEventMgr.cpp::CServerEventMgr::OnDetectingNotify)
        msg.SkipRemaining();
    }
}
