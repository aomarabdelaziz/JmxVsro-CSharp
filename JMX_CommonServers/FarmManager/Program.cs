using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.FarmManager;

internal static class Program
{
    // FarmManager.exe           console, like the original
    // FarmManager.exe --gui     the module window
    [STAThread]
    private static int Main(string[] args)
    {
        FarmManagerApp app = new();
        if (ModuleGui.Wanted(args))
            return ModuleGui.Run(args, () => [new FarmPage(app)]);
        return ServerApp.Startup(args);
    }
}
