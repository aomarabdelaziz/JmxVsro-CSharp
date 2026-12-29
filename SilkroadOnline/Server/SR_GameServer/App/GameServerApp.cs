using JmxVsro.BSNet.Security;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer;

/// <summary>
/// The application of SR_GameServer (CGameServer, GameServer.cpp): the game server of a shard. It
/// certifies, connects to the shard DB, loads the reference data with the game server's tables
/// and rules, builds the game and runs it on the main process. The original was built on the
/// August 2011 framework.
/// </summary>
/// <remarks>
/// Server.cfg keys of its block besides the framework's: see <c>Server.cfg.example</c> (read by
/// <see cref="GameConfig.Load"/> and <see cref="Game.Initialize"/>).
/// </remarks>
public sealed class GameServerApp : ServerApp
{
    /// <summary>GS_TASK_OVERLAP .. GS_TASK_OVERLAP_G: the overlap tasks of the DB jobs.</summary>
    public static readonly uint[] OverlapTaskIDs =
        [0x0100000A, 0x0100000B, 0x0100000C, 0x0100000D, 0x0100000E, 0x0100000F, 0x01000010];

    /// <summary>The number of overlap tasks (m_apOverlapTask[7]).</summary>
    public const int OverlapTaskCount = 7;

    // The offsets of the shard DB and log DB connection strings in the shard record (+0x24, +0x124).
    private const int ShardDbConnectOffset = 0x24;
    private const int LogDbConnectOffset = 0x124;
    private const int ConnectLength = 0x100;

    // The most distinct assert texts written to the fatal log (see RegisterMainProcessTask).
    private const int MaxLoggedAsserts = 1000;

    private EndlessLoopChecker? _loopChecker;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _loggedAsserts = new(StringComparer.Ordinal);

    public override string ModuleName => "SR_GameServer";

    protected override FrameworkVersion Framework => FrameworkVersion.V2011_08;

    /// <summary>The objects of the game server, once the tasks are registered.</summary>
    public GameServices? Services { get; private set; }

    /// <summary>The main process, once the tasks are registered.</summary>
    public GameMainProcess? MainProcess { get; private set; }

    /// <summary>
    /// CGameServer::CustomDump (slot 15): the object and record counts (<see cref="Game.DumpObjects"/>),
    /// on the main process's loop.
    /// </summary>
    public override void CustomDump()
    {
        if (MainProcess is not { } main)
            return;
        main.PostCommand(main.Game.DumpObjects);
    }

    /// <summary>
    /// CGameServer::OnFrameCommand (slot 16): the quest scripts are loaded again
    /// (<see cref="Quests.Engine.QuestManager.ResetScripts"/>), on the main process's loop.
    /// </summary>
    public override void OnFrameCommand()
    {
        if (MainProcess is not { } main)
            return;
        main.PostCommand(() => main.Game.Quests.ResetScripts());
    }

    /// <summary>The console name of the frame command (the quest script reload).</summary>
    protected override string? FrameCommandName => "reloadquests";

