using JmxVsro.Certification.Portal.Shell;
using JmxVsro.SroUi.Wpf;

namespace JmxVsro.Certification.Portal;

internal static class Program
{
    // CertificationPortal.exe [path\to\Certification.xml] [--no-start] [--demo]
    [STAThread]
    public static int Main(string[] args)
    {
        string? config = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        bool autoStart = !args.Contains("--no-start");
        bool demo = args.Contains("--demo");
        return SroWpf.Run(() => new MainWindow(PortalSettings.Load(), config, autoStart, demo));
    }
}
