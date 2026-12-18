using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenVSRO.SroUi.Wpf.Controls;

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
    // Laid out first among the roots (this module in a module window).
    public bool Primary { get; init; }
    // State in words under the label ("Running", "This module" ...); the vSRO state names without it.
    public string? StateWord { get; init; }
    public bool RunningHere { get; init; }
    public bool HiddenHere { get; init; }
    public bool HasLaunch { get; init; }

    public string Label => $"{Id}-{Module}";

    // Depth in the tree (0 for a root).
    public int Depth { get; internal set; }

    internal TopologyNode? Parent;
    internal readonly List<TopologyNode> Children = [];
    internal Point Position;
}

// The server bodies as a tree (a body hangs under its certifier), drawn left to right with orthogonal
// cords in the Silkroad palette: Blue (running) blue, Gray (standby) darker blue, waiting states
// yellow, Red red, the others dark grey. Drag to pan, wheel to zoom, click a node to select it.
public sealed class TopologyView : FrameworkElement
{
    private const double ColumnWidth = 220;
    private const double RowHeight = 92;
    private const double MinZoom = 0.3;
    private const double MaxZoom = 2.5;

    private static readonly Typeface s_label = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface s_small = new("Segoe UI");
    private static readonly Brush s_text = Palette.Brush("#e9e2cf");
    private static readonly Brush s_muted = Palette.Brush("#8a8270");
    private static readonly Pen s_gridPen = Palette.Pen("#0d0c0a", 1);
    private static readonly Pen s_cordIdle = Palette.Pen("#5a5446", 1, [2, 3]);
    private static readonly Pen s_cordUp = Palette.Pen("#c9a24c", 1.4);
    private static readonly Pen s_bezel = Palette.Pen("#6b6f78", 1);
    private static readonly Brush s_bezelFill = Palette.Brush("#16181c");
    private static readonly Brush s_stand = Palette.Brush("#4a4e57");
    private static readonly Brush s_select = Palette.Brush("#24e8c97a");
    private static readonly Pen s_selectPen = Palette.Pen("#e8c97a", 1);
    private static readonly Brush s_hover = Palette.Brush("#10e8c97a");
    private static readonly Brush s_runningBadge = Palette.Brush("#7fcf6a");
    private static readonly Pen s_badgePen = Palette.Pen("#000000", 1);
    private static readonly Pen s_launchPen = Palette.Pen("#7a7466", 1);
    private static readonly Brush s_shine = Palette.Brush("#30FFFFFF");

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
        Cursor = Cursors.Arrow;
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
        if (!_fitted && _nodes.Count > 0 && ActualWidth > 0)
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

