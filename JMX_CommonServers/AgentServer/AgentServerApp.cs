using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// AgentServer: the server a game client plays through. The GatewayServer certifies the account
// and hands the login over (0x6203 token); the client connects here, logs in with the token
// (0x6103), is registered at the GlobalManager and the shard's game server, and from then on its
// packets are relayed to the game server and back. The server also runs the XTrap anti-cheat
// challenges and a traffic filter. July 2011 framework.
public sealed class AgentServerApp : ServerApp
{
    public override string ModuleName => "AgentServer";

    protected override FrameworkVersion Framework => FrameworkVersion.V2011_07;

    // Engine flags 0x13, 100 pending accepts, security mode 2.
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.Flags = (NetEngineFlags)0x13;
        EngineConfig.AcceptCount = 100;
        EngineConfig.SecurityMode = (SecurityMode)2;
    }

    protected override bool RegisterMainProcessTask() =>
        Engine!.RegisterProactor(TaskMain, new AgentMainProcess(), null)
        && Engine.StartProactorWorkers(TaskMain, 1);

    // State 4, the traffic filter and XTrap (a failed XTrap start is logged, the server runs on).
    // The monitor graphs of the original window (UserCount, TokenCount, MsgSentCount,
    // MsgSentBytes) are not ported; the original also looked up the process ID of another
    // AgentServer without using it.
    protected override bool OnLocalDataInitialized()
    {
        SetServerState(4);
        UserManager.Instance.LoadTrafficFilterConfig();
        if (XTrap.Initialize() != 0)
        {
            Log.Printf(0x2000000, "###   XTrap Initialized Deactivated   ###");
            Log.Printf(0x2000001, "###   XTrap Initialized Deactivated   ###");
            return true;
        }
        Log.Printf(0x2000000, "###   XTrap Initialized Sucess   ###");
        return true;
    }

    // Removes the users and the tokens.
    protected override bool OnShutdown()
    {
        UserManager.Instance.RemoveAll();
        TokenManager.Instance.RemoveAll();
        return true;
    }
}
