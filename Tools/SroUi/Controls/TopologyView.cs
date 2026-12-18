using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;


namespace OpenVSRO.SroUi.Controls;

// One server body as the graph shows it.
public sealed class TopologyNode
{
    public ushort Id { get; init; }
    public string Module { get; init; } = "";
    public uint State { get; init; }
    public ushort Port { get; init; }
    public ushort ParentId { get; init; }
    // State of the cord between the body and its parent, if there is one.
    public uint? CordState { get; init; }
    // Laid out first among the roots (the certification body in the portal, this module in a module
    // window).
    public bool Primary { get; init; }
    // State in words under the label ("Running", "This server" ...); the vSRO state names without it.
    public string? StateWord { get; init; }
    // Started from the portal and running / hidden; an executable is chosen.
    public bool RunningHere { get; init; }
    public bool HiddenHere { get; init; }
    public bool HasLaunch { get; init; }

    public string Label => $"{Id}-{Module}";

    internal TopologyNode? Parent;
    internal readonly List<TopologyNode> Children = [];
    // Depth in the tree (0 for a root).
    public int Depth { get; internal set; }
    internal Point Position;
}

// The server bodies as a tree from the certification body (a body hangs under its certifier), drawn
// left to right with orthogonal cords like the cluster view of the screenshots, in the Silkroad
// palette. Drag to pan, wheel to zoom, click a node to select it.
public sealed class TopologyView : Control
{
    private const double ColumnWidth = 220;
    private const double RowHeight = 92;
    private const double MinZoom = 0.3;
    private const double MaxZoom = 2.5;

    private static readonly Typeface s_label = new("Segoe UI", FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Typeface s_small = new("Segoe UI");
    private static readonly IBrush s_text = new ImmutableSolidColorBrush(Color.Parse("#e9e2cf"));
    private static readonly IBrush s_muted = new ImmutableSolidColorBrush(Color.Parse("#8a8270"));
    private static readonly IPen s_gridPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#0d0c0a")), 1);
    private static readonly IPen s_cordIdle = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#5a5446")), 1,
        new ImmutableDashStyle([2, 3], 0));
    private static readonly IPen s_cordUp = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#c9a24c")), 1.4);
    private static readonly IPen s_bezel = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#6b6f78")), 1);
    private static readonly IBrush s_bezelFill = new ImmutableSolidColorBrush(Color.Parse("#16181c"));
    private static readonly IBrush s_stand = new ImmutableSolidColorBrush(Color.Parse("#4a4e57"));
    private static readonly IBrush s_select = new ImmutableSolidColorBrush(Color.Parse("#24e8c97a"));
    private static readonly IPen s_selectPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#e8c97a")), 1);
    private static readonly IBrush s_hover = new ImmutableSolidColorBrush(Color.Parse("#10e8c97a"));
    private static readonly IBrush s_runningBadge = new ImmutableSolidColorBrush(Color.Parse("#7fcf6a"));
    private static readonly IPen s_badgePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#000000")), 1);
    private static readonly IPen s_launchPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#7a7466")), 1);

    private List<TopologyNode> _nodes = [];
    private double _zoom = 0.9;
    private Vector _pan = new(40, 40);
    private bool _fitted;
    private Point? _dragStart;
    private Vector _panStart;
    private bool _dragged;
    private TopologyNode? _hover;

    public TopologyView()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    // Space on the left the buttons cover, kept free when fitting.
    public double LeftInset { get; set; } = 130;

    public ushort? Selected { get; private set; }
    public IReadOnlyList<TopologyNode> Nodes => _nodes;
    public double Zoom => _zoom;

    // A node was clicked (null: the background).
    public event Action<TopologyNode?>? NodeClicked;
    // Zoom or pan changed.
    public event Action? ViewChanged;

    public void SetNodes(IEnumerable<TopologyNode> nodes)
    {
        _nodes = Layout([.. nodes]);
        if (Selected is { } s && _nodes.All(n => n.Id != s))
            Selected = null;
        if (!_fitted && _nodes.Count > 0 && Bounds.Width > 0)
        {
            Fit();
            _fitted = true;
        }
        InvalidateVisual();
    }

