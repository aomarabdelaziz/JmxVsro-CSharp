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
        Game = new Game(this);
    }

    /// <summary>The shard DB (CShardDB, mode 2).</summary>
    public ShardDb Db { get; }
    /// <summary>The reference data (CReferenceData, g_pGameReferenceData).</summary>
    public ReferenceData RefData { get; }
    /// <summary>The settings of the SR_GameServer block of Server.cfg.</summary>
    public GameConfig Config { get; } = new();
    /// <summary>The GM levels of the IP groups (CGMLevelManager).</summary>
    public GMLevelManager GMLevels { get; } = new();
    /// <summary>The hours of the meter rate (MeterRateConfig_GetStatic).</summary>
    public MeterRateConfig MeterRate { get; } = new();
    /// <summary>The game (CGame, CMainProcess + 0x400D0): the world, its objects and timers.</summary>
    public Game Game { get; }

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
