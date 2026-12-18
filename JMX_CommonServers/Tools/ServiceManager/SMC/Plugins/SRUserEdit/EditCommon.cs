using System.Buffers.Binary;
using System.Globalization;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// The requests of the pages: 0x7203 {WORD shard manager, WORD 0x4007, BYTE operation (0 query,
// 1 update), BYTE editor, ...}. The shard manager answers with the massive 0x8007, which comes
// back unwrapped from 0xB203.
public static class EditMsg
{
    public const ushort RelayToBody = 0x7203;
    public const ushort EditCharacter = 0x4007;
    public const ushort EditReply = 0x8007;

    public static Msg New(CertShard shard, byte byOperation, byte byEditor)
    {
        Msg msg = new(RelayToBody);
        msg.WriteUInt16(shard.ManagerId);
        msg.WriteUInt16(EditCharacter);
        msg.WriteByte(byOperation);
        msg.WriteByte(byEditor);
        return msg;
    }

    public static Msg WriteInt64(this Msg msg, long n) => msg.WriteUInt64(unchecked((ulong)n));

    // A string of raw bytes: WORD length and the bytes (CMsg << std::string).
    public static Msg WriteRawString(this Msg msg, ReadOnlySpan<byte> text)
    {
        msg.WriteUInt16((ushort)text.Length);
        if (text.Length != 0)
            msg.WriteBytes(text);
        return msg;
    }

    public static Msg WriteFloat(this Msg msg, float f) => msg.WriteUInt32(BitConverter.SingleToUInt32Bits(f));

    public static ulong ReadUInt64(this MassiveMsg msg) => BinaryPrimitives.ReadUInt64LittleEndian(msg.ReadBytes(8));

    public static long ReadInt64(this MassiveMsg msg) => unchecked((long)msg.ReadUInt64());

    public static float ReadFloat(this MassiveMsg msg) => BitConverter.UInt32BitsToSingle(msg.ReadUInt32());

    // A fixed-size text field of a row (cut at the first NUL, like the original's terminated
    // copies).
    public static string ReadFixedString(this MassiveMsg msg, int nSize) => Ansi.GetFixedString(msg.ReadBytes(nSize));

    // The byte length of a text in the system code page (std::string::size of the original).
    public static int ByteLength(string text) => Ansi.Encoding.GetByteCount(text);
}

// The number checks of the pages (ReadUserEditNumber): only "-0123456789", the whole text a
// decimal number in the range of the destination; a warning names the text otherwise. An
// empty text fails without a warning.
public static class EditNumber
{
    public static bool TryRead(string text, long minimum, long maximum, out long value)
    {
        value = 0;
        if (text.Length == 0)
            return false;
        foreach (char c in text)
        {
            if (c != '-' && c is < '0' or > '9')
            {
                SmcLog.Write(SmcLog.Warning, $"[{text}] - Not Numeric!");
                return false;
            }
        }
        if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long parsed)
            || (parsed == 0 && text != "0") || parsed < minimum || parsed > maximum)
        {
            SmcLog.Write(SmcLog.Warning, $"[{text}] - Invalid numeric value!");
            return false;
        }
        value = parsed;
        return true;
    }

    public static bool Byte(string text, out byte value)
    {
        bool bOk = TryRead(text, byte.MinValue, byte.MaxValue, out long n);
        value = (byte)n;
        return bOk;
    }

    public static bool UInt16(string text, out ushort value)
    {
        bool bOk = TryRead(text, ushort.MinValue, ushort.MaxValue, out long n);
        value = (ushort)n;
        return bOk;
    }

    public static bool UInt32(string text, out uint value)
    {
        bool bOk = TryRead(text, uint.MinValue, uint.MaxValue, out long n);
        value = (uint)n;
        return bOk;
    }

    public static bool Int32(string text, out int value)
    {
        bool bOk = TryRead(text, int.MinValue, int.MaxValue, out long n);
        value = (int)n;
        return bOk;
    }

    public static bool Int64(string text, out long value) => TryRead(text, long.MinValue, long.MaxValue, out value);

    // SetDlgItemInt: signed or unsigned decimal of the 32-bit value.
    public static string Signed(long value) => unchecked((int)value).ToString(CultureInfo.InvariantCulture);
    public static string Unsigned(long value) => unchecked((uint)value).ToString(CultureInfo.InvariantCulture);

    // C "%f".
    public static string Float(float value) => ((double)value).ToString("F6", CultureInfo.InvariantCulture);
}

// The base of the plugin's pages (the dialog templates of the original): the shard combo, the
// combo helpers and the coloured list.
public abstract class EditPage(SmcContext context) : PluginPage(context)
{
    public override string Name => string.Empty;

    // FillUserEditShards: every shard with its ID; the item nSelection is selected (none if
    // there are fewer).
    protected void FillShards(ComboBox combo, int nSelection)
    {
        foreach (CertShard shard in Arch.Shards)
            AddComboItem(combo, shard.Name, shard.Id);
        combo.SelectedIndex = nSelection < combo.Items.Count ? nSelection : -1;
    }

    // ComboBox_GetCurSelData: the data of the selected item, 0 when none.
    protected static long ComboData(ComboBox combo) => SelectedData(combo) switch
    {
        ushort w => w,
        byte by => by,
        int n => n,
        uint dw => dw,
        long l => l,
        _ => 0,
    };

    protected static void SetSelection(ComboBox combo, int nIndex) =>
        combo.SelectedIndex = nIndex < combo.Items.Count ? nIndex : -1;

