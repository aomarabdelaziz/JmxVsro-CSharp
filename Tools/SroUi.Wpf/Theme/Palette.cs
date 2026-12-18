using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenVSRO.SroUi.Wpf;

// The Silkroad theme of the dashboard / PK2 Studio (black backdrop, metal-framed panels with a gold
// title bar, ochre parchment strips, steel-blue buttons): colours and the brushes styles cannot
// express (noise, parchment). All brushes are frozen.
public static class Palette
{
    public static readonly Color Bg = Parse("#050505");
    public static readonly Color Gold = Parse("#e8c97a");
    public static readonly Color GoldDim = Parse("#9a7a3c");
    public static readonly Color Text = Parse("#e9e2cf");
    public static readonly Color Muted = Parse("#a39a85");
    public static readonly Color Value = Parse("#f0dca0");
    public static readonly Color Good = Parse("#7fcf6a");
    public static readonly Color Bad = Parse("#e06464");
    public static readonly Color Warn = Parse("#e0b04f");
    public static readonly Color Blue = Parse("#8fb4ff");

    public static Color Parse(string s) => (Color)ColorConverter.ConvertFromString(s);

    public static SolidColorBrush Brush(string color) => Brush(Parse(color));

    public static SolidColorBrush Brush(Color color)
    {
        SolidColorBrush b = new(color);
        b.Freeze();
        return b;
    }

    public static Pen Pen(string color, double thickness, double[]? dashes = null)
    {
        Pen p = new(Brush(color), thickness);
        if (dashes != null)
            p.DashStyle = new DashStyle(dashes, 0);
        p.Freeze();
        return p;
    }

    // CSS linear-gradient(a, b ...): top to bottom, stops spread evenly unless given ("#rrggbb 55%").
    public static LinearGradientBrush Vertical(params string[] colors)
    {
        GradientStopCollection stops = [];
        for (int i = 0; i < colors.Length; i++)
        {
            string[] parts = colors[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double offset = parts.Length > 1 ? double.Parse(parts[1].TrimEnd('%'), CultureInfo.InvariantCulture) / 100
                : colors.Length == 1 ? 0 : (double)i / (colors.Length - 1);
            stops.Add(new GradientStop(Parse(parts[0]), offset));
        }
        LinearGradientBrush b = new(stops, new Point(0, 0), new Point(0, 1));
        b.Freeze();
        return b;
    }

    // CSS radial-gradient(ellipse at x y, color, transparent stop).
    public static RadialGradientBrush Radial(double x, double y, string color, double stop, double radiusX = 1, double radiusY = 1)
    {
        RadialGradientBrush b = new()
        {
            Center = new Point(x, y),
            GradientOrigin = new Point(x, y),
            RadiusX = radiusX,
            RadiusY = radiusY,
            GradientStops = { new GradientStop(Parse(color), 0), new GradientStop(Colors.Transparent, stop) },
        };
        b.Freeze();
        return b;
    }

    public static readonly Brush PanelBackground = Vertical("#1a1814", "#0f0e0b");
    public static readonly Brush DarkStrip = Vertical("#15130f", "#0a0908");
    public static readonly Brush KvCell = Vertical("#1c1a15", "#12110d");
    public static readonly Brush ParchmentBackground = Vertical("#e0ab58", "#c08a3c 55%", "#a8742e");
    public static readonly Brush ParchmentBlotch1 = Radial(0.2, 0.5, "#5A5A320A", 0.6, 0.6, 1);
    public static readonly Brush ParchmentBlotch2 = Radial(0.85, 0.4, "#4D5A320A", 0.55, 0.55, 1);
    public static readonly Brush PageGlow = Radial(0.5, 0, "#2E785A28", 0.55, 0.9, 0.9);

    private static ImageBrush? s_noise;

    // The fine grain of the web theme (an SVG fractal noise at 45 % black) as a 180 px tile.
    public static ImageBrush Noise => s_noise ??= CreateNoise();

    private static ImageBrush CreateNoise()
    {
        const int size = 180;
        Random random = new(1234);
        double[] values = new double[size * size];
        for (int i = 0; i < values.Length; i++)
            values[i] = random.NextDouble();
        // A light blur gives the soft grain of fractal noise instead of single-pixel speckles.
        byte[] pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double sum = 0;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                        sum += values[(y + dy + size) % size * size + (x + dx + size) % size] * (dx == 0 && dy == 0 ? 4 : 1);
                }
                double v = sum / 12;
                double a = Math.Clamp(0.5 + (v - 0.5) * 2.2, 0, 1) * 0.45;
                pixels[(y * size + x) * 4 + 3] = (byte)Math.Round(a * 255); // black, premultiplied: only alpha
            }
        }
        BitmapSource bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        bmp.Freeze();
        ImageBrush brush = new(bmp)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            Viewport = new Rect(0, 0, size, size),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }
}

// Attached properties the button template reads: corner radius, the outer rings (innermost first),
// the top shine line, and On (selected tab / option).
public static class Look
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached("Radius", typeof(CornerRadius), typeof(Look),
        new FrameworkPropertyMetadata(new CornerRadius(3)));
    public static readonly DependencyProperty Ring1Property = DependencyProperty.RegisterAttached("Ring1", typeof(Brush), typeof(Look));
    public static readonly DependencyProperty Ring2Property = DependencyProperty.RegisterAttached("Ring2", typeof(Brush), typeof(Look));
    public static readonly DependencyProperty Ring3Property = DependencyProperty.RegisterAttached("Ring3", typeof(Brush), typeof(Look));
    public static readonly DependencyProperty ShineProperty = DependencyProperty.RegisterAttached("Shine", typeof(Brush), typeof(Look));
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool), typeof(Look),
        new FrameworkPropertyMetadata(false));

    public static CornerRadius GetRadius(DependencyObject o) => (CornerRadius)o.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject o, CornerRadius v) => o.SetValue(RadiusProperty, v);
    public static Brush? GetRing1(DependencyObject o) => (Brush?)o.GetValue(Ring1Property);
    public static void SetRing1(DependencyObject o, Brush? v) => o.SetValue(Ring1Property, v);
    public static Brush? GetRing2(DependencyObject o) => (Brush?)o.GetValue(Ring2Property);
    public static void SetRing2(DependencyObject o, Brush? v) => o.SetValue(Ring2Property, v);
    public static Brush? GetRing3(DependencyObject o) => (Brush?)o.GetValue(Ring3Property);
    public static void SetRing3(DependencyObject o, Brush? v) => o.SetValue(Ring3Property, v);
    public static Brush? GetShine(DependencyObject o) => (Brush?)o.GetValue(ShineProperty);
    public static void SetShine(DependencyObject o, Brush? v) => o.SetValue(ShineProperty, v);
    public static bool GetOn(DependencyObject o) => (bool)o.GetValue(OnProperty);
    public static void SetOn(DependencyObject o, bool v) => o.SetValue(OnProperty, v);
}
