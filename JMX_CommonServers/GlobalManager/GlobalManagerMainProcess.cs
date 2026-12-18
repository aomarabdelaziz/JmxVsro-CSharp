using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Billing;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.GlobalManager.Punishments;
using OpenVSRO.GlobalManager.Slave;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.GlobalManager.Validation;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

/// <summary>
/// The GlobalManager's main process (task <see cref="ServerApp.TaskMain"/>).
/// </summary>
/// <remarks>
/// It owns the division's state and handles the requests of the other servers; the handlers are
/// split by topic into partial files:
/// <list type="bullet">
/// <item><c>.Users.cs</c>: logins and logouts of the AgentServers, login checks, failed validations.</item>
/// <item><c>.Shards.cs</c>: character names and changes, punishments, broadcasts, module versions, silk history.</item>
/// <item><c>.Billing.cs</c>: billing requests.</item>
/// <item><c>.Timers.cs</c>: the periodic work and the daily play time reset.</item>
/// </list>
/// Messages without a handler here go to the service manager (the SMC side).
/// </remarks>
public sealed partial class GlobalManagerMainProcess : ServerProcessMain
{
    private readonly GlobalManagerOptions _options;
    private readonly GlobalManagerSlave _slave;

    public GlobalManagerMainProcess(GlobalManagerOptions options, GlobalManagerSlave slave)
    {
        _options = options;
        _slave = slave;
        Users = new ContentUserRegistry(options.MaxUsersPerAddress, SavePlayTime);
        Punishments = new PunishmentManager(RelayToShardOfUser);
        Validation = new ValidationFailureTracker(options.ValidationPolicies, PunishAutomatically);
        Current = this;
    }

    /// <summary>
    /// The running main process. Used by the service manager, which does not get its
    /// dependencies passed in yet (refactor phase 2), and by the module window.
    /// </summary>
    public static GlobalManagerMainProcess? Current { get; private set; }

    public ContentUserRegistry Users { get; }
    public PunishmentManager Punishments { get; }
    public ValidationFailureTracker Validation { get; }
    public ServiceManagerProcess SM { get; } = new();
    public IBillingManager Billing { get; private set; } = new DummyBillingManager();
    public BillingSettings BillingSettings { get; private set; } = new(0, "127.0.0.1", 18810, 0x2000);

    protected override string RuntimeClassName => "CGlobalManagerMainProcess";

    // ---------------------------------------------------------------------------------------
    // Life cycle

    /// <summary>The base initialisation, then the billing manager (billing.ini), which must start.</summary>
    public override bool Initialize(ProcessTask owner, object? param)
    {
        if (!base.Initialize(owner, param))
            return false;
        CreateBillingManager();
        if (!Billing.Start())
        {
            Log.Fatal("BillingMgr- Failed to Start Service!");
            return false;
        }
        Log.Notify("BillingMgr- Service Initialized!");
        return true;
    }

    public override void SignalStop()
    {
        Billing.Stop();
        Log.Notify("BillingMgr- Service Terminated!");
        Billing.Dispose();
        Log.Notify("BillingMgr- Destroyed!");
        base.SignalStop();
    }

    private void CreateBillingManager()
    {
        BillingSettings = BillingSettings.Load();
        Log.Notify(BillingSettings.Type != 0
            ? $"BILLING SERVER[type: {BillingSettings.Type}, ip: {BillingSettings.Address}, port: {BillingSettings.Port}]"
            : "BILLING SERVER[dummy]");
        Billing = BillingSettings.CreateManager(() => new StandardBillingManager(this, Users));
        if (!Billing.Initialize(BillingSettings))
        {
            Log.Fatal("BillingMgr- Initialization Failure!");
            return;
        }
        Log.Notify("BillingMgr- Created!");
    }

    // ---------------------------------------------------------------------------------------
    // Handlers

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();

        // Users (.Users.cs)
        HandleRelayedPacket(GlobalOpcodes.UserCheckReq, OnUserCheck);
        HandleRelayedPacket(GlobalOpcodes.UserLoginReq, OnUserLogin);
        RegisterHandler(GlobalOpcodes.UserLogoutReq, (_, relayId, _, massive) => OnUsersLogout(massive!, relayId));
        RegisterHandler(GlobalOpcodes.ShardUsersReq, (_, relayId, _, massive) => OnShardUsers(massive, relayId));
        HandlePacket(GlobalOpcodes.PlayTimeRestart, OnPlayTimeRestart);
        HandleRelayedPacket(GlobalOpcodes.ValidationFailedReq, OnValidationFailed);
        HandleRelayedPacket(GlobalOpcodes.ValidationPassedReq, OnValidationPassed);

        // Shards (.Shards.cs)
        HandleRelayedPacket(GlobalOpcodes.CheckCharNameReq, OnCheckCharName);
        HandleRelayedPacket(GlobalOpcodes.CharCreateReq, (msg, relayId) => OnCharacterChanged(msg, relayId, CharacterChange.Created));
        HandleRelayedPacket(GlobalOpcodes.CharDeleteReq, (msg, relayId) => OnCharacterChanged(msg, relayId, CharacterChange.Deleted));
        HandleRelayedPacket(GlobalOpcodes.CharRenameReq, (msg, relayId) => OnCharacterChanged(msg, relayId, CharacterChange.Renamed));
        HandleRelayedPacket(GlobalOpcodes.PunishmentReq, OnPunishmentQuery);
        HandlePacket(GlobalOpcodes.BroadcastToShards, OnBroadcastToShards);
        HandlePacket(GlobalOpcodes.ModuleVersionReq, OnModuleVersionRequest);
        HandlePacket(GlobalOpcodes.SilkHistoryReq, OnSilkHistoryRequest);
        HandlePacket(GlobalOpcodes.SilkHistoryParam, OnSilkHistoryParam);

