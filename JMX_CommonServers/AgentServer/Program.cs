using JmxVsro.AgentServer.Gui;
using JmxVsro.ServerFramework;
using JmxVsro.ServerGui;

namespace JmxVsro.AgentServer;

internal static class Program
{
    /// <summary>
    /// <c>AgentServer.exe</c> runs in the console, like the original;
    /// <c>AgentServer.exe --gui</c> opens the module window.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        AgentServerApp app = new();
        return ModuleGui.Wanted(args)
            ? ModuleGui.Run(args, () => [new AgentPage(app)])
            : ServerApp.Startup(args);
    }
}