    public void Select(ushort? id)
    {
        Selected = id;
        InvalidateVisual();
    }

    public TopologyNode? Node(ushort id) => _nodes.FirstOrDefault(n => n.Id == id);

    // Screen position of a node's centre.
    public Point ScreenOf(TopologyNode n) => new(n.Position.X * _zoom + _pan.X, n.Position.Y * _zoom + _pan.Y);

    // ---------- layout ----------

    private static List<TopologyNode> Layout(List<TopologyNode> nodes)
    {
        Dictionary<ushort, TopologyNode> byId = [];
        foreach (TopologyNode n in nodes)
            byId.TryAdd(n.Id, n);
        foreach (TopologyNode n in nodes)
        {
            n.Children.Clear();
            n.Parent = null;
        }
        foreach (TopologyNode n in nodes)
        {
            if (n.ParentId != n.Id && byId.TryGetValue(n.ParentId, out TopologyNode? p) && !IsAncestor(n, p))
            {
                n.Parent = p;
                p.Children.Add(n);
            }
        }
        foreach (TopologyNode n in nodes)
            n.Children.Sort((a, b) => Subtree(a).CompareTo(Subtree(b)) is var c && c != 0 ? c : a.Id.CompareTo(b.Id));

        // Roots: the certification body first.
        List<TopologyNode> roots = [.. nodes.Where(n => n.Parent == null)
            .OrderByDescending(n => n.Primary).ThenBy(n => n.Id)];
        int row = 0;
        foreach (TopologyNode r in roots)
            Place(r, 0, ref row);
        return nodes;
    }

    private static bool IsAncestor(TopologyNode node, TopologyNode candidate)
    {
        for (TopologyNode? p = candidate; p != null; p = p.Parent)
        {
            if (p == node)
                return true;
        }
        return false;
    }

    private static int Subtree(TopologyNode n) => 1 + n.Children.Sum(Subtree);

    private static void Place(TopologyNode n, int depth, ref int row)
    {
        n.Depth = depth;
        if (n.Children.Count == 0)
        {
            n.Position = new Point(depth * ColumnWidth, row++ * RowHeight);
            return;
        }
        foreach (TopologyNode c in n.Children)
            Place(c, depth + 1, ref row);
        n.Position = new Point(depth * ColumnWidth, (n.Children[0].Position.Y + n.Children[^1].Position.Y) / 2);
    }

    // ---------- view ----------

    public void Fit()
    {
        if (_nodes.Count == 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;
        double minX = _nodes.Min(n => n.Position.X) - 70, maxX = _nodes.Max(n => n.Position.X) + 70;
        double minY = _nodes.Min(n => n.Position.Y) - 40, maxY = _nodes.Max(n => n.Position.Y) + 60;
        double w = Math.Max(1, Bounds.Width - LeftInset - 30), h = Math.Max(1, Bounds.Height - 50);
        _zoom = Math.Clamp(Math.Min(w / (maxX - minX), h / (maxY - minY)), MinZoom, 1.2);
        _pan = new Vector(LeftInset + (w - (maxX - minX) * _zoom) / 2 - minX * _zoom,
                          40 + (h - (maxY - minY) * _zoom) / 2 - minY * _zoom);
        ViewChanged?.Invoke();
        InvalidateVisual();
    }

    public void ZoomBy(double factor, Point? around = null)
    {
        Point c = around ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        double z = Math.Clamp(_zoom * factor, MinZoom, MaxZoom);
        _pan = new Vector(c.X - (c.X - _pan.X) * z / _zoom, c.Y - (c.Y - _pan.Y) * z / _zoom);
        _zoom = z;
        ViewChanged?.Invoke();
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!_fitted && _nodes.Count > 0)
        {
            Fit();
            _fitted = true;
        }
    }

