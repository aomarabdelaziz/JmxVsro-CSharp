using JmxVsro.GameServer.Gui;
using JmxVsro.ServerGui;

namespace JmxVsro.GameServer;

internal static class Program
{
    /// <summary>
    /// <c>SR_GameServer.exe</c> runs in the console, like the original (WinMain 0x401110);
    /// <c>SR_GameServer.exe --gui</c> opens the module window.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        GameServerApp app = new();
        return ModuleGui.Wanted(args)
            ? ModuleGui.Run(args, () => [new GamePage(app)])
            : ServerApp.Startup(args);
    }
}
