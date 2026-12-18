using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.SroUi.Wpf;

// Small builders for the views, the same helpers as the Avalonia SroUi (Ui.T, Ui.Btn, Ui.Card ...).
// The text "classes" of the Avalonia theme are applied here as properties. WPF has no letter spacing:
// spaced labels get hair spaces between their letters.
public static class Ui
{
    private static readonly CultureInfo s_en = CultureInfo.InvariantCulture;
    private static FontFamily? s_title;

    public static FontFamily TitleFont => s_title ??= (FontFamily)Application.Current.FindResource("TitleFont");
    public static readonly FontFamily BodyFont = new("Segoe UI, Tahoma, Verdana");
    public static readonly FontFamily MonoFont = new("Consolas, Courier New");

    public static string Upper(string text) => text.ToUpper(s_en);

    // The text with a hair (or thin) space after every letter, for the spaced capital labels.
    public static string Spaced(string text, double spacing)
    {
        if (spacing < 0.8 || text.Length < 2)
            return text;
        string gap = spacing >= 3.5 ? "  " : spacing >= 2.2 ? " " : " ";
        // As CSS letter-spacing: the gap follows every character, the spaces too; a word space becomes
        // an en space so the words stay apart from the wider letters.
        StringBuilder sb = new(text.Length * 3);
        for (int i = 0; i < text.Length; i++)
        {
            sb.Append(text[i] == ' ' ? ' ' : text[i]);
            if (i < text.Length - 1)
                sb.Append(gap);
        }
        return sb.ToString();
    }

    // Sets the text of a TextBlock made by T, keeping its letter spacing.
    public static void SetText(TextBlock t, string text) =>
        t.Text = t.Tag is double spacing ? Spaced(text, spacing) : text;

    public static T Tip<T>(this T element, object? tip) where T : FrameworkElement
    {
        element.ToolTip = tip;
        return element;
    }

    public static T With<T>(this T element, Action<T> setup) where T : FrameworkElement
    {
        setup(element);
        return element;
    }

    public static T Docked<T>(this T element, Dock dock) where T : UIElement
    {
        DockPanel.SetDock(element, dock);
        return element;
    }

    public static TextBlock T(string? text, params string[] classes)
    {
        TextBlock t = new() { Text = text ?? "", VerticalAlignment = VerticalAlignment.Center };
        foreach (string c in classes)
            Apply(t, c);
        if (t.Tag is double spacing)
            t.Text = Spaced(t.Text, spacing);
        return t;
    }

    public static TextBlock P(string? text, params string[] classes)
    {
        TextBlock t = T(text, classes);
        t.TextWrapping = TextWrapping.Wrap;
        t.VerticalAlignment = VerticalAlignment.Top;
        return t;
    }

