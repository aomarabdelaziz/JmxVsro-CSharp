using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OpenVSRO.Certification.Portal.Controls;
using OpenVSRO.Certification.Portal.Shell;

using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Modules;

// Certification / cluster control: the live chart, the server bodies as a graph with their states,
// the launcher for each body, and the log.
internal sealed class ClusterModule : IPortalModule
{
    private static readonly Color s_bodiesColor = Palette.Parse("#8fb4ff");
    private static readonly Color s_cordsColor = Palette.Parse("#e8a04f");
    private static readonly Color s_sessionsColor = Palette.Parse("#7fcf6a");

    private readonly PortalContext _ctx;
    private readonly Grid _view = Ui.Grid(null, "Auto,*,6,180");
    private readonly LiveChart _chart = new() { Height = 78 };
    private readonly TextBlock _bodiesValue = Ui.T("0", "sysvalue");
    private readonly TextBlock _cordsValue = Ui.T("0", "sysvalue");
    private readonly TextBlock _sessionsValue = Ui.T("0", "sysvalue");
    private readonly TextBlock _ceiling = Ui.T("", "caps");
    private readonly Border _sampling = new() { Padding = new Thickness(10, 2, 10, 2), CornerRadius = new CornerRadius(2), BorderThickness = new Thickness(1) };
    private readonly TopologyView _topology = new();
    private readonly Canvas _overlay = new();
    private readonly TextBlock _empty = Ui.T("", "muted");
    private readonly TextBlock _zoomText = Ui.T("", "value");
    private readonly TextBlock _infoText = Ui.T("", "small");
    private readonly Border _info;
    private readonly Button _startAll;
    private readonly Button _stopAll;
    private readonly Button _hideAll;
    private readonly Button _startSmc;
    private readonly DispatcherTimer _sample = new() { Interval = TimeSpan.FromSeconds(1) };
    private SroBorder? _card;
    private ushort? _cardFor;
    private bool _busy;
    private HashSet<string>? _localAddresses;

