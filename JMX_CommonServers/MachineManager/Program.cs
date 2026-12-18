using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.MachineManager;

internal static class Program
{
    // MachineManager.exe           console, like the original
    // MachineManager.exe --gui     the module window
    [STAThread]
    private static int Main(string[] args)
    {
        _ = new MachineManagerApp();
        if (ModuleGui.Wanted(args))
            return ModuleGui.Run(args, () => [new MachinePage()]);
        return ServerApp.Startup(args);
    }
}
