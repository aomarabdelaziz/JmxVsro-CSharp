using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using OpenVSRO.SroUi.Controls;

namespace OpenVSRO.SroUi;

/// <summary>Small builders for the views, the same helpers the SRClientless dashboard uses.</summary>
public static class Ui
{
    private static readonly CultureInfo s_en = CultureInfo.InvariantCulture;

    public static T Cls<T>(this T control, params string[] classes) where T : StyledElement
    {
        foreach (string c in classes)
            if (!string.IsNullOrEmpty(c))
                control.Classes.Add(c);
        return control;
    }

    public static T Tip<T>(this T control, object? tip) where T : Control
    {
        ToolTip.SetTip(control, tip);
        return control;
    }

    public static TextBlock T(string? text, params string[] classes) =>
        new TextBlock { Text = text ?? "", VerticalAlignment = VerticalAlignment.Center }.Cls(classes);

    public static TextBlock P(string? text, params string[] classes) =>
        new TextBlock { Text = text ?? "", TextWrapping = TextWrapping.Wrap }.Cls(classes);

    public static string Upper(string text) => text.ToUpper(s_en);

    /// <summary>A button; <c>primary</c> buttons are upper case like the dashboard's CSS <c>text-transform</c>.</summary>
    public static Button Btn(string text, string? cls = null, Action? onClick = null)
    {
        var button = new Button { Content = new TextBlock { Text = cls?.Contains("primary") == true ? Upper(text) : text } };
        if (cls is not null)
            button.Cls(cls.Split(' '));
        if (onClick is not null)
            button.Click += (_, _) => onClick();
        return button;
    }

    public static ToggleButton Switch(bool isChecked) => new ToggleButton { IsChecked = isChecked }.Cls("switch");

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        row.Children.AddRange(children);
        return row;
    }

    /// <summary>
    /// A metal-framed card with a gold title bar whose body fills the remaining height
    /// (the dashboard's <c>Ui.Card</c>, but docked so lists inside can scroll).
    /// </summary>
    public static SroBorder Card(string title, Control body, out TextBlock titleText, Control? titleRight = null)
    {
        titleText = T(Upper(title), "wintitle");
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bar.Children.Add(titleText);
        if (titleRight is not null)
        {
            Grid.SetColumn(titleRight, 1);
            bar.Children.Add(titleRight);
        }
        var titleBorder = new Border { Child = bar }.Cls("wintitle");
        DockPanel.SetDock(titleBorder, Dock.Top);
        return new SroBorder
        {
            Child = new DockPanel
            {
                Children =
                {
                    titleBorder,
                    new Border { Padding = new Thickness(12, 0, 12, 12), Child = body },
                },
            },
        }.Cls("frame");
    }

    /// <summary>Parchment section heading.</summary>
    public static SroBorder Strip(string text) =>
        new SroBorder { Child = T(Upper(text), "parchment") }.Cls("parchment", "strip");

    /// <summary>Key / value rows: label box on the left, gold value on the right.</summary>
    public static Grid Kv(IEnumerable<(string Key, Control Value)> rows, double keyWidth = 96)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{keyWidth.ToString(s_en)},*"), RowSpacing = 3 };
        int r = 0;
        foreach (var (key, value) in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = new Border { Child = T(Upper(key)) }.Cls("kvkey");
            var v = new Border { Child = value }.Cls("kvval");
            Grid.SetRow(k, r);
            Grid.SetRow(v, r);
            Grid.SetColumn(v, 1);
            grid.Children.Add(k);
            grid.Children.Add(v);
            r++;
        }
        return grid;
    }

    public static string Fmt(long n) => n.ToString("N0", s_en);

    public static string Bytes(long n)
    {
        if (n < 1024)
            return n.ToString(s_en) + " B";
        if (n < 1L << 20)
            return (n / 1024d).ToString("0.0", s_en) + " KB";
        if (n < 1L << 30)
            return (n / (double)(1L << 20)).ToString("0.0", s_en) + " MB";
        return (n / (double)(1L << 30)).ToString("0.00", s_en) + " GB";
    }

    /// <summary>A thin gold rule under a header (gold, black, dark gold), like the dashboard header.</summary>
    public static StackPanel GoldRule() => new()
    {
        Children =
        {
            new Border { Height = 1, Background = Palette.Brush(Palette.GoldDim) },
            new Border { Height = 2, Background = Brushes.Black },
            new Border { Height = 1, Background = Palette.Brush("#4a3b1c") },
        },
    };
}
