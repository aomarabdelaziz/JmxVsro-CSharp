using System.Net.NetworkInformation;
using System.Net.Sockets;
using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Files;

namespace OpenVSRO.ServerFramework;

// Server application (CServerApp): every server module derives its application class from it
// and calls ServerApp.Startup from Main.
//
// Life cycle (RunConsoleMode): Initialize, InitNetEngine, RegisterServerTasks,
// RequestServerCertification, then the control loop until PostQuit (or Ctrl+C), then Shutdown.
// The answer of the certification server (0xA003) makes the main process call SetServerState,
// CreateListener and, through 0x200C, InitLocalData, OnLocalDataInitialized and
// InitMonitorCounters.
public abstract class ServerApp
{
    // Task IDs of the server processes (the engine's own tasks are NetEngineTask.*).
    public const uint TaskMain = 0x01000000;      // ServerProcessMain (or the module's class)
    public const uint TaskOverlap = 0x01000001;   // ServerProcessOverlap

    // Messages of OnControlMsg.
    public const ushort ControlLog = 0x200A;            // DWORD flags, string: one log line
    public const ushort ControlQuit = 0x200B;
    public const ushort ControlInitLocalData = 0x200C;  // after certification

    // Server states (ServerBody.State) set by the application.
    public const int StateInitializing = 2;
    public const int StateCertifying = 3;
    public const int StateStopped = 8;

    // SERVER_CERTIFICATION_KEEP_ALIVE of the module (0 in GatewayServer and DownloadServer).
    protected virtual bool CertificationKeepAlive => false;

    // The framework version the original module was built on.
    protected virtual FrameworkVersion Framework => FrameworkVersion.V2008;

    public static ServerApp? Current { get; private set; }

    protected ServerApp()
    {
        Current = this;
    }

    // SERVER_MODULE_NAME: the module block of Server.cfg, the semaphore and the service name.
    public abstract string ModuleName { get; }

    public ServerLogHandler? LogHandler { get; set; }
    // Directory of the transferred files below the module directory (FileXfer_InitEngineAndName).
    public string FileTransDir { get; protected set; } = string.Empty;
    public NetEngineConfig EngineConfig { get; } = new();
    public int PendingState { get; protected set; } = 1;
    public NetEngine? Engine { get; private set; }

    // Logs "initialize module" and sets state 2.
    public virtual bool Initialize()
    {
        Log.Printf(0, "initialize module");
        SetServerState(StateInitializing);
        return true;
    }

