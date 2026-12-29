using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer;

/// <summary>
/// The main process of SR_GameServer (CMainProcess, MainProcess.cpp; task 0x01000000): it owns
/// the game (<see cref="GameServices.Game"/>) and runs it from its loop, leads the login of the
/// players between the shard manager, the agent servers and the clients, and keeps the cords to
/// the other servers.
/// </summary>
/// <remarks>
/// This file has the loop, the cords, the server states and the shard information; the login and
/// the relays to the players are in GameMainProcess.Login.cs.
/// </remarks>
public sealed partial class GameMainProcess : ServerProcessMain, IPlayerSaver
{
    /// <summary>A pass of the loop stops taking messages after 3 s.</summary>
    public const uint PassMessageTime = 3000;

    private readonly GameServices _services;
    private readonly ILobbyHost _host;
    private long _loopTick;
    private uint _shardManagerSession;

    /// <summary>CMainProcess::ctor: no tasks yet.</summary>
    public GameMainProcess(GameServices services) : this(services, main => new MainLobbyHost(main))
    {
    }

    /// <summary>A main process whose lobby runs on the given host (tests).</summary>
    internal GameMainProcess(GameServices services, Func<GameMainProcess, ILobbyHost> hostFactory)
    {
        _services = services;
        services.Main = this;
        _host = hostFactory(this);
        Lobby = new Lobby(_host);
        services.Lobby = Lobby;
        services.Saver = this;
        services.Log.Owner = () => MainTask;
        services.Log.Poster = job => PostJobToTask(job, OverlapTasks[2]);
        services.Log.ItemPoster = job => PostJobToTask(job, OverlapTasks[3]);
        services.Log.ServerEventPoster = job => PostJobToTask(job, OverlapTasks[5]);
        services.Log.SchedulePoster = job => PostJobToTask(job, OverlapTasks[6]);
        services.Log.CountQuery = services.Game.CountQuery;
        services.StorageJobPoster = PostStorageJob;
        services.Game.ExchangeJobPoster = job => PostJobToTask(job, OverlapTasks[1]);
        services.Game.OpenMarketJobPoster = job => PostJobToTask(job, OverlapTasks[1]);
        services.Game.QuotationJobPoster = job => PostJobToTask(job, OverlapTasks[0]);
        services.Game.NpcJobPoster = job => PostJobToTask(job, OverlapTasks[0]);
    }

    /// <summary>
    /// GameDBJob_Post (job, 1): a storage job to the second overlap task (asserted without one).
    /// </summary>
    private bool PostStorageJob(Items.StorageJob job)
    {
        ProcessTask? task = OverlapTasks[1];
        if (task == null)
            Diagnostics.AssertFail("GameDBJob_Post: no overlap task 1");
        return PostJobToTask(job, task);
    }

    protected override string RuntimeClassName => "CMainProcess";

    /// <summary>The services of the game server.</summary>
    public GameServices Services => _services;
    /// <summary>The game.</summary>
    public Game Game => _services.Game;
    /// <summary>+42400 m_ShardInfo: the shard information of the shard manager (0x3C06).</summary>
    public ShardInfo ShardInfo { get; } = new();
    /// <summary>m_pMainTask: the task of this process, the owner of the DB jobs (set by the application).</summary>
    public ProcessTask? MainTask { get; set; }
    /// <summary>The overlap tasks of the DB jobs (m_apOverlapTask, tasks 0x0100000A .. 0x01000010).</summary>
    public ProcessTask?[] OverlapTasks { get; } = new ProcessTask?[GameServerApp.OverlapTaskCount];
    /// <summary>The 0x3C06 messages received (not in the original; the GUI shows it).</summary>
    public int ShardInfoCount { get; private set; }

    /// <summary>m_dwLoopTick: the tick of the last pass of the loop (the endless loop checker reads it); 0 before the loop runs.</summary>
    public uint LoopTick => (uint)Interlocked.Read(ref _loopTick);

    /// <summary>g_dwShardManagerSession: the session of the cord to the shard manager, 0 without one.</summary>
    public uint ShardManagerSession => Volatile.Read(ref _shardManagerSession);

    private static uint TickNow() => (uint)Environment.TickCount64;

    // The console commands for the loop (the dump, the quest script reload).
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _commands = new();

