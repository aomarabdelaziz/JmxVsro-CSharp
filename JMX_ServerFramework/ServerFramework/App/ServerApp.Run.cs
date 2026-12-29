namespace JmxVsro.ServerFramework;

// Process start and the run loop.
public abstract partial class ServerApp
{
    /// <summary>
    /// Receives the startup errors and failure reports as well as the console (the module window
    /// shows them; the original showed message boxes).
    /// </summary>
    public static Action<string>? ErrorHandler { get; set; }

    /// <summary>BSMessageBoxPrintf: the console and <see cref="ErrorHandler"/>. Returns false.</summary>
    protected static bool ReportFailure(string text)
    {
        Console.Error.WriteLine(text);
        ErrorHandler?.Invoke(text);
        return false;
    }

    /// <summary>Ends the control loop (empty post in IOCP mode). False when there is no loop.</summary>
    public static bool PostQuit() => ServerGlobals.IOCPMode && ControlPort.Post(null);

    /// <summary>
    /// RunConsoleMode: the life cycle with the console as log receiver; ends with
    /// <see cref="PostQuit"/> or Ctrl+C. 1 after a normal end, -1 when a step failed.
    /// </summary>
    public static int RunConsoleMode() => RunMode(Log.WriteConsoleLine, console: true);

    /// <summary>
    /// The life cycle with the given log receiver. With <paramref name="console"/> the console title
    /// is set and Ctrl+C ends the loop; a window ends it with <see cref="PostQuit"/>.
    /// </summary>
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
        ServerStop.Listen();
        ConsoleCancelEventHandler onCancel = (_, e) =>
        {
            e.Cancel = true;
            PostQuit();
        };
        if (console)
        {
            Console.CancelKeyPress += onCancel;
            StartConsoleCommands(app);
            TrySetConsoleTitle(ServerGlobals.InstanceName.Length != 0 ? ServerGlobals.InstanceName : ServerGlobals.ServiceName);
        }

        int nResult = 1;
        if (!app.InitNetEngine() || !app.RegisterServerTasks() || !app.RequestServerCertification())
        {
            nResult = -1;
            // The log lines of the failed step are still in the queue.
            app.DrainControlPort();
        }
        else
        {
            while (ControlPort.Take(out LogLine line))
                app.OnLogLine(line.Flags, line.Text);
        }

