using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;

namespace OpenVSRO.DownloadServer;

internal static class Program
{
    // DownloadServer.exe           console, like the original
    // DownloadServer.exe --gui     the module window
    [STAThread]
    private static int Main(string[] args)
    {
        DownloadServerApp app = new();
        if (ModuleGui.Wanted(args))
            return ModuleGui.Run(args, () => [new DownloadsPage(app)]);
        return ServerApp.Startup(args);
    }
}
