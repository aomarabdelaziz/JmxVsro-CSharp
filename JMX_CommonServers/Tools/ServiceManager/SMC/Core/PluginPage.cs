using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Core;

// The page of a plugin with the table of its handlers by opcode (the plugins' m_aHandler).
// OnMsg calls the handler of the opcode and returns false when there is none.
public abstract class PluginPage : UserControl, ISmcPlugin
{
    private readonly Dictionary<ushort, Action<Msg?, MassiveMsg?>> _handlers = [];

    protected PluginPage(SmcContext context)
    {
        Context = context;
        Font = Dlu.DefaultFont;
        AutoScroll = true;
    }

    protected SmcContext Context { get; }
    protected SmcArchitecture Arch => Context.Arch;
    protected SmcNet Net => Context.Net;
    protected SmcSetting Setting => Context.Setting;
    protected static Dlu D => Dlu.Default;

    public new abstract string Name { get; }
    public Control View => this;

    protected void RegisterHandler(ushort wOpcode, Action<Msg?, MassiveMsg?> handler) => _handlers[wOpcode] = handler;

    protected void RegisterHandler(ushort wOpcode, Action<Msg> handler) =>
        _handlers[wOpcode] = (msg, massive) =>
        {
            if (msg != null)
                handler(msg);
        };

    protected void RegisterMassiveHandler(ushort wOpcode, Action<MassiveMsg> handler) =>
        _handlers[wOpcode] = (msg, massive) =>
        {
            if (massive != null)
                handler(massive);
            else
                msg?.SkipRemaining();
        };

    public virtual bool OnMsg(Msg? msg, MassiveMsg? massive)
    {
        ushort wOpcode = msg?.Opcode ?? massive?.Opcode ?? 0;
        if (!_handlers.TryGetValue(wOpcode, out Action<Msg?, MassiveMsg?>? handler))
            return false;
        handler(msg, massive);
        return true;
    }

    protected static void Log(uint dwFlags, string text) => SmcLog.Write(dwFlags, text);
    protected static void Notify(string text) => SmcLog.Write(SmcLog.Notify, text);
    protected static void Warning(string text) => SmcLog.Write(SmcLog.Warning, text);
    protected static void Fatal(string text) => SmcLog.Write(SmcLog.Fatal, text);

    // A message box of the page (MessageBoxA(m_hWnd, ...)).
    protected void Box(string text, string caption = "SMC", MessageBoxIcon icon = MessageBoxIcon.None) =>
        MessageBox.Show(this, text, caption, MessageBoxButtons.OK, icon);

    protected bool Ask(string text, string caption = "SMC") =>
        MessageBox.Show(this, text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    // A combo item with its data (ComboBox_AddStringFmtWithData).
    public sealed record ComboItem(string Text, object? Data)
    {
        public override string ToString() => Text;
    }

    protected static void AddComboItem(ComboBox combo, string text, object? data) => combo.Items.Add(new ComboItem(text, data));

    // The data of the selected item, null when none is selected (ComboBox_GetCurSelData).
    protected static object? SelectedData(ComboBox combo) => (combo.SelectedItem as ComboItem)?.Data;

    // Selects the item whose text is exactly the text; false when there is none.
    protected static bool SelectExact(ComboBox combo, string text)
    {
        for (int i = 0; i < combo.Items.Count; ++i)
        {
            if (combo.Items[i]?.ToString() == text)
            {
                combo.SelectedIndex = i;
                return true;
            }
        }
        return false;
    }
}
