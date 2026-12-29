using JmxVsro.GameServer.ServerEvents;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

/// <summary>
/// The server events of the game: the middleman of the shard manager's server events
/// (g_ServerEventMiddleman 0xD161CC) and the event daemons (g_EventDaemonMgr 0xD15574).
/// </summary>
public sealed partial class Game
{
    private IServerEventStore? _serverEventStore;

    /// <summary>CServerEvent_Middleman (GetSingleton_CServerEventMiddleman).</summary>
    public ServerEventMiddleman ServerEvents { get; } = new();

    /// <summary>CEventDaemonMgr (GetSingleton_CEventDaemonMgr).</summary>
    public EventDaemonManager EventDaemons { get; } = new();

    /// <summary>The selects of the middleman's load (the shard DB; tests replace it).</summary>
    public IServerEventStore ServerEventStore
    {
        get => _serverEventStore ??= new ShardServerEventStore(_services.Db);
        set => _serverEventStore = value;
    }

    /// <summary>m_ShardInfo.bServerEventSystem == 1 (false before the main process exists).</summary>
    public bool ServerEventSystemOn => _services.HasMain && _services.Main.ShardInfo.ServerEventSystem == 1;

    /// <summary>
    /// The end of InitializeGame (Game.cpp:3570): with the server event system on, the middleman's
    /// load; a failure logs "Failed to Initialize ServerEventMiddleman" (false).
    /// </summary>
    internal bool InitializeServerEvents()
    {
        if (ServerEventSystemOn && !ServerEvents.Initialize(this, ServerEventStore))
        {
            Diagnostics.Log(LogFlags.FatalToFile, "Failed to Initialize ServerEventMiddleman");
            return false;
        }
        return true;
    }

    /// <summary>
    /// CMainProcess::EnterGame (MainProcess.cpp:454, login and move): with the server event system
    /// on, the states and the remaining reward times to the entering player.
    /// </summary>
    internal void SendServerEventsForEnterGame(Objects.PlayerCharacter player)
    {
        if (!ServerEventSystemOn)
            return;
        ServerEvents.SendServerEventDataForEnterGame(player);
        ServerEvents.SendServerEventRemainRewardTimeForEnterGame(this, player);
    }
}
