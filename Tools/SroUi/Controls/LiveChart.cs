using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace OpenVSRO.SroUi.Controls;

// A strip chart with one sample per second per series (the last four minutes), lines in the series'
// colours over a dark grid with the ceiling and the age of the samples as labels.
public sealed class LiveChart : Control
{
    public const int Capacity = 240;

    private static readonly Typeface s_face = new("Consolas");
    private static readonly IBrush s_label = new ImmutableSolidColorBrush(Color.Parse("#77705f"));
    private static readonly IPen s_gridPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#1f1d18")), 1,
        new ImmutableDashStyle([3, 3], 0));
    private static readonly IPen s_axisPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#3a352a")), 1);

    private readonly List<(Color Color, double[] Ring)> _series = [];
    private int _count;
    private int _head;

    public LiveChart()
    {
        ClipToBounds = true;
    }

    // The smallest round value at or above every sample (and at least MinCeiling).
    public double Ceiling { get; private set; } = 4;
    public double MinCeiling { get; set; } = 4;

    public int AddSeries(Color color)
    {
        _series.Add((color, new double[Capacity]));
        return _series.Count - 1;
    }

    public void Push(params double[] values)
    {
        for (int i = 0; i < _series.Count; ++i)
            _series[i].Ring[_head] = i < values.Length ? values[i] : 0;
        _head = (_head + 1) % Capacity;
        _count = Math.Min(Capacity, _count + 1);
        double max = MinCeiling;
        foreach ((_, double[] ring) in _series)
        {
            for (int k = 0; k < _count; ++k)
                max = Math.Max(max, ring[k]);
        }
        Ceiling = NiceCeiling(max);
        InvalidateVisual();
    }

    private static double NiceCeiling(double v)
    {
        double[] steps = [4, 8, 12, 20, 40, 60, 80, 120, 200, 400, 600, 800, 1200, 2000, 4000];
        foreach (double s in steps)
        {
            if (v <= s)
                return s;
        }
        return Math.Ceiling(v / 1000) * 1000;
    }

    public override void Render(DrawingContext ctx)
    {
        const double left = 34, bottom = 16, top = 9;
        Rect plot = new(left, top, Math.Max(1, Bounds.Width - left - 8), Math.Max(1, Bounds.Height - top - bottom));

        for (int i = 0; i <= 3; ++i)
        {
            double y = plot.Bottom - plot.Height * i / 3;
            ctx.DrawLine(i == 0 ? s_axisPen : s_gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            Text(ctx, (Ceiling * i / 3).ToString("0", CultureInfo.InvariantCulture), left - 6, y - 7, alignRight: true);
        }
        for (int i = 0; i <= 4; ++i)
        {
            double x = plot.Left + plot.Width * i / 4;
            int age = (int)Math.Round((Capacity - 1) * (1 - i / 4.0));
            Text(ctx, i == 4 ? "now" : $"-{age} s", x, plot.Bottom + 2, center: true);
        }

        if (_count < 2)
            return;
        foreach ((Color color, double[] ring) in _series)
        {
            StreamGeometry geo = new();
            using (StreamGeometryContext g = geo.Open())
            {
                for (int k = 0; k < _count; ++k)
                {
                    int idx = (_head - _count + k + Capacity) % Capacity;
                    double x = plot.Right - plot.Width * (_count - 1 - k) / (Capacity - 1);
                    double y = plot.Bottom - plot.Height * Math.Min(1, ring[idx] / Ceiling);
                    if (k == 0)
                        g.BeginFigure(new Point(x, y), false);
                    else
                        g.LineTo(new Point(x, y));
                }
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(color), 1.6), geo);
        }
    }

    private static void Text(DrawingContext ctx, string s, double x, double y, bool alignRight = false, bool center = false)
    {
        FormattedText ft = new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, s_face, 10, s_label);
        double dx = alignRight ? -ft.Width : center ? -ft.Width / 2 : 0;
        ctx.DrawText(ft, new Point(x + dx, y));
    }
}
