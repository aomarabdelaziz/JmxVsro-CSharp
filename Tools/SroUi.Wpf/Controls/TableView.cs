using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenVSRO.SroUi.Wpf.Controls;

// A virtualized list whose rows are built by a function (no data templates needed).
public sealed class RowList : ListBox
{
    public Func<object, UIElement>? Factory { get; set; }

    public RowList()
    {
        Style = (Style)Application.Current.FindResource("Rows");
        ItemContainerStyle = (Style)Application.Current.FindResource("RowItem");
    }

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (element is ListBoxItem container && Factory != null)
            container.Content = Factory(item);
    }

    // The scroll viewer of the template.
    public ScrollViewer? Scroller => VisualTreeHelper.GetChildrenCount(this) > 0 ? VisualTreeHelper.GetChild(this, 0) as ScrollViewer : null;
}

// A read-only table: a parchment header and virtualized rows. A column width of 0 takes the rest of
// the width; with horizontal scrolling every column needs a width.
public sealed class TableView : DockPanel
{
    private readonly RowList _list = new();
    private readonly Grid _header = new();
    private readonly TextBlock _empty = Ui.T("", "muted");
    private string _columnSpec = "";
    private Brush?[]? _columnBrushes;

    public TableView((string Header, double Width)[] columns, bool scrollHorizontally = false, string emptyText = "No rows")
    {
        _empty.Text = emptyText;
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.Margin = new Thickness(0, 24, 0, 0);
        SetColumns(columns);
        _list.Factory = o => o is string?[] row ? Row(row) : new Grid();

        SroBorder head = SroBorder.Parchment(_header);
        head.BorderThickness = new Thickness(0, 0, 0, 1);
        head.Padding = new Thickness(0, 5, 0, 5);
        DockPanel inner = new() { LastChildFill = true };
        inner.Children.Add(head.Docked(Dock.Top));
        inner.Children.Add(new Grid { Children = { _list, _empty } });
        if (scrollHorizontally)
        {
            _list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            Children.Add(new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = inner,
            });
        }
        else
        {
            Children.Add(inner);
        }
    }

    public RowList List => _list;

    // Colour of one cell (row, column), or null for the column / default colour.
    public Func<string?[], int, Brush?>? CellBrush { get; set; }

    public void SetColumnBrushes(params Brush?[] brushes) => _columnBrushes = brushes;

    public void SetColumns((string Header, double Width)[] columns)
    {
        _columnSpec = string.Join(",", columns.Select(c => c.Width <= 0 ? "*" : c.Width.ToString(CultureInfo.InvariantCulture)));
        _header.ColumnDefinitions.Clear();
        foreach (GridLength l in Ui.Lengths(_columnSpec))
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = l });
        _header.Children.Clear();
        for (int i = 0; i < columns.Length; ++i)
        {
            TextBlock t = Ui.T(Ui.Upper(columns[i].Header), "parchment");
            t.Margin = new Thickness(10, 0, 10, 0);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            _header.Children.Add(t.At(0, i));
        }
    }

    public void SetRows(IReadOnlyList<string?[]> rows)
    {
        _list.ItemsSource = rows;
        _empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement Row(string?[] row)
    {
        Grid g = Ui.Grid(_columnSpec);
        for (int i = 0; i < row.Length && i < g.ColumnDefinitions.Count; ++i)
        {
            TextBlock t = new()
            {
                Text = row[i] ?? "NULL",
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (row[i] == null)
                t.Foreground = Palette.Brush("#5a5446");
            else if (CellBrush?.Invoke(row, i) is { } cb)
                t.Foreground = cb;
            else if (_columnBrushes != null && i < _columnBrushes.Length && _columnBrushes[i] is { } b)
                t.Foreground = b;
            if (row[i]?.Length > 40)
                t.ToolTip = row[i];
            g.Children.Add(Ui.Cell(t).At(0, i));
        }
        return g;
    }
}