    public ClusterModule(PortalContext ctx)
    {
        _info = Ui.SysItem(_infoText);
        _ctx = ctx;
        _chart.AddSeries(s_bodiesColor);
        _chart.AddSeries(s_cordsColor);
        _chart.AddSeries(s_sessionsColor);

        // ---------- chart strip ----------
        StackPanel legend = Ui.Row(8,
            Legend("Bodies", s_bodiesColor, _bodiesValue, "Bodies up (Running and Standby) / all bodies"),
            Legend("Cords", s_cordsColor, _cordsValue, "Cords established / all cords"),
            Legend("Sessions", s_sessionsColor, _sessionsValue, "Modules connected to this server"));
        _sampling.Child = Ui.T("SAMPLING").With(t => { t.FontSize = 10; t.FontWeight = FontWeights.Bold; });
        SetBadge(false);
        StackPanel right = Ui.Row(14, _ceiling, _sampling);
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid top = Ui.Grid("*,Auto");
        top.Children.Add(legend);
        top.Children.Add(right);
        Grid.SetColumn(right, 1);
        Border chartStrip = new()
        {
            Padding = new Thickness(14, 8, 14, 4),
            Background = Palette.Vertical("#0f0e0c", "#0a0908"),
            BorderBrush = Palette.Brush("#2a2620"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = Ui.Column(6, top, _chart),
        };
        _view.Children.Add(chartStrip);

        // ---------- topology ----------
        _startAll = Ui.Btn("Start all", "nav", () => _ = StartAll()).Tip("Start every module with a chosen executable, parents first");
        _stopAll = Ui.Btn("Stop all", "nav", () => _ = StopAll()).Tip("Stop every module the portal started, children first");
        _hideAll = Ui.Btn("Hide all", "nav", ToggleHideAll).Tip("Hide or show the windows of the modules the portal started");
        _startSmc = Ui.Btn("Start SMC", "nav", () => _ = _ctx.StartSmcAsync())
            .Tip("Start the ServiceManager console (the location is chosen the first time; change it in Setting ▸ SMC location)");
        foreach (Button b in new[] { _startAll, _stopAll, _hideAll, _startSmc })
        {
            b.Width = 110;
            b.HorizontalAlignment = HorizontalAlignment.Left;
        }
        StackPanel buttons = new StackPanel
        {
            Margin = new Thickness(14, 52, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Children = { _startAll, _stopAll, _hideAll, new Border { Height = 8 }, _startSmc },
        }.SpaceOut(6);

        _info.Margin = new Thickness(14, 12, 0, 0);
        _info.HorizontalAlignment = HorizontalAlignment.Left;
        _info.VerticalAlignment = VerticalAlignment.Top;
        _info.Show(false);

        _zoomText.Width = 54;
        _zoomText.TextAlignment = TextAlignment.Center;
        StackPanel zoom = Ui.Row(4,
            Ui.Btn("−", "seg", () => _topology.ZoomBy(1 / 1.2)).Tip("Zoom out (−)"),
            _zoomText,
            Ui.Btn("+", "seg", () => _topology.ZoomBy(1.2)).Tip("Zoom in (+)"),
            Ui.Btn("Fit", "seg", _topology.Fit).Tip("Fit the graph (F)"));
        Border zoomBox = Ui.SysItem(zoom);
        zoomBox.Padding = new Thickness(6, 4, 6, 4);
        zoomBox.Margin = new Thickness(0, 12, 14, 0);
        zoomBox.HorizontalAlignment = HorizontalAlignment.Right;
        zoomBox.VerticalAlignment = VerticalAlignment.Top;

        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.TextAlignment = TextAlignment.Center;

        Grid graph = new() { Children = { _topology, _empty, buttons, _info, zoomBox, _overlay } };
        Grid.SetRow(graph, 1);
        _view.Children.Add(graph);

        GridSplitter split = new()
        {
            ResizeDirection = GridResizeDirection.Rows, Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch,
            Style = (Style)Application.Current.FindResource("Splitter"),
        };
        Grid.SetRow(split, 2);
        _view.Children.Add(split);

        Border logBox = new()
        {
            Background = Palette.Vertical("#0c0b09", "#080706"),
            BorderBrush = Palette.Brush("#2a2620"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new LogPanel(),
        };
        Grid.SetRow(logBox, 3);
        _view.Children.Add(logBox);

        _topology.NodeClicked += OnNodeClicked;
        _topology.ViewChanged += () =>
        {
            _zoomText.Text = $"{_topology.Zoom * 100:0}%";
            PlaceCard();
        };
        _ctx.TopologyChanged += Rebuild;
        _ctx.ServerChanged += Rebuild;
        _ctx.LauncherChanged += Rebuild;
        _ctx.SessionsChanged += UpdateValues;
        _sample.Tick += (_, _) => Sample();
        _sample.Start();
        Rebuild();
    }

    public string Title => "Cluster control";
    public string Tip => "F5 reload · F fit · click a node";
    public FrameworkElement View => _view;

    public void Activated() => Rebuild();

    public void Deactivated() => CloseCard();

    public bool OnKey(KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox)
            return false;
        switch (e.Key)
        {
            case Key.F:
                _topology.Fit();
                return true;
            case Key.Add or Key.OemPlus:
                _topology.ZoomBy(1.2);
                return true;
            case Key.Subtract or Key.OemMinus:
                _topology.ZoomBy(1 / 1.2);
                return true;
            case Key.Escape when _card != null:
                CloseCard();
                _topology.Select(null);
                return true;
        }
        return false;
    }

    private static Border Legend(string name, Color color, TextBlock value, string tip)
    {
        value.MinWidth = 0;
        StackPanel row = Ui.Row(8, Ui.Swatch(color), Ui.T(Ui.Upper(name), "syslabel"), value);
        return Ui.SysItem(row).Tip(tip);
    }

    // ---------- data ----------

    private (int BlueBodies, int Bodies, int UpCords, int Cords) Counts()
    {
        lock (_ctx.Host.TopologyLock)
        {
            Topology? t = _ctx.Host.Topology;
            if (t == null)
                return (0, 0, 0, 0);
            return (t.Bodies.Count(b => BodyState.IsRunning(b.State)), t.Bodies.Count,
                    t.Cords.Count(c => c.State == BodyState.CordEstablished), t.Cords.Count);
        }
    }

    private void Sample()
    {
        (int blue, int bodies, int up, _) = Counts();
        _chart.MinCeiling = Math.Max(4, bodies);
        _chart.Push(blue, up, _ctx.Host.Sessions().Count);
        _ceiling.Text = $"CEILING {_chart.Ceiling:0} · 1 SAMPLE / SECOND";
        bool live = _ctx.Host.IsRunning;
        SetBadge(live);
        ((TextBlock)_sampling.Child!).Text = live ? "SAMPLING" : "IDLE";
        UpdateValues();
    }

    private void UpdateValues()
    {
        (int blue, int bodies, int up, int cords) = Counts();
        _bodiesValue.Text = $"{blue}/{bodies}";
        _cordsValue.Text = $"{up}/{cords}";
        _sessionsValue.Text = _ctx.Host.Sessions().Count.ToString(CultureInfo.InvariantCulture);
    }

    private void Rebuild()
    {
        List<TopologyNode> nodes = [];
        lock (_ctx.Host.TopologyLock)
        {
            if (_ctx.Host.Topology is { } t)
            {
                ushort certId = t.CertBody?.Id ?? 0;
                foreach (ServerBody b in t.Bodies)
                {
                    ushort parent = b.CertifierId;
                    ServerCord? cord = t.Cords.FirstOrDefault(c => (c.ChildId == b.Id && c.ParentId == parent)
                                                                  || (c.ChildId == parent && c.ParentId == b.Id));
                    nodes.Add(new TopologyNode
                    {
                        Id = b.Id, Module = t.ModuleName(b.ModuleId), State = b.State, Port = b.BindPort, ParentId = parent,
                        CordState = cord?.State, Primary = b.Id == certId, StateWord = b.Id == certId ? "This server" : StateText.Body(b.State),
                        RunningHere = _ctx.Launcher.ProcessOf(b.Id) != null, HiddenHere = _ctx.Launcher.IsHidden(b.Id),
                        HasLaunch = _ctx.Settings.LaunchFor(b.Id) != null,
                    });
                }
            }
        }
        _topology.SetNodes(nodes);
        _zoomText.Text = $"{_topology.Zoom * 100:0}%";
        _empty.Show(nodes.Count == 0);
        _empty.Text = _ctx.Host.State switch
        {
            HostState.Starting => "Loading the certification tables…",
            _ when !_ctx.ConfigExists => "No configuration yet.\nFill in the Configuration page and save it.",
            _ => "The certification server is stopped.\nStart it from Server ▸ Start.",
        };
        _hideAll.Content = new TextBlock { Text = _ctx.Launcher.AnyHidden ? "Show all" : "Hide all" };
        _stopAll.IsEnabled = !_busy && _ctx.Launcher.RunningCount > 0;
        _hideAll.IsEnabled = _ctx.Launcher.RunningCount > 0;
        _startAll.IsEnabled = !_busy && nodes.Count > 0;
        UpdateValues();
        UpdateInfo();
        if (_cardFor is { } id)
        {
            if (_topology.Node(id) is { } n)
                ShowCard(n);
            else
                CloseCard();
        }
    }

    // The strip over the graph: the selected body in one line.
    private void UpdateInfo()
    {
        if (_topology.Selected is not { } id || Describe(id) is not { } d)
        {
            _info.Show(false);
            return;
        }
        _info.Show(true);
        _infoText.Text = $"body {id} · module {d.ModuleId} · {d.Machine} :{d.Port} · {d.Where}";
    }

    private sealed record BodyDetails(byte ModuleId, string Module, string Machine, string IP, ushort Port, string Where,
                                      string State, string Cord, string Certifier, bool Local);

    private BodyDetails? Describe(ushort id)
    {
        lock (_ctx.Host.TopologyLock)
        {
            if (_ctx.Host.Topology is not { } t || t.Body(id) is not { } b)
                return null;
            ServerMachine? m = t.Machine(b.MachineId);
            string where = string.Join(" / ", new[]
            {
                b.DivisionId != 0 ? t.Divisions.FirstOrDefault(d => d.Id == b.DivisionId)?.Name ?? $"division {b.DivisionId}" : "-",
                b.FarmId != 0 ? t.Farms.FirstOrDefault(f => f.Id == b.FarmId)?.Name ?? $"farm {b.FarmId}" : "-",
                b.ShardId != 0 ? t.Shards.FirstOrDefault(s => s.Id == b.ShardId)?.Name ?? $"shard {b.ShardId}" : "-",
            });
            ServerCord? cord = t.Cords.FirstOrDefault(c => c.ChildId == b.Id && c.ParentId == b.CertifierId);
            string cordText = cord != null
                ? $"cord #{cord.Id} to body {cord.ParentId}: {BodyState.CordName(cord.State)} ({(cord.BindType != 0 ? "private" : "public")})"
                : "no cord to the certifier";
            string certifier = t.Body(b.CertifierId) is { } c ? $"{c.Id}-{t.ModuleName(c.ModuleId)}" : "-";
            bool local = m != null && (IsLocal(m.PrivateIP) || IsLocal(m.PublicIP));
            return new BodyDetails(b.ModuleId, t.ModuleName(b.ModuleId), m?.Name ?? $"machine {b.MachineId}",
                m?.PrivateIP ?? "?", b.BindPort, where, StateText.BodyLong(b.State), cordText, certifier, local);
        }
    }

    private bool IsLocal(string ip)
    {
        if (_localAddresses == null)
        {
            _localAddresses = ["127.0.0.1", "0.0.0.0", "localhost"];
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    foreach (UnicastIPAddressInformation a in ni.GetIPProperties().UnicastAddresses)
                        _localAddresses.Add(a.Address.ToString());
                }
            }
            catch (NetworkInformationException)
            {
            }
        }
        return _localAddresses.Contains(ip) || (IPAddress.TryParse(ip, out IPAddress? a2) && IPAddress.IsLoopback(a2));
    }

