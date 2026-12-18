using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace OpenVSRO.SroUi.Wpf.Controls;

// A strip chart with one sample per second per series (the last four minutes), lines in the series'
// colours over a dark grid with the ceiling and the age of the samples as labels.
public sealed class LiveChart : FrameworkElement
{
    public const int Capacity = 240;

    private static readonly Typeface s_face = new("Consolas");
    private static readonly Brush s_label = Palette.Brush("#77705f");
    private static readonly Pen s_gridPen = Palette.Pen("#1f1d18", 1, [3, 3]);
    private static readonly Pen s_axisPen = Palette.Pen("#3a352a", 1);

    private readonly List<(Pen Pen, double[] Ring)> _series = [];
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
        Pen pen = new(Palette.Brush(color), 1.6);
        pen.Freeze();
        _series.Add((pen, new double[Capacity]));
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

    protected override void OnRender(DrawingContext ctx)
    {
        const double left = 34, bottom = 16, top = 9;
        Rect plot = new(left, top, Math.Max(1, ActualWidth - left - 8), Math.Max(1, ActualHeight - top - bottom));
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        for (int i = 0; i <= 3; ++i)
        {
            double y = plot.Bottom - plot.Height * i / 3;
            ctx.DrawLine(i == 0 ? s_axisPen : s_gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            Text(ctx, (Ceiling * i / 3).ToString("0", CultureInfo.InvariantCulture), left - 6, y - 7, dpi, alignRight: true);
        }
        for (int i = 0; i <= 4; ++i)
        {
            double x = plot.Left + plot.Width * i / 4;
            int age = (int)Math.Round((Capacity - 1) * (1 - i / 4.0));
            Text(ctx, i == 4 ? "now" : $"-{age} s", x, plot.Bottom + 2, dpi, center: true);
        }

        if (_count < 2)
            return;
        foreach ((Pen pen, double[] ring) in _series)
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
                        g.BeginFigure(new Point(x, y), false, false);
                    else
                        g.LineTo(new Point(x, y), true, false);
                }
            }
            geo.Freeze();
            ctx.DrawGeometry(null, pen, geo);
        }
    }

    private static void Text(DrawingContext ctx, string s, double x, double y, double dpi, bool alignRight = false, bool center = false)
    {
        FormattedText ft = new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, s_face, 10, s_label, dpi);
        double dx = alignRight ? -ft.Width : center ? -ft.Width / 2 : 0;
        ctx.DrawText(ft, new Point(x + dx, y));
    }
}
