using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.AgentServer;

internal static class Program
{
    // AgentServer.exe           console, like the original
    // AgentServer.exe --gui     the module window
    [STAThread]
    private static int Main(string[] args)
    {
        _ = new AgentServerApp();
        if (ModuleGui.Wanted(args))
            return ModuleGui.Run(args, () => [new AgentPage()]);
        return ServerApp.Startup(args);
    }
}
