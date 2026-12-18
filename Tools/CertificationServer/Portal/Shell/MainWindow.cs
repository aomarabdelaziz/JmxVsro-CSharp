using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OpenVSRO.Certification.Portal.Modules;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Shell;

// The portal window: header with the server state, the nav bar with the menus and the module tabs,
// the shown module, the status bar.
internal sealed class MainWindow : Window
{
    private readonly PortalSettings _settings;
    private readonly PortalContext _ctx;
    private readonly List<IPortalModule> _modules = [];
    private readonly Dictionary<IPortalModule, Button> _tabs = [];
    private readonly ContentControl _content = new();
    private readonly Border _serverDot = Ui.StatusDot();
    private readonly TextBlock _serverText = Ui.T("", "sysvalue");
    private readonly Border _dbDot = Ui.StatusDot();
    private readonly TextBlock _dbText = Ui.T("", "sysvalue");
    private readonly TextBlock _sessionsText = Ui.T("0", "sysvalue");
    private readonly TextBlock _listenText = Ui.T("-", "sysvalue");
    private readonly TextBlock _hint = Ui.T("", "caps");
    private readonly TextBlock _status = Ui.T("", "small", "muted");
    private readonly TextBlock _statusRight = Ui.T("", "small", "muted");
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private MenuItem? _autoStartItem;
    private IPortalModule? _current;
    private bool _closing;

    public Dialogs DialogLayer { get; } = new();
    public Toasts ToastLayer { get; } = new();

    public MainWindow(PortalSettings settings, string? configArg, bool autoStart, bool demo)
    {
        _settings = settings;
        SroWpf.Style(this);
        Title = "Certification Portal";
        Width = Math.Max(1100, settings.Width);
        Height = Math.Max(680, settings.Height);
        MinWidth = 1000;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (settings.Maximized)
            WindowState = WindowState.Maximized;

        Log.BaseDirectory = AppContext.BaseDirectory;
        settings.ReadOnly = demo;
        (CertificationConfig config, bool exists) = demo ? (DemoTopology.Config(), true) : LoadConfig(configArg ?? settings.LastConfig);
        _ctx = new PortalContext(this, settings, config, exists) { Demo = demo };

        _modules.Add(new ClusterModule(_ctx));
        _modules.Add(new SessionsModule(_ctx));
        _modules.Add(new BillingModule(_ctx));
        _modules.Add(new ConfigurationModule(_ctx));
        _modules.Add(new DatabaseModule(_ctx));

        DockPanel page = new();
        page.Children.Add(Header());
        page.Children.Add(NavBar());
        page.Children.Add(StatusBar());
        page.Children.Add(_content);
        Content = new Grid
        {
            Children =
            {
                new SroBorder { Background = Palette.Brush(Palette.Bg), Overlay = Palette.PageGlow, Noise = true, Child = page },
                DialogLayer,
                ToastLayer,
            },
        };

        _ctx.ServerChanged += UpdateHeader;
        _ctx.SessionsChanged += UpdateHeader;
        _ctx.TopologyChanged += UpdateHeader;
        _ctx.ConfigChanged += UpdateHeader;
        _clock.Tick += (_, _) => UpdateStatusRight();
        _clock.Start();
        PreviewKeyDown += OnWindowKey;
        Closing += OnClosing;

        SelectModule(exists ? _modules[0] : _modules.First(m => m.Title == "Configuration"));
        UpdateHeader();
        bool opened = false;
        ContentRendered += (_, _) =>
        {
            if (opened)
                return;
            opened = true;
            if (!exists)
            {
                ToastLayer.Show($"No {CertificationConfig.FileName} found: fill in the configuration and save it");
                return;
            }
            if (demo || (autoStart && settings.AutoStartServer))
                _ = _ctx.StartServerAsync();
        };
    }

    private static (CertificationConfig, bool) LoadConfig(string? arg)
    {
        string? path = CertificationConfig.Find(arg);
        if (path == null && arg != null && !File.Exists(arg))
            path = CertificationConfig.Find(null);
        if (path != null && File.Exists(path))
        {
            try
            {
                CertificationConfig cfg = CertificationConfig.Load(path);
                cfg.Path = Path.GetFullPath(path);
                Log.Info("Program", "config: " + cfg.Path);
                return (cfg, true);
            }
            catch (ConfigException e)
            {
                Log.Fatal("Program", $"Failed to deserialize config {path}: {e.Message}");
                return (CertificationConfig.CreateDefault(Path.GetFullPath(path)), false);
            }
        }
        return (CertificationConfig.CreateDefault(CertificationConfig.DefaultPath), false);
    }

    // ---------- layout ----------

