using OpenVSRO.BSNet.Security;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.MachineManager;

// MachineManager: runs on every server machine. It starts and stops the server modules there on
// request of the GlobalManager (0x6301 / 0x6302, relayed) and reports the processor and memory
// counters (0x6304). A module is the program <module dir>\<module name>.exe; it runs when its
// single-instance semaphore (named after the module) exists. Server.cfg
// "ShutdownProcessTimeout" sets how long a stopped module may take before it is terminated.
// The original was built on the 2008 framework.
public sealed class MachineManagerApp : ServerApp
{
    public override string ModuleName => "MachineManager";

    protected override FrameworkVersion Framework => FrameworkVersion.V2008;

    // The framework defaults with security mode 3.
    protected override void SetDefaultEngineConfig()
    {
        base.SetDefaultEngineConfig();
        EngineConfig.SecurityMode = (SecurityMode)3;
    }

    protected override bool RegisterMainProcessTask() =>
        Engine!.RegisterProactor(TaskMain, new MachineManagerMainProcess(), null)
        && Engine.StartProactorWorkers(TaskMain, 1);

    // State 5 (in service), then the PDH query with both counters.
    protected override bool OnLocalDataInitialized()
    {
        SetServerState(5);
        PerfCounter.OpenQuery();
        PerfCounter.Add(PerfCounter.Processor);
        PerfCounter.Add(PerfCounter.Memory);
        return true;
    }

    protected override bool OnShutdown()
    {
        PerfCounter.CloseAll();
        return true;
    }
}
