using JmxVsro.DownloadServer.Gui;
using JmxVsro.ServerFramework;
using JmxVsro.ServerGui;

namespace JmxVsro.DownloadServer;

internal static class Program
{
    /// <summary>
    /// <c>DownloadServer.exe</c> runs in the console, like the original;
    /// <c>DownloadServer.exe --gui</c> opens the module window.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        DownloadServerApp app = new();
        return ModuleGui.Wanted(args)
            ? ModuleGui.Run(args, () => [new DownloadsPage(app)])
            : ServerApp.Startup(args);
    }
}
