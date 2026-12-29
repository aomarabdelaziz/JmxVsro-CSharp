using JmxVsro.BSNet;
using JmxVsro.BSNet.Files;

namespace JmxVsro.ServerFramework;

/// <summary>
/// Server application (CServerApp): every server module derives its application class from it
/// and calls <see cref="Startup(string[])"/> from Main.
/// </summary>
/// <remarks>
/// Life cycle (<see cref="RunMode"/>): <see cref="Initialize"/>, <see cref="InitNetEngine"/>,
/// <see cref="RegisterServerTasks"/>, <see cref="RequestServerCertification"/>, then the control
/// loop until <see cref="PostQuit"/> (or Ctrl+C), then <see cref="Shutdown"/>. The certification
/// answer (0xA003) makes the main process call <see cref="SetServerState"/>,
/// <see cref="CreateListener"/> and <see cref="InitializeLocalData"/>.
/// </remarks>
public abstract partial class ServerApp
{
    /// <summary>Task of the main process (<see cref="ServerProcessMain"/> or the module's class).</summary>
    public const uint TaskMain = 0x01000000;
    /// <summary>Task of the overlap process (<see cref="ServerProcessOverlap"/>).</summary>
    public const uint TaskOverlap = 0x01000001;

    public const int StateInitializing = ServerState.Initializing;
    public const int StateCertifying = ServerState.Certifying;
    public const int StateStopped = ServerState.Stopped;

    protected ServerApp()
    {
        Current = this;
    }

    public static ServerApp? Current { get; private set; }

    /// <summary>SERVER_MODULE_NAME: the module block of Server.cfg, the semaphore and the service name.</summary>
    public abstract string ModuleName { get; }

    /// <summary>SERVER_CERTIFICATION_KEEP_ALIVE: the certification server is a keep-alive target.</summary>
    protected virtual bool CertificationKeepAlive => false;

    /// <summary>The framework version the original module was built on.</summary>
    protected virtual FrameworkVersion Framework => FrameworkVersion.V2008;

    public ServerLogHandler? LogHandler { get; set; }

    /// <summary>Directory of the transferred files below the module directory (FileXfer_InitEngineAndName).</summary>
    public string FileTransDir { get; protected set; } = string.Empty;

    public NetEngineConfig EngineConfig { get; } = new();

    /// <summary>The state to set once the architecture is known (kept by <see cref="SetServerState"/> until then).</summary>
    public int PendingState { get; protected set; } = 1;

    public NetEngine? Engine { get; private set; }

    /// <summary>Logs "initialize module" and sets state 2.</summary>
    public virtual bool Initialize()
    {
        Log.Notify("initialize module");
        SetServerState(StateInitializing);
        return true;
    }

    // -------------------------------------------------------------------------------------------
    // Network engine and tasks

    /// <summary>Engine parameter defaults (called by <see cref="InitNetEngine"/> first).</summary>
    protected virtual void SetDefaultEngineConfig()
    {
        EngineConfig.Sockets[0].SendQueueLimit = -1;
        EngineConfig.Sockets[1].SendQueueLimit = -1;
        EngineConfig.Flags = NetEngineFlags.Server | (NetEngineFlags)0x02;
        EngineConfig.AcceptCount = 10;
        EngineConfig.MaxConnectTime = 60;
        EngineConfig.DebugFlagsDebuggerPresent = 0x112;
        EngineConfig.DebugFlagsStandAlone = 0x201;
        EngineConfig.Sockets[1].SendMode = 1;
        EngineConfig.Sockets[0].SendMode = 0;
        EngineConfig.FileCacheLimit = 0;
        EngineConfig.SendFileKind = FileKind.Legacy;
        EngineConfig.RecvFileKind = FileKind.Legacy;
    }

    /// <summary>Called by <see cref="InitNetEngine"/> after the framework's settings, before the engine is initialised.</summary>
    protected virtual void OnEngineConfig()
    {
    }

