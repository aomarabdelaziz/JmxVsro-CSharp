namespace OpenVSRO.SMC.UI;

// One graph of a MonitorGraphView (CMoniterGraphData): the samples of a value source, the
// newest at the right edge, 4 pixels per sample to the left.
public sealed class MonitorGraph(string name, Color line, Func<float> source, int nMaxSamples)
{
    private readonly LinkedList<float> _samples = new();
    private int _nSampleCount;

    public string Name { get; } = name;
    public Color Line { get; } = line;
    public bool Visible { get; set; } = true;
    public float Current { get; private set; }
    public float Min { get; private set; } = float.MaxValue;
    public float Max { get; private set; } = float.MinValue;
    public IReadOnlyCollection<float> Samples => _samples;

    // Reads the source, appends its value, drops the oldest sample beyond the limit and tracks
    // the minimum and maximum.
    public void AddSample()
    {
        Current = source();
        ++_nSampleCount;
        _samples.AddLast(Current);
        if (_nSampleCount > nMaxSamples)
            _samples.RemoveFirst();
        Min = Math.Min(Min, Current);
        Max = Math.Max(Max, Current);
    }

    public void Clear() => _samples.Clear();

    public void Draw(Graphics g, float fMin, float fMax, Rectangle rc)
    {
        int nHeight = rc.Height - 16;
        int x = rc.Right - 4;
        Point? previous = null;
        using Pen pen = new(Line);
        for (LinkedListNode<float>? node = _samples.Last; node != null && x > rc.Left + 31; node = node.Previous)
        {
            int y = (int)(nHeight - node.Value * (double)nHeight / (fMax - fMin));
            if (y < 0)
                y = 0;
            Point pt = new(x, y);
            if (previous == null)
                g.FillRectangle(new SolidBrush(Line), x, y, 1, 1);
            else
                g.DrawLine(pen, previous.Value, pt);
            previous = pt;
            x -= 4;
        }
    }
}

// A window of graphs over a grid (the plugins' copy of CServerMoniterView): sampled by a 1 s
// timer, the value scale grows with the largest sample (9/8 of it, at least 120), an optional
// legend; the right button opens the view menu. The numbers on the axis and in the legend are
// shown only with bShowNumbers.
public sealed class MonitorGraphView : Control
{
    private static readonly Color[] s_colors =
    [
        FromRef(0xFFFFFF), FromRef(0xD0FF9A), FromRef(0x41B5FF), FromRef(0xFEFF9F), FromRef(0x73F5C2),
        FromRef(0x7AF5FF), FromRef(0xC3AEFF), FromRef(0xF2CFBA), FromRef(0x9BC9DB),
    ];

    private static Color FromRef(uint clr) => Color.FromArgb((int)(clr & 0xFF), (int)((clr >> 8) & 0xFF), (int)((clr >> 16) & 0xFF));

    private readonly SortedDictionary<uint, MonitorGraph> _graphs = [];
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Color _back = FromRef(0x17261C);
    private readonly Color _axis = FromRef(0x6AA67A);
    private readonly Color _text = Color.White;
    private readonly Font _font = new("Arial", 8f);
    private int _nNextColor;
    private readonly float _fMinValue = 0f;
    private float _fMaxValue = 120f;
    private int _nGridStep = 50;
    private readonly long _scaleTick = 0;

    public bool ShowLegend { get; set; } = true;
    public bool ShowNumbers { get; set; }
    public int MaxSamples { get; set; } = 5000;

