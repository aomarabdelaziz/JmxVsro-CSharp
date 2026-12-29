using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.BSNet.Security;
using JmxVsro.GlobalManager.Jobs;
using JmxVsro.GlobalManager.Jobs.Smc;
using JmxVsro.GlobalManager.Slave;
using JmxVsro.ServerFramework;

namespace JmxVsro.GlobalManager;

/// <summary>
/// The GlobalManager: the central server of a division.
/// </summary>
/// <remarks>
/// It certifies the division's servers, keeps the logged-in users, runs the service manager for
/// the SMC, the punishments, the failed-validation counts, billing and the silk history. The
/// original was built on the January 2011 framework.
/// <para>
/// Server.cfg keys of its block besides the framework's: see <see cref="GlobalManagerOptions"/>.
/// </para>
/// </remarks>
public sealed class GlobalManagerApp : ServerApp
{
    private const int StateReady = 4;

    // The account DB password the original inserts after "PWD=" of a division 2 AccountDBConfig
    // (a value compiled into its binary). Not part of the source: empty.
    private const string Division2AccountPassword = "";

    /// <summary>Connections per database (GlobalManager 0x4c8590).</summary>
    private const int DBSessionCount = 4;

    public override string ModuleName => "GlobalManager";

    /// <summary>Server.cfg settings; read when the tasks are registered (Server.cfg is loaded by then).</summary>
    public GlobalManagerOptions Options { get; private set; } = new();

    /// <summary>The main process, once the tasks are registered.</summary>
    public GlobalManagerMainProcess? MainProcess { get; private set; }

    /// <summary>The framework defaults with both security modes.</summary>
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = SecurityMode.Basic | SecurityMode.KeyExchange;
    }

    /// <summary>The main process and the slave (silk history), one thread each.</summary>
    protected override bool RegisterMainProcessTask()
    {
        Options = GlobalManagerOptions.FromServerConfig();
        GlobalManagerSlave slave = new(() => MainProcess);
        MainProcess = new GlobalManagerMainProcess(Options, slave);
        return Engine!.RegisterProactor(TaskMain, MainProcess, null)
            && Engine.StartProactorWorkers(TaskMain, 1)
            && Engine.RegisterProactor(GlobalManagerSlave.TaskSlave, slave, null)
            && Engine.StartProactorWorkers(GlobalManagerSlave.TaskSlave, 1);
    }

    /// <summary>
    /// After the certification: the databases, the security descriptions, the franchise
    /// addresses and the punishments; then state 4, 0x631C {division} to the parent, and the time
    /// of the last play time reset.
    /// </summary>
    protected override bool OnLocalDataInitialized()
    {
        ServerBody self = ServerArch.SelfBody!;
        GlobalManagerMainProcess main = MainProcess!;
        if (!OpenDatabases(self))
            return false;

        if (!SecurityRecords.LoadAndApply(GmDB.Default, 0, replace: false))
        {
            Log.Fatal("security description data loading failed....");
            return false;
        }
        if (GmDB.Account is not null)
            main.ReloadFranchiseAddresses();
        if (main.Punishments.Load(GmDB.Account))
            main.StartPunishmentTimer();
        else
            Log.Fatal("Cannot get punishment information");

        SetServerState(StateReady);
        ServerArch.NotifyBodies.Remove(self.ParentId);
        Msg divisionNotify = new Msg(GlobalOpcodes.DivisionNotify).WriteByte(self.DivisionId);
        if (!main.RelayMsgToBody(divisionNotify, self.ParentId, 0, 0, 0))
            Log.Printf(Log.FatalToFileFlags, "It was Failed to Initialize the Silk History Loadbalancer...");

        if (!LoadLastPlayTimeReset(main))
        {
            Log.Fatal("MeterRateSytem data loading failed....");
            return false;
        }
        return true;
    }

    protected override bool OnShutdown()
    {
        Database.DestroySession(GmDB.Default);
        MainProcess?.Users.Clear();
        return true;
    }

    // ---------------------------------------------------------------------------------------

    /// <summary>The division DB, then the account and silk DBs (each falls back to the one before).</summary>
    private bool OpenDatabases(ServerBody self)
    {
        if (!Database.InitEnvironment(self.Division?.DBConnect ?? string.Empty))
        {
            Log.Fatal("Failed to initialize db");
            return false;
        }
        Log.Notify("Successfully DB Initialized!");
        GmDB.Default = Database.CreateSession(DBSessionCount, null);
        if (GmDB.Default is null)
        {
            Log.Fatal("Can't connect to account DB");
            return false;
        }
        // Logged at the fatal level by the original, so it stands out.
        Log.Fatal(Options.MaxUsersPerAddress is int max
            ? $"Max User Count Restriction Per IP: overrided to {max}"
            : "Max User Count Restriction Per IP: system default (infinite)");
        Log.Notify("Account DB Successfully Connected!");

        if (Options.AccountDbConnection is { } accountConnection)
        {
            string? connection = self.Division?.Id == 2 ? InsertDivision2Password(accountConnection) : accountConnection;
            if (connection is null)
            {
                Log.Fatal("invalid account db connection string !!!");
                return false;
            }
            GmDB.Account = Database.CreateSession(DBSessionCount, connection);
            if (GmDB.Account is null)
            {
                Log.Fatal("can't connect to global db");
                return false;
            }
            Log.Notify("account db connected successfully");
        }
        else
        {
            GmDB.Account = GmDB.Default;
        }

        if (Options.SilkDbConnection is { } silkConnection)
        {
            GmDB.Silk = Database.CreateSession(DBSessionCount, silkConnection);
            if (GmDB.Silk is null)
            {
                Log.Fatal("Can't connect to Silk DB!!!");
                return false;
            }
            Log.Notify("Silk DB Connected Successfully!!");
        }
        else
        {
            GmDB.Silk = GmDB.Account;
            Log.Notify("Silk DB is assigned to Account DB!!");
        }
        return true;
    }

    // Division 2: the password goes after "PWD=" of "PWD=;"; null without one.
    private static string? InsertDivision2Password(string connection)
    {
        int index = connection.IndexOf("PWD=;", StringComparison.Ordinal);
        return index < 0 ? null : connection[..(index + 4)] + Division2AccountPassword + connection[(index + 4)..];
    }


    // Runs at once (not on the overlap process): the original read it here as well.
    private static bool LoadLastPlayTimeReset(GlobalManagerMainProcess main)
    {
        PlayTimeResetJob job = PlayTimeResetJob.CreateRead(main.Owner, time => main.LastPlayTimeReset = time);
        bool ok = job.Execute() && job.OnComplete();
        job.ReturnToPool();
        return ok;
    }
}
