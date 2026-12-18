using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.FarmManager;

// FarmManager: the manager of one server farm. Besides the framework (certification, server
// architecture, cords, relays, file transfer) it runs the UDP ping echo service for the clients
// and, when its cord to the GlobalManager is up, drops the patch file data and asks the
// GlobalManager for it again (0x6306). The original was built on the 2007 framework, whose
// behaviour the framework reproduces with ServerGlobals.Framework (V2007).
public sealed class FarmManagerApp : ServerApp
{
    public override string ModuleName => "FarmManager";

    protected override FrameworkVersion Framework => FrameworkVersion.V2007;

    // The framework defaults with security mode 3.
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = (SecurityMode)3;
    }

    // The main process (for the window).
    public FarmManagerMainProcess? MainProcess { get; private set; }

    protected override bool RegisterMainProcessTask()
    {
        MainProcess = new FarmManagerMainProcess();
        return Engine!.RegisterProactor(TaskMain, MainProcess, null) && Engine.StartProactorWorkers(TaskMain, 1);
    }

    // State 5 (in service).
    protected override bool OnLocalDataInitialized()
    {
        SetServerState(5);
        return true;
    }
}
