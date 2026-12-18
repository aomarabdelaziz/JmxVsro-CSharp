using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace OpenVSRO.SroUi;

/// <summary>
/// The Silkroad-style theme of the dashboard (black backdrop, metal-framed panels with a gold title bar, ochre
/// parchment strips, steel-blue buttons): colors and the brushes that styles cannot express (noise, parchment).
/// </summary>
public static class Palette
{
    public static readonly Color Bg = Color.Parse("#050505");
    public static readonly Color Line = Color.Parse("#3a352a");
    public static readonly Color Frame = Color.Parse("#77736a");
    public static readonly Color FrameDark = Color.Parse("#2b2a27");
    public static readonly Color Gold = Color.Parse("#e8c97a");
    public static readonly Color GoldDim = Color.Parse("#9a7a3c");
    public static readonly Color Text = Color.Parse("#e9e2cf");
    public static readonly Color Muted = Color.Parse("#a39a85");
    public static readonly Color Value = Color.Parse("#f0dca0");
    public static readonly Color Good = Color.Parse("#7fcf6a");
    public static readonly Color Bad = Color.Parse("#e06464");
    public static readonly Color Warn = Color.Parse("#e0b04f");
    public static readonly Color Sox = Color.Parse("#f2c94c");
    public static readonly Color Blue = Color.Parse("#8fb4ff");

    public static IBrush Brush(string color) => new ImmutableSolidColorBrush(Color.Parse(color));

    public static IBrush Brush(Color color) => new ImmutableSolidColorBrush(color);

    /// <summary>CSS <c>linear-gradient(a, b ...)</c>: top to bottom, stops spread evenly unless given.</summary>
    public static IBrush Vertical(params string[] colors)
    {
        var stops = new GradientStops();
        for (int i = 0; i < colors.Length; i++)
        {
            string[] parts = colors[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double offset = parts.Length > 1 ? double.Parse(parts[1].TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture) / 100
                : colors.Length == 1 ? 0 : (double)i / (colors.Length - 1);
            stops.Add(new GradientStop(Color.Parse(parts[0]), offset));
        }
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = stops,
        };
    }

    /// <summary>CSS <c>radial-gradient(ellipse at x y, color, transparent stop)</c>.</summary>
    public static IBrush Radial(double x, double y, string color, double stop, double radiusX = 1, double radiusY = 1) => new RadialGradientBrush
    {
        Center = new RelativePoint(x, y, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(x, y, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(radiusX, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(radiusY, RelativeUnit.Relative),
        GradientStops =
        [
            new GradientStop(Color.Parse(color), 0),
            new GradientStop(Colors.Transparent, stop),
        ],
    };

    // Panels: noise over a dark gradient.
    public static readonly IBrush PanelBackground = Vertical("#1a1814", "#0f0e0b");

    // Parchment strips (legends, table headers, section titles): ochre gradient with two darker blotches.
    public static readonly IBrush ParchmentBackground = Vertical("#e0ab58", "#c08a3c 55%", "#a8742e");
    public static readonly IBrush ParchmentBlotch1 = Radial(0.2, 0.5, "#5A5A320A", 0.6, 0.6, 1);
    public static readonly IBrush ParchmentBlotch2 = Radial(0.85, 0.4, "#4D5A320A", 0.55, 0.55, 1);

    // Page: a faint gold glow at the top.
    public static readonly IBrush PageGlow = Radial(0.5, 0, "#2E785A28", 0.55, 0.9, 0.9);

    private static ImageBrush? s_noise;

    /// <summary>
    /// The fine grain of the web theme (an SVG fractal noise at 45% black), as a 180 px tile. Created on first use
    /// (needs the renderer).
    /// </summary>
    public static ImageBrush Noise => s_noise ??= CreateNoise();

    private static ImageBrush CreateNoise()
    {
        const int size = 180;
        var random = new Random(1234);
        var values = new double[size * size];
        for (int i = 0; i < values.Length; i++)
            values[i] = random.NextDouble();
        // A light blur gives the soft grain of fractal noise instead of single-pixel speckles.
        var alpha = new byte[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double sum = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        sum += values[(y + dy + size) % size * size + (x + dx + size) % size] * (dx == 0 && dy == 0 ? 4 : 1);
                double v = sum / 12; // ~0.5 +- 0.15
                double a = Math.Clamp(0.5 + (v - 0.5) * 2.2, 0, 1) * 0.45;
                alpha[y * size + x] = (byte)Math.Round(a * 255);
            }
        }

        var bitmap = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var frame = bitmap.Lock())
        {
            var row = new byte[size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                    row[x * 4 + 3] = alpha[y * size + x]; // black, premultiplied: only alpha
                System.Runtime.InteropServices.Marshal.Copy(row, 0, frame.Address + y * frame.RowBytes, row.Length);
            }
        }
        return new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            DestinationRect = new RelativeRect(0, 0, size, size, RelativeUnit.Absolute),
        };
    }
}
