using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.GatewayServer;

internal static class Program
{
    // GatewayServer.exe           console, like the original
    // GatewayServer.exe --gui     the module window
    [STAThread]
    private static int Main(string[] args)
    {
        _ = new GatewayServerApp();
        if (ModuleGui.Wanted(args))
            return ModuleGui.Run(args, () => [new GatewayPage()]);
        return ServerApp.Startup(args);
    }
}