    private UIElement Header()
    {
        StackPanel title = new()
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Ui.T("Certification Portal", "h1"),
                Ui.T("SILKROAD CERTIFICATION & BILLING SERVER", "h1small").With(t => t.Margin = new Thickness(0, 3, 0, 0)),
            },
        };
        StackPanel chips = Ui.Row(8,
            Chip("SERVER", _serverDot, _serverText),
            Chip("DATABASE", _dbDot, _dbText),
            Chip("SESSIONS", null, _sessionsText),
            Chip("LISTEN", null, _listenText));
        chips.VerticalAlignment = VerticalAlignment.Center;
        chips.HorizontalAlignment = HorizontalAlignment.Right;
        Grid grid = Ui.Grid("Auto,*");
        grid.Children.Add(title);
        grid.Children.Add(chips.At(0, 1));
        StackPanel header = new()
        {
            Children =
            {
                new Border
                {
                    Padding = new Thickness(20, 10, 20, 10), Background = Palette.Vertical("#0f0e0c", "#070707"),
                    BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 1), Child = grid,
                },
                Ui.GoldRule(),
            },
        };
        return header.Docked(Dock.Top);
    }

    private static Border Chip(string label, Border? dot, TextBlock value)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal };
        if (dot != null)
            row.Children.Add(dot);
        row.Children.Add(Ui.T(label, "syslabel").With(t => t.Margin = new Thickness(0, 0, 8, 0)));
        row.Children.Add(value);
        return Ui.SysItem(row);
    }

    private UIElement NavBar()
    {
        Button app = Ui.Btn("Application", "menu").WithMenu(Menu(
            ("Open configuration file…", () => OpenConfigFile(), null),
            ("Open the config folder", () => OpenFolder(_ctx.Config.BaseDirectory), null),
            ("Open the logs folder", () => OpenFolder(Path.Combine(AppContext.BaseDirectory, "logs")), null),
            ("-", null, null),
            ("Exit", () => Close(), "Alt+F4")));
        Button server = Ui.Btn("Server", "menu").WithMenu(Menu(
            ("Start", () => _ = _ctx.StartServerAsync(), null),
            ("Stop", () => _ = StopServerAsk(), null),
            ("Restart", () => _ = _ctx.RestartServerAsync(), null),
            ("-", null, null),
            ("Reload certification tables", () => _ = _ctx.ReloadTopologyAsync(), "F5")));
        ContextMenu settingMenu = Menu(
            ("Configuration", () => SelectModule("Configuration"), null),
            ("Database", () => SelectModule("Database"), null),
            ("SMC location…", () => _ = _ctx.ChooseSmcAsync(), null),
            ("-", null, null),
            (AutoStartText, ToggleAutoStart, null));
        _autoStartItem = settingMenu.Items[^1] as MenuItem;
        Button setting = Ui.Btn("Setting", "menu").WithMenu(settingMenu);

        StackPanel left = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(app);
        left.Children.Add(server.With(b => b.Margin = new Thickness(2, 0, 0, 0)));
        left.Children.Add(setting.With(b => b.Margin = new Thickness(2, 0, 0, 0)));
        left.Children.Add(new Border { Width = 1, Height = 22, Background = Palette.Brush("#3a352a"), Margin = new Thickness(10, 0, 10, 0) });
        foreach (IPortalModule m in _modules)
        {
            IPortalModule module = m;
            Button tab = Ui.Btn(Ui.Upper(m.Title), "modtab", () => SelectModule(module)).Tip(m.Tip);
            tab.Margin = new Thickness(0, 0, 8, 0);
            _tabs[m] = tab;
            left.Children.Add(tab);
        }
        Grid bar = Ui.Grid("*,Auto");
        bar.Children.Add(left);
        bar.Children.Add(_hint.At(0, 1));
        Border nav = new()
        {
            Padding = new Thickness(14, 6, 20, 6), Background = Palette.Vertical("#15130f", "#0a0908"),
            BorderBrush = Palette.Brush("#2a2620"), BorderThickness = new Thickness(0, 0, 0, 1), Child = bar,
        };
        return nav.Docked(Dock.Top);
    }

    private string AutoStartText => (_settings.AutoStartServer ? "✓ " : "") + "Start the server when the portal opens";

    private void ToggleAutoStart()
    {
        _settings.AutoStartServer = !_settings.AutoStartServer;
        _settings.Save();
        ToastLayer.Show(_settings.AutoStartServer ? "The server starts when the portal opens" : "The server is started by hand");
        if (_autoStartItem != null)
            _autoStartItem.Header = AutoStartText;
    }

    private static ContextMenu Menu(params (string Text, Action? Click, string? Gesture)[] items)
    {
        ContextMenu m = new();
        foreach ((string text, Action? click, string? gesture) in items)
        {
            if (text == "-")
            {
                m.Items.Add(new Separator());
                continue;
            }
            MenuItem item = new() { Header = text, InputGestureText = gesture ?? "" };
            if (click != null)
                item.Click += (_, _) => click();
            m.Items.Add(item);
        }
        return m;
    }

    private UIElement StatusBar()
    {
        Grid grid = Ui.Grid("Auto,*,Auto");
        Border dot = Ui.StatusDot();
        Ui.SetDot(dot, true);
        dot.Margin = new Thickness(0, 0, 12, 0);
        grid.Children.Add(dot);
        grid.Children.Add(_status.At(0, 1));
        grid.Children.Add(_statusRight.At(0, 2));
        Border bar = new()
        {
            Padding = new Thickness(16, 5, 16, 5), Background = Palette.Vertical("#12110e", "#090807"),
            BorderBrush = Palette.Brush("#2a2620"), BorderThickness = new Thickness(0, 1, 0, 0), Child = grid,
        };
        return bar.Docked(Dock.Bottom);
    }

    // ---------- modules ----------

    public void SelectModule(string title)
    {
        if (_modules.FirstOrDefault(m => m.Title == title) is { } m)
            SelectModule(m);
    }

    private void SelectModule(IPortalModule module)
    {
        if (_current == module)
            return;
        _current?.Deactivated();
        _current = module;
        foreach ((IPortalModule m, Button b) in _tabs)
            Ui.SetOn(b, m == module);
        _content.Content = module.View;
        Ui.SetText(_hint, module.Tip.ToUpperInvariant());
        module.Activated();
    }

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        if (DialogLayer.IsOpen)
            return;
        if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None)
        {
            _ = _ctx.ReloadTopologyAsync();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D9)
        {
            int n = e.Key - Key.D1;
            if (n < _modules.Count)
            {
                SelectModule(_modules[n]);
                e.Handled = true;
                return;
            }
        }
        if (_current?.OnKey(e) == true)
            e.Handled = true;
    }

    // ---------- state ----------

    private void UpdateHeader()
    {
        CertificationHost host = _ctx.Host;
        (string state, bool? on) = host.State switch
        {
            HostState.Running => ("RUNNING", true),
            HostState.Starting => ("STARTING", (bool?)null),
            HostState.Stopping => ("STOPPING", null),
            _ => ("STOPPED", false),
        };
        _serverText.Text = state;
        Ui.SetDot(_serverDot, on);
        _dbText.Text = host.DatabaseOk switch { true => "OK", false => "FAILED", _ => "—" };
        Ui.SetDot(_dbDot, host.DatabaseOk);
        _sessionsText.Text = host.Sessions().Count.ToString(CultureInfo.InvariantCulture);
        _listenText.Text = host.ListenEndPoint?.ToString() ?? "—";
        _status.Text = host.LastError is { } err && !host.IsRunning
            ? "Not started: " + err
            : $"{(_ctx.ConfigExists ? "" : "(not saved yet) ")}{_ctx.Config.Path}";
        Title = host.IsRunning ? $"Certification Portal — {host.ListenEndPoint}" : "Certification Portal";
        UpdateStatusRight();
    }

    private void UpdateStatusRight()
    {
        CertificationHost host = _ctx.Host;
        if (host.Started is { } started)
        {
            TimeSpan up = DateTime.Now - started;
            _statusRight.Text = $"up {(int)up.TotalHours:00}:{up.Minutes:00}:{up.Seconds:00} · " +
                                $"{host.CertificationRequests} certifications · {host.Billing?.Requests ?? 0} billing requests";
        }
        else
        {
            _statusRight.Text = "server stopped";
        }
    }

    private async Task StopServerAsk()
    {
        if (!_ctx.Host.IsRunning)
            return;
        int sessions = _ctx.Host.Sessions().Count;
        if (sessions > 0 && !await DialogLayer.Confirm("Stop the server",
                $"{sessions} module(s) are connected. Stopping the certification server ends their sessions.", "Stop", danger: true))
            return;
        await _ctx.StopServerAsync();
    }

    private async void OpenConfigFile()
    {
        Microsoft.Win32.OpenFileDialog dlg = new() { Title = "Open Certification.xml", Filter = "Certification.xml|*.xml|All files|*.*" };
        if (dlg.ShowDialog(this) != true)
            return;
        string path = dlg.FileName;
        CertificationConfig cfg;
        try
        {
            cfg = CertificationConfig.Load(path);
        }
        catch (ConfigException e)
        {
            await DialogLayer.Info("Configuration", $"{path}\n\n{e.Message}");
            return;
        }
        bool restart = _ctx.Host.IsRunning && await DialogLayer.Confirm("Configuration",
            $"Use {path}?\n\nThe running server is restarted with it.", "Restart");
        if (_ctx.Host.IsRunning && !restart)
            return;
        await _ctx.ApplyConfigAsync(cfg, restart);
        ToastLayer.Show("Configuration: " + path);
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception e) when (e is IOException or Win32Exception or UnauthorizedAccessException)
        {
        }
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closing)
            return;
        e.Cancel = true;
        int sessions = _ctx.Host.Sessions().Count;
        if (sessions > 0 && !await DialogLayer.Confirm("Exit",
                $"{sessions} module(s) are connected to the certification server. Closing the portal stops the server.",
                "Exit", danger: true))
            return;
        _closing = true;
        _settings.Maximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            _settings.Width = Width;
            _settings.Height = Height;
        }
        _settings.Save();
        _ctx.Launcher.ShowAll();
        _clock.Stop();
        await _ctx.Host.StopAsync();
        Close();
    }
}