    // SelectUserEditComboString (CB_FINDSTRING): the first item starting with the text, case
    // ignored; the selection stays when there is none.
    protected static void SelectPrefix(ComboBox combo, string text)
    {
        for (int i = 0; i < combo.Items.Count; ++i)
        {
            if ((combo.Items[i]?.ToString() ?? string.Empty).StartsWith(text, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }

    protected Label RLabel(string text, int x, int y, int cx, int cy) => EditUi.RLabel(this, text, x, y, cx, cy);
    protected Label CLabel(string text, int x, int y, int cx, int cy) => EditUi.CLabel(this, text, x, y, cx, cy);

    // A disabled (0x58...) edit of the template.
    protected TextBox Off(int x, int y, int cx, int cy)
    {
        TextBox box = D.Edit(this, x, y, cx, cy);
        box.Enabled = false;
        return box;
    }

    protected void Frame(string text, int x, int y, int cx, int cy) => D.Group(this, text, x, y, cx, cy).SendToBack();

    protected bool Confirm(string text, string caption) =>
        MessageBox.Show(this, text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    protected void WarnBox(string text, string caption) =>
        MessageBox.Show(this, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    protected static void Enable(bool bEnable, params Control[] controls)
    {
        foreach (Control control in controls)
            control.Enabled = bEnable;
    }

    protected static void ClearText(params Control[] controls)
    {
        foreach (Control control in controls)
            control.Text = string.Empty;
    }
}

public static class EditUi
{
    private static Dlu D => Dlu.Default;

    // A right-aligned static (SS_RIGHT).
    public static Label RLabel(Control parent, string text, int x, int y, int cx, int cy)
    {
        Label label = D.Label(parent, text, x, y, cx, cy);
        label.TextAlign = ContentAlignment.TopRight;
        return label;
    }

    // A centred sunken static ("Original" / "New" headers).
    public static Label CLabel(Control parent, string text, int x, int y, int cx, int cy)
    {
        Label label = D.Label(parent, text, x, y, cx, cy);
        label.TextAlign = ContentAlignment.MiddleCenter;
        label.BorderStyle = BorderStyle.Fixed3D;
        return label;
    }

    // ES_NUMBER: only digits can be typed.
    public static T NumberOnly<T>(T box) where T : TextBox
    {
        box.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && e.KeyChar is < '0' or > '9')
                e.Handled = true;
        };
        return box;
    }

    // The list drawing of the item, member and nick pages: every cell white (light yellow when
    // the row is selected) with its text in the colour codes of the console, 5 pixels in.
    public static void ColorList(ListView list)
    {
        list.OwnerDraw = true;
        list.DrawColumnHeader += (_, e) => e.DrawDefault = true;
        list.DrawSubItem += (_, e) =>
        {
            Color back = e.Item!.Selected ? Color.FromArgb(255, 255, 200) : Color.White;
            using (SolidBrush brush = new(back))
                e.Graphics.FillRectangle(brush, e.Bounds);
            ColorText.Draw(e.Graphics, list.Font, e.SubItem?.Text ?? string.Empty, new Point(e.Bounds.Left + 5, e.Bounds.Top));
        };
    }

    // The right click of a list (NM_RCLICK).
    public static void OnRightClick(ListView list, Action action) =>
        list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                action();
        };

    // CWin32Control_PopupMenu::TrackAtCursor: the menu at the cursor; the chosen item runs its
    // action (a grayed item cannot be chosen). An empty menu shows nothing.
    public static void ShowMenu(Control owner, params (string Text, bool Enabled, Action Action)[] items)
    {
        if (items.Length == 0)
            return;
        ContextMenuStrip menu = new();
        foreach ((string text, bool bEnabled, Action action) in items)
        {
            ToolStripItem item = menu.Items.Add(text, null, (_, _) => action());
            item.Enabled = bEnabled;
        }
        menu.Closed += (_, _) => owner.BeginInvoke(menu.Dispose);
        menu.Show(owner, owner.PointToClient(Cursor.Position));
    }
}

// The base of the plugin's modal dialogs (CWin32Dialog::DoModal): OK runs OnOk and closes with
// DialogResult.OK when it returns true.
public abstract class EditDialog : Form
{
    protected static Dlu D => Dlu.Default;
    protected readonly Button OkButton, CancelButtonControl;

    protected EditDialog(string caption, int cx, int cy, (int X, int Y, int Cx, int Cy) ok, (int X, int Y, int Cx, int Cy) cancel,
                         string okText = "OK", string cancelText = "Cancel")
    {
        Text = caption;
        Font = Dlu.DefaultFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = D.Size(cx, cy);
        OkButton = D.Button(this, okText, ok.X, ok.Y, ok.Cx, ok.Cy, (_, _) =>
        {
            if (OnOk())
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        });
        CancelButtonControl = D.Button(this, cancelText, cancel.X, cancel.Y, cancel.Cx, cancel.Cy);
        CancelButtonControl.DialogResult = DialogResult.Cancel;
        AcceptButton = OkButton;
        CancelButton = CancelButtonControl;
    }

    protected abstract bool OnOk();

    protected TextBox ReadOnlyEdit(int x, int y, int cx, int cy)
    {
        TextBox box = D.Edit(this, x, y, cx, cy, bReadOnly: true);
        return box;
    }

    protected Label RLabel(string text, int x, int y, int cx, int cy) => EditUi.RLabel(this, text, x, y, cx, cy);

    protected static void AddItem(ComboBox combo, string text, object data) => combo.Items.Add(new PluginPage.ComboItem(text, data));

    protected static long ComboData(ComboBox combo) => (combo.SelectedItem as PluginPage.ComboItem)?.Data switch
    {
        ushort w => w,
        byte by => by,
        int n => n,
        uint dw => dw,
        long l => l,
        _ => 0,
    };
}
