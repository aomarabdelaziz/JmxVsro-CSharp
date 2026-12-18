namespace OpenVSRO.SMC.UI;

// Dialog units of the original resource dialogs (Arial 8 or MS Shell Dlg 8): the controls of a
// page are placed with the coordinates of its .rc template. One horizontal unit is a quarter
// of the font's average character width, one vertical unit an eighth of its height.
public sealed class Dlu
{
    public float X { get; }
    public float Y { get; }

    public Dlu(Font font)
    {
        System.Drawing.Size size = TextRenderer.MeasureText("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz", font,
                                             System.Drawing.Size.Empty, TextFormatFlags.NoPadding);
        X = (size.Width / 52f) / 4f;
        Y = font.Height / 8f;
    }

    public static Font DefaultFont { get; } = new("Arial", 8f);
    public static Dlu Default { get; } = new(DefaultFont);

    public Rectangle Rect(int x, int y, int cx, int cy) =>
        new((int)Math.Round(x * X), (int)Math.Round(y * Y), (int)Math.Round(cx * X), (int)Math.Round(cy * Y));

    public Size Size(int cx, int cy) => new((int)Math.Round(cx * X), (int)Math.Round(cy * Y));

    // Adds the control to the parent at the dialog-unit rectangle.
    public T Place<T>(Control parent, T control, int x, int y, int cx, int cy) where T : Control
    {
        control.Bounds = Rect(x, y, cx, cy);
        parent.Controls.Add(control);
        return control;
    }

    public Label Label(Control parent, string text, int x, int y, int cx, int cy) =>
        Place(parent, new Label { Text = text, AutoSize = false }, x, y, cx, cy);

    public TextBox Edit(Control parent, int x, int y, int cx, int cy, bool bPassword = false, bool bReadOnly = false,
                        bool bMultiline = false) =>
        Place(parent, new TextBox
        {
            UseSystemPasswordChar = bPassword,
            ReadOnly = bReadOnly,
            Multiline = bMultiline,
            ScrollBars = bMultiline ? ScrollBars.Vertical : ScrollBars.None,
        }, x, y, cx, cy);

    public Button Button(Control parent, string text, int x, int y, int cx, int cy, EventHandler? click = null)
    {
        Button button = Place(parent, new Button { Text = text, UseVisualStyleBackColor = true }, x, y, cx, cy);
        if (click != null)
            button.Click += click;
        return button;
    }

    public ComboBox Combo(Control parent, int x, int y, int cx, int cy, bool bDropDownList = true) =>
        Place(parent, new ComboBox { DropDownStyle = bDropDownList ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown },
              x, y, cx, cy);

    public CheckBox Check(Control parent, string text, int x, int y, int cx, int cy) =>
        Place(parent, new CheckBox { Text = text }, x, y, cx, cy);

    public GroupBox Group(Control parent, string text, int x, int y, int cx, int cy) =>
        Place(parent, new GroupBox { Text = text }, x, y, cx, cy);

    public ListView List(Control parent, int x, int y, int cx, int cy, params (string Text, int Width)[] columns)
    {
        ListView list = Place(parent, Lists.NewReport(), x, y, cx, cy);
        foreach ((string text, int nWidth) in columns)
            list.Columns.Add(text, nWidth);
        return list;
    }

    public DateTimePicker Date(Control parent, int x, int y, int cx, int cy, bool bTime = false) =>
        Place(parent, new DateTimePicker
        {
            Format = bTime ? DateTimePickerFormat.Time : DateTimePickerFormat.Short,
            ShowUpDown = bTime,
        }, x, y, cx, cy);
}

// List view helpers of the plugins.
public static class Lists
{
    // A report list view with full-row selection and grid lines.
    public static ListView NewReport(bool bCheckBoxes = false, bool bMultiSelect = false) => new()
    {
        View = View.Details,
        FullRowSelect = true,
        GridLines = true,
        HideSelection = false,
        MultiSelect = bMultiSelect,
        CheckBoxes = bCheckBoxes,
    };

    // Adds a row of texts (the first is the item, the others sub-items).
    public static ListViewItem AddRow(ListView list, object? tag, params object?[] texts)
    {
        ListViewItem item = new(texts.Length != 0 ? texts[0]?.ToString() ?? string.Empty : string.Empty) { Tag = tag };
        for (int i = 1; i < texts.Length; ++i)
            item.SubItems.Add(texts[i]?.ToString() ?? string.Empty);
        list.Items.Add(item);
        return item;
    }

    // Sets the text of a cell, adding sub-items as needed.
    public static void SetText(ListViewItem item, int nSubItem, string text)
    {
        while (item.SubItems.Count <= nSubItem)
            item.SubItems.Add(string.Empty);
        item.SubItems[nSubItem].Text = text;
    }

    public static T? SelectedTag<T>(ListView list) where T : class =>
        list.SelectedItems.Count != 0 ? list.SelectedItems[0].Tag as T : null;

    // Every row as tab-separated text (ListView_CopyAllToClipboard).
    public static void CopyAll(ListView list)
    {
        System.Text.StringBuilder text = new();
        text.AppendLine(string.Join('\t', list.Columns.Cast<ColumnHeader>().Select(c => c.Text)));
        foreach (ListViewItem item in list.Items)
            text.AppendLine(string.Join('\t', item.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)));
        if (text.Length != 0)
            Clipboard.SetText(text.ToString());
    }
}
