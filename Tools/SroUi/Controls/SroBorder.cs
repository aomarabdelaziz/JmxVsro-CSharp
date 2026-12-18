using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace OpenVSRO.SroUi.Controls;

/// <summary>
/// A border that can also paint what the web theme layered with CSS: overlay gradients, the noise grain, and the
/// concentric inner frame lines of the metal panels (<c>inset 0 0 0 1px #000, inset 0 0 0 3px #2b2a27 ...</c>).
/// Children are drawn on top, like in the browser.
/// </summary>
public class SroBorder : Border
{
    public static readonly StyledProperty<bool> NoiseProperty = AvaloniaProperty.Register<SroBorder, bool>(nameof(Noise));

    public static readonly StyledProperty<IBrush?> OverlayProperty = AvaloniaProperty.Register<SroBorder, IBrush?>(nameof(Overlay));

    public static readonly StyledProperty<IBrush?> Overlay2Property = AvaloniaProperty.Register<SroBorder, IBrush?>(nameof(Overlay2));

    /// <summary>Inner frame lines from the outside in, e.g. <c>"1 #000, 2 #2b2a27, 1 #000"</c>.</summary>
    public static readonly StyledProperty<string?> RingsProperty = AvaloniaProperty.Register<SroBorder, string?>(nameof(Rings));

    private readonly Layers _layers;
    private string? _parsedRings;
    private (double Thickness, IPen Pen)[] _rings = [];

    public SroBorder()
    {
        // Border.Render is sealed: the extra layers are a child visual drawn before the content.
        _layers = new Layers(this);
        VisualChildren.Insert(0, _layers);
    }

    public bool Noise
    {
        get => GetValue(NoiseProperty);
        set => SetValue(NoiseProperty, value);
    }

    public IBrush? Overlay
    {
        get => GetValue(OverlayProperty);
        set => SetValue(OverlayProperty, value);
    }

    public IBrush? Overlay2
    {
        get => GetValue(Overlay2Property);
        set => SetValue(Overlay2Property, value);
    }

    public string? Rings
    {
        get => GetValue(RingsProperty);
        set => SetValue(RingsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NoiseProperty || change.Property == OverlayProperty || change.Property == Overlay2Property
            || change.Property == RingsProperty || change.Property == CornerRadiusProperty || change.Property == BorderThicknessProperty)
            _layers?.InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _layers.Measure(availableSize);
        return base.MeasureOverride(availableSize);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _layers.Arrange(new Rect(finalSize));
        return base.ArrangeOverride(finalSize);
    }

    private void RenderLayers(DrawingContext context)
    {
        bool noise = Noise;
        IBrush? overlay = Overlay, overlay2 = Overlay2;
        var rings = ParseRings();
        if (!noise && overlay is null && overlay2 is null && rings.Length == 0)
            return;
        var border = BorderThickness;
        var inner = new Rect(Bounds.Size).Deflate(border);
        if (inner.Width <= 0 || inner.Height <= 0)
            return;
        double radius = Math.Max(0, CornerRadius.TopLeft - Math.Max(border.Left, border.Top));

        if (overlay is not null)
            context.DrawRectangle(overlay, null, new RoundedRect(inner, radius));
        if (overlay2 is not null)
            context.DrawRectangle(overlay2, null, new RoundedRect(inner, radius));
        if (noise)
            context.DrawRectangle(Palette.Noise, null, new RoundedRect(inner, radius));

        double offset = 0;
        foreach (var (thickness, pen) in rings)
        {
            var rect = inner.Deflate(offset + thickness / 2);
            if (rect.Width <= 0 || rect.Height <= 0)
                break;
            context.DrawRectangle(null, pen, new RoundedRect(rect, Math.Max(0, radius - offset - thickness / 2)));
            offset += thickness;
        }
    }

    private sealed class Layers(SroBorder owner) : Control
    {
        public override void Render(DrawingContext context) => owner.RenderLayers(context);

        protected override void OnInitialized()
        {
            base.OnInitialized();
            IsHitTestVisible = false;
        }
    }

    private (double Thickness, IPen Pen)[] ParseRings()
    {
        string? rings = Rings;
        if (rings == _parsedRings)
            return _rings;
        _parsedRings = rings;
        _rings = string.IsNullOrWhiteSpace(rings)
            ? []
            : rings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(r => r.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Select(p => (double.Parse(p[0], CultureInfo.InvariantCulture),
                    (IPen)new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse(p[1])), double.Parse(p[0], CultureInfo.InvariantCulture))))
                .ToArray();
        return _rings;
    }
}