    /// <summary>
    /// Not in the original: a command of the console runs on this loop, after the messages of a
    /// pass and before the game update (the server window ran it on its own thread, beside the
    /// game).
    /// </summary>
    public void PostCommand(Action command) => _commands.Enqueue(command);
    private uint HostTick => _host.TickCount;

    // -------------------------------------------------------------------------------------------
    // Message loop

    /// <summary>
    /// CMainProcess::Run: the messages queued at the start of a pass (a pass ends after 3 s),
    /// 1 ms idle when there are none, then the game update with the seconds since the last pass
    /// while the server is in state 4 or 5. A queue that fails ends the loop without a log.
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        if (task.IsStopping)
            return;
        uint dwLastTick = TickNow();
        while (!task.IsStopping)
        {
            uint dwStart = TickNow();
            int nCount = task.Queue.Count;
            if (nCount > 0)
            {
                for (int i = 0; i < nCount; ++i)
                {
                    if (!task.Queue.Pop(out Msg? msg, 0))
                        return;
                    if (msg != null)
                    {
                        Dispatch(msg, 0, 0, null);
                        CheckMsgFullyConsumed(msg);
                    }
                    if (TickNow() - dwStart >= PassMessageTime)
                        break;
                }
            }
            else
            {
                Thread.Sleep(1);
            }
            while (_commands.TryDequeue(out Action? command))
                command();
            uint dwNow = TickNow();
            uint dwElapsed = dwNow - dwLastTick;
            Interlocked.Exchange(ref _loopTick, dwNow);
            dwLastTick = dwNow;
            float fElapsed = (float)(dwElapsed / 1000.0);
            if (ServerArch.SelfBody is { State: 5 or 4 })
                Game.Update(fElapsed);
        }
    }

    // -------------------------------------------------------------------------------------------
    // Handlers

    /// <summary>A packet handler; a massive message with the opcode is unhandled.</summary>
    private void On(ushort wOpcode, Action<Msg, uint> handler) =>
        RegisterHandler(wOpcode, (msg, relayId, context, massive) =>
        {
            if (msg != null)
                handler(msg, relayId);
            else
                OnUnhandledMsg(null, relayId, context, massive);
        });

    /// <summary>
    /// CMainProcess::OnUnhandledMsg: a packet without a handler goes to
    /// <see cref="Game.OnUnhandledMsg"/>. A massive message has no game handler; it goes to the
    /// framework (logged and released).
    /// </summary>
    protected override void OnUnhandledMsg(Msg? msg, uint relayId, uint context, MassiveMsg? massive)
    {
        if (msg == null)
        {
            base.OnUnhandledMsg(msg, relayId, context, massive);
            return;
        }
        Game.OnUnhandledMsg(msg);
    }

    /// <summary>vf06: the framework's handlers, then g_aMainProcessHandler in the order of the table.</summary>
    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        InitLoginHandlers();
        On(GameOpcodes.ShardInfo, (msg, _) => OnShardInfo(msg));
        InitPlayerRelayHandlers();
    }

    /// <summary>
    /// 0x3C06 (shard manager): the shard information. The billing URL goes to the multi-farm CGI
    /// caller; the meter rate hours are taken when 0 &lt; first &lt; second &lt; 24.
    /// </summary>
    internal void OnShardInfo(Msg msg)
    {
        ShardInfo.Read(msg);
        ++ShardInfoCount;
        _services.Billing.BaseUrl = ShardInfo.BillingServerUrl;
        byte byFirst = ShardInfo.MeterRateFirstHour;
        byte bySecond = ShardInfo.MeterRateSecondHour;
        if (byFirst != 0 && bySecond != 0 && byFirst < 24 && bySecond < 24 && byFirst < bySecond)
        {
            _services.MeterRate.FirstHour = byFirst;
            _services.MeterRate.SecondHour = bySecond;
        }
    }

    // -------------------------------------------------------------------------------------------
    // Cords and server states

    /// <summary>
    /// sub_416E90 (slot 41): a cord came up. A game server is marked online; the shard manager's
    /// session is kept for <see cref="SendToShardManager"/>.
    /// </summary>
    protected override void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
        if (peer == null)
            return;
        switch (ModuleOf(peer))
        {
            case "SR_GameServer":
                Game.Map.SetGameServerOnline(peer.Id, true);
                Diagnostics.Log(LogFlags.Notify, $"Connected to GameServer [#{peer.Id}]");
                break;
            case "AgentServer":
                Diagnostics.Log(LogFlags.Notify, $"Connected to AgentServer [#{peer.Id}]");
                break;
            case "FarmManager":
                Diagnostics.Log(LogFlags.Notify, $"Connected to FarmManager [#{peer.Id}]");
                break;
            case "SR_ShardManager":
                Diagnostics.Log(LogFlags.Notify, $"Connected to ShardManager [#{peer.Id}]");
                Volatile.Write(ref _shardManagerSession, cord.SessionId);
                break;
            default:
                Diagnostics.Log(LogFlags.Warning, $"Connected to Unknown Module!! [#{peer.Id} - Name: {peer.Module?.Name}]");
                break;
        }
    }

    /// <summary>sub_416F80: a cord closed. The players of a lost agent server or shard manager are disconnected.</summary>
    protected override void OnCordClosed(ServerCord cord, ServerBody? peer)
    {
        if (peer == null)
            return;
        switch (ModuleOf(peer))
        {
            case "SR_GameServer":
                Game.Map.SetGameServerOnline(peer.Id, false);
                Diagnostics.Log(LogFlags.Fatal, $"Disconnected from GameServer! [#{peer.Id}]");
                break;
            case "AgentServer":
                Diagnostics.Log(LogFlags.Fatal, $"Disconnected from AgentServer! [#{peer.Id}]");
                Game.OnAgentServerClosed(peer.Id);
                break;
            case "FarmManager":
                Diagnostics.Log(LogFlags.Fatal, $"Disconnected from FarmManager! [#{peer.Id}]");
                break;
            case "SR_ShardManager":
                Diagnostics.Log(LogFlags.Fatal, $"Disconnected from ShardManager, all user connections will be lost (but, data saved)!!! [#{peer.Id}]");
                Game.OnShardManagerClosed();
                Volatile.Write(ref _shardManagerSession, 0);
                break;
            default:
                Diagnostics.Log(LogFlags.Fatal, $"Diconnected from unknown server!! [#{peer.Id} - Name: {peer.Module?.Name}]");
                break;
        }
    }

    /// <summary>
    /// CMainProcess::OnServerBodyStateChanged: the shard manager that reaches state 4 while this
    /// server runs (4 or 5) is asked for the game worlds; another game server of this module that
    /// starts or stops running (state 5) goes up or down in the game.
    /// </summary>
    protected override void OnServerBodyStateChanged(ServerBody body, int nOldState)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self == null)
            return;
        if (ModuleOf(body) == "SR_ShardManager" && self.State is 5 or 4 && body.State == 4)
            RequestGameWorlds();
        if (body.Module != self.Module)
            return;
        if (body.State == 5)
        {
            if (nOldState != 5)
            {
                Game.OnGameServerUp(body.Id);
                Game.Map.SetGameServerOnline(body.Id, true);
            }
        }
        else if (nOldState == 5)
        {
            Game.OnGameServerDown(body.Id);
            Game.Map.SetGameServerOnline(body.Id, false);
        }
    }

    private static string? ModuleOf(ServerBody body) => body.Module?.Name;

    // -------------------------------------------------------------------------------------------
    // Sending

    /// <summary>
    /// CMainProcess::SendToShardManager (sub_430990): the message to the shard manager's session;
    /// without one the message is dropped with a log line.
    /// </summary>
    public bool SendToShardManager(Msg msg)
    {
        uint dwSession = ShardManagerSession;
        if (dwSession == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "Trying to send msg invalid shardmanager session");
            return false;
        }
        NetEngine.Current?.SendMsg(dwSession, msg);
        return true;
    }

    /// <summary>CGameWorldMgr::RequestGameWorlds (sub_5F6DF0): 0x7C10 to the shard manager when there is a cord to it.</summary>
    public void RequestGameWorlds()
    {
        if (ShardManagerSession != 0)
            SendToShardManager(new Msg(GameOpcodes.GameWorldListReq));
    }

    /// <summary>
    /// CMainProcess::PostJobToTask: the job to an overlap task (false without a task or when the
    /// task refuses it).
    /// </summary>
    public bool PostJobToTask(OverlapJobLocal job, ProcessTask? task) => task != null && SendOverlapJob(job, task);

    /// <summary>InitGame: PreInitGame (nothing), the game, the game world request.</summary>
    public bool InitGame()
    {
        if (!Game.Initialize())
            return false;
        RequestGameWorlds();
        return true;
    }
}
