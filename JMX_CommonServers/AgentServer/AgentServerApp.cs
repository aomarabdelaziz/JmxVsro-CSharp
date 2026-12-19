using OpenVSRO.AgentServer.Users;
using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

/// <summary>
/// The AgentServer: the server a game client plays through.
/// </summary>
/// <remarks>
/// The GatewayServer certifies the account and hands the login over (a token); the client
/// connects here and logs in with it, is registered at the GlobalManager and the shard's game
/// server, and from then on its packets are passed to the game server and back. It also runs the
/// XTrap anti-cheat challenges and a traffic filter. Built on the July 2011 framework.
/// </remarks>
public sealed class AgentServerApp : ServerApp
{
    private const int StateReady = 4;

    // Engine flag bits 0x02 of the original (0x13); this engine does not use it.
    private const NetEngineFlags OriginalExtraFlags = (NetEngineFlags)0x02;

    public override string ModuleName => "AgentServer";

    protected override FrameworkVersion Framework => FrameworkVersion.V2011_07;

    /// <summary>The main process, once the tasks are registered.</summary>
    public AgentMainProcess? MainProcess { get; private set; }

    /// <summary>Up to 5000 sessions, 100 pending accepts, the key exchange.</summary>
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.Flags = NetEngineFlags.Server | NetEngineFlags.Large | OriginalExtraFlags;
        EngineConfig.AcceptCount = 100;
        EngineConfig.SecurityMode = SecurityMode.KeyExchange;
    }

    /// <summary>The main process with the traffic filter and the XTrap detection of Server.cfg (loaded by then).</summary>
    protected override bool RegisterMainProcessTask()
    {
        bool xtrapDetection = ServerGlobals.FindExtraValue("xtrap_detection") is { } value
            && string.Equals(value, "service_on", StringComparison.OrdinalIgnoreCase);
        if (xtrapDetection)
            Log.Notify("XTrap detection on : detected users are disconnected");
        bool loginIPCheck = !(ServerGlobals.FindExtraValue("login_ip_check") is { } check
            && string.Equals(check, "off", StringComparison.OrdinalIgnoreCase));
        if (!loginIPCheck)
            Log.Warning("login ip check off : a login is accepted from any address (test servers only)");
        MainProcess = new AgentMainProcess(TrafficFilterSettings.Parse(ServerGlobals.FindExtraValue), xtrapDetection, loginIPCheck);
        return Engine!.RegisterProactor(TaskMain, MainProcess, null)
            && Engine.StartProactorWorkers(TaskMain, 1);
    }

    /// <summary>State 4, then the traffic filter report and XTrap (a failed start is logged; the server runs on).</summary>
    protected override bool OnLocalDataInitialized()
    {
        SetServerState(StateReady);
        AgentMainProcess main = MainProcess!;
        LogTrafficFilter(main.Users.TrafficFilter);
        if (main.XTrap.Start())
        {
            Log.Fatal("###   XTrap Initialized Sucess   ###");
            return true;
        }
        Log.Fatal("###   XTrap Initialized Deactivated   ###");
        Log.Printf(Log.FatalToFileFlags, "###   XTrap Initialized Deactivated   ###");
        return true;
    }

    // The original's banner lines.
    private static void LogTrafficFilter(TrafficFilterSettings filter)
    {
        if (filter.Enabled)
        {
            Log.Fatal("****************************");
            Log.Fatal("Traffic Filter Turned On !!!");
            Log.Fatal($"Traffic Filter Configuration [{filter.MaxPackets} Packets / {filter.PeriodMs} ms]");
            Log.Fatal("*****************************");
        }
        else
        {
            Log.Warning("*****************************");
            Log.Warning("Traffic Filter Turned Off !!!");
            Log.Warning("*****************************");
        }
    }

    protected override bool OnShutdown()
    {
        MainProcess?.Users.Clear();
        MainProcess?.Tokens.Clear();
        return true;
    }
}
