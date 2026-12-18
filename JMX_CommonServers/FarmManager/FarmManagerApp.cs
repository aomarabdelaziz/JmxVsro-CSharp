using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.FarmManager;

/// <summary>
/// The FarmManager: the manager of one server farm.
/// </summary>
/// <remarks>
/// Besides the framework's work (certification, server architecture, cords, relays, file
/// transfer) it answers the clients' UDP pings (port 15850) and, when its cord to the
/// GlobalManager comes up, asks the GlobalManager for the patch file data again (0x6306). It has
/// no settings of its own in Server.cfg. The original was built on the 2007 framework, whose
/// differences the framework reproduces (<see cref="FrameworkVersion.V2007"/>).
/// </remarks>
public sealed class FarmManagerApp : ServerApp
{
    private const int StateInService = 5;

    public override string ModuleName => "FarmManager";

    protected override FrameworkVersion Framework => FrameworkVersion.V2007;

    /// <summary>The main process, once the tasks are registered.</summary>
    public FarmManagerMainProcess? MainProcess { get; private set; }

    /// <summary>The framework defaults with both security modes.</summary>
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = SecurityMode.Basic | SecurityMode.KeyExchange;
    }

    protected override bool RegisterMainProcessTask()
    {
        MainProcess = new FarmManagerMainProcess();
        return Engine!.RegisterProactor(TaskMain, MainProcess, null)
            && Engine.StartProactorWorkers(TaskMain, 1);
    }

    /// <summary>The farm goes in service.</summary>
    protected override bool OnLocalDataInitialized()
    {
        SetServerState(StateInService);
        return true;
    }
}
