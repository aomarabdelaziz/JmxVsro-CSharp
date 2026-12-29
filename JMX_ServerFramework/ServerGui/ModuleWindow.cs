using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;
using JmxVsro.SroUi.Wpf;
using JmxVsro.SroUi.Wpf.Controls;

namespace JmxVsro.ServerGui;

// The window of a server module: header with the module's state, body, certification server,
// address and sessions; pages Cluster (chart, graph and log), Architecture, and the module's own
// pages. The server runs the framework life cycle on its own thread with this window as log receiver.
internal sealed class ModuleWindow : Window
{
    private readonly string[] _args;
    private readonly Action<int> _onExit;
    private readonly List<IModulePage> _pages = [];
    private readonly Dictionary<IModulePage, Button> _tabs = [];
    private readonly ContentControl _content = new();
    private readonly Border _stateDot = Ui.StatusDot();
    private readonly TextBlock _stateText = Ui.T("", "sysvalue");
    private readonly TextBlock _bodyText = Ui.T("—", "sysvalue");
    private readonly TextBlock _certText = Ui.T("—", "sysvalue");
    private readonly TextBlock _ipText = Ui.T("—", "sysvalue");
    private readonly TextBlock _sessionsText = Ui.T("0", "sysvalue");
    private readonly TextBlock _hint = Ui.T("", "caps");
    private readonly TextBlock _status = Ui.T("", "small", "muted");
    private readonly TextBlock _statusRight = Ui.T("", "small", "muted");
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly LogPage _log;
    private IModulePage? _current;
    private Thread? _server;
    private DateTime? _started;
    private bool _ended;
    private bool _closing;

    public Dialogs DialogLayer { get; } = new();
    public Toasts ToastLayer { get; } = new();

    public ModuleWindow(string[] args, IModulePage[] modulePages, Action<int> onExit)
    {
        _args = args;
        _onExit = onExit;
        ModuleGui.Window = this;
        SroWpf.Style(this);
        string module = ServerApp.Current?.ModuleName ?? "Server module";
        Title = module;
        Width = 1280;
        Height = 820;
        MinWidth = 960;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _log = new LogPage();
        _pages.Add(_log);
        _pages.Add(new ArchitecturePage());
        _pages.AddRange(modulePages);

        DockPanel page = new();
        page.Children.Add(Header(module));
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

        SelectPage(_pages[0]);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        PreviewKeyDown += OnKey;
        Closing += OnClosing;
        ContentRendered += (_, _) =>
        {
            if (_server == null)
                StartServer();
        };
        Tick();
    }

    // ---------- server thread ----------

    private void StartServer()
    {
        ServerApp.ErrorHandler = text => Ui.Post(() =>
        {
            _log.Add(0x2000000, "error: " + text);
            ToastLayer.Show(text, error: true);
        });
        _server = new Thread(() =>
        {
            int result = 0;
            int startup = ServerApp.Startup(_args, () =>
            {
                Ui.Post(() => _started = DateTime.Now);
                result = ServerApp.RunMode((flags, text) => _log.Add(flags, text), console: false);
                return result;
            });
            int code = startup != 0 ? startup : result;
            Ui.Post(() => OnServerEnded(code));
        })
        {
            IsBackground = true,
            Name = "server",
        };
        _server.Start();
    }

    private void OnServerEnded(int code)
    {
        _ended = true;
        _started = null;
        _onExit(code);
        if (code < 0)
        {
            // The framework ends silently when a start step fails (the console shows the same).
            _log.Add(0x2000000, ServerArch.SelfBody == null && ServerGlobals.CertificationIP.Length > 0
                ? $"stopped: no certification (is the certification server at {ServerGlobals.CertificationIP}:{ServerGlobals.CertificationPort} running?)"
                : "stopped: a start step failed");
        }
        Tick();
        // A stop request (MachineManager) waits for the process, so the window goes too.
        if (_closing || ServerStop.WasRequested)
        {
            Close();
            return;
        }
        ToastLayer.Show(code < 0 ? "The module stopped after an error: see the log" : "The module has stopped", error: code < 0);
    }

    // ---------- layout ----------

