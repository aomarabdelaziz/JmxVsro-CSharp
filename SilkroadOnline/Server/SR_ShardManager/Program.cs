using OpenVSRO.ServerGui;
using OpenVSRO.ShardManager.Gui;

namespace OpenVSRO.ShardManager;

internal static class Program
{
    /// <summary>
    /// <c>SR_ShardManager.exe</c> runs in the console, like the original (WinMain 0x40ba30);
    /// <c>SR_ShardManager.exe --gui</c> opens the module window.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        ShardManagerApp app = new();
        return ModuleGui.Wanted(args)
            ? ModuleGui.Run(args, () => [new ShardPage(app)])
            : ServerApp.Startup(args);
    }
}
