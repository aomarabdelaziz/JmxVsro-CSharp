using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace OpenVSRO.SroUi.Controls;

// One line of a log view. Severity orders the levels (higher is worse); Level is the text shown.
public sealed record LogItem(DateTime Time, string Source, int Severity, string Level, string Message, IBrush LevelBrush);

// A log as a table (type, source, message, time) with a search box and a severity filter. Lines can
// be added from any thread; they are shown every 200 ms and followed while the list is at its end.
public sealed class LogView : DockPanel
{
    public const int KeptEntries = 5000;

    private readonly (string Text, int Min)[] _filters;
    private readonly ConcurrentQueue<LogItem> _incoming = new();
    private readonly List<LogItem> _all = [];
    private readonly AvaloniaList<LogItem> _items = [];
    private readonly ListBox _list = new ListBox().Cls("rows");
    private readonly TextBox _search = new() { Watermark = "Search the log", Width = 300 };
    private readonly ComboBox _level = new() { Width = 190 };
    private readonly TextBlock _count = Ui.T("", "small", "muted");
    private readonly DispatcherTimer _flush = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly string _columns;
    private readonly int _highlightFrom;

    // filters: the choices of the level box with their lowest severity, the first one selected.
    // highlightFrom: messages of this severity and above are shown in their level colour.
    public LogView((string Text, int Min)[] filters, string sourceHeader = "LOGGER", double sourceWidth = 170, int highlightFrom = 1)
    {
        _highlightFrom = highlightFrom;
        _filters = filters;
        _columns = $"120,{sourceWidth.ToString(CultureInfo.InvariantCulture)},*,190";
        foreach ((string text, _) in filters)
            _level.Items.Add(text);
        _level.SelectedIndex = 0;
        _level.SelectionChanged += (_, _) => Refill();
        _search.TextChanged += (_, _) =>
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        };
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            Refill();
        };

        Grid bar = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(10, 8, 10, 6) };
        bar.Children.Add(_search);
        _count.Margin = new Thickness(0, 0, 14, 0);
        Grid.SetColumn(_count, 2);
        Grid.SetColumn(_level, 3);
        bar.Children.Add(_count);
        bar.Children.Add(_level);
        DockPanel.SetDock(bar, Dock.Top);
        Children.Add(bar);

        Grid head = new() { ColumnDefinitions = new ColumnDefinitions(_columns) };
        string[] names = ["TYPE", sourceHeader, "LOG", "TIME"];
        for (int i = 0; i < names.Length; ++i)
        {
            TextBlock t = Ui.T(names[i], "parchment");
            t.Margin = new Thickness(10, 0);
            Grid.SetColumn(t, i);
            head.Children.Add(t);
        }
        SroBorder header = new SroBorder { Child = head, Padding = new Thickness(0, 5) }.Cls("parchment", "th");
        DockPanel.SetDock(header, Dock.Top);
        Children.Add(header);

        _list.ItemsSource = _items;
        _list.ItemTemplate = new FuncDataTemplate<LogItem>((e, _) => e == null ? new Panel() : Row(e), supportsRecycling: false);
        Children.Add(_list);

        _flush.Tick += (_, _) => Flush();
        AttachedToVisualTree += (_, _) => _flush.Start();
        DetachedFromVisualTree += (_, _) => _flush.Stop();
    }

    // Adds a line (any thread).
    public void Add(LogItem item) => _incoming.Enqueue(item);

    private bool Matches(LogItem e)
    {
        if (e.Severity < _filters[Math.Max(0, _level.SelectedIndex)].Min)
            return false;
        string q = _search.Text ?? "";
        return q.Length == 0 || e.Message.Contains(q, StringComparison.OrdinalIgnoreCase)
               || e.Source.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void Refill()
    {
        Flush();
        _items.Clear();
        _items.AddRange(_all.Where(Matches));
        UpdateCount();
        ScrollToEnd();
    }

    private void Flush()
    {
        if (_incoming.IsEmpty)
            return;
        bool atEnd = IsAtEnd();
        List<LogItem> add = [];
        while (_incoming.TryDequeue(out LogItem? e))
        {
            _all.Add(e);
            if (Matches(e))
                add.Add(e);
        }
        if (_all.Count > KeptEntries)
            _all.RemoveRange(0, _all.Count - KeptEntries);
        if (add.Count == 0)
            return;
        _items.AddRange(add);
        if (_items.Count > KeptEntries)
            _items.RemoveRange(0, _items.Count - KeptEntries);
        UpdateCount();
        if (atEnd)
            ScrollToEnd();
    }

    private void UpdateCount() => _count.Text = _items.Count == 1 ? "1 entry" : $"{_items.Count} entries";

    private bool IsAtEnd() =>
        _list.Scroll is not ScrollViewer sv || sv.Offset.Y >= sv.Extent.Height - sv.Viewport.Height - 30;

    private void ScrollToEnd()
    {
        if (_items.Count > 0)
            Dispatcher.UIThread.Post(() => _list.ScrollIntoView(_items.Count - 1), DispatcherPriority.Background);
    }

    private Control Row(LogItem e)
    {
        Grid g = new() { ColumnDefinitions = new ColumnDefinitions(_columns) };
        StackPanel type = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        type.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = e.LevelBrush, VerticalAlignment = VerticalAlignment.Center });
        type.Children.Add(new TextBlock { Text = e.Level, Foreground = e.LevelBrush, VerticalAlignment = VerticalAlignment.Center }.Cls("level"));
        Add(g, 0, type);
        Add(g, 1, new TextBlock { Text = e.Source, Foreground = Palette.Brush("#a39a85"), TextTrimming = TextTrimming.CharacterEllipsis });
        TextBlock msg = new()
        {
            Text = e.Message.Replace("\r", "").Replace("\n", "  ⏎ "),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = e.Severity >= _highlightFrom ? e.LevelBrush : Palette.Brush("#e9e2cf"),
        };
        if (e.Message.Length > 90 || e.Message.Contains('\n'))
            ToolTip.SetTip(msg, new TextBlock { Text = e.Message, FontFamily = new FontFamily("Consolas"), FontSize = 11 });
        Add(g, 2, msg);
        Add(g, 3, new TextBlock
        {
            Text = e.Time.ToString("yyyy-MM-dd HH:mm:ss fff", CultureInfo.InvariantCulture),
            Foreground = Palette.Brush("#77705f"),
        }.Cls("mono"));
        return g;
    }

    private static void Add(Grid g, int col, Control c)
    {
        c.VerticalAlignment = VerticalAlignment.Center;
        Border cell = new Border { Child = c }.Cls("cell");
        Grid.SetColumn(cell, col);
        g.Children.Add(cell);
    }
}
