using JmxVsro.MachineManager.Gui;
using JmxVsro.ServerFramework;
using JmxVsro.ServerGui;

namespace JmxVsro.MachineManager;

internal static class Program
{
    /// <summary>
    /// <c>MachineManager.exe</c> runs in the console, like the original;
    /// <c>MachineManager.exe --gui</c> opens the module window.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        MachineManagerApp app = new();
        return ModuleGui.Wanted(args)
            ? ModuleGui.Run(args, () => [new MachinePage(app)])
            : ServerApp.Startup(args);
    }
}