    // ---------- node card ----------

    private void OnNodeClicked(TopologyNode? n)
    {
        UpdateInfo();
        if (n == null)
            CloseCard();
        else
            ShowCard(n);
    }

    private void CloseCard()
    {
        _overlay.Children.Clear();
        _card = null;
        _cardFor = null;
    }

    private void ShowCard(TopologyNode n)
    {
        if (Describe(n.Id) is not { } d)
        {
            CloseCard();
            return;
        }
        LaunchEntry? launch = _ctx.Settings.LaunchFor(n.Id);
        Process? mine = _ctx.Launcher.ProcessOf(n.Id);
        string status;
        if (n.Primary)
            status = "this server (the portal)";
        else if (mine != null)
            status = $"running here · PID {mine.Id}{(_ctx.Launcher.IsHidden(n.Id) ? " · hidden" : "")}";
        else if (launch != null && ModuleLauncher.FindForeign(launch.ExePath) is { } other)
            status = $"running, not started here · PID {other.Id}";
        else
            status = "not started here";

        StackPanel body = new();
        TextBlock title = Ui.T(n.Label, "gold");
        title.FontWeight = FontWeights.Bold;
        title.FontSize = 14;
        body.Children.Add(title);
        body.Children.Add(Ui.T($"{d.Machine} · {d.IP} :{d.Port}{(d.Local ? "" : " · remote machine")}", "small"));
        body.Children.Add(Ui.T($"module {d.ModuleId} · {d.Where}", "small", "muted"));
        body.Children.Add(Ui.T($"state {d.State} · certifier {d.Certifier}", "small", "muted"));
        body.Children.Add(Ui.T(d.Cord, "small", "muted"));
        TextBlock st = Ui.T(status, "small");
        st.Foreground = Palette.Brush(mine != null ? Palette.Good : Palette.Value);
        st.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(st);
        TextBlock exe = Ui.T(launch?.ExePath ?? "no executable chosen", "small", "muted");
        exe.TextTrimming = TextTrimming.CharacterEllipsis;
        exe.MaxWidth = 300;
        if (launch != null)
            exe.Tip(launch.ExePath + (launch.Arguments.Length > 0 ? " " + launch.Arguments : ""));
        body.Children.Add(exe);

        if (!n.Primary)
        {
            ushort id = n.Id;
            string label = n.Label;
            Button browse = Ui.Btn("Browse", "seg", () => _ = Browse(id, label)).Tip("Choose the executable of this module");
            Button start = Ui.Btn("Start", "seg", () =>
            {
                if (_ctx.Launcher.Start(id, label) is { } err)
                    _ctx.Toast(err, error: true);
            });
            start.IsEnabled = launch != null && mine == null;
            Button stop = Ui.Btn("Stop", "seg", () => _ = StopOne(id, label));
            stop.IsEnabled = mine != null;
            Button hide = Ui.Btn(_ctx.Launcher.IsHidden(id) ? "Show" : "Hide", "seg", () => _ctx.Launcher.ToggleHidden(id));
            hide.IsEnabled = mine != null;
            StackPanel row = Ui.Row(6, browse, start, stop, hide);
            row.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(row);
        }

        _card = SroBorder.NodeCard(body.SpaceOut(3));
        _card.Width = 330;
        _cardFor = n.Id;
        _overlay.Children.Clear();
        _overlay.Children.Add(_card);
        PlaceCard();
    }

