using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// GlobalManager: the central server of a division. It certifies the servers of the division,
// keeps the logged-in users (content users), runs the service manager for the SMC, the
// punishments, the user validation history, billing and the silk history. The original was built
// on the January 2011 framework (ServerGlobals.Framework V2011_01).
//
// Server.cfg keys of the module block besides the framework ones: MaxUserForNonePCBangIP,
// AccountDBConfig, SilkDBConfig, AutomatedPunisher and Login/IBUV/MOTP + FailureTolerance,
// FailureBlockTimeMin, PunishmentGuide, PunishmentDescription.
public sealed class GlobalManagerApp : ServerApp
{
    // The account database password the original inserts after "PWD=" of a division 2
    // AccountDBConfig (a fixed value compiled into its binary). Not part of the source: empty.
    private const string AccountDBPassword = "";

    public override string ModuleName => "GlobalManager";

    protected override FrameworkVersion Framework => FrameworkVersion.V2011_01;

    // The framework defaults with security mode 3.
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = (SecurityMode)3;
    }

    // The main process (TaskMain, 1 thread) and the slave (silk history, 1 thread).
    protected override bool RegisterMainProcessTask() =>
        Engine!.RegisterProactor(TaskMain, new GlobalManagerMainProcess(), null)
        && Engine.StartProactorWorkers(TaskMain, 1)
        && Engine.RegisterProactor(GlobalManagerSlave.TaskSlave, new GlobalManagerSlave(), null)
        && Engine.StartProactorWorkers(GlobalManagerSlave.TaskSlave, 1);

    private static bool LoadSecurityDescriptions()
    {
        if (!SMJobUtil.LoadSecurityRecords(GmDB.Default, 0, out List<CertDataSetting> settings,
                                           out List<CertDataGroup> groups, out List<CertDataGroupIP> groupIPs))
        {
            return false;
        }
        CertData.BuildPrivilegedIPMaps(groups, settings, groupIPs);
        return true;
    }

    private static void LoadPunishments(GlobalManagerMainProcess main)
    {
        if (!PunishmentMgr.Instance.Load(main.Owner))
        {
            Log.Printf(0x2000000, "Cannot get punishment information");
            return;
        }
        main.RegisterPunishmentTimer();
    }

    private static bool InitValidationHistory(GlobalManagerMainProcess main)
    {
        UserValidationHistoryMgr mgr = UserValidationHistoryMgr.Instance;
        mgr.SetPunisher(main.SM, ServerGlobals.FindExtraValue("AutomatedPunisher") ?? "AutomatedPunisher");
        SetValidationConfig(mgr, 0, "Login", "LoginPunishmentDescription");
        SetValidationConfig(mgr, 1, "IBUV", "IBUVPunishmentDescription");
        // The default description is spelled like this in the original.
        SetValidationConfig(mgr, 2, "MOTP", "MOTPPunishmenDescription");
        return true;
    }

    private static void SetValidationConfig(UserValidationHistoryMgr mgr, int nCheck, string prefix, string defaultDesc)
    {
        string? tolerance = ServerGlobals.FindExtraValue(prefix + "FailureTolerance");
        string? block = ServerGlobals.FindExtraValue(prefix + "FailureBlockTimeMin");
        string guide = ServerGlobals.FindExtraValue(prefix + "PunishmentGuide") ?? prefix + "PunishmentGuide";
        string desc = ServerGlobals.FindExtraValue(prefix + "PunishmentDescription") ?? defaultDesc;
        uint dwBlock = block != null ? (uint)GmUtil.Atol(block) : 10;
        uint dwTolerance = tolerance != null ? (uint)GmUtil.Atol(tolerance) : 3;
        mgr.SetConfig(nCheck, guide, desc, dwTolerance, dwBlock);
    }

    // The play time reset of the account DB, run here (type 0: reads the time of the last one).
    private static bool LoadLastPlayTimeReset()
    {
        OverlapJobResetPlayTimeOfGlobalServer job = OverlapJobResetPlayTimeOfGlobalServer.Alloc();
        bool bOk = job.Setup(0, 0) && job.Execute() && job.OnComplete();
        job.ReturnToPool();
        return bOk;
    }

    // The division DB, the account and silk DBs, the security descriptions, the franchise
    // addresses, the punishments and the user validation; state 4; 0x631C {division} to the
    // parent; the time of the last play time reset.
    protected override bool OnLocalDataInitialized()
    {
        ServerBody self = ServerArch.SelfBody!;
        if (!Database.InitEnvironment(self.Division?.DBConnect ?? string.Empty))
        {
            Log.Printf(0x2000000, "Failed to initialize db");
            return false;
        }
        Log.Printf(0, "Successfully DB Initialized!");
        GmDB.Default = Database.CreateSession(null);
        if (GmDB.Default == null)
        {
            Log.Printf(0x2000000, "Can't connect to account DB");
            return false;
        }
        string? value = ServerGlobals.FindExtraValue("MaxUserForNonePCBangIP");
        if (value != null)
        {
            ContentUserManager.MaxUserPerIP = GmUtil.Atol(value);
            Log.Printf(0x2000000, $"Max User Count Restriction Per IP: overrided to {ContentUserManager.MaxUserPerIP}");
        }
        else
        {
            Log.Printf(0x2000000, "Max User Count Restriction Per IP: system default (infinite)");
        }
        Log.Printf(0, "Account DB Successfully Connected!");

        string? config = ServerGlobals.FindExtraValue("AccountDBConfig");
        if (config != null)
        {
            string connect = config;
            if (self.Division?.Id == 2)
            {
                int nPos = config.IndexOf("PWD=;", StringComparison.Ordinal);
                if (nPos < 0)
                {
                    Log.Printf(0x2000000, "invalid account db connection string !!!");
                    return false;
                }
                connect = config[..(nPos + 4)] + AccountDBPassword + config[(nPos + 4)..];
            }
            GmDB.Account = Database.CreateSession(connect);
            if (GmDB.Account == null)
            {
                Log.Printf(0x2000000, "can't connect to global db");
                return false;
            }
            Log.Printf(0, "account db connected successfully");
        }
        else
        {
            GmDB.Account = GmDB.Default;
        }

        config = ServerGlobals.FindExtraValue("SilkDBConfig");
        if (config != null)
        {
            GmDB.Silk = Database.CreateSession(config);
            if (GmDB.Silk == null)
            {
                Log.Printf(0x2000000, "Can't connect to Silk DB!!!");
                return false;
            }
            Log.Printf(0, "Silk DB Connected Successfully!!");
        }
        else
        {
            GmDB.Silk = GmDB.Account;
            Log.Printf(0, "Silk DB is assigned to Account DB!!");
        }

        if (!LoadSecurityDescriptions())
        {
            Log.Printf(0x2000000, "security description data loading failed....");
            return false;
        }
        if (GmDB.Account != null)
            ContentUserManager.LoadFranchiseIPs();
        GlobalManagerMainProcess main = GlobalManagerMainProcess.Instance!;
        LoadPunishments(main);
        if (GlobalManagerSlave.Instance != null)
            GlobalManagerSlave.Instance.MainProcess = main;
        if (!InitValidationHistory(main))
        {
            Log.Printf(0x2000000, "User Validation History Mgr Initialize Failed!!!");
            return false;
        }
        SetServerState(4);
        ServerArch.NotifyBodies.Remove(self.ParentId);
        // The monitor graph counters of the original window are not ported.

        Msg msg = new(GlobalManagerMainProcess.MsgDivisionNotify);
        msg.WriteByte(self.DivisionId);
        if (!main.RelayMsgToBody(msg, self.ParentId, 0, 0, 0))
            Log.Printf(0x2000001, "It was Failed to Initialize the Silk History Loadbalancer...");
        if (!LoadLastPlayTimeReset())
        {
            Log.Printf(0x2000000, "MeterRateSytem data loading failed....");
            return false;
        }
        return true;
    }

    protected override bool OnShutdown()
    {
        Database.DestroySession(GmDB.Default);
        ContentUserManager.Instance.RemoveAll();
        return true;
    }
}