    private TopologyNode? HitTest(Point screen)
    {
        Point w = new((screen.X - _pan.X) / _zoom, (screen.Y - _pan.Y) / _zoom);
        double labels = Math.Max(30, 26 / _zoom);
        return _nodes.FirstOrDefault(n => new Rect(n.Position.X - 60, n.Position.Y - 28, 120, 52 + labels).Contains(w));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Focus();
        _dragStart = e.GetPosition(this);
        _panStart = _pan;
        _dragged = false;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point p = e.GetPosition(this);
        if (_dragStart is { } start)
        {
            Vector d = p - start;
            if (_dragged || Math.Abs(d.X) + Math.Abs(d.Y) > 4)
            {
                _dragged = true;
                _pan = _panStart + d;
                Cursor = new Cursor(StandardCursorType.SizeAll);
                ViewChanged?.Invoke();
                InvalidateVisual();
            }
            return;
        }
        TopologyNode? hover = HitTest(p);
        if (hover != _hover)
        {
            _hover = hover;
            Cursor = new Cursor(hover != null ? StandardCursorType.Hand : StandardCursorType.Arrow);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragStart == null)
            return;
        e.Pointer.Capture(null);
        _dragStart = null;
        Cursor = new Cursor(StandardCursorType.Arrow);
        if (_dragged)
            return;
        TopologyNode? n = HitTest(e.GetPosition(this));
        Selected = n?.Id;
        InvalidateVisual();
        NodeClicked?.Invoke(n);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover != null)
        {
            _hover = null;
            InvalidateVisual();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomBy(Math.Pow(1.12, e.Delta.Y), e.GetPosition(this));
        e.Handled = true;
    }

    // ---------- drawing ----------

