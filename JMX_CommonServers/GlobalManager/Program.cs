using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.GlobalManager;

internal static class Program
{
    // GlobalManager.exe           console, like the original
    // GlobalManager.exe --gui     the module window
    [STAThread]
    private static int Main(string[] args)
    {
        _ = new GlobalManagerApp();
        if (ModuleGui.Wanted(args))
            return ModuleGui.Run(args, () => [new UsersPage(), new ServicePage()]);
        return ServerApp.Startup(args);
    }
}
