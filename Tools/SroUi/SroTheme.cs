using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace OpenVSRO.SroUi;

// The theme as styles of an application: Fluent recoloured by Theme.axaml, the PK2 Studio styles
// (Studio.axaml) and the shared portal / module styles (Sro.axaml).
public static class SroTheme
{
    private static readonly Uri s_base = new("avares://OpenVSRO.SroUi/");

    public static void Apply(Application app)
    {
        app.RequestedThemeVariant = ThemeVariant.Dark;
        app.Styles.Add(new FluentTheme());
        foreach (string file in new[] { "Theme", "Studio", "Sro" })
            app.Styles.Add(new StyleInclude(s_base) { Source = new Uri($"avares://OpenVSRO.SroUi/Theme/{file}.axaml") });
    }

    // Runs a window with the theme until it closes (for programs without their own App class).
    public static int Run(string[] args, Func<Window> createWindow) =>
        AppBuilder.Configure(() => new SroApplication(createWindow))
            .UsePlatformDetect()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
}

public sealed class SroApplication(Func<Window> createWindow) : Application
{
    public override void Initialize() => SroTheme.Apply(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = createWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