    /// <summary>The framework defaults with security mode 3 (as the other servers of the shard).</summary>
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = SecurityMode.Basic | SecurityMode.KeyExchange;
    }

    /// <summary>
    /// CGameServer::RegisterMainProcessTask: the exit and abort logs, then the main process and
    /// the seven overlap tasks of the DB jobs (one worker each) in their slots.
    /// </summary>
    /// <remarks>
    /// Deviation: the original pins the overlap tasks C..G to CPUs 2..3; the engine has no
    /// affinity, so the OS schedules them. Not in the original: a failed assert (BSAssertFail,
    /// which writes only a minidump there) goes to the fatal log as "BSAssertFail: ..." (each text
    /// once, at most 1000 texts), so a check that fails at startup or in play names itself.
    /// </remarks>
    protected override bool RegisterMainProcessTask()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => LogOnExit();
        ServerCommonDiagnostics.AssertHandler = where =>
        {
            if (_loggedAsserts.Count < MaxLoggedAsserts && _loggedAsserts.TryAdd(where, 0))
                Log.Printf(LogFlags.FatalToFile, "BSAssertFail: " + where);
        };
        NetEngine engine = Engine!;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode, ConnectAsMode = ShardDb.GameServerMode }, new ReferenceData { GameServerRules = true });
        Services = services;
        MainProcess = new GameMainProcess(services);

        if (!RegisterTask(engine, TaskMain, MainProcess))
            return false;
        MainProcess.MainTask = engine.GetProactor(TaskMain);
        for (int i = 0; i < OverlapTaskCount; ++i)
        {
            if (!RegisterTask(engine, OverlapTaskIDs[i], new ServerProcessOverlap()))
                return false;
            if (MainProcess.OverlapTasks[i] != null)
                Diagnostics.AssertFail("CGameServer::RegisterMainProcessTask: overlap slot " + i);
            MainProcess.OverlapTasks[i] = engine.GetProactor(OverlapTaskIDs[i]);
        }
        return true;
    }

    // Registers a task and starts one worker.
    private static bool RegisterTask(NetEngine engine, uint dwTaskID, ServiceObject job) =>
        engine.RegisterProactor(dwTaskID, job, null) && engine.StartProactorWorkers(dwTaskID, 1);

    /// <summary>CGameServer::LogOnExit: "OnExit() Called"; an exit while the loop checker runs is asserted.</summary>
    private void LogOnExit()
    {
        Log.AppendFatalLine("OnExit() Called");
        if (_loopChecker is { IsRunning: true })
            Diagnostics.AssertFail("CGameServer::LogOnExit: exit while running");
    }

    /// <summary>The shard DB and log DB connection strings of the shard record.</summary>
    public static (string Shard, string Log) GetDbConnectStrings(CertShard shard) =>
        (Ansi.GetFixedString(shard.Raw.AsSpan(ShardDbConnectOffset, ConnectLength)),
         Ansi.GetFixedString(shard.Raw.AsSpan(LogDbConnectOffset, ConnectLength)));

    /// <summary>
    /// CGameServer::OnLocalDataInitialized: the shard database, the reference tables, the instance
    /// tables, the game (InitGame); state 4 and the endless loop checker. Runs on the overlap task.
    /// </summary>
    protected override bool OnLocalDataInitialized()
    {
        GameServices services = Services!;
        ServerGlobals.SeedRandom(Environment.TickCount);
        CertShard? shard = ServerArch.SelfBody?.Shard;
        (string shardDb, string logDb) = shard != null ? GetDbConnectStrings(shard) : (string.Empty, string.Empty);
        if (!services.Db.Connect(shardDb, logDb))
        {
            Log.Printf(LogFlags.FatalToFile, "DB Connection Failed!");
            return false;
        }
        Log.Printf(LogFlags.Notify, "InitializeDB is Successful");
        if (!services.Db.RegisterRefTables(services.RefData))
        {
            Log.Printf(LogFlags.FatalToFile, "Failed To Load Reference Data");
            return false;
        }
        Log.Printf(LogFlags.Notify, "LoadReferenceData is Successful");
        if (!services.Db.RegisterInstanceTables())
        {
            Log.Printf(LogFlags.FatalToFile, "Failed To Setup Instance Data");
            return false;
        }
        Log.Printf(LogFlags.Notify, "SetupInstanceDataAccess is Successful");
        if (!MainProcess!.InitGame())
        {
            Log.Printf(LogFlags.FatalToFile, "Failed To Init Local Data");
            return false;
        }
        ReleaseLoadingMemory();
        SetServerState(4);
        Log.Printf(LogFlags.Notify, "InitializeLocalData() Succeeded!!!");
        GameMainProcess main = MainProcess;
        _loopChecker = new EndlessLoopChecker(() => main.LoopTick,
            line => Log.AppendTimestampedLine(EndlessLoopChecker.LogFileName, line));
        _loopChecker.Start();
        return true;
    }

    /// <summary>
    /// Not in the original: the rows read while loading are garbage once the data is built. One
    /// compacting collection gives the memory back ("memory after loading : ...", as the shard
    /// manager logs it).
    /// </summary>
    private static void ReleaseLoadingMemory()
    {
        long before = GC.GetTotalMemory(false);
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        long after = GC.GetTotalMemory(false);
        Log.Notify($"memory after loading : data {after >> 20} MB (was {before >> 20} MB with the loading garbage), process {Environment.WorkingSet >> 20} MB");
    }

    /// <summary>CGameServer::OnShutdown: the endless loop checker stops, the database disconnects.</summary>
    protected override bool OnShutdown()
    {
        _loopChecker?.Stop();
        Services?.Game.Shutdown();
        Services?.Db.Disconnect();
        return true;
    }
}