    private UIElement Header(string module)
    {
        StackPanel title = new()
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Ui.T(module, "h1"),
                Ui.T("SILKROAD SERVER MODULE", "h1small").With(t => t.Margin = new Thickness(0, 3, 0, 0)),
            },
        };
        StackPanel chips = Ui.Row(8,
            Chip("STATE", _stateDot, _stateText),
            Chip("BODY", null, _bodyText),
            Chip("CERTIFICATION", null, _certText),
            Chip("PUBLIC IP", null, _ipText),
            Chip("SESSIONS", null, _sessionsText));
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

    /// <summary>The instance (AgentServer_2) once started, else the module name.</summary>
    private static string InstanceTitle => ServerGlobals.InstanceName.Length > 0 ? ServerGlobals.InstanceName : ServerApp.Current?.ModuleName ?? "Server module";

    private static string Folder => ServerGlobals.ModuleDir.Length > 0 ? ServerGlobals.ModuleDir : AppContext.BaseDirectory;

    private UIElement NavBar()
    {
        Button app = Ui.Btn("Application", "menu").WithMenu(Ui.Menu(
            ("Open the module folder", () => Open(Folder)),
            ("Open Server.cfg", () => Open(System.IO.Path.Combine(Folder, "Server.cfg"))),
            ("-", null),
            ("Exit", () => Close())));
        Button server = Ui.Btn("Server", "menu").WithMenu(Ui.Menu(("Shut down", () => _ = ShutDownAsk())));

        StackPanel left = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(app);
        left.Children.Add(server.With(b => b.Margin = new Thickness(2, 0, 0, 0)));
        left.Children.Add(new Border { Width = 1, Height = 22, Background = Palette.Brush("#3a352a"), Margin = new Thickness(10, 0, 10, 0) });
        foreach (IModulePage p in _pages)
        {
            IModulePage page = p;
            Button tab = Ui.Btn(Ui.Upper(p.Title), "modtab", () => SelectPage(page)).Tip(p.Tip);
            tab.Margin = new Thickness(0, 0, 8, 0);
            _tabs[p] = tab;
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

    private void SelectPage(IModulePage page)
    {
        _current = page;
        foreach ((IModulePage p, Button b) in _tabs)
            Ui.SetOn(b, p == page);
        _content.Content = page.View;
        Ui.SetText(_hint, page.Tip.ToUpperInvariant());
        try
        {
            page.Refresh();
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (DialogLayer.IsOpen)
            return;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D9 && e.Key - Key.D1 < _pages.Count)
        {
            SelectPage(_pages[e.Key - Key.D1]);
            e.Handled = true;
        }
    }

    // ---------- state ----------

    private void Tick()
    {
        ServerApp? app = ServerApp.Current;
        ServerBody? self = ServerArch.SelfBody;
        int state = _ended ? ServerApp.StateStopped : self?.State ?? app?.PendingState ?? 0;
        _stateText.Text = Ui.Upper(BodyStates.Word(state));
        _stateText.Foreground = BodyStates.Brush(state);
        Ui.SetDot(_stateDot, state is 4 or 5 ? true : state is 6 or 7 or 8 ? false : null);
        _bodyText.Text = self != null ? $"#{self.Id}" : "—";
        _certText.Text = ServerGlobals.CertificationIP.Length > 0 ? $"{ServerGlobals.CertificationIP}:{ServerGlobals.CertificationPort}" : "—";
        _ipText.Text = ServerGlobals.PublicIPText.Length > 0 ? ServerGlobals.PublicIPText : "—";
        NetEngine? engine = _ended ? null : NetEngine.Current;
        NetEngineStatistics stats = engine?.GetStatistics() ?? default;
        _sessionsText.Text = stats.SessionUsed.ToString(CultureInfo.InvariantCulture);
        _log.Sample(stats);
        _status.Text = Folder;
        if (_started is { } started)
        {
            TimeSpan up = DateTime.Now - started;
            _statusRight.Text = $"up {(int)up.TotalHours:00}:{up.Minutes:00}:{up.Seconds:00}";
        }
        else
        {
            _statusRight.Text = _ended ? "stopped" : "starting";
        }
        Title = $"{InstanceTitle} — {BodyStates.Word(state)}";
        try
        {
            _current?.Refresh();
        }
        catch (InvalidOperationException)
        {
            // a list changed on the server thread while it was read; the next second reads it again
        }
    }

    private async Task ShutDownAsk()
    {
        if (_ended)
            return;
        if (await DialogLayer.Confirm("Shut down", $"Shut down {InstanceTitle}? Its connections are closed.", "Shut down", danger: true))
        {
            ServerApp.PostQuit();
            ToastLayer.Show("Shutting down…");
        }
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_ended || _server == null)
            return;
        e.Cancel = true;
        if (_closing)
            return;
        if (!await DialogLayer.Confirm("Exit", $"Close the window and shut down {InstanceTitle}?", "Shut down", danger: true))
            return;
        _closing = true;
        ToastLayer.Show("Shutting down…");
        if (!ServerApp.PostQuit())
        {
            // the loop has not started (startup still running): the window closes with the process
            _ended = true;
            Close();
        }
    }

    private static void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
        }
    }
}
