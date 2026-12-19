namespace OpenVSRO.ServerFramework;

// Process globals of the server module (SERVER_GLOBALS, g_ServerGlobals). ServerApp.Startup
// fills the first part and the option defaults, ServerConfig.Load the rest from Server.cfg.
public static class ServerGlobals
{
    // The framework version the module was built on (set by ServerApp.Startup from
    // ServerApp.Framework before anything else runs).
    public static FrameworkVersion Framework = FrameworkVersion.V2008;
    // JMX_FRAMEWORK_2007 (FarmManager).
    public static bool Framework2007 => Framework == FrameworkVersion.V2007;
    // JMX_FRAMEWORK_2011 (AgentServer, GlobalManager, SR_ShardManager).
    public static bool Framework2011 => Framework >= FrameworkVersion.V2011_01;

    public static bool IOCPMode;                     // PostQuit posts to the control queue
    public static string ServiceName = string.Empty; // the module name

    /// <summary>
    /// The instance of the module: the exe name when the exe was copied under another name
    /// (AgentServer_2.exe), else the module name. It names the single-instance semaphore, the
    /// window and the Server.cfg block the instance reads (when that block exists); the module
    /// still introduces itself as <see cref="ServiceName"/>.
    /// </summary>
    public static string InstanceName = string.Empty;

    /// <summary>Server.cfg BindIP: the local address of the listener and of every outgoing connection ("" none).</summary>
    public static string BindIP = string.Empty;
    public static string CommandLine = string.Empty;
    public static string ModuleDir = string.Empty;   // directory of the exe without the final '\'
    public static uint PublicIP;                     // network byte order (first octet low)
    public static string PublicIPText = string.Empty;
    public static int ProcessorCount;

    // Server.cfg "certification <ip> , <port>" and "certification_ip_bind <ip>"
    public static string CertificationIP = string.Empty;
    public static string CertificationBindIP = string.Empty;
    public static int CertificationPort;

    public static int MainThreadId;

    // BSDebug flag words (BSDBG_*), defaults 0x112 / 0x201
    public static uint DebugOptionDebuggerPresent;
    public static uint DebugOptionStandAlone;
    public static uint NetEngineDebugOptionDebuggerPresent;
    public static uint NetEngineDebugOptionStandAlone;
    public static bool DumpMsgPool;
    public static bool ReportConnectionLog;
    public static int MaxSendQueDepth = -1;
    public static bool PromptAtClose;
    // dw2B4: 1 reaches the certification server through a keep-alive target.
    public static bool CertificationKeepAlive;
    public static bool WritePerfLogToText;

    // Keys of the module's Server.cfg block that are not options above, with their value (the
    // first one of a key stays, like std::map::insert).
    public static readonly SortedDictionary<string, string> Extra = new(StringComparer.Ordinal);

    // g_dwSelfDivisionID: division of this server's body, stored for 0x200C.
    public static uint SelfDivisionId;

    // srand(GetTickCount()) / rand(): 0..0x7FFF.
    private static readonly Lock s_randomSync = new();
    private static Random s_random = new();
    public static void SeedRandom(int nSeed)
    {
        lock (s_randomSync)
            s_random = new Random(nSeed);
    }

    public static int Rand()
    {
        lock (s_randomSync)
            return s_random.Next(0x8000);
    }

    public static string? FindExtraValue(string key) => Extra.GetValueOrDefault(key);

    /// <summary>The option defaults Startup sets before Server.cfg is read.</summary>
    public static void SetOptionDefaults(bool bCertificationKeepAlive)
    {
        DebugOptionDebuggerPresent = 0x112;
        DebugOptionStandAlone = 0x201;
        DumpMsgPool = false;
        MaxSendQueDepth = -1;
        PromptAtClose = false;
        CertificationKeepAlive = bCertificationKeepAlive;
        WritePerfLogToText = false;
    }
}

// Versions of JMX_Library / JMX_ServerFramework the original modules were built on. Each keeps
// the behaviour of its version where it differs (see the C++ FRAMEWORK_2011.md and the
// FarmManager README).
public enum FrameworkVersion
{
    V2007,      // FarmManager (2007-06)
    V2008,      // GatewayServer, DownloadServer, MachineManager (2008-11)
    V2011_01,   // GlobalManager (2011-01): the 2011 framework with the January DB layer
    V2011_07,   // AgentServer (2011-07)
    V2011_08,   // SR_ShardManager (2011-08)
}