    // vSRO body state names (Replace.Common ServerBodyState).
    public static string StateName(uint s) => s switch
    {
        0 => "None", 1 => "Wait", 2 => "Busy", 3 => "Cert", 4 => "Gray", 5 => "Blue", 6 => "Red", 7 => "Exit", 8 => "Hide", _ => "?",
    };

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
        List<TopologyNode> roots = [.. nodes.Where(n => n.Parent == null).OrderByDescending(n => n.Primary).ThenBy(n => n.Id)];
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
        if (_nodes.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0)
            return;
        double minX = _nodes.Min(n => n.Position.X) - 70, maxX = _nodes.Max(n => n.Position.X) + 70;
        double minY = _nodes.Min(n => n.Position.Y) - 40, maxY = _nodes.Max(n => n.Position.Y) + 60;
        double w = Math.Max(1, ActualWidth - LeftInset - 30), h = Math.Max(1, ActualHeight - 50);
        _zoom = Math.Clamp(Math.Min(w / (maxX - minX), h / (maxY - minY)), MinZoom, 1.2);
        _pan = new Vector(LeftInset + (w - (maxX - minX) * _zoom) / 2 - minX * _zoom,
                          40 + (h - (maxY - minY) * _zoom) / 2 - minY * _zoom);
        ViewChanged?.Invoke();
        InvalidateVisual();
    }

    public void ZoomBy(double factor, Point? around = null)
    {
        Point c = around ?? new Point(ActualWidth / 2, ActualHeight / 2);
        double z = Math.Clamp(_zoom * factor, MinZoom, MaxZoom);
        _pan = new Vector(c.X - (c.X - _pan.X) * z / _zoom, c.Y - (c.Y - _pan.Y) * z / _zoom);
        _zoom = z;
        ViewChanged?.Invoke();
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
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

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _dragStart = e.GetPosition(this);
        _panStart = _pan;
        _dragged = false;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point p = e.GetPosition(this);
        if (_dragStart is { } start)
        {
            Vector d = p - start;
            if (_dragged || Math.Abs(d.X) + Math.Abs(d.Y) > 4)
            {
                _dragged = true;
                _pan = _panStart + d;
                Cursor = Cursors.SizeAll;
                ViewChanged?.Invoke();
                InvalidateVisual();
            }
            return;
        }
        TopologyNode? hover = HitTest(p);
        if (hover != _hover)
        {
            _hover = hover;
            Cursor = hover != null ? Cursors.Hand : Cursors.Arrow;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragStart == null)
            return;
        ReleaseMouseCapture();
        _dragStart = null;
        Cursor = Cursors.Arrow;
        if (_dragged)
            return;
        TopologyNode? n = HitTest(e.GetPosition(this));
        Selected = n?.Id;
        InvalidateVisual();
        NodeClicked?.Invoke(n);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != null)
        {
            _hover = null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomBy(Math.Pow(1.12, e.Delta / 120.0), e.GetPosition(this));
        e.Handled = true;
    }

    // ---------- drawing ----------

    protected override void OnRender(DrawingContext ctx)
    {
        Rect bounds = new(RenderSize);
        ctx.DrawRectangle(Brushes.Transparent, null, bounds);

        // a faint grid in world space
        double step = 40 * _zoom;
        if (step >= 12)
        {
            for (double x = _pan.X % step; x < bounds.Width; x += step)
                ctx.DrawLine(s_gridPen, new Point(x, 0), new Point(x, bounds.Height));
            for (double y = _pan.Y % step; y < bounds.Height; y += step)
                ctx.DrawLine(s_gridPen, new Point(0, y), new Point(bounds.Width, y));
        }

        ctx.PushTransform(new MatrixTransform(_zoom, 0, 0, _zoom, _pan.X, _pan.Y));
        foreach (TopologyNode n in _nodes.Where(n => n.Children.Count > 0))
            DrawCords(ctx, n);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (TopologyNode n in _nodes)
            DrawNode(ctx, n, dpi);
        ctx.Pop();
    }

    private static void DrawCords(DrawingContext ctx, TopologyNode p)
    {
        double x0 = p.Position.X + 30;
        double mx = p.Position.X + ColumnWidth / 2;
        Pen trunk = p.Children.Any(c => c.CordState == 2u) ? s_cordUp : s_cordIdle;
        ctx.DrawLine(trunk, new Point(x0, p.Position.Y - 4), new Point(mx, p.Position.Y - 4));
        double top = Math.Min(p.Position.Y, p.Children.Min(c => c.Position.Y)) - 4;
        double bottom = Math.Max(p.Position.Y, p.Children.Max(c => c.Position.Y)) - 4;
        ctx.DrawLine(s_cordIdle, new Point(mx, top), new Point(mx, bottom));
        foreach (TopologyNode c in p.Children)
        {
            Pen pen = c.CordState == 2u ? s_cordUp : s_cordIdle;
            if (pen == s_cordUp)
                ctx.DrawLine(pen, new Point(mx, p.Position.Y - 4), new Point(mx, c.Position.Y - 4));
            ctx.DrawLine(pen, new Point(mx, c.Position.Y - 4), new Point(c.Position.X - 30, c.Position.Y - 4));
        }
    }

    private static readonly Dictionary<uint, (Brush Screen, Brush? Glow)> s_screens = [];

    private static (Brush Screen, Brush? Glow) Screen(uint state)
    {
        if (s_screens.TryGetValue(state, out var cached))
            return cached;
        (string top, string bottom, string? glow) = state switch
        {
            // vSRO colours: Blue (service on) blue, Gray (up, service off) a darker blue
            5u => ("#6fb0f0", "#2763b8", "#334f9be8"),
            4u => ("#4f7fb0", "#1d3a60", "#1f4f9be8"),
            6u => ("#e06464", "#7a2c2c", "#33e06464"),
            1u or 2u or 3u => ("#e8c97a", "#8a6a20", "#26e8c97a"),
            _ => ("#30343c", "#1a1c21", null),
        };
        var r = ((Brush)Palette.Vertical(top, bottom), glow != null ? (Brush)Palette.Brush(glow) : null);
        s_screens[state] = r;
        return r;
    }

    private void DrawNode(DrawingContext ctx, TopologyNode n, double dpi)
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
        FormattedText label = Text(n.Label, s_label, labelSize, s_text, dpi);
        FormattedText subText = Text(sub, s_small, subSize, s_muted, dpi);
        double boxWidth = Math.Max(132, Math.Max(label.Width, subText.Width) + 16);
        Rect box = new(x - boxWidth / 2, y - 30, boxWidth, 58 + Math.Max(30, 26 / _zoom));
        if (Selected == n.Id)
            ctx.DrawRoundedRectangle(s_select, s_selectPen, box, 3, 3);
        else if (_hover == n)
            ctx.DrawRoundedRectangle(s_hover, null, box, 3, 3);

        (Brush screen, Brush? glow) = Screen(n.State);
        if (glow != null)
            ctx.DrawRoundedRectangle(glow, null, new Rect(x - 30, y - 24, 60, 40), 6, 6);
        // monitor: bezel, screen, stand
        ctx.DrawRoundedRectangle(s_bezelFill, s_bezel, new Rect(x - 24, y - 19, 48, 31), 2, 2);
        ctx.DrawRoundedRectangle(screen, null, new Rect(x - 21, y - 16, 42, 25), 1, 1);
        ctx.DrawRectangle(s_shine, null, new Rect(x - 21, y - 16, 42, 8));
        ctx.DrawRectangle(s_stand, null, new Rect(x - 4, y + 12, 8, 5));
        ctx.DrawRoundedRectangle(s_stand, null, new Rect(x - 12, y + 16, 24, 3), 1, 1);

        // launcher badge: green diamond while started here, a hollow one with an executable chosen
        if (n.RunningHere || n.HasLaunch)
        {
            Point c = new(x + 24, y - 19);
            StreamGeometry diamond = new();
            using (StreamGeometryContext g = diamond.Open())
            {
                g.BeginFigure(new Point(c.X, c.Y - 5), true, true);
                g.LineTo(new Point(c.X + 5, c.Y), true, false);
                g.LineTo(new Point(c.X, c.Y + 5), true, false);
                g.LineTo(new Point(c.X - 5, c.Y), true, false);
            }
            diamond.Freeze();
            ctx.DrawGeometry(n.RunningHere ? s_runningBadge : s_bezelFill, n.RunningHere ? s_badgePen : s_launchPen, diamond);
        }

        ctx.DrawText(label, new Point(x - label.Width / 2, y + 23));
        ctx.DrawText(subText, new Point(x - subText.Width / 2, y + 23 + label.Height));
    }

    private static FormattedText Text(string text, Typeface face, double size, Brush brush, double dpi) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, dpi);
}
