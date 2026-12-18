using OpenVSRO.FarmManager.Gui;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.FarmManager;

internal static class Program
{
    /// <summary>
    /// <c>FarmManager.exe</c> runs in the console, like the original;
    /// <c>FarmManager.exe --gui</c> opens the module window.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        FarmManagerApp app = new();
        return ModuleGui.Wanted(args)
            ? ModuleGui.Run(args, () => [new FarmPage(app)])
            : ServerApp.Startup(args);
    }
}