    private void PlaceCard()
    {
        if (_card == null || _cardFor is not { } id || _topology.Node(id) is not { } n)
            return;
        Point p = _topology.ScreenOf(n);
        double w = 330, h = _card.DesiredSize.Height > 0 ? _card.DesiredSize.Height : 210;
        double x = p.X + 70 * _topology.Zoom + 10;
        if (x + w > _topology.ActualWidth - 8)
            x = p.X - 70 * _topology.Zoom - w - 10;
        double y = Math.Clamp(p.Y - 40, 8, Math.Max(8, _topology.ActualHeight - h - 8));
        Canvas.SetLeft(_card, Math.Max(8, x));
        Canvas.SetTop(_card, y);
    }

    private async Task Browse(ushort id, string label)
    {
        LaunchEntry? current = _ctx.Settings.LaunchFor(id);
        string? dir = current != null ? Path.GetDirectoryName(current.ExePath) : _ctx.Settings.Launch.Values.Select(v => Path.GetDirectoryName(v.ExePath)).FirstOrDefault();
        Microsoft.Win32.OpenFileDialog dlg = new() { Title = $"Executable of {label}", Filter = "Programs|*.exe" };
        if (dir != null && Directory.Exists(dir))
            dlg.InitialDirectory = dir;
        if (dlg.ShowDialog(_ctx.Window) != true)
            return;
        string path = dlg.FileName;

        TextBox args = Ui.Input("none");
        args.Text = current?.Arguments ?? "";
        StackPanel form = Ui.Column(6, Ui.P(path, "small"), Ui.T("COMMAND LINE ARGUMENTS", "fieldlabel"), args);
        int r = await _ctx.Dialogs.Run($"Launch {label}", form, ["Save", "Cancel"], 0, 1, focus: args, width: 520);
        if (r != 0)
            return;
        _ctx.Settings.SetLaunch(id, new LaunchEntry { ExePath = path, Arguments = args.Text?.Trim() ?? "" });
        _ctx.Toast($"{label}: {Path.GetFileName(path)}");
        Rebuild();
    }

