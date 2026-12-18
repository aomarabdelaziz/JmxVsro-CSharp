using OpenVSRO.BSNet.Security;
using OpenVSRO.MachineManager.Performance;
using OpenVSRO.MachineManager.Processes;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.MachineManager;

/// <summary>
/// The MachineManager: runs on every server machine.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Starts and stops the server modules of the machine when the GlobalManager asks
///   (0x6301 / 0x6302, relayed). A module is the program &lt;exe folder&gt;\&lt;module name&gt;.exe.</item>
/// <item>Reports the machine's processor and memory counters (0x6304).</item>
/// </list>
/// Server.cfg <c>ShutdownProcessTimeout</c> sets how long a stopped module may take before it is
/// terminated. The original was built on the 2008 framework.
/// </remarks>
public sealed class MachineManagerApp : ServerApp
{
    private const int StateInService = 5;

    private readonly PerformanceSampler _sampler = new();

    public override string ModuleName => "MachineManager";

    protected override FrameworkVersion Framework => FrameworkVersion.V2008;

    /// <summary>Server.cfg settings; read when the tasks are registered (Server.cfg is loaded by then).</summary>
    public MachineManagerOptions Options { get; private set; } = MachineManagerOptions.Default;

    /// <summary>The main process, once the tasks are registered.</summary>
    public MachineManagerMainProcess? MainProcess { get; private set; }

    /// <summary>The counters of the last 0x6304 (read by the module window).</summary>
    public MachineCounters ReportedCounters => _sampler.Current;

    /// <summary>The framework defaults with both security modes.</summary>
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = SecurityMode.Basic | SecurityMode.KeyExchange;
    }

    protected override bool RegisterMainProcessTask()
    {
        Options = MachineManagerOptions.FromServerConfig();
        ModuleProcessManager processes = new(ServerGlobals.ModuleDir, Options);
        MainProcess = new MachineManagerMainProcess(processes, _sampler);
        return Engine!.RegisterProactor(TaskMain, MainProcess, null)
            && Engine.StartProactorWorkers(TaskMain, 1);
    }

    /// <summary>The server goes in service, then the counters are opened.</summary>
    protected override bool OnLocalDataInitialized()
    {
        SetServerState(StateInService);
        _sampler.Open();
        return true;
    }

    protected override bool OnShutdown()
    {
        _sampler.Dispose();
        return true;
    }
}
