using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ShardManager.Arena;
using JmxVsro.ServerCommon.Billing;
using JmxVsro.ShardManager.Billing;
using JmxVsro.ShardManager.Events;
using JmxVsro.ShardManager.Guilds;
using JmxVsro.ShardManager.Maintenance;
using JmxVsro.ShardManager.Messenger;
using JmxVsro.ShardManager.Parties;
using JmxVsro.ShardManager.Schedules;
using JmxVsro.ShardManager.Siege;
using JmxVsro.ShardManager.Temples;
using JmxVsro.ShardManager.TrainingCamps;
using JmxVsro.ShardManager.Transactions;
using JmxVsro.ShardManager.Users;
using JmxVsro.ShardManager.Votes;
using JmxVsro.ShardManager.Worlds;

namespace JmxVsro.ShardManager;

/// <summary>
/// The objects of one shard manager: what the original kept in singletons (g_pShardDB,
/// g_pClientManager, g_pGuildManager, g_pPartyManager, ...). The application creates it before
/// the tasks are registered; the main process and every subsystem get it in their constructor.
/// The main process thread owns the state; the subsystems are only called from it (the tasks of
/// the maintainer, the crest uploader and the one-by-one processor talk to it by messages).
/// </summary>
public sealed class ShardServices
{
    private ShardMainProcess? _main;

    /// <summary>The shard DB (g_pShardDB) and the reference data it loads.</summary>
    public ShardServices(ShardDb db, ReferenceData refData)
    {
        Db = db;
        RefData = refData;
        GMLevels = new GMLevelManager();
        Users = new ClientManager(this);
        GameWorlds = new GameWorldManager(this);
        Transactions = new TransactionManager();
        CallUsers = new CallUserManager(this);
        Guilds = new GuildManager(this);
        TrainingCamps = new TrainingCampManager(this);
        Messenger = new MessengerManager(this);
        Parties = new PartyManager(this);
        Votes = new VoteManager(this);
        Reputation = new AssociationReputationManager(this);
        SiegeFortresses = new SiegeFortressManager(this);
        ServerEvents = new ServerEventManager(this);
        Schedules = new ShardScheduleManager(this);
        ScheduleExecutor = new ShardScheduleExecutor(this);
        FlagWorlds = new FlagWorldManager(this);
        BattleArenas = new BattleArenaManager(this);
        Temples = new ShardTempleGate(this);
        Maintainer = new ShardMaintainer(this);
        CrestUploader = new CrestUploader(this);
        OneByOne = new OneByOneProcessor(this);
        BillingWeb = new CgiCallForMultiFarmManager();
        BillingChecker = new MultifarmBillingChecker(BillingWeb);
    }

    /// <summary>The main process (set once it is created).</summary>
    public ShardMainProcess Main
    {
        get => _main ?? throw new InvalidOperationException("no main process");
        set => _main = value;
    }

    /// <summary>True once <see cref="Main"/> is set.</summary>
    public bool HasMain => _main != null;

    // ---- data -----------------------------------------------------------------------------------
    /// <summary>The shard DB (CShardDB, g_pShardDB).</summary>
    public ShardDb Db { get; }
    /// <summary>The reference data (CReferenceData).</summary>
    public ReferenceData RefData { get; }
    /// <summary>The GM levels of the IP groups (CGMLevelManager, g_pGMLevelManager).</summary>
    public GMLevelManager GMLevels { get; }
    /// <summary>The hours of the meter rate (MeterRateConfig_GetStatic).</summary>
    public MeterRateConfig MeterRate { get; } = new();

    // ---- core (wave 2) --------------------------------------------------------------------------
    /// <summary>The users (CClientManager).</summary>
    public ClientManager Users { get; }
    /// <summary>The game worlds (CGameWorldMgr).</summary>
    public GameWorldManager GameWorlds { get; }
    /// <summary>The transactions (COverlappedJobMgr).</summary>
    public TransactionManager Transactions { get; }
    /// <summary>The call user requests (CCallUserMgr).</summary>
    public CallUserManager CallUsers { get; }
    /// <summary>The billing web of a multi-farm setup (CCgiCallForMuiltiFarmMgr).</summary>
    public CgiCallForMultiFarmManager BillingWeb { get; }
    /// <summary>The task of task ID 0x01000010 (CMultifarmBillingServerActivatedChecker).</summary>
    public MultifarmBillingChecker BillingChecker { get; }

    // ---- subsystems (wave 3) --------------------------------------------------------------------
    /// <summary>CGuildManager (Guild.cpp).</summary>
    public GuildManager Guilds { get; }
    /// <summary>CTrainingCampManager (TrainingCamp.cpp).</summary>
    public TrainingCampManager TrainingCamps { get; }
    /// <summary>CMessengerMgr (Messenger.cpp).</summary>
    public MessengerManager Messenger { get; }
    /// <summary>CPartyManager (PartyManager.cpp).</summary>
    public PartyManager Parties { get; }
    /// <summary>CVoteManager (Vote.cpp).</summary>
    public VoteManager Votes { get; }
    /// <summary>CAssociationReputationMgr (AssociationReputation.cpp).</summary>
    public AssociationReputationManager Reputation { get; }
    /// <summary>CSiegeFortressMgr (SiegeFortress.cpp).</summary>
    public SiegeFortressManager SiegeFortresses { get; }
    /// <summary>CServerEventMgr (ServerEventMgr.cpp).</summary>
    public ServerEventManager ServerEvents { get; }
    /// <summary>CShard_ScheduleManager g_ShardScheduleManager (ShardSchedule.cpp).</summary>
    public ShardScheduleManager Schedules { get; }
    /// <summary>CShard_ScheduleExecutor g_ShardScheduleExecutor (ShardScheduleJob.cpp).</summary>
    public ShardScheduleExecutor ScheduleExecutor { get; }
    /// <summary>CFlagWorldMgr (FlagWorld.cpp).</summary>
    public FlagWorldManager FlagWorlds { get; }
    /// <summary>CBattleArenaMgr (BattleArena.cpp).</summary>
    public BattleArenaManager BattleArenas { get; }
    /// <summary>The temple gates (ShardTempleGate.cpp).</summary>
    public ShardTempleGate Temples { get; }
    /// <summary>CShardMaintainer, task 0x0100000C (ShardMaintainer.cpp).</summary>
    public ShardMaintainer Maintainer { get; }
    /// <summary>CCrestUploader, task 0x0100000D (CrestUploader.cpp).</summary>
    public CrestUploader CrestUploader { get; }
    /// <summary>COneByOneProcessor, task 0x0100000E (OneByOneProcessor.cpp).</summary>
    public OneByOneProcessor OneByOne { get; }
}