        // Billing (.Billing.cs)
        HandleRelayedPacket(GlobalOpcodes.BillingInfoReq, OnBillingInfoRequest);
        HandleRelayedPacket(GlobalOpcodes.BillingEventReq, OnBillingEvent);
        HandlePacket(GlobalOpcodes.BillingEndedAck, OnBillingEnded);

        // Answers that need nothing
        foreach (ushort opcode in GlobalOpcodes.Ignored)
            HandlePacket(opcode, _ => { });
        foreach (ushort opcode in GlobalOpcodes.Skipped)
            HandlePacket(opcode, msg => msg.SkipRemaining());

        SM.Init(Owner);
        RegisterTimers();
    }

    protected override void OnUnhandledMsg(Msg? msg, uint relayId, uint context, MassiveMsg? massive)
    {
        if (!SM.Dispatch(msg, massive, relayId, context))
            base.OnUnhandledMsg(msg, relayId, context, massive);
    }

    protected override void OnRelayFailed(ushort opcode, uint context)
    {
        switch (opcode)
        {
            case 0x6318:
            case 0x6902:
            case 0x6903:
            case 0x6905:
            case 0x6A00:
            case 0xA317:
            case 0xA902:
                return;
            case GlobalOpcodes.ValidationFailedAck:
            case GlobalOpcodes.ValidationPassedAck:
                Log.Warning($"IBUV Ack[{opcode}] Relay failed!");
                return;
        }
        SM.OnRelayFailed(opcode, context);
    }

    // ---------------------------------------------------------------------------------------
    // Cords, bodies and sessions

    /// <summary>
    /// State 5 when every cord of this server is up, else 4. A FarmManager coming up starts the
    /// play time reset when the last one was not today.
    /// </summary>
    protected override void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
        if (ServerArch.SelfBody is not { } self)
            return;
        bool farmManager = peer?.Module == ServerArch.FindModuleByName("FarmManager");
        bool allUp = true;
        foreach (ServerCord c in ServerArch.CollectCordsForBody(self.Id))
        {
            if (!IsUp(c))
            {
                allUp = false;
                break;
            }
            // As the original: checked for every cord that is up before the first that is not.
            if (farmManager && IsPlayTimeResetDue())
                OnPlayTimeResetTimer(TimerShardUser);
        }
        ServerArch.SetBodyStateAndBroadcast(allUp ? 5 : 4, self.Id, 0);
    }

    protected override void OnCordClosed(ServerCord cord, ServerBody? peer)
    {
        if (ServerArch.SelfBody is not { } self)
            return;
        bool allUp = ServerArch.CollectCordsForBody(self.Id).All(IsUp);
        ServerArch.SetBodyStateAndBroadcast(allUp ? 5 : 4, self.Id, 0);
        SM.OnCordClosed();
    }

    private static bool IsUp(ServerCord cord) => cord.Status is 2 or 3;

    /// <summary>An AgentServer that leaves service takes its users with it.</summary>
    protected override void OnServerBodyStateChanged(ServerBody body, int oldState)
    {
        if (body.Module != ServerArch.FindModuleByName("AgentServer") || oldState != 5 || body.State == 5)
            return;
        int users = Users.UnregisterByAgent(body.Id);
        Log.Printf(Log.FatalToFileFlags, $"agent server is broken !!. all associated user is unregistered : {users}");
    }

    protected override void OnSessionClosed(uint sessionId) => SM.OnSessionClosed(sessionId);

    protected override void OnFileDone(uint sessionId, uint param) => SM.OnFileDone(sessionId);

    protected override void OnFileFailed(uint sessionId) => SM.OnFileFailed();

    // ---------------------------------------------------------------------------------------
    // Shared

    /// <summary>Queues a job (0x6319) for the slave thread.</summary>
    public void PostToSlave(Msg job) => _slave.Post(job);

    /// <summary>Reloads the franchise addresses (SK_gamebang_ip); their number, -1 when the query fails.</summary>
    public int ReloadFranchiseAddresses()
    {
        List<(uint IP, short Capacity)>? addresses = FranchiseAddressQuery.Load(GmDB.Account);
        if (addresses is null)
            return -1;
        Users.ApplyFranchiseAddresses(addresses);
        return addresses.Count;
    }

    // A logged-out user with a play time count: its play time goes to the account DB.
    private void SavePlayTime(ContentUser user)
    {
        if (user.PlayTime.IsCounting)
            SendOverlapJob(SavePlayTimeJob.Create(Owner, user.JID, (ushort)user.PlayTime.TotalSeconds), null);
    }

    // A message to the shard manager of a logged-in user (punishment notices).
    private void RelayToShardOfUser(uint jid, Msg msg)
    {
        if (Users.Find(jid) is { } user && ServerArch.FindShard(user.ShardId) is { } shard)
            RelayMsgToBody(msg, shard.ManagerId, 0, 0, 0);
    }

    private bool PunishAutomatically(string account, ValidationPolicy policy) =>
        SM.RegisterAutomatedPunishment(account, _options.AutomatedPunisher, policy.Guide, policy.Description, policy.BlockTimeMinutes);
}
