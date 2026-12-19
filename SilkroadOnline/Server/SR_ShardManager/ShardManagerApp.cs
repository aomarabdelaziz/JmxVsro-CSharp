using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Maintenance;

namespace OpenVSRO.ShardManager;

/// <summary>
/// The application of SR_ShardManager (CShardManager, ShardManager.cpp): the manager of one
/// shard. It keeps the accounts and characters of the shard's users, leads the login from the
/// agent server to a game server, and owns the shard-wide state (guilds, alliances, parties,
/// messenger, training camps, game worlds, siege fortresses, schedules) for the game servers of
/// the shard. The original was built on the August 2011 framework.
/// </summary>
/// <remarks>
/// Server.cfg keys of its block besides the framework's: see <c>Server.cfg.example</c>
/// (read by <see cref="ShardMainProcess.LoadLocaleConfig"/>).
/// </remarks>
public sealed class ShardManagerApp : ServerApp
{
    /// <summary>The shard overlap task (DB and admin query jobs).</summary>
    public const uint TaskShardOverlap = 0x0100000A;
    /// <summary>The shard maintainer task.</summary>
    public const uint TaskShardMaintainer = 0x0100000C;
    /// <summary>The crest uploader task.</summary>
    public const uint TaskCrestUploader = 0x0100000D;
    /// <summary>The one-by-one processor task.</summary>
    public const uint TaskOneByOne = 0x0100000E;
    /// <summary>The multi-farm billing checker task (registered here, started by InitGameWorld).</summary>
    public const uint TaskMultifarmBilling = ShardMainProcess.TaskMultifarmBilling;

    // The offsets of the shard DB and log DB connection strings in the shard record (+0x24, +0x124).
    private const int ShardDbConnectOffset = 0x24;
    private const int LogDbConnectOffset = 0x124;
    private const int ConnectLength = 0x100;

    private Thread? _watchdog;
    private volatile bool _watchdogRun;

    public override string ModuleName => "SR_ShardManager";

    protected override FrameworkVersion Framework => FrameworkVersion.V2011_08;

    /// <summary>The objects of the shard, once the tasks are registered.</summary>
    public ShardServices? Services { get; private set; }

    /// <summary>The main process, once the tasks are registered.</summary>
    public ShardMainProcess? MainProcess { get; private set; }