    /// <summary>
    /// Makes the engine, fills the configuration (log receiver, maintainer timing, Server.cfg
    /// options, sessions to <see cref="TaskMain"/>), initialises it and starts the listen (1
    /// thread), I/O (default count) and maintainer (1) workers.
    /// </summary>
    public virtual bool InitNetEngine()
    {
        Engine = new NetEngine();
        SetDefaultEngineConfig();
        foreach (SocketConfig socket in EngineConfig.Sockets)
        {
            socket.SessionTaskId = TaskMain;
            socket.SendMode = 1;
        }
        EngineConfig.Sockets[0].SendQueueLimit = ServerGlobals.MaxSendQueDepth;

        MaintainerConfig maintainer = EngineConfig.Maintainer;
        maintainer.WaitTimeout = 1000;
        maintainer.Flags = MaintainerConfig.JobFlags.ReapSessions | MaintainerConfig.JobFlags.KeepAlive;
        maintainer.Jobs[0].Period = 10000;      // idle sessions checked every 10 s
        maintainer.Jobs[2].Period = 1000;       // keep-alive reconnects every second

        EngineConfig.DebugFlagsDebuggerPresent = ServerGlobals.DebugOptionDebuggerPresent;
        EngineConfig.DebugFlagsStandAlone = ServerGlobals.DebugOptionStandAlone;
        EngineConfig.Log = (dwFlags, text) => Log.Printf(dwFlags, text);
        EngineConfig.DefaultBindIP = ServerGlobals.BindIP.Length != 0 ? ServerGlobals.BindIP : null;
        if (ServerGlobals.Framework2011)
            EngineConfig.PeerNotRespondingLogFlags = LogFlags.FatalToFile;
        OnEngineConfig();
        if (!Engine.Initialize(EngineConfig))
            return false;
        return Engine.StartProactorWorkers(NetEngineTask.Listen, 1)
            && Engine.StartProactorWorkers(NetEngineTask.IO, 0)
            && Engine.StartProactorWorkers(NetEngineTask.Maintainer, 1);
    }

    /// <summary>Registers and starts the overlap process, then <see cref="RegisterMainProcessTask"/>, then the file transfer.</summary>
    public virtual bool RegisterServerTasks()
    {
        NetEngine engine = Engine!;
        // The 2011 framework reports every failed step (a message box in AgentServer 0x430a00).
        bool b2011 = ServerGlobals.Framework2011;
        if (!engine.RegisterProactor(TaskOverlap, new ServerProcessOverlap(), null))
            return b2011 ? ReportFailure("It has been failed to register task") : false;
        if (!engine.StartProactorWorkers(TaskOverlap, 1))
            return b2011 ? ReportFailure("It has been failed to activate task") : false;
        if (!RegisterMainProcessTask())
            return b2011 ? ReportFailure("It has been failed to initialize server task main") : false;
        if (!FileTransMgr.Initialize(FileTransDir))
            return b2011 ? ReportFailure("It has been failed to initialize server ftp manager") : false;
        Log.Notify("successfully server task registered");
        return true;
    }

    /// <summary>Registers and starts <see cref="ServerProcessMain"/> as <see cref="TaskMain"/>. Modules register their own class.</summary>
    protected virtual bool RegisterMainProcessTask() =>
        Engine!.RegisterProactor(TaskMain, new ServerProcessMain(), null)
        && Engine.StartProactorWorkers(TaskMain, 1);

    // -------------------------------------------------------------------------------------------
    // Certification and local data

    /// <summary>
    /// Sets state 3 and connects to the certification server of Server.cfg (a keep-alive target
    /// with <see cref="CertificationKeepAlive"/>).
    /// </summary>
    public virtual bool RequestServerCertification()
    {
        Log.Notify("request server certification");
        SetServerState(StateCertifying);
        string? bindIP = ServerGlobals.CertificationBindIP.Length != 0 ? ServerGlobals.CertificationBindIP : null;
        ushort wPort = (ushort)ServerGlobals.CertificationPort;
        if (ServerGlobals.CertificationKeepAlive)
        {
            Engine!.AddKeepAliveTarget(ServerGlobals.CertificationIP, wPort, bindIP, 0, 0);
            return true;
        }
        return Engine!.Connect(ServerGlobals.CertificationIP, wPort, bindIP, 0, 0) != 0;
    }

    /// <summary>Listener on the port of this server's body.</summary>
    public virtual bool CreateListener()
    {
        ServerBody self = ServerArch.SelfBody ?? throw new InvalidOperationException("no server body");
        if (Engine!.Listen(null, self.Port))
            return true;
        Log.Fatal($"cannot create listener : port ({self.Port})");
        return false;
    }

