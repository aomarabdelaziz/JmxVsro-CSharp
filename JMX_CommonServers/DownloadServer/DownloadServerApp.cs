using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;
using OpenVSRO.DownloadServer.Clients;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.DownloadServer;

/// <summary>
/// The DownloadServer: serves the patch files to the game clients.
/// </summary>
/// <remarks>
/// Flow:
/// <list type="number">
/// <item>The GlobalManager hands over the list of patch files (0x6305).</item>
/// <item>The DownloadServer fetches the files from it into
///   <c>&lt;exe folder&gt;\download_files\&lt;module ID&gt;_&lt;n&gt;\</c> (framework file transfer).</item>
/// <item>The clients request the files with 0x6004 {file ID, offset}; the framework streams them.</item>
/// </list>
/// Server.cfg <c>USER_LIMIT</c> limits the number of client sessions.
/// </remarks>
public sealed class DownloadServerApp : ServerApp
{
    /// <summary>Folder of the patch files below the exe folder.</summary>
    public const string DownloadFolder = "download_files";

    // Engine flag bits 0x02 and 0x20 of the original (0x33); this engine does not use them.
    private const NetEngineFlags OriginalExtraFlags = (NetEngineFlags)0x22;

    public DownloadServerApp()
    {
        FileTransDir = DownloadFolder;
    }

    public override string ModuleName => "DownloadServer";

    /// <summary>Server.cfg settings; read when the tasks are registered (Server.cfg is loaded by then).</summary>
    public DownloadServerOptions Options { get; private set; } = new(ConfiguredUserLimit: null);

    /// <summary>The main process, once the tasks are registered.</summary>
    public DownloadServerMainProcess? MainProcess { get; private set; }

    /// <summary>A snapshot of the server's state for the module window.</summary>
    public DownloadServerStatus GetStatus() => DownloadServerStatus.Capture(this);

    // ---------------------------------------------------------------------------------------
    // Engine

    /// <summary>
    /// Differences from the framework defaults: up to 5000 sessions, 100 pending accepts, a file
    /// cache of a quarter of the memory, served files memory-mapped, and both security modes.
    /// </summary>
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.Flags = NetEngineFlags.Server | NetEngineFlags.Large | OriginalExtraFlags;
        EngineConfig.AcceptCount = 100;
        EngineConfig.FileCacheLimit = (ulong)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 4;
        EngineConfig.SendFileKind = FileKind.Mapped;
        EngineConfig.SecurityMode = SecurityMode.Basic | SecurityMode.KeyExchange;
    }

    /// <summary>Stale sessions are checked every 5 minutes and closed after 5 minutes.</summary>
    protected override void OnEngineConfig()
    {
        const uint fiveMinutes = 5 * 60 * 1000;
        EngineConfig.Maintainer.Jobs[0].Period = fiveMinutes;
        EngineConfig.Maintainer.Jobs[0].Param = fiveMinutes;
    }

    protected override bool RegisterMainProcessTask()
    {
        Options = DownloadServerOptions.FromServerConfig();
        MainProcess = new DownloadServerMainProcess(new ClientSessionLimiter(Options.UserLimit));
        return Engine!.RegisterProactor(TaskMain, MainProcess, null)
            && Engine.StartProactorWorkers(TaskMain, 1);
    }

    // ---------------------------------------------------------------------------------------
    // After certification

    /// <summary>The server goes in service (state 5) and reports its user limit.</summary>
    protected override bool OnLocalDataInitialized()
    {
        const int stateInService = 5;
        Log.Notify("Initializing Local Data...");
        SetServerState(stateInService);

        // The original logs the limit at the fatal level, so it stands out in the console.
        Log.Fatal(Options.ConfiguredUserLimit is int limit
            ? $"Max Concurrent User Count Overrided: {limit}"
            : "Max Concurrent User Count: Unlimited");
        return true;
    }
}
