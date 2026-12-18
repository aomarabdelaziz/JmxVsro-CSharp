using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.DownloadServer;

// DownloadServer: serves the patch files to the game clients. The GlobalManager hands it the
// list of patch files (0x6305); the DownloadServer fetches the files from that session with the
// framework file transfer (0x6004 / 0xA004) into <module dir>\download_files\<module>_<x>\ and
// the clients then request them with 0x6004 {DWORD file ID, DWORD offset}. Server.cfg
// "USER_LIMIT" limits the number of client sessions.
public sealed class DownloadServerApp : ServerApp
{
    // g_dwDownloadUserLimit: the most sessions accepted from clients; uint.MaxValue for no limit.
    public static uint UserLimit = uint.MaxValue;

    public DownloadServerApp()
    {
        FileTransDir = "download_files";
        UserLimit = uint.MaxValue;
    }

    public override string ModuleName => "DownloadServer";

    // The main process (for the window).
    public DownloadServerMainProcess? MainProcess { get; private set; }

    // Value of "USER_LIMIT" of the module's Server.cfg block, null without one.
    public static string? FindUserLimitConfig() => ServerGlobals.FindExtraValue("USER_LIMIT");

    // Engine flags 0x33, 100 pending accepts, a file cache of a quarter of the physical memory,
    // served files memory-mapped, security mode 3.
    protected override void SetDefaultEngineConfig()
    {
        EngineConfig.Sockets[0].SendQueueLimit = -1;
        EngineConfig.Sockets[1].SendQueueLimit = -1;
        EngineConfig.Flags = (NetEngineFlags)0x33;
        EngineConfig.AcceptCount = 100;
        EngineConfig.MaxConnectTime = 60;
        EngineConfig.FileCacheLimit = (ulong)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 2;
        EngineConfig.DebugFlagsDebuggerPresent = 0x112;
        EngineConfig.DebugFlagsStandAlone = 0x201;
        EngineConfig.Sockets[1].SendMode = 1;
        EngineConfig.Sockets[0].SendMode = 0;
        EngineConfig.SendFileKind = FileKind.Mapped;
        EngineConfig.RecvFileKind = FileKind.Legacy;
        EngineConfig.SecurityMode = (SecurityMode)3;
    }

    // Stale sessions are reaped every 300 s after 300 s.
    protected override void OnEngineConfig()
    {
        EngineConfig.Maintainer.Jobs[0].Period = 300000;
        EngineConfig.Maintainer.Jobs[0].Param = 300000;
    }

    protected override bool RegisterMainProcessTask()
    {
        MainProcess = new DownloadServerMainProcess();
        return Engine!.RegisterProactor(TaskMain, MainProcess, null) && Engine.StartProactorWorkers(TaskMain, 1);
    }

    // State 5 (in service), then Server.cfg USER_LIMIT.
    protected override bool OnLocalDataInitialized()
    {
        Log.Printf(0, "Initializing Local Data...");
        SetServerState(5);
        string? value = FindUserLimitConfig();
        if (value != null)
        {
            UserLimit = unchecked((uint)ServerConfig.Atol(value));
            Log.Printf(0x2000000, $"Max Concurrent User Count Overrided: {unchecked((int)UserLimit)}");
            return true;
        }
        Log.Printf(0x2000000, "Max Concurrent User Count: Unlimited");
        return true;
    }

    // The original registered the session count graph of its server window.
    protected override bool InitMonitorCounters() => true;
}