    /// <summary>
    /// 0x200C, after certification: <see cref="InitLocalData"/>, the division ID,
    /// <see cref="OnLocalDataInitialized"/> and <see cref="InitMonitorCounters"/>. Runs on the
    /// overlap task (the GlobalManager: on its main process).
    /// </summary>
    public void InitializeLocalData()
    {
        bool bLocalData = InitLocalData();
        ServerGlobals.SelfDivisionId = ServerArch.SelfBody!.DivisionId;
        bool bInitialized = OnLocalDataInitialized();
        InitMonitorCounters();
        // AgentServer 0x430d20. The older frameworks logged nothing and ignored both results; as
        // the C++ OpenVSRO (551a208a) they now report either way, so a script starting the
        // servers in order can watch the fatal log.
        if (ServerGlobals.Framework2011 || (bLocalData && bInitialized))
            Log.Printf(LogFlags.FatalToFile, $"{ServerGlobals.ServiceName} is initialized successfully");
        else
            Log.Printf(LogFlags.FatalToFile, $"{ServerGlobals.ServiceName} failed to initialize its local data");
    }

    /// <summary>First step of the local data.</summary>
    protected virtual bool InitLocalData() => true;

    /// <summary>The local data is ready (the module loads its own data here).</summary>
    protected virtual bool OnLocalDataInitialized() => true;

    /// <summary>The monitor graphs of the original's server window (none here).</summary>
    protected virtual bool InitMonitorCounters() => true;

    /// <summary>
    /// The state of this server's body (broadcast with 0x2005), kept in <see cref="PendingState"/>
    /// until the architecture is known.
    /// </summary>
    public virtual void SetServerState(int nState)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self != null)
            ServerArch.SetBodyStateAndBroadcast(nState, self.Id, 0);
        else
            PendingState = nState;
    }

    // -------------------------------------------------------------------------------------------
    // Shutdown

    /// <summary>Called by <see cref="Shutdown"/> after the engine is gone.</summary>
    protected virtual bool OnShutdown() => true;

    /// <summary>
    /// State 8 (7 in the 2007 framework, FarmManager 0x409a10), file transfer reset, at least
    /// 300 ms, engine shutdown, <see cref="OnShutdown"/>, architecture and certification data freed.
    /// </summary>
    public virtual bool Shutdown()
    {
        long qwStart = Environment.TickCount64;
        SetServerState(ServerGlobals.Framework2007 ? ServerState.State7 : StateStopped);
        FileTransMgr.ResetAll();
        if (Environment.TickCount64 - qwStart < 300)
            Thread.Sleep(300);
        Engine?.Shutdown();
        Engine = null;
        OnShutdown();
        FreeCertArchData();
        CertData.FreeAll();
        return true;
    }

    /// <summary>
    /// CServerApp::CustomDump (slot 15, 0x403660): the module's part of the server window's dump
    /// (SERVER_DUMP_CUSTOM); nothing here. The console command "dump" runs it.
    /// </summary>
    public virtual void CustomDump()
    {
    }

    /// <summary>
    /// CServerApp::OnFrameCommand (slot 16, the 2011 framework): the server window's frame command;
    /// nothing here. The console command <see cref="FrameCommandName"/> runs it.
    /// </summary>
    public virtual void OnFrameCommand()
    {
    }

    /// <summary>The console name of <see cref="OnFrameCommand"/>; null: the module has no frame command.</summary>
    protected virtual string? FrameCommandName => null;

    /// <summary>Frees the architecture and the module version data.</summary>
    public static void FreeCertArchData() => ServerArch.FreeAll();

    // -------------------------------------------------------------------------------------------
    // Log lines

    /// <summary>
    /// A log line from the control queue: fatal lines with bit 0 (and 0x3000000) go to the fatal
    /// log file; every line except 0x3000000 goes to the receiver (2007 framework, FarmManager
    /// 0x409b50: only 0x2000001 to the file, every line shown).
    /// </summary>
    protected virtual void OnLogLine(uint dwFlags, string text)
    {
        const uint FileOnly = 0x3000000;
        if (ServerGlobals.Framework2007)
        {
            if (dwFlags == LogFlags.FatalToFile)
                Log.AppendFatalLine(text);
            LogHandler?.Invoke(dwFlags, text);
            return;
        }
        if (dwFlags == LogFlags.FatalToFile || dwFlags == FileOnly)
            Log.AppendFatalLine(text);
        if (dwFlags != FileOnly)
            LogHandler?.Invoke(dwFlags, text);
    }
}