    // The text classes of the Avalonia theme.
    private static void Apply(TextBlock t, string c)
    {
        switch (c)
        {
            case "muted": t.Foreground = Palette.Brush(Palette.Muted); break;
            case "value": t.Foreground = Palette.Brush(Palette.Value); break;
            case "gold": t.Foreground = Palette.Brush(Palette.Gold); break;
            case "good": t.Foreground = Palette.Brush(Palette.Good); break;
            case "bad": t.Foreground = Palette.Brush(Palette.Bad); break;
            case "small": t.FontSize = 12; break;
            case "tiny": t.FontSize = 11; break;
            case "mono": t.FontFamily = MonoFont; t.FontSize = 12; break;
            case "level": t.FontSize = 11; t.FontWeight = FontWeights.SemiBold; t.Tag = 1.0; break;
            case "caps": t.Foreground = Palette.Brush(Palette.Muted); t.FontSize = 11; t.Tag = 1.4; break;
            case "syslabel": t.Foreground = Palette.Brush(Palette.Muted); t.FontSize = 10; t.Tag = 1.2; break;
            case "sysvalue":
                t.Foreground = Palette.Brush(Palette.Value);
                t.FontWeight = FontWeights.SemiBold;
                t.FontSize = 12;
                t.TextAlignment = TextAlignment.Right;
                break;
            case "h1":
                t.FontFamily = TitleFont;
                t.FontWeight = FontWeights.Bold;
                t.FontSize = 22;
                t.Foreground = new LinearGradientBrush(new GradientStopCollection
                {
                    new(Palette.Parse("#fff3c9"), 0), new(Palette.Gold, 0.45), new(Palette.GoldDim, 1),
                }, 90);
                t.Effect = new DropShadowEffect { ShadowDepth = 1, Direction = 270, BlurRadius = 3, Color = Colors.Black, Opacity = 1 };
                break;
            case "h1small":
                t.FontFamily = TitleFont;
                t.FontWeight = FontWeights.SemiBold;
                t.FontSize = 10;
                t.Foreground = Palette.Brush("#c9a861");
                t.Tag = 4.0;
                break;
            case "wintitle":
                t.FontFamily = TitleFont;
                t.FontWeight = FontWeights.Bold;
                t.FontSize = 13;
                t.Foreground = Palette.Brush(Palette.Gold);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.Tag = 2.5;
                break;
            case "parchment":
                t.Foreground = Palette.Brush("#1a0f02");
                t.FontWeight = FontWeights.Bold;
                t.FontSize = 11;
                t.Tag = 1.6;
                break;
            case "fieldlabel":
                t.Foreground = Palette.Brush(Palette.Muted);
                t.FontSize = 11;
                t.Margin = new Thickness(0, 10, 0, 4);
                t.Tag = 1.2;
                break;
            case "hint":
                t.Foreground = Palette.Brush("#77705f");
                t.FontSize = 11.5;
                t.TextWrapping = TextWrapping.Wrap;
                t.Margin = new Thickness(0, 4, 0, 0);
                break;
        }
    }

    // A button of the theme: nav, seg, modtab, side, menu, primary (upper case), sro, danger.
    public static Button Btn(string text, string? kind = null, Action? onClick = null)
    {
        Button b = new() { Content = new TextBlock { Text = kind == "primary" ? Upper(text) : text } };
        if (kind == "modtab" || kind == "primary")
            ((TextBlock)b.Content).Text = Spaced(((TextBlock)b.Content).Text, 1.4);
        b.Style = (Style)Application.Current.FindResource(kind is null ? "Btn" : "Btn." + kind);
        if (onClick is not null)
            b.Click += (_, _) => onClick();
        return b;
    }

    // Selected tab / option (navy with a gold ring).
    public static void SetOn(Button b, bool on) => Look.SetOn(b, on);

    public static TextBox Input(string? watermark = null, double width = double.NaN, bool field = false)
    {
        TextBox t = new() { Tag = watermark, Width = width, Style = (Style)Application.Current.FindResource("Input") };
        if (field)
        {
            t.FontFamily = MonoFont;
            t.FontSize = 13;
            t.Padding = new Thickness(8, 6, 8, 6);
        }
        return t;
    }

