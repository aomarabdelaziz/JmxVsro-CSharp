using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.ServerGui;

// Cluster: like the portal's cluster control. The engine counters as a chart (one sample a second),
// the bodies of the certification answer as a tree (each under its certifier) with this module
// highlighted and the cords coloured by state, and the module's log below.
internal sealed class LogPage : IModulePage
{
    private static readonly Color s_sessions = Palette.Parse("#8fb4ff");
    private static readonly Color s_files = Palette.Parse("#e8a04f");
    private static readonly Color s_users = Palette.Parse("#7fcf6a");

    private readonly Grid _view = Ui.Grid(null, "Auto,*,6,220");
    private readonly LiveChart _chart = new() { Height = 78 };
    private readonly TextBlock _sessions = Ui.T("0", "sysvalue");
    private readonly TextBlock _files = Ui.T("0", "sysvalue");
    private readonly TextBlock _users = Ui.T("0", "sysvalue");
    private readonly TextBlock _ceiling = Ui.T("", "caps");
    private readonly TopologyView _graph = new() { LeftInset = 30 };
    private readonly Canvas _overlay = new();
    private readonly TextBlock _empty = Ui.T("Not certified yet: the cluster appears with the certification answer.", "muted");
    private readonly TextBlock _graphInfo = Ui.T("", "caps");
    private readonly TextBlock _zoom = Ui.T("", "value");
    private readonly LogView _logView = new([("All types", 0), ("Warnings and fatal", 1), ("Fatal only", 2)],
        sourceHeader: "MODULE", sourceWidth: 150);
    private SroBorder? _card;
    private ushort? _cardFor;
    private string? _lastKey;
    private bool _selfSelected;

    public LogPage()
    {
        _chart.AddSeries(s_sessions);
        _chart.AddSeries(s_files);
        _chart.AddSeries(s_users);
        StackPanel legend = Ui.Row(8,
            Legend("Sessions", s_sessions, _sessions, "Sessions of the network engine (clients and servers)"),
            Legend("Open files", s_files, _files, "Files the engine has open for sending"),
            Legend("File users", s_users, _users, "Sessions that are receiving a file"));
        Grid top = Ui.Grid("*,Auto");
        top.Children.Add(legend);
        _ceiling.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(_ceiling);
        Grid.SetColumn(_ceiling, 1);
        _view.Children.Add(new Border
        {
            Padding = new Thickness(14, 8, 14, 4),
            Background = Palette.Vertical("#0f0e0c", "#0a0908"),
            BorderBrush = Palette.Brush("#2a2620"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = Ui.Column(6, top, _chart),
        });

        // graph with its title strip, zoom box and node card
        _graphInfo.Margin = new Thickness(16, 12, 0, 0);
        _graphInfo.HorizontalAlignment = HorizontalAlignment.Left;
        _graphInfo.VerticalAlignment = VerticalAlignment.Top;
        _zoom.Width = 54;
        _zoom.TextAlignment = TextAlignment.Center;
        StackPanel zoom = Ui.Row(4,
            Ui.Btn("−", "seg", () => _graph.ZoomBy(1 / 1.2)).Tip("Zoom out"),
            _zoom,
            Ui.Btn("+", "seg", () => _graph.ZoomBy(1.2)).Tip("Zoom in"),
            Ui.Btn("Fit", "seg", _graph.Fit).Tip("Fit the graph"));
        Border zoomBox = Ui.SysItem(zoom);
        zoomBox.Padding = new Thickness(6, 4, 6, 4);
        zoomBox.Margin = new Thickness(0, 10, 14, 0);
        zoomBox.HorizontalAlignment = HorizontalAlignment.Right;
        zoomBox.VerticalAlignment = VerticalAlignment.Top;
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        Grid graph = new() { Children = { _graph, _empty, _graphInfo, zoomBox, _overlay } };
        Grid.SetRow(graph, 1);
        _view.Children.Add(graph);
        _graph.NodeClicked += n =>
        {
            if (n == null)
                CloseCard();
            else
                ShowCard(n.Id);
        };
        _graph.ViewChanged += () =>
        {
            _zoom.Text = $"{_graph.Zoom * 100:0}%";
            PlaceCard();
        };

        GridSplitter split = new()
        {
            ResizeDirection = GridResizeDirection.Rows, Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch,
            Style = (Style)Application.Current.FindResource("Splitter"),
        };
        Grid.SetRow(split, 2);
        _view.Children.Add(split);
        Border log = new()
        {
            Background = Palette.Vertical("#0c0b09", "#080706"),
            BorderBrush = Palette.Brush("#2a2620"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = _logView,
        };
        Grid.SetRow(log, 3);
        _view.Children.Add(log);
        _view.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _card != null)
            {
                CloseCard();
                e.Handled = true;
            }
            else if (e.Key == Key.F && e.OriginalSource is not TextBox)
            {
                _graph.Fit();
                e.Handled = true;
            }
        };
    }

    public string Title => "Cluster";
    public string Tip => "F fit · click a node · the log below";
    public FrameworkElement View => _view;

    private static Border Legend(string name, Color color, TextBlock value, string tip)
    {
        value.MinWidth = 0;
        StackPanel row = Ui.Row(8, Ui.Swatch(color), Ui.T(Ui.Upper(name), "syslabel"), value);
        return Ui.SysItem(row).Tip(tip);
    }

    // One sample of the engine counters (every second, on the UI thread).
    public void Sample(NetEngineStatistics s)
    {
        _chart.Push(s.SessionUsed, s.OpenFiles, s.FileUsers);
        _sessions.Text = s.SessionUsed.ToString(CultureInfo.InvariantCulture);
        _files.Text = s.OpenFiles.ToString(CultureInfo.InvariantCulture);
        _users.Text = s.FileUsers.ToString(CultureInfo.InvariantCulture);
        _ceiling.Text = $"CEILING {_chart.Ceiling:0} · 1 SAMPLE / SECOND";
    }

