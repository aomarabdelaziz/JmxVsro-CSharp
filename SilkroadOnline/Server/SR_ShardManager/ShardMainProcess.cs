using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Servers;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Util;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager;

/// <summary>
/// The main process of SR_ShardManager (CMainProcess, MainProcess.cpp; task 0x01000000): the
/// users and their characters, the login sequence between the agent servers and the game
/// servers, the relays between the game servers and the subsystems, and the timers of the shard.
/// </summary>
/// <remarks>
/// The handlers are split by topic:
/// <list type="bullet">
/// <item><c>.Handlers.cs</c>: the handler table (g_aMainProcessHandler) and the framework hooks.</item>
/// <item><c>.Startup.cs</c>: LoadLocaleConfig and InitGameWorld.</item>
/// <item><c>.Timers.cs</c>: the scheduler tick and the timer callbacks.</item>
/// <item><c>.Login.cs</c>: the login sequence (agent, GlobalManager, game server) and the disconnects.</item>
/// <item><c>.Lobby.cs</c>: the character lobby (0x7007) and the shard maintainer answers (0x380E).</item>
/// <item><c>.Servers.cs</c>: the game server broadcasts, the server states, the GlobalManager, SMC and billing requests.</item>
/// <item><c>.Relay.cs</c>: the forwarders to the subsystems, 0x7C00, 0x7808 and the GM commands.</item>
/// <item><c>.Admin.cs</c>: the admin query jobs (0x4001 .. 0x4023).</item>
/// <item><c>.Events.cs</c>: the integration renames, the event and temple requests.</item>
/// <item><c>.World.cs</c>: the weather broadcast, the Seth temple, suspected users, level 3 uniques.</item>
/// </list>
/// <para>A subsystem registers further handlers through <see cref="AddHandler"/> before the
/// process is initialised, and further timers with <see cref="Timers"/>.</para>
/// </remarks>
public sealed partial class ShardMainProcess : ServerProcessMain
{
    private readonly ShardServices _services;
    private long _loopTick;

    /// <summary>CMainProcess::ctor (0x40c280): no tasks yet; the shard info allows the OS time change by default.</summary>
    public ShardMainProcess(ShardServices services)
    {
        _services = services;
        services.Main = this;
        ShardInfo.OsTimeChangeState = 1;
    }

    protected override string RuntimeClassName => "CMainProcess";

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => _services;
    /// <summary>The users (+421B8 m_ClientManager).</summary>
    public ClientManager Users => _services.Users;
    /// <summary>+400D0 the abuse filter.</summary>
    public StringCheck StringCheck { get; } = new();
    /// <summary>+422F8 the climates.</summary>
    public ClimateManager Climates { get; } = new();
    /// <summary>The game server bodies by position (g_mapGameServerIndex).</summary>
    public GameServerIndex GameServers { get; } = new();
    /// <summary>+42308 the shard overlap task (0x0100000A) of the DB and admin query jobs.</summary>
    public ProcessTask? OverlapProcessTask { get; set; }
    /// <summary>+4230C the crest uploader task (0x0100000D).</summary>
    public ProcessTask? CrestUploaderTask { get; set; }
    /// <summary>+42310 the shard information (0x3C06).</summary>
    public ShardInfo ShardInfo { get; } = new();
    /// <summary>+423C0 the tick of the last play time timer.</summary>
    public uint PlayTimeTick { get; private set; }
    /// <summary>+423C4 the timers.</summary>
    public ScheduledCallbacker Timers { get; } = new();
    /// <summary>+423D8 the suspected users (JIDs, 0x4014 command 0).</summary>
    public SortedSet<uint> SuspectedUsers { get; } = [];

    /// <summary>+423BC the tick of the last loop pass (watched by the watchdog); 0 before the loop runs.</summary>
    public uint LoopTick => (uint)Interlocked.Read(ref _loopTick);

    /// <summary>The GlobalManager body of this server's division.</summary>
    public static ushort GlobalManagerID => ServerArch.SelfBody?.Division?.GlobalManagerId ?? 0;

    /// <summary>The shard ID of this server (the first WORD of the shard record).</summary>
    public static ushort ShardID => ServerArch.SelfBody?.Shard?.Id ?? 0;

    private static uint TickNow() => (uint)Environment.TickCount64;

    /// <summary>CMainProcess::IsArenaMatchOpen (+0x423B0): the battle arena match type (0 occupy, 1 point, 2 flag) is switched on.</summary>
    public byte IsArenaMatchOpen(byte byMatch) => byMatch switch
    {
        0 => ShardInfo.ArenaMatchOccupy,
        1 => ShardInfo.ArenaMatchPoint,
        2 => ShardInfo.ArenaMatchFlag,
        _ => 0,
    };

    // -------------------------------------------------------------------------------------------
    // Message loop

