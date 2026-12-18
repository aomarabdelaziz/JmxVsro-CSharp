using OpenVSRO.GlobalManager.Gui;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.GlobalManager;

internal static class Program
{
    /// <summary>
    /// <c>GlobalManager.exe</c> runs in the console, like the original;
    /// <c>GlobalManager.exe --gui</c> opens the module window.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        GlobalManagerApp app = new();
        return ModuleGui.Wanted(args)
            ? ModuleGui.Run(args, () => [new UsersPage(app), new ServicePage(app)])
            : ServerApp.Startup(args);
    }
}
