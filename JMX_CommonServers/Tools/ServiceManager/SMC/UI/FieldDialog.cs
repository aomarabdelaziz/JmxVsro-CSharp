namespace OpenVSRO.SMC.UI;

// A small modal dialog of labelled text fields with OK / Cancel (the plugins' property
// dialogs, CWin32PropertyDialog): each field may start with a text and may be read only.
public sealed class FieldDialog : Form
{
    private readonly Dictionary<string, TextBox> _fields = new(StringComparer.Ordinal);

    // fields: (label, initial text, read only); sizes in dialog units.
    public FieldDialog(string caption, int nWidth, (string Label, string? Text, bool ReadOnly)[] fields,
                       int nLabelWidth = 37, int nFieldX = 47)
    {
        Dlu d = Dlu.Default;
        Text = caption;
        Font = Dlu.DefaultFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        int y = 7;
        foreach ((string label, string? text, bool bReadOnly) in fields)
        {
            d.Label(this, label, 7, y + 2, nLabelWidth, 8);
            TextBox box = d.Edit(this, nFieldX, y, nWidth - nFieldX - 7, 14, bReadOnly: bReadOnly);
            box.Text = text ?? string.Empty;
            box.Enabled = !bReadOnly;
            _fields[label] = box;
            y += 16;
        }
        y += 4;
        Button ok = d.Button(this, "OK", nWidth - 110, y, 50, 14);
        ok.DialogResult = DialogResult.OK;
        Button cancel = d.Button(this, "Cancel", nWidth - 57, y, 50, 14);
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = ok;
        CancelButton = cancel;
        ClientSize = d.Size(nWidth, y + 21);
    }

    public string this[string label] => _fields[label].Text;
}
