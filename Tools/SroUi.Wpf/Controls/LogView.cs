using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenVSRO.SroUi.Wpf.Controls;

// One line of a log view. Severity orders the levels (higher is worse); Level is the text shown.
public sealed record LogItem(DateTime Time, string Source, int Severity, string Level, string Message, Brush LevelBrush);

// A log as a table (type, source, message, time) with a search box and a severity filter. Lines can
// be added from any thread; they are shown every 200 ms and followed while the list is at its end.
public sealed class LogView : DockPanel
{
    public const int KeptEntries = 5000;

    private readonly (string Text, int Min)[] _filters;
    private readonly ConcurrentQueue<LogItem> _incoming = new();
    private readonly List<LogItem> _all = [];
    private readonly ObservableCollection<LogItem> _items = [];
    private readonly RowList _list = new();
    private readonly TextBox _search = Ui.Input("Search the log", 300);
    private readonly Button _level;
    private readonly TextBlock _count = Ui.T("", "small", "muted");
    private readonly DispatcherTimer _flush = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly string _columns;
    private readonly int _highlightFrom;
    private int _filter;

    // filters: the choices of the level button with their lowest severity, the first one selected.
    // highlightFrom: messages of this severity and above are shown in their level colour.
    public LogView((string Text, int Min)[] filters, string sourceHeader = "LOGGER", double sourceWidth = 170, int highlightFrom = 1)
    {
        _filters = filters;
        _highlightFrom = highlightFrom;
        _columns = $"120,{sourceWidth.ToString(CultureInfo.InvariantCulture)},*,190";

        // the level choice: a button with a menu (the theme has no drop-down template)
        _level = Ui.Btn(filters[0].Text + "  ▾", "sro");
        _level.MinWidth = 190;
        ContextMenu menu = new();
        for (int i = 0; i < filters.Length; i++)
        {
            int index = i;
            MenuItem item = new() { Header = filters[i].Text };
            item.Click += (_, _) =>
            {
                _filter = index;
                ((TextBlock)_level.Content).Text = filters[index].Text + "  ▾";
                Refill();
            };
            menu.Items.Add(item);
        }
        _level.WithMenu(menu);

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

        Grid bar = Ui.Grid("Auto,*,Auto,Auto");
        bar.Margin = new Thickness(10, 8, 10, 6);
        bar.Children.Add(_search.At(0, 0));
        _count.Margin = new Thickness(0, 0, 14, 0);
        bar.Children.Add(_count.At(0, 2));
        bar.Children.Add(_level.At(0, 3));
        Children.Add(bar.Docked(Dock.Top));

        Grid head = Ui.Grid(_columns);
        string[] names = ["TYPE", sourceHeader, "LOG", "TIME"];
        for (int i = 0; i < names.Length; ++i)
        {
            TextBlock t = Ui.T(names[i], "parchment");
            t.Margin = new Thickness(10, 0, 10, 0);
            head.Children.Add(t.At(0, i));
        }
        SroBorder header = SroBorder.Parchment(head);
        header.BorderThickness = new Thickness(0, 0, 0, 1);
        header.Padding = new Thickness(0, 5, 0, 5);
        Children.Add(header.Docked(Dock.Top));

        _list.ItemsSource = _items;
        _list.Factory = o => o is LogItem e ? Row(e) : new Grid();
        Children.Add(_list);

        _flush.Tick += (_, _) => Flush();
        Loaded += (_, _) => _flush.Start();
        Unloaded += (_, _) => _flush.Stop();
    }

    // Adds a line (any thread).
    public void Add(LogItem item) => _incoming.Enqueue(item);

    private bool Matches(LogItem e)
    {
        if (e.Severity < _filters[_filter].Min)
            return false;
        string q = _search.Text ?? "";
        return q.Length == 0 || e.Message.Contains(q, StringComparison.OrdinalIgnoreCase)
               || e.Source.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void Refill()
    {
        Flush();
        _items.Clear();
        foreach (LogItem e in _all.Where(Matches))
            _items.Add(e);
        UpdateCount();
        ScrollToEnd();
    }

    private void Flush()
    {
        if (_incoming.IsEmpty)
            return;
        bool atEnd = IsAtEnd();
        int added = 0;
        while (_incoming.TryDequeue(out LogItem? e))
        {
            _all.Add(e);
            if (Matches(e))
            {
                _items.Add(e);
                ++added;
            }
        }
        if (_all.Count > KeptEntries)
            _all.RemoveRange(0, _all.Count - KeptEntries);
        while (_items.Count > KeptEntries)
            _items.RemoveAt(0);
        if (added == 0)
            return;
        UpdateCount();
        if (atEnd)
            ScrollToEnd();
    }

    private void UpdateCount() => _count.Text = _items.Count == 1 ? "1 entry" : $"{_items.Count} entries";

    private bool IsAtEnd() =>
        _list.Scroller is not { } sv || sv.VerticalOffset >= sv.ScrollableHeight - 2;

    private void ScrollToEnd()
    {
        if (_items.Count > 0)
            Dispatcher.BeginInvoke(() => _list.ScrollIntoView(_items[^1]), DispatcherPriority.Background);
    }

    private UIElement Row(LogItem e)
    {
        Grid g = Ui.Grid(_columns);
        StackPanel type = Ui.Row(8,
            new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = e.LevelBrush, VerticalAlignment = VerticalAlignment.Center },
            Ui.T(e.Level, "level").With(t => t.Foreground = e.LevelBrush));
        g.Children.Add(Ui.Cell(type).At(0, 0));
        g.Children.Add(Ui.Cell(new TextBlock { Text = e.Source, Foreground = Palette.Brush("#a39a85"), TextTrimming = TextTrimming.CharacterEllipsis }).At(0, 1));
        TextBlock msg = new()
        {
            Text = e.Message.Replace("\r", "").Replace("\n", "  ⏎ "),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = e.Severity >= _highlightFrom ? e.LevelBrush : Palette.Brush("#e9e2cf"),
        };
        if (e.Message.Length > 90 || e.Message.Contains('\n'))
            msg.ToolTip = new TextBlock { Text = e.Message, FontFamily = Ui.MonoFont, FontSize = 11 };
        g.Children.Add(Ui.Cell(msg).At(0, 2));
        g.Children.Add(Ui.Cell(Ui.T(e.Time.ToString("yyyy-MM-dd HH:mm:ss fff", CultureInfo.InvariantCulture), "mono")
            .With(t => t.Foreground = Palette.Brush("#77705f"))).At(0, 3));
        return g;
    }
}