    /// <summary>vf03 (0x40b5e0): the framework defaults with security mode 3.</summary>
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = SecurityMode.Basic | SecurityMode.KeyExchange;
    }

    /// <summary>
    /// vf07 (0x40b610): the exit log, then the tasks: main process, the shard overlap task, the
    /// shard maintainer, the crest uploader, the one-by-one processor (one worker each) and the
    /// multi-farm billing checker (registered only; InitGameWorld starts it). The framework's own
    /// overlap task (0x01000001) is registered before, as in the original.
    /// </summary>
    protected override bool RegisterMainProcessTask()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log.AppendFatalLine("OnExit() Called");
        NetEngine engine = Engine!;
        ShardServices services = new(new ShardDb(), new ReferenceData());
        Services = services;
        MainProcess = new ShardMainProcess(services);

        if (!RegisterTask(engine, TaskMain, MainProcess))
            return false;
        if (!RegisterTask(engine, TaskShardOverlap, new ServerProcessOverlap()))
            return false;
        MainProcess.OverlapProcessTask = engine.GetProactor(TaskShardOverlap);
        if (MainProcess.OverlapProcessTask == null)
            Diagnostics.AssertFail("CShardManager::RegisterMainProcessTask: overlap task");
        if (!RegisterTask(engine, TaskShardMaintainer, services.Maintainer))
            return false;
        if (!RegisterTask(engine, TaskCrestUploader, services.CrestUploader))
            return false;
        MainProcess.CrestUploaderTask = engine.GetProactor(TaskCrestUploader);
        if (!RegisterTask(engine, TaskOneByOne, services.OneByOne))
            return false;
        return engine.RegisterProactor(TaskMultifarmBilling, services.BillingChecker, null);
    }

    // Registers a task and starts one worker.
    private static bool RegisterTask(NetEngine engine, uint dwTaskID, ServiceObject job) =>
        engine.RegisterProactor(dwTaskID, job, null) && engine.StartProactorWorkers(dwTaskID, 1);

    /// <summary>The shard DB and log DB connection strings of the shard record.</summary>
    public static (string Shard, string Log) GetDbConnectStrings(CertShard shard) =>
        (Ansi.GetFixedString(shard.Raw.AsSpan(ShardDbConnectOffset, ConnectLength)),
         Ansi.GetFixedString(shard.Raw.AsSpan(LogDbConnectOffset, ConnectLength)));

    /// <summary>
    /// vf11 (0x40b870): the shard database, the reference and instance tables, the game worlds,
    /// the GM levels, the guilds, the training camps, the associations, the main process' game
    /// world initialisation (its result is not checked), the deleted characters, the watchdog;
    /// state 4. Runs on the overlap task.
    /// </summary>
    protected override bool OnLocalDataInitialized()
    {
        ShardServices services = Services!;
        CertShard? shard = ServerArch.SelfBody?.Shard;
        (string shardDb, string logDb) = shard != null ? GetDbConnectStrings(shard) : (string.Empty, string.Empty);
        if (!services.Db.Connect(shardDb, logDb))
        {
            Log.Printf(LogFlags.Fatal, "DB Connection Failed!");
            return false;
        }
        if (!services.Db.RegisterRefTables(services.RefData))
            return false;
        if (!services.Db.RegisterInstanceTables())
            return false;
        if (!services.GameWorlds.DBInitialize())
        {
            Log.Printf(LogFlags.FatalToFile, "Initialize GameWorld Failed!!");
            return false;
        }
        services.GMLevels.Init();
        services.Guilds.Load();
        services.TrainingCamps.Load();
        services.Reputation.LoadAssociations();
        MainProcess!.InitGameWorld();
        services.Maintainer.LoadDeletedChars();
        CrestUploader.IsCrestFtpEnabled(MainProcess.ShardInfo);
        StartWatchdog();
        ReleaseLoadingMemory();
        SetServerState(4);
        return true;
    }

    /// <summary>
    /// Not in the original: the rows read while loading (the reference tables, guilds, camps) are
    /// garbage once the data is built, but the GC keeps the memory it grew to. One compacting
    /// collection (the large object heap included) gives it back to the system; the data size
    /// before and after is logged ("memory after loading : ...").
    /// </summary>
    private static void ReleaseLoadingMemory()
    {
        long before = GC.GetTotalMemory(false);
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        long after = GC.GetTotalMemory(false);
        long process = Environment.WorkingSet;
        Log.Notify($"memory after loading : data {after >> 20} MB (was {before >> 20} MB with the loading garbage), process {process >> 20} MB");
    }

    /// <summary>vf12 (0x40b9b0): the guild and training camp managers, the database, the watchdog.</summary>
    protected override bool OnShutdown()
    {
        if (Services is { } services)
        {
            services.Guilds.Clear();
            services.TrainingCamps.Clear();
            services.Db.Disconnect();
        }
        _watchdogRun = false;
        _watchdog = null;
        return true;
    }

    /// <summary>
    /// vf17 (0x40b540, the commands of the server window): reserved 0 reloads the suspected user
    /// list (command 0 register, 1 unregister, 2 log). Runs on the main process thread (the
    /// original called it from the window thread).
    /// </summary>
    public void OnSuspectedUserCommand(uint dwReserved, uint dwCommand)
    {
        if (dwReserved == 0)
            MainProcess?.PostToProcess(() => MainProcess.LoadSuspectedUsers(dwCommand));
    }

    // -------------------------------------------------------------------------------------------
    // Watchdog

    /// <summary>CShardManager::StartWatchdogThread (0x40b4b0): the watchdog at priority below normal.</summary>
    private void StartWatchdog()
    {
        _watchdogRun = true;
        _watchdog = new Thread(WatchdogThread) { IsBackground = true, Name = "ShardWatchdog", Priority = ThreadPriority.BelowNormal };
        _watchdog.Start();
    }

    /// <summary>
    /// 0x40b420: every 10 ms checks the main process' loop tick and asserts (at most every 10 s)
    /// when the loop has not turned for more than 10 s.
    /// </summary>
    private void WatchdogThread()
    {
        uint dwLastAssert = 0;
        while (_watchdogRun)
        {
            ShardMainProcess? main = MainProcess;
            if (main == null)
                Diagnostics.AssertFail("CShardManager::WatchdogThread: no main process");
            uint dwTick = main?.LoopTick ?? 0;
            if (dwTick != 0)
            {
                uint dwNow = (uint)Environment.TickCount64;
                int nDiff = (int)(dwNow - dwTick);
                if ((nDiff == int.MinValue || Math.Abs(nDiff) > 10000) && dwNow - dwLastAssert > 10000)
                {
                    Diagnostics.AssertFail("CShardManager::WatchdogThread: the main loop has not turned for 10 s");
                    dwLastAssert = (uint)Environment.TickCount64;
                }
            }
            Thread.Sleep(10);
        }
    }
}
