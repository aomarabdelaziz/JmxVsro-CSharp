using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace OpenVSRO.SroUi.Wpf;

// Starts a WPF application with the theme (for programs without their own App class) and gives a
// window the look of the theme: black backdrop, light text, body font, a dark title bar.
public static partial class SroWpf
{
    private static readonly Uri s_theme = new("pack://application:,,,/OpenVSRO.SroUi.Wpf;component/Theme/Theme.xaml");

    // Loads the theme into the application's resources (creates the application when there is none).
    public static Application EnsureApplication()
    {
        Application app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        if (!app.Resources.MergedDictionaries.Any(d => d.Source == s_theme))
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = s_theme });
        return app;
    }

    // Runs the window until it closes. Call on an STA thread ([STAThread] Main).
    public static int Run(Func<Window> createWindow)
    {
        Application app = EnsureApplication();
        Window window = createWindow();
        return app.Run(window);
    }

    public static void Style(Window w)
    {
        w.Background = Palette.Brush(Palette.Bg);
        w.Foreground = Palette.Brush(Palette.Text);
        w.FontFamily = Ui.BodyFont;
        w.FontSize = 14;
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
        w.SourceInitialized += (_, _) => DarkTitleBar(w);
    }

    // DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 2004 and later); ignored where not supported.
    private static void DarkTitleBar(Window w)
    {
        try
        {
            nint hwnd = new WindowInteropHelper(w).Handle;
            int on = 1;
            DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
        }
        catch (DllNotFoundException)
        {
        }
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
