using System.Globalization;
using System.Text;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.BSNet.Security;
using JmxVsro.ServerFramework;

namespace JmxVsro.GatewayServer;

// GatewayServer: the server the game client logs in through. It checks the client version
// (0x6100), sends the shard list (0x6101) and the notices (0x6104), certifies the account
// (0x6102) and hands the login to an AgentServer of the chosen shard. 2008 framework.
//
// Server.cfg keys of the module block besides the framework ones: LastFullVersion_<module>,
// AccountDBConfig, CertifyUserKey and IBUVQueueReserveCount, IBUVQueuePrepareRatio,
// IBUVCharacterSet (required), IBUVStringSize, IBUVFailureIPTolerance,
// IBUVFailureIPExpirySeconds. IBUVEnabled "0" (not in the original): a login without the image code,
// ImageTrans.dll is not needed.
public sealed class GatewayServerApp : ServerApp
{
    // The account database password the original inserts after "PWD=" of a division 2
    // AccountDBConfig (a fixed value compiled into its binary). Not part of the source: empty.
    private const string AccountDBPassword = "";

    private const int StateReady = 4;

    public override string ModuleName => "GatewayServer";

    // Up to 5000 sessions, 100 pending accepts, both security modes.
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.Flags = NetEngineFlags.Server | NetEngineFlags.Large | (NetEngineFlags)0x02;   // 0x13: bit 0x02 is unused here
        EngineConfig.AcceptCount = 100;
        EngineConfig.SecurityMode = SecurityMode.Basic | SecurityMode.KeyExchange;
    }

    // Connections per database (the 2008 library opened 30 for every pool): one per certifier process.
    private const int DBSessionCount = 30;

    // The main process, the 30 certifier processes and the IBUV process (1 thread each).
    protected override bool RegisterMainProcessTask() =>
        Engine!.RegisterProactor(TaskMain, new GatewayMainProcess(), null)
        && Engine.StartProactorWorkers(TaskMain, 1)
        && UserCertifier.InitProcessPool(Engine)
        && Engine.RegisterProactor(IBUVProcess.TaskIBUV, new IBUVProcess(), null)
        && Engine.StartProactorWorkers(IBUVProcess.TaskIBUV, 1);

    private static bool FailLoadModuleVersions()
    {
        Log.Printf(0x2000000, "cannot load module version data from DB");
        return false;
    }

    // InitDBAndModuleVersions: client versions of Server.cfg, databases, module versions,
    // privileged addresses, shards, download servers, notices, the IBUV process; state 4.
    protected override bool OnLocalDataInitialized()
    {
        ServerBody self = ServerArch.SelfBody!;
        foreach (CertModule module in ServerArch.Modules ?? [])
        {
            string? value = ServerGlobals.FindExtraValue($"LastFullVersion_{module.Name}");
            if (value == null)
                continue;
            uint dwVersion = (uint)ServerConfig.Atol(value);
            GatewayData.LastFullVersion.TryAdd(module.Name, dwVersion);
            Log.Printf(0, $"FullVersion Setup [{module.Name}] : Version [{(int)dwVersion}]");
        }

        if (!Database.InitEnvironment(self.Division?.DBConnect ?? string.Empty))
            return false;
        DBSessionMgr? connection = Database.CreateSession(DBSessionCount, null);
        if (connection == null)
        {
            Log.Printf(0x2000000, "cannot connect DB");
            return FailLoadModuleVersions();
        }
        Log.Printf(0, "DB Connected.");
        GatewayData.GatewayDB = connection;
        if (!ConnectAccountDB(self.DivisionId, connection, out bool bFatal))
            return bFatal ? false : FailLoadModuleVersions();

        List<ModuleVersionRecord> modules = [];
        List<ModuleVersionFile> files = [];
        if (!LoadRecords("select * from _ModuleVersion with (NOLOCK) where nValid = 1", modules))
        {
            Log.Printf(0x2000001, "cannot loading _ModuleVersion Table");
            return FailLoadModuleVersions();
        }
        if (!LoadRecords("select * from _ModuleVersionFile with (NOLOCK) where nValid = 1", files))
        {
            Log.Printf(0x2000001, "cannot loading _ModuleVersionFile Table");
            return FailLoadModuleVersions();
        }
        foreach (ModuleVersionRecord version in modules)
            Log.Printf(0, $"version : {version.Raw[5]}, {(int)version.Version}, {version.VersionText}");
        ModuleVersion.StoreAndIndexLists(files, modules);
        GatewayData.CollectFarmManagerAddrs();

        if (!LoadPrivilegedIPs())
        {
            Log.Printf(0x2000001, "cannot load _PrivilegedIP Table");
            return FailLoadModuleVersions();
        }

        ShardConditionManager.BuildMap();
        GatewayData.BuildDownloadServerList();
        if (!ArticleManager.ReloadFromDB())
            return false;
        ShardConditionManager.RefreshServiceType(0);
        // The monitor graph counters of the original window are not ported (GatewayData keeps
        // the session and certification time statistics).

        if (!GatewayData.IBUVEnabled)
            Log.Printf(LogFlags.Fatal, "IBUV: off (IBUVEnabled \"0\"), the login asks for no image code");
        else if (!InitIBUV())
            return false;
        SetServerState(StateReady);
        return true;
    }

    // The account database: division 2 with the compiled-in password, 1 and 11 from
    // AccountDBConfig, the others use the gateway database. bFatal: return false without the
    // "cannot load module version data" line (as the original).
    private static bool ConnectAccountDB(byte byDivision, DBSessionMgr connection, out bool bFatal)
    {
        bFatal = false;
        if (byDivision == 2)
        {
            string? config = ServerGlobals.FindExtraValue("AccountDBConfig");
            if (config == null)
            {
                Log.Printf(0x2000000, "AccountDBConfig required !!!");
                return false;
            }
            int nPos = config.IndexOf("PWD=;", StringComparison.Ordinal);
            if (nPos < 0)
            {
                Log.Printf(0x2000000, "invalid account db connection string !!!");
                bFatal = true;
                return false;
            }
            string connect = config[..(nPos + 4)] + AccountDBPassword + config[(nPos + 4)..];
            GatewayData.AccountDB = Database.CreateSession(DBSessionCount, connect);
            if (GatewayData.AccountDB == null)
            {
                // The configured string, without the inserted password.
                Log.Printf(0x2000000, $"cannot connect to account DB : {config}");
                return false;
            }
            Log.Printf(0, "Account DB Connected Successfully");
        }
        else if (byDivision == 1 || byDivision == 11)
        {
            string? config = ServerGlobals.FindExtraValue("AccountDBConfig");
            if (config == null)
            {
                Log.Printf(0x2000000, "need AccountDBConfig !!!");
                return false;
            }
            GatewayData.AccountDB = Database.CreateSession(DBSessionCount, config);
            if (GatewayData.AccountDB == null)
            {
                Log.Printf(0x2000000, $"cannot connect to DB : {config}");
                return false;
            }
            Log.Printf(0, $"successfully DB Connected : {config}");
        }
        else
        {
            GatewayData.AccountDB = connection;
        }
        return true;
    }

    // Rows of a query into records of their size (a zeroed row before each row).
    private static bool LoadRecords<T>(string sql, List<T> list) where T : PackedRecord, new()
    {
        int nSize = new T().Raw.Length;
        DBQuery query = new(GatewayData.GatewayDB, 0, nSize)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                T record = new();
                q.Buffer.AsSpan(q.BufferOffset, nSize).CopyTo(record.Raw);
                list.Add(record);
                return true;
            },
        };
        return query.ExecuteFormat(sql) >= 0;
    }

    // _PrivilegedIP rows {DWORD first, DWORD last}: the ranges into PrivilegedIPManager.
    private static bool LoadPrivilegedIPs()
    {
        DBQuery query = new(GatewayData.GatewayDB, 0, 8)
        {
            Param = 2,
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                uint dwFirst = row.ReadUInt32();
                uint dwLast = row.ReadUInt32();
                PrivilegedIPManager.Instance.AddRange(dwFirst, dwLast);
                return true;
            },
        };
        return query.ExecuteFormat("select * from _PrivilegedIP") >= 0;
    }

    // The IBUV settings of Server.cfg and the IBUV process. IBUVCharacterSet is required.
    private bool InitIBUV()
    {
        Log.Printf(0, "IBUV Initialization Start Now!");
        string? value = ServerGlobals.FindExtraValue("IBUVQueueReserveCount");
        uint dwReserveCount = value != null ? (uint)ServerConfig.Atol(value) : 20000;
        value = ServerGlobals.FindExtraValue("IBUVQueuePrepareRatio");
        float fPrepareRatio = value != null ? (float)Atof(value) : 0.05f;
        string? charSet = ServerGlobals.FindExtraValue("IBUVCharacterSet");
        if (charSet == null)
        {
            // "Huh! The image certification code was changed, check the settings!!!!" (Korean,
            // code page 949; the original also showed it in a message box captioned "image
            // certification initialisation error").
            Log.Printf(0x2000001, MissingCharSetText);
            return false;
        }
        value = ServerGlobals.FindExtraValue("IBUVStringSize");
        int nStringSize = value != null ? ServerConfig.Atol(value) : 6;
        Log.Printf(0x2000001, $"IBUV: StringSize: {nStringSize}, CharSet: {charSet}");
        ProcessTask? mainTask = Engine!.GetProactor(TaskMain);
        IBUVProcess? process = IBUVProcess.Instance;
        if (process == null || !process.Initialize(charSet, mainTask, dwReserveCount, fPrepareRatio, nStringSize))
        {
            Log.Printf(0x2000001, "Failed to initialize IBUV Process!!!");
            return false;
        }
        value = ServerGlobals.FindExtraValue("IBUVFailureIPTolerance");
        IBUVIPBlockMgr.Instance.FailureIPTolerance = value != null ? (uint)ServerConfig.Atol(value) : 0;
        value = ServerGlobals.FindExtraValue("IBUVFailureIPExpirySeconds");
        int nExpiry = value != null ? ServerConfig.Atol(value) : 0;
        IBUVIPBlockMgr.Instance.FailureExpirySeconds = nExpiry > 0 ? (uint)nExpiry : 0;
        Log.Printf(0, "IBUV Process Initialization Successfully Finished!");
        return true;
    }

    private static string MissingCharSetText => CodePage949().GetString(
    [
        0xC7, 0xEA, 0x21, 0x20, 0xC0, 0xCC, 0xB9, 0xCC, 0xC1, 0xF6, 0x20, 0xC0, 0xCE, 0xC1, 0xF5, 0x20,
        0xC4, 0xDA, 0xB5, 0xE5, 0x20, 0xBA, 0xAF, 0xB0, 0xE6, 0xB5, 0xC8, 0x20, 0xB3, 0xD1, 0xC0, 0xCC,
        0x20, 0xBF, 0xC3, 0xB6, 0xF3, 0xBF, 0xD4, 0xB4, 0xC2, 0xB5, 0xA5, 0x20, 0xBC, 0xBC, 0xC6, 0xC3,
        0xC8, 0xAE, 0xC0, 0xCE, 0xC7, 0xD8, 0xBA, 0xB8, 0xBB, 0xEF, 0x21, 0x21, 0x21, 0x21,
    ]);

    private static Encoding CodePage949()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(949);
    }

    // atof: the leading number of the text, 0 without one.
    public static double Atof(string text)
    {
        text = text.TrimStart();
        int nEnd = 0;
        while (nEnd < text.Length && (char.IsAsciiDigit(text[nEnd]) || text[nEnd] is '.' or '-' or '+' or 'e' or 'E'))
            ++nEnd;
        for (; nEnd > 0; --nEnd)
        {
            if (double.TryParse(text.AsSpan(0, nEnd), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return value;
        }
        return 0;
    }

    // vf12: frees the gateway data and closes the databases.
    protected override bool OnShutdown()
    {
        ShardConditionManager.DestroyAll();
        GatewayData.ClearDownloadServerList();
        ModuleVersion.FreeAllData();
        IBUVProcess.Instance?.Close();
        Database.DestroyAllSessions();
        return false;
    }
}