    public MonitorGraphView()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _timer.Interval = 1000;
        _timer.Tick += (_, _) =>
        {
            SampleGraphs();
            Invalidate();
        };
        MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                ShowMenu(e.Location);
        };
    }

    public void Start() => _timer.Start();

    // False when the ID has a graph.
    public bool AddGraph(uint dwId, string name, Func<float> source)
    {
        if (_graphs.ContainsKey(dwId))
            return false;
        _graphs.Add(dwId, new MonitorGraph(name, s_colors[_nNextColor++], source, MaxSamples));
        _nNextColor %= s_colors.Length;
        return true;
    }

    public bool RemoveGraph(uint dwId) => _graphs.Remove(dwId);

    public MonitorGraph? FindGraph(uint dwId) => _graphs.GetValueOrDefault(dwId);

    // One sample per graph, then the scale: it grows at once and shrinks never (the original
    // waits a second after a tick that is never set).
    private void SampleGraphs()
    {
        int nScale = 120;
        foreach (MonitorGraph graph in _graphs.Values)
        {
            graph.AddSample();
            if (nScale < graph.Max)
                nScale = (int)(graph.Max * 9.0 * 0.125);
        }
        float fScale = nScale;
        if (!(_fMaxValue < fScale) && Environment.TickCount64 - _scaleTick <= 1000)
            return;
        _fMaxValue = fScale;
        _nGridStep = Math.Max(1, (int)(fScale / 3.0));
    }

    private int ValueToY(float fValue)
    {
        double dHeight = ClientSize.Height - 16;
        return (int)(dHeight - fValue * dHeight / (_fMaxValue - _fMinValue));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle rc = ClientRectangle;
        using (SolidBrush back = new(_back))
            g.FillRectangle(back, rc);
        int nAxisY = rc.Bottom - 16;
        int nAxisX = rc.Left + 35;
        int nRight = rc.Right - 4;
        using (Pen axis = new(_axis))
        {
            g.DrawLine(axis, nAxisX, rc.Top + 4, nAxisX, nAxisY);
            g.DrawLine(axis, nAxisX, nAxisY, nRight, nAxisY);
        }
        if (ShowNumbers)
        {
            DrawRight(g, ((int)_fMaxValue).ToString(), nAxisX, 0);
            DrawRight(g, ((int)_fMinValue).ToString(), nAxisX, nAxisY - _font.Height);
        }
        using (Pen grid = new(_axis) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
        {
            int nValue = (int)_fMinValue + _nGridStep;
            for (int y = ValueToY(nValue); y > rc.Top; y = ValueToY(nValue))
            {
                g.DrawLine(grid, nAxisX, y, nRight, y);
                if (ShowNumbers)
                    DrawRight(g, nValue.ToString(), nAxisX, y - 4);
                nValue += _nGridStep;
            }
        }
        if (ShowLegend)
            DrawLegend(g, rc.Left);
        foreach (MonitorGraph graph in _graphs.Values)
        {
            if (graph.Visible)
                graph.Draw(g, _fMinValue, _fMaxValue, rc);
        }
    }

    private void DrawRight(Graphics g, string text, int x, int y)
    {
        Size size = TextRenderer.MeasureText(text, _font);
        TextRenderer.DrawText(g, text, _font, new Point(x - size.Width, y), _text);
    }

    private string LegendText(MonitorGraph graph) => ShowNumbers ? $"({(int)graph.Current}){graph.Name}" : graph.Name;

    private void DrawLegend(Graphics g, int nLeft)
    {
        int x = nLeft + 10;
        if (_graphs.Count == 0)
            return;
        int nWidth = _graphs.Values.Max(gr => TextRenderer.MeasureText(LegendText(gr), _font).Width) + 29;
        Rectangle legend = new(x + 35 - 4, 0, nWidth + 8, 10 + 16 * _graphs.Count - 9);
        using (SolidBrush back = new(_back))
            g.FillRectangle(back, legend);
        using (Pen outline = new(_axis))
            g.DrawRectangle(outline, legend);
        int y = 2;
        foreach (MonitorGraph graph in _graphs.Values)
        {
            using (Pen line = new(graph.Line))
                g.DrawLine(line, x + 35, y + 8, x + 45, y + 8);
            string text = LegendText(graph);
            TextRenderer.DrawText(g, text, _font, new Point(x + 47, y), graph.Line);
            int nText = TextRenderer.MeasureText(text, _font).Width;
            if (graph.Visible)
            {
                using SolidBrush marker = new(_text);
                g.FillEllipse(marker, nText + x + 54, y + 3, 10, 10);
            }
            y += 16;
        }
    }

    // Start / Stop / Option (no action), View: legend, show / hide all, each graph.
    private void ShowMenu(Point location)
    {
        ContextMenuStrip menu = new();
        menu.Items.Add("Start Moniter");
        menu.Items.Add("Stop Moniter");
        menu.Items.Add("Option");
        menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem view = new("View");
        menu.Items.Add(view);
        view.DropDownItems.Add(new ToolStripMenuItem("Show Legend", null, (_, _) => { ShowLegend = !ShowLegend; Invalidate(); })
        {
            Checked = ShowLegend,
        });
        view.DropDownItems.Add(new ToolStripSeparator());
        view.DropDownItems.Add("Show All Moniter", null, (_, _) => SetAllVisible(true));
        view.DropDownItems.Add("Hide All Moniter", null, (_, _) => SetAllVisible(false));
        view.DropDownItems.Add(new ToolStripSeparator());
        foreach (MonitorGraph graph in _graphs.Values)
        {
            view.DropDownItems.Add(new ToolStripMenuItem($"Show {graph.Name}", null, (_, _) =>
            {
                graph.Visible = !graph.Visible;
                Invalidate();
            })
            { Checked = graph.Visible });
        }
        menu.Show(this, location);
    }

    private void SetAllVisible(bool bVisible)
    {
        foreach (MonitorGraph graph in _graphs.Values)
            graph.Visible = bVisible;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _font.Dispose();
        }
        base.Dispose(disposing);
    }
}