    private async Task StopOne(ushort id, string label)
    {
        if (!await _ctx.Dialogs.Confirm("Stop module", $"Stop {label}? Its window is asked to close, then the process is ended.",
                "Stop", danger: true))
            return;
        await _ctx.Launcher.StopAsync(id, label);
    }

    // Bodies with an executable, parents before children.
    private List<TopologyNode> LaunchOrder() =>
        [.. _topology.Nodes.Where(n => !n.Primary && _ctx.Settings.LaunchFor(n.Id) != null)
            .OrderBy(n => n.Depth).ThenBy(n => n.Id)];

    private async Task StartAll()
    {
        List<TopologyNode> order = LaunchOrder().Where(n => _ctx.Launcher.ProcessOf(n.Id) == null).ToList();
        if (order.Count == 0)
        {
            _ctx.Toast("Nothing to start: choose the executables with Browse on each node", error: _ctx.Settings.Launch.Count == 0);
            return;
        }
        _busy = true;
        Rebuild();
        try
        {
            int started = 0;
            foreach (TopologyNode n in order)
            {
                if (_ctx.Launcher.Start(n.Id, n.Label) is { } err)
                    _ctx.Toast(err, error: true);
                else
                    ++started;
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(_ctx.Settings.StartAllDelay, 0, 30)));
            }
            _ctx.Toast($"{started} module(s) started");
        }
        finally
        {
            _busy = false;
            Rebuild();
        }
    }

    private async Task StopAll()
    {
        List<TopologyNode> order = LaunchOrder().Where(n => _ctx.Launcher.ProcessOf(n.Id) != null).Reverse().ToList();
        if (order.Count == 0)
            return;
        if (!await _ctx.Dialogs.Confirm("Stop all",
                $"Stop the {order.Count} module(s) the portal started? Modules started elsewhere are not touched.", "Stop all", danger: true))
            return;
        _busy = true;
        Rebuild();
        try
        {
            foreach (TopologyNode n in order)
                await _ctx.Launcher.StopAsync(n.Id, n.Label);
        }
        finally
        {
            _busy = false;
            Rebuild();
        }
    }

    // The SAMPLING / IDLE badge: blue while the server runs.
    private void SetBadge(bool live)
    {
        _sampling.BorderBrush = Palette.Brush(live ? "#36508a" : "#5a4520");
        _sampling.Background = live ? Palette.Vertical("#4f9be8", "#2763b8") : Palette.Brush("#1e1708");
        if (_sampling.Child is TextBlock t)
            t.Foreground = Palette.Brush(live ? "#ffffff" : "#e8c97a");
    }

    private void ToggleHideAll() => _ctx.Launcher.SetAllHidden(!_ctx.Launcher.AnyHidden);
}
