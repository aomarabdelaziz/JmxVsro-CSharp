using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Billing;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer;

/// <summary>
/// The objects of one game server: what the original kept in singletons and globals (g_pShardDB,
/// g_pGameReferenceData, the GameConfig globals, g_pGame, ...). The application creates it before
/// the tasks are registered; the main process and every subsystem get it in their constructor.
/// The main process thread owns the world; nothing here is locked.
/// </summary>
public sealed class GameServices
{
    private GameMainProcess? _main;

    /// <summary>The shard DB in game server mode and the reference data with the game server rules.</summary>
    public GameServices(ShardDb db, ReferenceData refData)
    {
        Db = db;
        RefData = refData;
        Queries = new ShardDbQueries(db);
        LogQueries = new LogDbQueries(db);
        Log = new LogBuilder(() => LogQueries) { RefData = refData };
        Game = new Game(this);
        Log.FindObject = Game.FindObject;
        Enchant = new Items.Enchant.EnchantServices(this);
    }

    /// <summary>The shard DB (CShardDB, mode 2).</summary>
    public ShardDb Db { get; }
    /// <summary>The selects, calls and save statements on the shard DB (tests replace them).</summary>
    public IShardQueries Queries { get; set; }
    /// <summary>The statements of the log database (tests replace them).</summary>
    public ILogQueries LogQueries { get; set; }
    /// <summary>The builder of the log database rows (CLogBuilder).</summary>
    public LogBuilder Log { get; }
    /// <summary>
    /// The save of a player's data while it is in the world (CGObjPC::BackupData); the main process,
    /// null before it is created (nothing is saved then).
    /// </summary>
    public IPlayerSaver? Saver { get; set; }
    /// <summary>
    /// GameDBJob_Post (job, 1): posts a storage job to the second overlap task; the main process,
    /// tests run the job by hand. Null: nothing is posted (the update answers 0x1811).
    /// </summary>
    public Func<Items.StorageJob, bool>? StorageJobPoster { get; set; }

    /// <summary>The reference data (CReferenceData, g_pGameReferenceData).</summary>
    public ReferenceData RefData { get; }
    /// <summary>The settings of the SR_GameServer block of Server.cfg.</summary>
    public GameConfig Config { get; } = new();
    /// <summary>The GM levels of the IP groups (CGMLevelManager).</summary>
    public GMLevelManager GMLevels { get; set; } = new();
    /// <summary>The hours of the meter rate (MeterRateConfig_GetStatic).</summary>
    public MeterRateConfig MeterRate { get; } = new();
    /// <summary>g_pCgiCallForMuiltiFarmMgr: the billing pages of the multi farm manager (the silk of the players).</summary>
    public CgiCallForMultiFarmManager Billing { get; } = new();
    /// <summary>The game (CGame, CMainProcess + 0x400D0): the world, its objects and timers.</summary>
    public Game Game { get; }
    /// <summary>The rolls, parameters and job posts of the enchantments (tests replace the members).</summary>
    public Items.Enchant.EnchantServices Enchant { get; }

    /// <summary>The lobby of the main process (CLobby, CMainProcess + 0x423B0), null before the main process made it.</summary>
    public Login.Lobby? Lobby { get; set; }

    /// <summary>The main process (set once it is created).</summary>
    public GameMainProcess Main
    {
        get => _main ?? throw new InvalidOperationException("no main process");
        set => _main = value;
    }

    /// <summary>True once <see cref="Main"/> is set.</summary>
    public bool HasMain => _main != null;
}

/// <summary>The save of a player's data in the world (CGObjPC::BackupData, slot 157).</summary>
public interface IPlayerSaver
{
    /// <summary>
    /// CGObjPC::BackupData (<paramref name="nMask"/>, 0): the ExpOffset check, then a save job of
    /// the parts (<see cref="PlayerCharacter.SaveParts"/>); false when there is nothing to save or
    /// it is not posted.
    /// </summary>
    bool Backup(PlayerCharacter player, int nMask);
}