    // Engine parameter defaults (called by InitNetEngine first).
    protected virtual void SetDefaultEngineConfig()
    {
        EngineConfig.Sockets[0].SendQueueLimit = -1;
        EngineConfig.Sockets[1].SendQueueLimit = -1;
        EngineConfig.Flags = (NetEngineFlags)3;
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

    // Called by InitNetEngine after the framework's settings, before the engine is initialised.
    protected virtual void OnEngineConfig()
    {
    }

    // Makes the engine, fills the configuration (log receiver, maintainer timing, Server.cfg
    // options, session tasks TaskMain), initialises it and starts the listen (1 thread), I/O
    // (default count) and maintainer (1) workers.
    public virtual bool InitNetEngine()
    {
        Engine = new NetEngine();
        SetDefaultEngineConfig();
        EngineConfig.Sockets[0].SessionTaskId = TaskMain;
        EngineConfig.Sockets[1].SessionTaskId = TaskMain;
        EngineConfig.Sockets[1].SendMode = 1;
        EngineConfig.Sockets[0].SendMode = 1;
        EngineConfig.Sockets[0].SendQueueLimit = ServerGlobals.MaxSendQueDepth;
        EngineConfig.Maintainer.WaitTimeout = 1000;
        EngineConfig.Maintainer.Jobs[2].Period = 1000;
        EngineConfig.Maintainer.Flags = MaintainerConfig.JobFlags.ReapSessions | MaintainerConfig.JobFlags.KeepAlive;
        EngineConfig.Maintainer.Jobs[0].Period = 10000;
        EngineConfig.DebugFlagsDebuggerPresent = ServerGlobals.DebugOptionDebuggerPresent;
        EngineConfig.DebugFlagsStandAlone = ServerGlobals.DebugOptionStandAlone;
        EngineConfig.Log = (dwFlags, text) => Log.Printf(dwFlags, text);
        if (ServerGlobals.Framework2011)
            EngineConfig.PeerNotRespondingLogFlags = 0x2000001;
        OnEngineConfig();
        if (!Engine.Initialize(EngineConfig))
            return false;
        return Engine.StartProactorWorkers(NetEngineTask.Listen, 1)
            && Engine.StartProactorWorkers(NetEngineTask.IO, 0)
            && Engine.StartProactorWorkers(NetEngineTask.Maintainer, 1);
    }

    // Registers and starts the overlap process, then RegisterMainProcessTask, then the file
    // transfer.
    public virtual bool RegisterServerTasks()
    {
        NetEngine engine = Engine!;
        if (ServerGlobals.Framework2011)
        {
            // AgentServer 0x430a00: every failed step is reported (a message box in the original).
            if (!engine.RegisterProactor(TaskOverlap, new ServerProcessOverlap(), null))
                return ReportFailure("It has been failed to register task");
            if (!engine.StartProactorWorkers(TaskOverlap, 1))
                return ReportFailure("It has been failed to activate task");
            if (!RegisterMainProcessTask())
                return ReportFailure("It has been failed to initialize server task main");
            if (!FileTransMgr.Initialize(FileTransDir))
                return ReportFailure("It has been failed to initialize server ftp manager");
            Log.Printf(0, "successfully server task registered");
            return true;
        }
        if (!engine.RegisterProactor(TaskOverlap, new ServerProcessOverlap(), null)
            || !engine.StartProactorWorkers(TaskOverlap, 1)
            || !RegisterMainProcessTask())
        {
            return false;
        }
        if (!FileTransMgr.Initialize(FileTransDir))
            return false;
        Log.Printf(0, "successfully server task registered");
        return true;
    }

    // Registers and starts ServerProcessMain as TaskMain. Modules register their own class.
    protected virtual bool RegisterMainProcessTask() =>
        Engine!.RegisterProactor(TaskMain, new ServerProcessMain(), null)
        && Engine.StartProactorWorkers(TaskMain, 1);

    // Sets state 3 and connects to the certification server of Server.cfg (keep-alive target
    // with CertificationKeepAlive).
    public virtual bool RequestServerCertification()
    {
        Log.Printf(0, "request server certification");
        SetServerState(StateCertifying);
        string? bindIP = ServerGlobals.CertificationBindIP.Length != 0 ? ServerGlobals.CertificationBindIP : null;
        if (ServerGlobals.CertificationKeepAlive)
        {
            Engine!.AddKeepAliveTarget(ServerGlobals.CertificationIP, (ushort)ServerGlobals.CertificationPort,
                                       bindIP, 0, 0);
            return true;
        }
        return Engine!.Connect(ServerGlobals.CertificationIP, (ushort)ServerGlobals.CertificationPort,
                               bindIP, 0, 0) != 0;
    }

    // 0x200C, first step.
    protected virtual bool InitLocalData() => true;

    // Listener on the port of this server's body.
    public virtual bool CreateListener()
    {
        ServerBody self = ServerArch.SelfBody ?? throw new InvalidOperationException("no server body");
        if (!Engine!.Listen(null, self.Port))
        {
            Log.Printf(0x2000000, $"cannot create listener : port ({self.Port})");
            return false;
        }
        return true;
    }

    // 0x200C, after the division ID was stored.
    protected virtual bool OnLocalDataInitialized() => true;

    // Called by Shutdown after the engine is gone.
    protected virtual bool OnShutdown() => true;

    // 0x200C, last step: the monitor graphs of the original's server window (none here).
    protected virtual bool InitMonitorCounters() => true;

    // State 8, file transfer reset, at least 300 ms, engine shutdown, OnShutdown, architecture
    // and certification data freed.
    public virtual bool Shutdown()
    {
        long qwStart = Environment.TickCount64;
        // State 7 in the 2007 framework (FarmManager 0x409a10).
        SetServerState(ServerGlobals.Framework2007 ? 7 : StateStopped);
        FileTransMgr.ResetAll();
        if (Environment.TickCount64 - qwStart < 300)
            Thread.Sleep(300);
        if (Engine != null)
        {
            Engine.Shutdown();
            Engine = null;
        }
        OnShutdown();
        FreeCertArchData();
        CertData.FreeAll();
        return true;
    }

    // SERVER_CONTROL_* messages.
    public virtual void OnControlMsg(Msg msg)
    {
        switch (msg.Opcode)
        {
            case ControlLog:
                {
                    uint dwFlags = msg.ReadUInt32();
                    string text = msg.ReadString();
                    if (ServerGlobals.Framework2007)
                    {
                        // FarmManager 0x409b50: only 0x2000001 to the fatal log, always shown.
                        if (dwFlags == 0x2000001)
                            Log.AppendFatalLine(text);
                        LogHandler?.Invoke(dwFlags, text);
                        break;
                    }
                    if (dwFlags == 0x2000001 || dwFlags == 0x3000000)
                        Log.AppendFatalLine(text);
                    if (dwFlags != 0x3000000)
                        LogHandler?.Invoke(dwFlags, text);
                }
                break;

            case ControlQuit:
                PostQuit();
                break;

            case ControlInitLocalData:
                InitLocalData();
                ServerGlobals.SelfDivisionId = ServerArch.SelfBody!.DivisionId;
                OnLocalDataInitialized();
                InitMonitorCounters();
                if (ServerGlobals.Framework2011)
                    Log.Printf(0x2000001, $"{ServerGlobals.ServiceName} is initialized successfully");
                break;
        }
    }

    // State of this server's body (broadcast with 0x2005), kept in PendingState until the
    // architecture is known.
    public virtual void SetServerState(int nState)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self != null)
        {
            ServerArch.SetBodyStateAndBroadcast(nState, self.Id, 0);
            return;
        }
        PendingState = nState;
    }

    // Frees the architecture, all maps and the module version data.
    public static void FreeCertArchData() => ServerArch.FreeAll();

    // Receives the startup errors and failure reports as well as the console (the module window
    // shows them; the original showed message boxes).
    public static Action<string>? ErrorHandler { get; set; }

    // BSMessageBoxPrintf of the 2011 framework: the console here. Returns false.
    protected static bool ReportFailure(string text)
    {
        Console.Error.WriteLine(text);
        ErrorHandler?.Invoke(text);
        return false;
    }

    // -------------------------------------------------------------------------------------------
    // Run mode

    // Ends the control loop (empty post in IOCP mode). False when there is no loop.
    public static bool PostQuit() => ServerGlobals.IOCPMode && ControlPort.Post(null);

    // RunConsoleMode: the life cycle with the console as log receiver; ends with PostQuit or
    // Ctrl+C. 1 after a normal end, -1 when a step failed (Shutdown was called).
    public static int RunConsoleMode() => RunMode(Log.WriteConsoleLine, console: true);

    // The life cycle with the given log receiver. With console the console title is set and Ctrl+C
    // ends the loop; a window ends it with PostQuit.
    public static int RunMode(ServerLogHandler logHandler, bool console)
    {
        ServerApp app = Current ?? throw new InvalidOperationException("no server application");
        app.LogHandler = logHandler;
        if (!app.Initialize())
        {
            app.Shutdown();
            return -1;
        }

        ControlPort.Open();
        ServerGlobals.IOCPMode = true;
        ConsoleCancelEventHandler onCancel = (_, e) =>
        {
            e.Cancel = true;
            PostQuit();
        };
        if (console)
        {
            Console.CancelKeyPress += onCancel;
            try
            {
                Console.Title = ServerGlobals.ServiceName;
            }
            catch (Exception)
            {
                // no console window
            }
        }

        int nResult = 1;
        if (!app.InitNetEngine() || !app.RegisterServerTasks() || !app.RequestServerCertification())
        {
            nResult = -1;
            // The log lines of the failed step are still in the queue.
            DrainControlPort(app);
        }
        else
        {
            while (ControlPort.Take(out Msg? msg))
                app.OnControlMsg(msg!);
        }

        app.Shutdown();
        DrainControlPort(app);
        if (console)
            Console.CancelKeyPress -= onCancel;
        ServerGlobals.IOCPMode = false;
        ControlPort.Close();
        return nResult;
    }

    // Not in the original: the log lines posted before the loop ends are written.
    private static void DrainControlPort(ServerApp app)
    {
        while (ControlPort.TryTake(out Msg? msg))
        {
            if (msg != null)
                app.OnControlMsg(msg);
        }
    }

    // -------------------------------------------------------------------------------------------
    // Startup

    private static int StartupError(ref Semaphore? semaphore, string module, string boxText, string fileText)
    {
        string message = string.Format(boxText.Replace("[%s]", "[{0}]"), module);
        Console.Error.WriteLine(message);
        ErrorHandler?.Invoke(message);
        Log.WriteStartupErrorFile(module, fileText);
        semaphore?.Dispose();
        semaphore = null;
        return -1;
    }

    // Startup: process start of a server module. Fills ServerGlobals, checks for a second
    // instance, loads Server.cfg, finds the public address and runs the console mode. Errors go
    // to the console and <module dir>\StartupError_<module>.txt. 0, or -1 on errors.
    public static int Startup(string[] args) => Startup(args, RunConsoleMode);

    // The same checks, then the given run mode (the console, or a module window).
    public static int Startup(string[] args, Func<int> run)
    {
        ServerApp app = Current ?? throw new InvalidOperationException("no server application");
        string module = app.ModuleName;
        ServerGlobals.Framework = app.Framework;
        OpenVSRO.BSLib.DB.DBLayer.Version2011_01 = ServerGlobals.Framework2011;
        OpenVSRO.BSLib.DB.DBLayer.LogPrintf = (dwFlags, text) => Log.Printf(dwFlags, text);

        ServerGlobals.SeedRandom(Environment.TickCount);
        ServerGlobals.ProcessorCount = Environment.ProcessorCount;
        ServerGlobals.MainThreadId = Environment.CurrentManagedThreadId;
        ServerGlobals.IOCPMode = false;
        ServerGlobals.ServiceName = module;
        ServerGlobals.CommandLine = string.Join(' ', args);

        Semaphore? semaphore = CreateSingleInstanceSemaphore(ServerGlobals.Framework2011 ? "Global\\" + module : module, out bool bAlreadyRunning);
        ServerGlobals.ModuleDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (bAlreadyRunning)
        {
            return StartupError(ref semaphore, module, "cannot create semaphore : module already executing",
                                "cannot create semaphore : module already executing");
        }

        ServerGlobals.DebugOptionDebuggerPresent = 0x112;
        ServerGlobals.DebugOptionStandAlone = 0x201;
        ServerGlobals.DumpMsgPool = false;
        ServerGlobals.MaxSendQueDepth = -1;
        ServerGlobals.PromptAtClose = false;
        ServerGlobals.CertificationKeepAlive = app.CertificationKeepAlive;
        ServerGlobals.WritePerfLogToText = false;
        if (!ServerConfig.Load(module))
        {
            return StartupError(ref semaphore, module,
                                "can't find server.cfg or failed to parse server config block [%s]",
                                "paring config error");
        }
        if (ServerGlobals.CertificationIP.Length == 0 && !ServerArch.IsCertificationModule(module))
        {
            return StartupError(ref semaphore, module, "there is no assigned ip for certifying server [%s]",
                                "certification ip is void");
        }
        if (!GetPublicIPv4Address(out string ipText, out uint dwIP))
        {
            return StartupError(ref semaphore, module, "failed to identify public ip of this machine",
                                "cannot identity machine public ip");
        }
        ServerGlobals.PublicIPText = ipText;
        ServerGlobals.PublicIP = dwIP;

        run();
        semaphore?.Dispose();
        return 0;
    }

    // SingleInstance_CreateSemaphore: semaphore named after the module. Named semaphores exist
    // on Windows only; elsewhere no check is made.
    private static Semaphore? CreateSingleInstanceSemaphore(string name, out bool bAlreadyRunning)
    {
        bAlreadyRunning = false;
        try
        {
            Semaphore semaphore = new(0, 1, name, out bool bCreatedNew);
            if (!bCreatedNew)
            {
                semaphore.Dispose();
                bAlreadyRunning = true;
                return null;
            }
            return semaphore;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            // A semaphore of that name exists and belongs to another user: the module runs.
            bAlreadyRunning = true;
            return null;
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }

    // -------------------------------------------------------------------------------------------
    // Machine helpers

    // Network byte order (first octet in the low byte): 10/8, 172.16/12, 192.168/16.
    public static bool IsPrivateIPv4(uint dwIP) =>
        (dwIP & 0xFF) == 10 || (dwIP & 0xF0FF) == 0x10AC || (dwIP & 0xFFFF) == 0xA8C0;

    // Not in the originals: the PublicIP line of Server.cfg ("common" block or the module's own
    // block) replaces the address string (the detected address stays); null without a valid
    // a.b.c.d value.
    private static string? ConfiguredPublicIP()
    {
        string? value = ServerGlobals.FindExtraValue("PublicIP");
        if (value == null)
            return null;
        int p = 0;
        int nParts = 0;
        while (p < value.Length)
        {
            int nValue = 0;
            int nDigits = 0;
            while (p < value.Length && value[p] >= '0' && value[p] <= '9' && nDigits < 3)
            {
                nValue = nValue * 10 + (value[p++] - '0');
                ++nDigits;
            }
            if (nDigits == 0 || nValue > 255)
                return null;
            ++nParts;
            if (p < value.Length && value[p] == '.' && nParts < 4)
                ++p;
            else if (p < value.Length)
                return null;
        }
        return nParts == 4 ? value : null;
    }

    // 169.254/16 (APIPA): the address of an adapter without a network.
    public static bool IsLinkLocalIPv4(uint dwIP) => (dwIP & 0xFFFF) == 0xFEA9;

    // Net_GetPublicIPv4Address: the first address that is not loopback, 0 or private, else a
    // private one. Differences to the original, whose address table (GetIpAddrTable) normally
    // has no disconnected adapters: adapters that are not up and link-local addresses are
    // skipped, and of the private addresses the one of an adapter with a default gateway is
    // taken (the original took the last one, which can be a virtual switch).
    public static bool GetPublicIPv4Address(out string ipText, out uint dwIP)
    {
        ipText = string.Empty;
        dwIP = 0;
        uint dwPrivate = 0;
        bool bPrivateHasGateway = false;
        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                    continue;
                IPInterfaceProperties props = nic.GetIPProperties();
                bool bGateway = props.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any));
                foreach (UnicastIPAddressInformation info in props.UnicastAddresses)
                {
                    if (info.Address.AddressFamily != AddressFamily.InterNetwork)
                        continue;
                    uint dwAddr = BitConverter.ToUInt32(info.Address.GetAddressBytes());
                    if (dwAddr == 0x0100007F || dwAddr == 0 || IsLinkLocalIPv4(dwAddr))
                        continue;
                    if (!IsPrivateIPv4(dwAddr))
                    {
                        dwIP = dwAddr;
                        goto found;
                    }
                    if (!bPrivateHasGateway)
                    {
                        dwPrivate = dwAddr;
                        bPrivateHasGateway = bGateway;
                    }
                }
            }
        }
        catch (NetworkInformationException)
        {
            return false;
        }
        dwIP = dwPrivate;
    found:
        if (dwIP == 0)
            return false;
        ipText = ConfiguredPublicIP()
            ?? $"{dwIP & 0xFF}.{(dwIP >> 8) & 0xFF}.{(dwIP >> 16) & 0xFF}.{dwIP >> 24}";
        return true;
    }
}
