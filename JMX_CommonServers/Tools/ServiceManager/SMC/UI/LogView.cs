using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.UI;

// The console's log list (CLogWindow): Type, Log and Time columns, each line in the colour of
// its severity, the Log column with its own colour codes. Right click: Save & Clear, Save,
// Clear.
public sealed class LogView : ListView
{
    private static readonly string[] s_severityNames = ["notify", "warnning", "fatal", "unknown"];
    private readonly SmcSetting _setting;

    public LogView(SmcSetting setting)
    {
        _setting = setting;
        View = View.Details;
        FullRowSelect = true;
        MultiSelect = false;
        HideSelection = false;
        OwnerDraw = true;
        Font = Dlu.DefaultFont;
        Columns.Add("Type", 60);
        Columns.Add("Log", 360);
        Columns.Add("Time", 150);
        DrawColumnHeader += (_, e) => e.DrawDefault = true;
        DrawSubItem += OnDrawSubItem;
        ContextMenuStrip menu = new();
        menu.Items.Add("Save && Clear", null, (_, _) => { Save(); Clear(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Save", null, (_, _) => Save());
        menu.Items.Add("Clear", null, (_, _) => Clear());
        ContextMenuStrip = menu;
    }

    // The original reads the slot after the table for higher severities (empty).
    public static string GetSeverityName(uint dwFlags)
    {
        int nSeverity = (byte)(dwFlags >> 24);
        return nSeverity <= 3 ? s_severityNames[nSeverity] : string.Empty;
    }

    public void AddLog(uint dwFlags, string text)
    {
        DateTime now = DateTime.Now;
        ListViewItem item = new(GetSeverityName(dwFlags)) { Tag = dwFlags };
        item.SubItems.Add(text);
        item.SubItems.Add(now.ToString("yyyy/MM/dd - HH:mm:ss fff"));
        Items.Add(item);
        item.EnsureVisible();
    }

    private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        Color back = e.Item!.Selected ? Color.FromArgb(255, 255, 200) : Color.White;
        using (SolidBrush brush = new(back))
            e.Graphics.FillRectangle(brush, e.Bounds);
        string text = e.SubItem?.Text ?? string.Empty;
        int nSeverityColor = (int)(((uint)(e.Item.Tag ?? 0u)) >> 24);
        if (e.ColumnIndex == 1)
            ColorText.Draw(e.Graphics, Font, text, e.Bounds.Location);
        else
            ColorText.Draw(e.Graphics, Font, text, e.Bounds.Location, nSeverityColor);
    }

    // SMCReportLog_[y-m-d h-m-s].txt next to SMC.exe: Type, Log, Time per line.
    public void Save()
    {
        DateTime now = DateTime.Now;
        string fileName = Path.Combine(_setting.CurrentDir, $"SMCReportLog_[{now:yyyy-MM-dd HH-mm-ss}].txt");
        try
        {
            using StreamWriter writer = new(fileName);
            foreach (ListViewItem item in Items)
                writer.Write($"{item.SubItems[0].Text}\t{item.SubItems[1].Text}\t{item.SubItems[2].Text}\n");
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
        SmcLog.Write(SmcLog.Notify, $"successfully log saved : {fileName}");
    }

    public new void Clear() => Items.Clear();
}