    // A grid from column and row specs like "380,*,Auto,2*".
    public static Grid Grid(string? columns = null, string? rows = null)
    {
        Grid g = new();
        foreach (GridLength l in Lengths(columns))
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = l });
        foreach (GridLength l in Lengths(rows))
            g.RowDefinitions.Add(new RowDefinition { Height = l });
        return g;
    }

    public static IEnumerable<GridLength> Lengths(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
            yield break;
        foreach (string p in spec.Split(',', StringSplitOptions.TrimEntries))
        {
            if (p.Equals("Auto", StringComparison.OrdinalIgnoreCase))
                yield return GridLength.Auto;
            else if (p.EndsWith('*'))
                yield return new GridLength(p.Length == 1 ? 1 : double.Parse(p[..^1], s_en), GridUnitType.Star);
            else
                yield return new GridLength(double.Parse(p, s_en));
        }
    }

    public static T At<T>(this T element, int row, int column = 0, int rowSpan = 1, int columnSpan = 1) where T : UIElement
    {
        System.Windows.Controls.Grid.SetRow(element, row);
        System.Windows.Controls.Grid.SetColumn(element, column);
        if (rowSpan > 1)
            System.Windows.Controls.Grid.SetRowSpan(element, rowSpan);
        if (columnSpan > 1)
            System.Windows.Controls.Grid.SetColumnSpan(element, columnSpan);
        return element;
    }

    // Adds the spacing between the children a panel already has (StackPanel has no Spacing in WPF).
    public static T SpaceOut<T>(this T panel, double spacing) where T : StackPanel
    {
        bool horizontal = panel.Orientation == Orientation.Horizontal;
        UIElement[] children = [.. panel.Children.Cast<UIElement>()];
        for (int i = 0; i < children.Length - 1; i++)
        {
            if (children[i] is FrameworkElement fe)
            {
                Thickness m = fe.Margin;
                fe.Margin = horizontal ? new Thickness(m.Left, m.Top, m.Right + spacing, m.Bottom) : new Thickness(m.Left, m.Top, m.Right, m.Bottom + spacing);
            }
        }
        return panel;
    }

    public static void Show(this UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    // Children side by side with the spacing between them.
    public static StackPanel Row(double spacing, params UIElement[] children) => Stack(Orientation.Horizontal, spacing, children);

    public static StackPanel Column(double spacing, params UIElement[] children) => Stack(Orientation.Vertical, spacing, children);

    private static StackPanel Stack(Orientation o, double spacing, UIElement[] children)
    {
        StackPanel s = new() { Orientation = o };
        for (int i = 0; i < children.Length; i++)
        {
            if (i < children.Length - 1 && children[i] is FrameworkElement fe)
            {
                Thickness m = fe.Margin;
                fe.Margin = o == Orientation.Horizontal
                    ? new Thickness(m.Left, m.Top, m.Right + spacing, m.Bottom)
                    : new Thickness(m.Left, m.Top, m.Right, m.Bottom + spacing);
            }
            s.Children.Add(children[i]);
        }
        return s;
    }

    // A metal-framed card with a gold title bar whose body fills the rest.
    public static SroBorder Card(string title, UIElement body, out TextBlock titleText, UIElement? titleRight = null)
    {
        titleText = T(Upper(title), "wintitle");
        Grid bar = Grid("*,Auto");
        bar.Children.Add(titleText);
        if (titleRight is not null)
            bar.Children.Add(titleRight.At(0, 1));
        Border titleBorder = new()
        {
            Child = bar,
            Background = Palette.Vertical("#25231f", "#0c0b0a"),
            BorderBrush = Palette.Brush("#77736a"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(3, 3, 0, 0),
            Padding = new Thickness(12, 7, 12, 6),
            Margin = new Thickness(1, 1, 1, 12),
        };
        DockPanel.SetDock(titleBorder, Dock.Top);
        return SroBorder.Frame(new DockPanel
        {
            Children = { titleBorder, new Border { Padding = new Thickness(12, 0, 12, 12), Child = body } },
        });
    }

    public static SroBorder Card(string title, UIElement body) => Card(title, body, out _);

    // Parchment section heading.
    public static SroBorder Strip(string text)
    {
        SroBorder s = SroBorder.Parchment(T(Upper(text), "parchment"));
        s.BorderThickness = new Thickness(1);
        s.Padding = new Thickness(14, 4, 14, 4);
        s.Margin = new Thickness(0, 14, 0, 4);
        return s;
    }

    // Key / value rows: label box on the left, gold value on the right.
    public static Grid Kv(IEnumerable<(string Key, UIElement Value)> rows, double keyWidth = 96)
    {
        Grid g = Grid($"{keyWidth.ToString(s_en)},*");
        int r = 0;
        foreach ((string key, UIElement value) in rows)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock kt = T(Upper(key));
            kt.Foreground = Palette.Brush(Palette.Muted);
            kt.FontSize = 11;
            kt.Text = Spaced(kt.Text, 1.4);
            Border k = new()
            {
                Child = kt, Background = Palette.KvCell, BorderBrush = Palette.Brush("#3a352a"), BorderThickness = new Thickness(1, 1, 0, 1),
                Padding = new Thickness(10, 5, 10, 5), MinHeight = 31, Margin = new Thickness(0, 0, 0, 3),
            };
            if (value is TextBlock vt)
            {
                if (vt.ReadLocalValue(TextBlock.ForegroundProperty) == DependencyProperty.UnsetValue)
                    vt.Foreground = Palette.Brush(Palette.Value);
                vt.TextAlignment = TextAlignment.Right;
                vt.TextWrapping = TextWrapping.Wrap;
                vt.VerticalAlignment = VerticalAlignment.Center;
            }
            Border v = new()
            {
                Child = value, Background = Palette.KvCell, BorderBrush = Palette.Brush("#3a352a"), BorderThickness = new Thickness(0, 1, 1, 1),
                Padding = new Thickness(10, 5, 10, 5), MinHeight = 31, Margin = new Thickness(0, 0, 0, 3),
            };
            g.Children.Add(k.At(r));
            g.Children.Add(v.At(r, 1));
            r++;
        }
        return g;
    }

    // A dark chip of the header (label and value).
    public static Border SysItem(UIElement child) => new()
    {
        Child = child,
        Padding = new Thickness(8, 2, 8, 2),
        BorderBrush = Palette.Brush("#3a352a"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(2),
        Background = Palette.DarkStrip,
        VerticalAlignment = VerticalAlignment.Center,
    };

    // The diamond status dot; SetDot colours it.
    public static Border StatusDot() => new()
    {
        Width = 8,
        Height = 8,
        Margin = new Thickness(0, 0, 6, 0),
        CornerRadius = new CornerRadius(1),
        Background = Palette.Brush(Palette.Muted),
        RenderTransformOrigin = new Point(0.5, 0.5),
        RenderTransform = new RotateTransform(45),
        VerticalAlignment = VerticalAlignment.Center,
    };

    // on: green with a glow, off: red, null: muted.
    public static void SetDot(Border dot, bool? on)
    {
        Color c = on switch { true => Palette.Good, false => Palette.Bad, _ => Palette.Muted };
        dot.Background = Palette.Brush(c);
        dot.Effect = on is null ? null : new DropShadowEffect { ShadowDepth = 0, BlurRadius = 6, Color = c, Opacity = 1 };
    }

    public static Border Swatch(Color c) => new()
    {
        Width = 8, Height = 8, CornerRadius = new CornerRadius(1), Background = Palette.Brush(c), VerticalAlignment = VerticalAlignment.Center,
    };

    // A table cell (padding and the dark line under it).
    public static Border Cell(UIElement child) => new()
    {
        Child = child,
        Padding = new Thickness(10, 4, 10, 4),
        BorderBrush = Palette.Brush("#1d1b16"),
        BorderThickness = new Thickness(0, 0, 0, 1),
    };

    public static ToggleButton Switch(bool isChecked) =>
        new() { IsChecked = isChecked, Style = (Style)Application.Current.FindResource("Switch") };

    // A thin gold rule under a header (gold, black, dark gold).
    public static StackPanel GoldRule() => new()
    {
        Children =
        {
            new Border { Height = 1, Background = Palette.Brush(Palette.GoldDim) },
            new Border { Height = 2, Background = Brushes.Black },
            new Border { Height = 1, Background = Palette.Brush("#4a3b1c") },
        },
    };

    public static ContextMenu Menu(params (string Text, Action? Click)[] items)
    {
        ContextMenu m = new();
        foreach ((string text, Action? click) in items)
        {
            if (text == "-")
            {
                m.Items.Add(new Separator());
                continue;
            }
            MenuItem item = new() { Header = text };
            if (click != null)
                item.Click += (_, _) => click();
            m.Items.Add(item);
        }
        return m;
    }

    // Opens the menu under the button when it is clicked.
    public static Button WithMenu(this Button b, ContextMenu menu)
    {
        b.Click += (_, _) =>
        {
            menu.PlacementTarget = b;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        return b;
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

    public static void Post(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);

    public static void RunOnce(TimeSpan after, Action a)
    {
        DispatcherTimer t = new() { Interval = after };
        t.Tick += (_, _) =>
        {
            t.Stop();
            a();
        };
        t.Start();
    }
}
