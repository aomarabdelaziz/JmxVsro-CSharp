using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenVSRO.SroUi.Wpf.Controls;

// A border that also paints what the web theme layered with CSS: overlay gradients, the noise grain,
// and the concentric inner frame lines of the metal panels ("1 #000, 2 #2b2a27, 1 #000"). The child is
// drawn on top.
public class SroBorder : Border
{
    public static readonly DependencyProperty NoiseProperty = DependencyProperty.Register(nameof(Noise), typeof(bool), typeof(SroBorder),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OverlayProperty = DependencyProperty.Register(nameof(Overlay), typeof(Brush), typeof(SroBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty Overlay2Property = DependencyProperty.Register(nameof(Overlay2), typeof(Brush), typeof(SroBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    // Inner frame lines from the outside in, e.g. "1 #000, 2 #2b2a27, 1 #000".
    public static readonly DependencyProperty RingsProperty = DependencyProperty.Register(nameof(Rings), typeof(string), typeof(SroBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private string? _parsedRings;
    private (double Thickness, Pen Pen)[] _rings = [];

    public bool Noise
    {
        get => (bool)GetValue(NoiseProperty);
        set => SetValue(NoiseProperty, value);
    }

    public Brush? Overlay
    {
        get => (Brush?)GetValue(OverlayProperty);
        set => SetValue(OverlayProperty, value);
    }

    public Brush? Overlay2
    {
        get => (Brush?)GetValue(Overlay2Property);
        set => SetValue(Overlay2Property, value);
    }

    public string? Rings
    {
        get => (string?)GetValue(RingsProperty);
        set => SetValue(RingsProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Thickness border = BorderThickness;
        Rect inner = new(border.Left, border.Top, Math.Max(0, ActualWidth - border.Left - border.Right),
            Math.Max(0, ActualHeight - border.Top - border.Bottom));
        if (inner.Width <= 0 || inner.Height <= 0)
            return;
        double radius = Math.Max(0, CornerRadius.TopLeft - Math.Max(border.Left, border.Top));
        if (Overlay is { } o)
            dc.DrawRoundedRectangle(o, null, inner, radius, radius);
        if (Overlay2 is { } o2)
            dc.DrawRoundedRectangle(o2, null, inner, radius, radius);
        if (Noise)
            dc.DrawRoundedRectangle(Palette.Noise, null, inner, radius, radius);
        double offset = 0;
        foreach ((double thickness, Pen pen) in ParseRings())
        {
            Rect r = inner;
            r.Inflate(-(offset + thickness / 2), -(offset + thickness / 2));
            if (r.Width <= 0 || r.Height <= 0)
                break;
            double rr = Math.Max(0, radius - offset - thickness / 2);
            dc.DrawRoundedRectangle(null, pen, r, rr, rr);
            offset += thickness;
        }
    }

    private (double, Pen)[] ParseRings()
    {
        string? rings = Rings;
        if (rings == _parsedRings)
            return _rings;
        _parsedRings = rings;
        _rings = string.IsNullOrWhiteSpace(rings)
            ? []
            : [.. rings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(r => r.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Select(p =>
                {
                    double t = double.Parse(p[0], CultureInfo.InvariantCulture);
                    return (t, Palette.Pen(p[1], t));
                })];
        return _rings;
    }

    // ---------- the panel kinds of the theme ----------

    // Metal-framed panel.
    public static SroBorder Frame(UIElement? child = null) => new()
    {
        Child = child,
        Background = Palette.PanelBackground,
        Noise = true,
        BorderBrush = Palette.Brush("#77736a"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(4),
        Rings = "1 #000000, 2 #2b2a27, 1 #000000",
    };

    // Ochre parchment strip (section titles, table headers).
    public static SroBorder Parchment(UIElement? child = null) => new()
    {
        Child = child,
        Background = Palette.ParchmentBackground,
        Overlay = Palette.ParchmentBlotch1,
        Overlay2 = Palette.ParchmentBlotch2,
        Noise = true,
        BorderBrush = Brushes.Black,
    };

    // Game dialog frame.
    public static SroBorder Dialog(UIElement? child = null) => new()
    {
        Child = child,
        Background = Palette.Vertical("#2b2b2b", "#1a1a1a"),
        BorderBrush = Palette.Brush("#8a8a8a"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(3),
        Rings = "1 #000000, 2 #3c3c3c",
    };

    // The card shown over the topology for a node.
    public static SroBorder NodeCard(UIElement? child = null) => new()
    {
        Child = child,
        Background = Palette.PanelBackground,
        Noise = true,
        BorderBrush = Palette.Brush("#9a7a3c"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(3),
        Rings = "1 #000000, 1 #2b2a27",
        Padding = new Thickness(14, 10, 14, 12),
    };
}