    public override void Render(DrawingContext ctx)
    {
        Rect bounds = new(Bounds.Size);
        ctx.FillRectangle(Brushes.Transparent, bounds);

        // a faint grid in world space
        double step = 40 * _zoom;
        if (step >= 12)
        {
            IPen gridPen = s_gridPen;
            for (double x = _pan.X % step; x < bounds.Width; x += step)
                ctx.DrawLine(gridPen, new Point(x, 0), new Point(x, bounds.Height));
            for (double y = _pan.Y % step; y < bounds.Height; y += step)
                ctx.DrawLine(gridPen, new Point(0, y), new Point(bounds.Width, y));
        }

        using (ctx.PushTransform(Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_pan.X, _pan.Y)))
        {
            foreach (TopologyNode n in _nodes.Where(n => n.Children.Count > 0))
                DrawCords(ctx, n);
            foreach (TopologyNode n in _nodes)
                DrawNode(ctx, n);
        }
    }

    private static void DrawCords(DrawingContext ctx, TopologyNode p)
    {
        double x0 = p.Position.X + 30;
        double mx = p.Position.X + ColumnWidth / 2;
        IPen trunk = p.Children.Any(c => c.CordState == 2u) ? s_cordUp : s_cordIdle;
        ctx.DrawLine(trunk, new Point(x0, p.Position.Y - 4), new Point(mx, p.Position.Y - 4));
        double top = Math.Min(p.Position.Y, p.Children.Min(c => c.Position.Y)) - 4;
        double bottom = Math.Max(p.Position.Y, p.Children.Max(c => c.Position.Y)) - 4;
        ctx.DrawLine(s_cordIdle, new Point(mx, top), new Point(mx, bottom));
        foreach (TopologyNode c in p.Children)
        {
            IPen pen = c.CordState == 2u ? s_cordUp : s_cordIdle;
            if (pen == s_cordUp)
                ctx.DrawLine(pen, new Point(mx, p.Position.Y - 4), new Point(mx, c.Position.Y - 4));
            ctx.DrawLine(pen, new Point(mx, c.Position.Y - 4), new Point(c.Position.X - 30, c.Position.Y - 4));
        }
    }

    private static (Color Top, Color Bottom, Color? Glow) Screen(uint state) => state switch
    {
        // vSRO colours: Blue (service on) blue, Gray (up, service off) a darker blue
        5u => (Color.Parse("#6fb0f0"), Color.Parse("#2763b8"), Color.Parse("#334f9be8")),
        4u => (Color.Parse("#4f7fb0"), Color.Parse("#1d3a60"), Color.Parse("#1f4f9be8")),
        6u => (Color.Parse("#e06464"), Color.Parse("#7a2c2c"), Color.Parse("#33e06464")),
        1u or 2u or 3u =>
            (Color.Parse("#e8c97a"), Color.Parse("#8a6a20"), Color.Parse("#26e8c97a")),
        _ => (Color.Parse("#30343c"), Color.Parse("#1a1c21"), null),
    };

    private void DrawNode(DrawingContext ctx, TopologyNode n)
    {
        double x = n.Position.X, y = n.Position.Y;
        // The texts first: the highlight box is as wide as the wider of them.
        double labelSize = Math.Max(12.5, 11.5 / _zoom);
        double subSize = Math.Max(10, 9.5 / _zoom);
        string sub = (n.StateWord ?? StateName(n.State)).ToUpperInvariant();
        if (n.Port != 0)
            sub += " · :" + n.Port.ToString(CultureInfo.InvariantCulture);
        if (n.HiddenHere)
            sub += " · HIDDEN";
        double textWidth = Math.Max(Measure(n.Label, s_label, labelSize), Measure(sub, s_small, subSize));
        double boxWidth = Math.Max(132, textWidth + 16);
        Rect box = new(x - boxWidth / 2, y - 30, boxWidth, 58 + Math.Max(30, 26 / _zoom));
        if (Selected == n.Id)
            ctx.DrawRectangle(s_select, s_selectPen, new RoundedRect(box, 3));
        else if (_hover == n)
            ctx.DrawRectangle(s_hover, null, new RoundedRect(box, 3));

        (Color top, Color bottom, Color? glow) = Screen(n.State);
        if (glow is { } g)
            ctx.DrawRectangle(new ImmutableSolidColorBrush(g), null, new RoundedRect(new Rect(x - 30, y - 24, 60, 40), 6));
        // monitor: bezel, screen, stand
        ctx.DrawRectangle(s_bezelFill, s_bezel, new RoundedRect(new Rect(x - 24, y - 19, 48, 31), 2));
        LinearGradientBrush screen = new()
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 1) },
        };
        ctx.DrawRectangle(screen, null, new RoundedRect(new Rect(x - 21, y - 16, 42, 25), 1));
        ctx.DrawRectangle(new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0xff, 0xff, 0xff)), null,
            new Rect(x - 21, y - 16, 42, 8));
        ctx.FillRectangle(s_stand, new Rect(x - 4, y + 12, 8, 5));
        ctx.DrawRectangle(s_stand, null, new RoundedRect(new Rect(x - 12, y + 16, 24, 3), 1));

        // launcher badge: green diamond while started here, a hollow one with an executable chosen
        if (n.RunningHere || n.HasLaunch)
        {
            Point c = new(x + 24, y - 19);
            StreamGeometry diamond = new();
            using (StreamGeometryContext g2 = diamond.Open())
            {
                g2.BeginFigure(new Point(c.X, c.Y - 5), true);
                g2.LineTo(new Point(c.X + 5, c.Y));
                g2.LineTo(new Point(c.X, c.Y + 5));
                g2.LineTo(new Point(c.X - 5, c.Y));
                g2.EndFigure(true);
            }
            ctx.DrawGeometry(n.RunningHere ? s_runningBadge : s_bezelFill, n.RunningHere ? s_badgePen : s_launchPen, diamond);
        }

        // Text keeps a readable size on screen when the graph is zoomed out.
        double h = DrawCentered(ctx, n.Label, s_label, labelSize, s_text, x, y + 23);
        DrawCentered(ctx, sub, s_small, subSize, s_muted, x, y + 23 + h);
    }

    // vSRO body state names (Replace.Common ServerBodyState).
    public static string StateName(uint s) => s switch
    {
        0 => "None", 1 => "Wait", 2 => "Busy", 3 => "Cert", 4 => "Gray", 5 => "Blue", 6 => "Red", 7 => "Exit", 8 => "Hide", _ => "?",
    };

    private static double Measure(string text, Typeface face, double size) =>
        new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, s_text).Width;

    // Returns the height of the text.
    private static double DrawCentered(DrawingContext ctx, string text, Typeface face, double size, IBrush brush, double cx, double y)
    {
        FormattedText ft = new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);
        ctx.DrawText(ft, new Point(cx - ft.Width / 2, y));
        return ft.Height;
    }
}