    /// <summary>
    /// vf03 (0x40d7c0): the messages queued at the start of a pass (a pass ends after 5 s), 1 ms
    /// idle when there are none, the scheduler tick after every pass. A failure of a pass is
    /// logged ("Exception occurred in Shard Update") and the next pass starts.
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        if (task.IsStopping)
            return;
        uint dwLastTick = TickNow();
        Interlocked.Exchange(ref _loopTick, dwLastTick);
        bool bQuit = false;
        while (!task.IsStopping && !bQuit)
        {
            try
            {
                uint dwStart = TickNow();
                int nCount = task.Queue.Count;
                if (nCount != 0)
                {
                    for (int i = 0; i < nCount; ++i)
                    {
                        if (!task.Queue.Pop(out Msg? msg, 0))
                        {
                            Log.Printf(LogFlags.Fatal, "Msg Que of MainProc return FALSE. now thread will be terminated");
                            bQuit = true;
                            break;
                        }
                        if (msg == null)
                            continue;
                        // The original releases its reference here (g_pBSNet->ReleaseMsg) and
                        // leaves the data alone: a massive part (0x600D) is kept by its massive
                        // message and read when the last part arrives (Msg.Retained).
                        Dispatch(msg, 0, 0, null);
                        CheckMsgFullyConsumed(msg);
                        if (TickNow() - dwStart >= 5000)
                            break;
                    }
                }
                else
                {
                    Thread.Sleep(1);
                }
                if (!bQuit)
                {
                    uint dwNow = TickNow();
                    Interlocked.Exchange(ref _loopTick, dwNow);
                    uint dwElapsed = dwNow - dwLastTick;
                    dwLastTick = dwNow;
                    OnTickScheduler(dwElapsed);
                }
            }
            catch (Exception e)
            {
                Log.Printf(LogFlags.Fatal, "Exception occurred in Shard Update");
                // Not in the original: the reason goes to the fatal log file.
                Log.AppendFatalLine($"Exception occurred in Shard Update: {e}");
            }
        }
        Log.Printf(LogFlags.Fatal, "MainProcess Thread END!");
    }

    // -------------------------------------------------------------------------------------------
    // Sending

    /// <summary>g_pBSNet->SendMsg: the message to the session (nothing without engine).</summary>
    public void SendToSession(uint dwSessionID, Msg msg) => NetEngine.Current?.SendMsg(dwSessionID, msg);

    /// <summary>True for a game server body of this shard.</summary>
    private static bool IsGameServerOfShard(ServerBody body, ServerBody self, CertModule? gameServer) =>
        body.ShardId == self.ShardId && body.Module == gameServer;

    /// <summary>
    /// CMainProcess::BroadcastToGameServers (0x412120): to every running (state 5) game server of
    /// the shard with a connected route, except the session <paramref name="dwExceptSession"/>.
    /// </summary>
    public void BroadcastToGameServers(Msg msg, uint dwExceptSession)
    {
        if (ServerArch.SelfBody is not { } self || ServerArch.Bodies is not { } bodies)
            return;
        CertModule? gameServer = ServerArch.FindModuleByName("SR_GameServer");
        foreach (ServerBody body in bodies)
        {
            if (body == self || body.State != 5 || !IsGameServerOfShard(body, self, gameServer))
                continue;
            ServerCord? cord = ServerArch.FindRoute(body.Id);
            if (cord is { SessionId: not 0 } && (dwExceptSession == 0 || dwExceptSession != cord.SessionId))
                SendToSession(cord.SessionId, msg);
        }
    }

    /// <summary>CMainProcess::BroadcastToAllGameServers (0x4121e0): to every game server of the shard with a connected route.</summary>
    public void BroadcastToAllGameServers(Msg msg)
    {
        if (ServerArch.SelfBody is not { } self || ServerArch.Bodies is not { } bodies)
            return;
        CertModule? gameServer = ServerArch.FindModuleByName("SR_GameServer");
        foreach (ServerBody body in bodies)
        {
            if (body == self || !IsGameServerOfShard(body, self, gameServer))
                continue;
            ServerCord? cord = ServerArch.FindRoute(body.Id);
            if (cord is { SessionId: not 0 })
                SendToSession(cord.SessionId, msg);
        }
    }

    /// <summary>
    /// CMainProcess::SendToServerBody (0x412290): relayed (0x6008, context the JID) to the body
    /// when it has a route and runs (state 5); false otherwise.
    /// </summary>
    public bool SendToServerBody(Msg msg, ushort wBodyID, uint dwJID)
    {
        ServerBody? body = ServerArch.FindRoute(wBodyID) != null ? ServerArch.FindBody(wBodyID) : null;
        if (body == null || body.State != 5)
            return false;
        return RelayMsgToBody(msg, body.Id, 0, 0, dwJID);
    }

    /// <summary>CMainProcess::CountReadyGameServers (0x4142c0): every game server of the shard runs (state 5) and is connected.</summary>
    public static bool AreAllGameServersReady()
    {
        if (ServerArch.SelfBody is not { } self || ServerArch.Bodies is not { } bodies)
            return false;
        CertModule? gameServer = ServerArch.FindModuleByName("SR_GameServer");
        foreach (ServerBody body in bodies)
        {
            if (body == self || !IsGameServerOfShard(body, self, gameServer))
                continue;
            if (body.State != 5)
                return false;
            if (ServerArch.FindRoute(body.Id) is not { SessionId: not 0 })
                return false;
        }
        return true;
    }

    /// <summary>
    /// CMainProcess_GetServerBodyIDIfGameServer (0x40dea0): the peer body of the session's cord
    /// when it runs (state 5), 0 otherwise.
    /// </summary>
    public static ushort GetServerBodyIDIfRunning(uint dwSessionID)
    {
        ServerCord? cord = ServerArch.FindCordBySession(dwSessionID);
        ServerBody? body = cord?.FindPeerOfSelf();
        return body is { State: 5 } ? body.Id : (ushort)0;
    }

    /// <summary>
    /// CMainProcess_GetServerBodyField13 (0x40ded0): the session of the route to the running
    /// (state 5) body, 0 otherwise.
    /// </summary>
    public static uint GetBodySession(ushort wBodyID)
    {
        ServerBody? body = ServerArch.FindBody(wBodyID);
        if (body == null || body.State != 5)
            return 0;
        return ServerArch.FindRoute(wBodyID)?.SessionId ?? 0;
    }

    /// <summary>Posts a job to the shard overlap task (0x0100000A; SendOverlapJob(job, m_pOverlapProcessTask)).</summary>
    public bool PostShardOverlapJob(OverlapJobLocal job) => SendOverlapJob(job, OverlapProcessTask);
}
