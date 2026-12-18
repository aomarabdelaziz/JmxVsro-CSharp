using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace OpenVSRO.SroUi.Controls;

// A read-only table: a parchment header and virtualized rows. A column width of 0 takes the rest
// of the width; with horizontal scrolling every column needs a width.
public sealed class TableView : DockPanel
{
    private readonly ListBox _list = new ListBox().Cls("rows");
    private readonly Grid _header = new();
    private readonly TextBlock _empty = Ui.T("", "muted");
    private string _columnSpec = "";
    private IBrush?[]? _columnBrushes;

    public TableView((string Header, double Width)[] columns, bool scrollHorizontally = false, string emptyText = "No rows")
    {
        _empty.Text = emptyText;
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.Margin = new Thickness(0, 24, 0, 0);
        SetColumns(columns);
        _list.ItemTemplate = new FuncDataTemplate<string?[]>((row, _) => row == null ? new Panel() : Row(row), supportsRecycling: false);

        SroBorder head = new SroBorder { Child = _header }.Cls("parchment", "th");
        head.Padding = new Thickness(0, 5);
        DockPanel inner = new() { LastChildFill = true };
        DockPanel.SetDock(head, Dock.Top);
        inner.Children.Add(head);
        inner.Children.Add(new Panel { Children = { _list, _empty } });
        if (scrollHorizontally)
        {
            Children.Add(new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content = inner,
            });
        }
        else
        {
            Children.Add(inner);
        }
    }

    public ListBox List => _list;

    // Colour of one cell (row, column), or null for the column / default colour.
    public Func<string?[], int, IBrush?>? CellBrush { get; set; }

    // Colours per column (null keeps the default).
    public void SetColumnBrushes(params IBrush?[] brushes) => _columnBrushes = brushes;

    public void SetColumns((string Header, double Width)[] columns)
    {
        _columnSpec = string.Join(",", columns.Select(c => c.Width <= 0 ? "*" : c.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        _header.ColumnDefinitions = new ColumnDefinitions(_columnSpec);
        _header.Children.Clear();
        for (int i = 0; i < columns.Length; ++i)
        {
            TextBlock t = Ui.T(Ui.Upper(columns[i].Header), "parchment");
            t.Margin = new Thickness(10, 0);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(t, i);
            _header.Children.Add(t);
        }
    }

    public void SetRows(IReadOnlyList<string?[]> rows)
    {
        _list.ItemsSource = rows;
        _empty.IsVisible = rows.Count == 0;
    }

    private Control Row(string?[] row)
    {
        Grid g = new() { ColumnDefinitions = new ColumnDefinitions(_columnSpec) };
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
                ToolTip.SetTip(t, row[i]);
            Border cell = new Border { Child = t }.Cls("cell");
            Grid.SetColumn(cell, i);
            g.Children.Add(cell);
        }
        return g;
    }
}