        ServerStop.EndListen();
        app.Shutdown();
        app.DrainControlPort();
        if (console)
            Console.CancelKeyPress -= onCancel;
        ServerGlobals.IOCPMode = false;
        ControlPort.Close();
        return nResult;
    }

    private static void TrySetConsoleTitle(string title)
    {
        try
        {
            Console.Title = title;
        }
        catch (Exception)
        {
            // no console window
        }
    }

    /// <summary>Not in the original: the log lines posted before the loop ends are written.</summary>
    private void DrainControlPort()
    {
        while (ControlPort.TryTake(out LogLine? line))
        {
            if (line is { } posted)
                OnLogLine(posted.Flags, posted.Text);
        }
    }

    // -------------------------------------------------------------------------------------------
    // Startup

    /// <summary>
    /// Startup: process start of a server module. Fills <see cref="ServerGlobals"/>, checks for a
    /// second instance, loads Server.cfg, finds the public address and runs the console mode.
    /// Errors go to the console and &lt;module dir&gt;\StartupError_&lt;module&gt;.txt. 0, or -1 on errors.
    /// </summary>
    public static int Startup(string[] args) => Startup(args, RunConsoleMode);

    /// <summary>The same checks, then the given run mode (the console, or a module window).</summary>
    public static int Startup(string[] args, Func<int> run)
    {
        ServerApp app = Current ?? throw new InvalidOperationException("no server application");
        string module = app.ModuleName;
        JmxVsro.BSLib.DB.DBLayer.LogPrintf = (dwFlags, text) => Log.Printf(dwFlags, text);

        ServerGlobals.SeedRandom(Environment.TickCount);
        ServerGlobals.ProcessorCount = Environment.ProcessorCount;
        ServerGlobals.MainThreadId = Environment.CurrentManagedThreadId;
        ServerGlobals.IOCPMode = false;
        ServerGlobals.ServiceName = module;
        ServerGlobals.InstanceName = InstanceNameOf(module);
        ServerGlobals.CommandLine = string.Join(' ', args);
        string instanceName = ServerGlobals.InstanceName;

        using SingleInstance? instance = SingleInstance.TryAcquire("Global\\" + instanceName);
        ServerGlobals.ModuleDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (instance == null)
            return StartupError(instanceName, "cannot create semaphore : module already executing", "cannot create semaphore : module already executing");

        ServerGlobals.SetOptionDefaults(app.CertificationKeepAlive);
        if (!ServerConfig.Load(module))
            return StartupError(instanceName, "can't find server.cfg or failed to parse server config block [{0}]", "paring config error");
        if (ServerGlobals.CertificationIP.Length == 0 && !ServerArch.IsCertificationModule(module))
            return StartupError(instanceName, "there is no assigned ip for certifying server [{0}]", "certification ip is void");
        ServerGlobals.BindIP = ServerGlobals.FindExtraValue("BindIP") is { } bindIP && PublicAddress.IsIPv4Text(bindIP) ? bindIP : string.Empty;
        if (!PublicAddress.TryFind(out string ipText, out uint dwIP))
            return StartupError(instanceName, "failed to identify public ip of this machine", "cannot identity machine public ip");
        ServerGlobals.PublicIPText = ipText;
        ServerGlobals.PublicIP = dwIP;

        run();
        return 0;
    }

    /// <summary>
    /// Whether Server.cfg asks for the module window (ServerUI "window"); false for the console, null
    /// without the key or the file.
    /// </summary>
    public static bool? ReadConfiguredWindow()
    {
        if (Current is not { } app)
            return null;
        try
        {
            byte[] text = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Server.cfg"));
            return ServerConfig.ReadServerUIWindow(text, ServerConfig.SelectBlock(text, app.ModuleName, InstanceNameOf(app.ModuleName)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;        // Startup reports it
        }
    }

    /// <summary>
    /// The instance name: the exe name when it differs from the module name (a copy such as
    /// AgentServer_2.exe), else the module name.
    /// </summary>
    private static string InstanceNameOf(string module)
    {
        string? exe = Path.GetFileNameWithoutExtension(Environment.ProcessPath);
        return string.IsNullOrEmpty(exe) || string.Equals(exe, module, StringComparison.OrdinalIgnoreCase) ? module : exe;
    }

    /// <summary>A startup error: the message to the console and the window, the short text to the startup error file. -1.</summary>
    private static int StartupError(string module, string messageFormat, string fileText)
    {
        string message = string.Format(messageFormat, module);
        Console.Error.WriteLine(message);
        ErrorHandler?.Invoke(message);
        Log.WriteStartupErrorFile(module, fileText);
        return -1;
    }

    /// <summary>
    /// SingleInstance_CreateSemaphore: a semaphore named after the module, held while the module
    /// runs. Named semaphores exist on Windows only; elsewhere no check is made.
    /// </summary>
    private sealed class SingleInstance : IDisposable
    {
        private readonly Semaphore? _semaphore;

        private SingleInstance(Semaphore? semaphore) => _semaphore = semaphore;

        /// <summary>The instance, or null when the module already runs.</summary>
        public static SingleInstance? TryAcquire(string name)
        {
            try
            {
                Semaphore semaphore = new(0, 1, name, out bool bCreatedNew);
                if (bCreatedNew)
                    return new SingleInstance(semaphore);
                semaphore.Dispose();
                return null;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
            {
                // A semaphore of that name exists and belongs to another user: the module runs.
                return null;
            }
            catch (PlatformNotSupportedException)
            {
                return new SingleInstance(null);
            }
        }

        public void Dispose() => _semaphore?.Dispose();
    }
}