    // A log line of the framework (any thread): the high byte of the flags is the level
    // (0 notify, 1 warning, 2 fatal).
    public void Add(uint flags, string text)
    {
        int level = (int)Math.Min(flags >> 24, 3);
        Brush brush = level switch
        {
            0 => Palette.Brush("#8fb4ff"),
            1 => Palette.Brush("#e0b04f"),
            2 => Palette.Brush("#e06464"),
            _ => Palette.Brush("#a39a85"),
        };
        string name = Log.LevelName(flags);
        _logView.Add(new LogItem(DateTime.Now, ServerGlobals.ServiceName, level, name.Length > 0 ? name : "unknown", text, brush));
    }

    // The graph from the architecture (every second while shown; redrawn when a state changed).
    public void Refresh()
    {
        ServerBody[] bodies = [.. ServerArch.Bodies ?? []];
        ServerCord[] cords = [.. ServerArch.Cords ?? []];
        ushort self = ServerArch.SelfBody?.Id ?? 0;
        string key = $"{self}|" + string.Join(";", bodies.Select(b => $"{b.Id}:{b.State}")) + "|" + string.Join(";", cords.Select(c => $"{c.Id}:{c.Status}"));
        if (key == _lastKey)
            return;
        _lastKey = key;
        List<TopologyNode> nodes = [];
        foreach (ServerBody b in bodies)
        {
            ServerCord? cord = cords.FirstOrDefault(c => (c.FromId == b.Id && c.ToId == b.ParentId) || (c.FromId == b.ParentId && c.ToId == b.Id));
            nodes.Add(new TopologyNode
            {
                Id = b.Id, Module = b.Module?.Name ?? "?", State = unchecked((uint)b.State), Port = b.Port, ParentId = b.ParentId,
                CordState = cord?.Status, Primary = b.Id == self,
                StateWord = b.Id == self ? $"This module · {BodyStates.Word(b.State)}" : BodyStates.Word(b.State),
            });
        }
        _graph.SetNodes(nodes);
        if (!_selfSelected && self != 0)
        {
            _selfSelected = true;
            _graph.Select(self);
        }
        _empty.Show(nodes.Count == 0);
        int up = bodies.Count(b => b.State is 4 or 5);
        _graphInfo.Text = nodes.Count == 0 ? "" : $"CLUSTER · {nodes.Count} SERVERS · {up} UP · CLICK A NODE";
        _zoom.Text = $"{_graph.Zoom * 100:0}%";
        if (_cardFor is { } id)
            ShowCard(id);
    }

    // ---------- node card ----------

    private void CloseCard()
    {
        _overlay.Children.Clear();
        _card = null;
        _cardFor = null;
    }

    private void ShowCard(ushort id)
    {
        if (ServerArch.FindBody(id) is not { } b || _graph.Node(id) is null)
        {
            CloseCard();
            return;
        }
        ushort self = ServerArch.SelfBody?.Id ?? 0;
        ServerArch.CountCordsForBody(id, out uint nCords, out uint nConnected);
        ServerCord? up = ServerArch.Cords?.FirstOrDefault(c => c.FromId == id && c.ToId == b.ParentId);
        string certifier = ServerArch.FindBody(b.ParentId) is { } p ? $"{p.Id}-{p.Module?.Name}" : "-";
        StackPanel body = new();
        TextBlock title = Ui.T($"{b.Id}-{b.Module?.Name}{(id == self ? "  (this module)" : "")}", "gold");
        title.FontWeight = FontWeights.Bold;
        title.FontSize = 14;
        body.Children.Add(title);
        body.Children.Add(Ui.T($"{b.Machine?.Name ?? "?"} · {b.Machine?.PrivateIP ?? "?"} :{b.Port}", "small"));
        string where = string.Join(" / ", new[]
        {
            b.Division?.Name ?? "-", b.Farm?.Name ?? "-", b.Shard?.Name ?? "-",
        });
        body.Children.Add(Ui.T($"module {b.ModuleId} · {where}", "small", "muted"));
        TextBlock st = Ui.T($"state {BodyStates.Long(b.State)} · certifier {certifier}", "small");
        st.Foreground = BodyStates.Brush(b.State);
        body.Children.Add(st);
        body.Children.Add(Ui.T(up != null
            ? $"cord #{up.Id} to the certifier: {BodyStates.Cord(up.Status)} ({(up.Private != 0 ? "private" : "public")})"
            : "no cord to the certifier", "small", "muted"));
        body.Children.Add(Ui.T($"{nConnected} of {nCords} cords connected", "small", "muted"));
        _card = SroBorder.NodeCard(body.SpaceOut(3));
        _card.Width = 330;
        _cardFor = id;
        _overlay.Children.Clear();
        _overlay.Children.Add(_card);
        PlaceCard();
    }

    private void PlaceCard()
    {
        if (_card == null || _cardFor is not { } id || _graph.Node(id) is not { } n)
            return;
        Point p = _graph.ScreenOf(n);
        double w = 330, h = _card.DesiredSize.Height > 0 ? _card.DesiredSize.Height : 170;
        double x = p.X + 70 * _graph.Zoom + 10;
        if (x + w > _graph.ActualWidth - 8)
            x = p.X - 70 * _graph.Zoom - w - 10;
        Canvas.SetLeft(_card, Math.Max(8, x));
        Canvas.SetTop(_card, Math.Clamp(p.Y - 40, 8, Math.Max(8, _graph.ActualHeight - h - 8)));
    }
}
