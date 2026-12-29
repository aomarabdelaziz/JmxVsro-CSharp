using System.Runtime.InteropServices;
using System.Windows;
using JmxVsro.ServerFramework;
using JmxVsro.SroUi.Wpf;

namespace JmxVsro.ServerGui;

// A page a module adds to its window (refreshed every second while shown).
public interface IModulePage
{
    string Title { get; }
    string Tip { get; }
    FrameworkElement View { get; }
    void Refresh();
}

// Entry of the window mode: "<Module>.exe --gui" (or -window) opens the module window, "--console"
// the console. Without either Server.cfg decides (ServerUI "window" / "console"), else the console
// mode of the original.
public static partial class ModuleGui
{
    private static readonly string[] s_guiArgs = ["--gui", "-gui", "/gui", "--window", "-window", "/window"];
    private static readonly string[] s_consoleArgs = ["--console", "-console", "/console"];

    public static bool Wanted(string[] args)
    {
        if (args.Any(a => s_consoleArgs.Contains(a, StringComparer.OrdinalIgnoreCase)))
            return false;
        return args.Any(a => s_guiArgs.Contains(a, StringComparer.OrdinalIgnoreCase)) || ServerApp.ReadConfiguredWindow() == true;
    }

    // The arguments without the mode switches (the framework keeps the command line).
    public static string[] ServerArgs(string[] args) =>
        [.. args.Where(a => !s_guiArgs.Contains(a, StringComparer.OrdinalIgnoreCase)
                            && !s_consoleArgs.Contains(a, StringComparer.OrdinalIgnoreCase))];

    // Runs the module in its window until the window closes. The console the exe started with is
    // released, so only the window stays.
    public static int Run(string[] args, Func<IModulePage[]>? pages = null)
    {
        if (OperatingSystem.IsWindows())
            FreeConsole();
        string[] serverArgs = ServerArgs(args);
        int result = 0;
        SroWpf.Run(() => new ModuleWindow(serverArgs, pages?.Invoke() ?? [], r => result = r));
        return result;
    }

    internal static ModuleWindow? Window { get; set; }

    // The window's confirmation dialog (false without a window).
    public static Task<bool> Confirm(string title, string message, string ok = "OK", bool danger = false) =>
        Window?.DialogLayer.Confirm(title, message, ok, danger) ?? Task.FromResult(false);

    // A short note in the window's corner.
    public static void Toast(string text, bool error = false) => Window?.ToastLayer.Show(text, error);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();
}
