using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// IPBlock (SMPlugins\IPBlock.dll). The original is a shell: the IP type combo box is never
// filled, "Query" reads the address and sends nothing, the window has no message handlers and
// its "New IP Block" dialog is not reachable (it checks the range and adds nothing). The port
// keeps the page as it is.
public sealed class IPBlock : PluginPage
{
    private readonly ComboBox _ipType;
    private readonly TextBox _ip;
    private readonly ListView _list;

    // The original's IP control shows 0.0.0.0 (IPM_SETADDRESS 0), not an empty field.
    private const string EmptyAddress = "0.0.0.0";

    public override string Name => "IPBlock";

    public IPBlock(SmcContext context) : base(context)
    {
        // IDD_IPBLOCK (522 x 260)
        _ipType = D.Combo(this, 37, 7, 73, 43);
        _ip = D.Edit(this, 129, 7, 110, 13);
        _ip.Text = EmptyAddress;
        D.Button(this, "Query", 241, 7, 73, 13, (_, _) => OnQuery());
        D.Button(this, "Clear", 316, 7, 45, 13, (_, _) => OnClear());
        D.Button(this, "Copy To Clipboard", 362, 7, 73, 13, (_, _) => OnCopyToClipboard());
        _list = PluginUtil.Anchor(D.List(this, 7, 23, 508, 230,
            ("Idx", 60), ("IP [Begin]", 120), ("IP [End]", 120), ("GM", 100), ("Issue Date", 130),
            ("ISP Name", 160), ("Description", 400)));
        D.Label(this, "IP", 114, 7, 13, 12).TextAlign = ContentAlignment.MiddleCenter;
        D.Label(this, "IP Type", 7, 7, 29, 12).TextAlign = ContentAlignment.MiddleCenter;
    }

    // "a.b.c.d" with the first number in the high byte.
    public static string IPToString(uint dwIP) =>
        $"{dwIP >> 24}.{(dwIP >> 16) & 0xFF}.{(dwIP >> 8) & 0xFF}.{dwIP & 0xFF}";

    private void OnCopyToClipboard()
    {
        if (_list.Items.Count == 0)
        {
            Warning("there is no data at result");
            return;
        }
        Lists.CopyAll(_list);
        Notify("IP data copyed to clipboard");
    }

    private void OnClear()
    {
        _ip.Text = EmptyAddress;
        _list.Items.Clear();
        _ipType.Enabled = true;
    }

    // Disables the IP type and sends nothing (as the original).
    private void OnQuery()
    {
        _ipType.Enabled = false;
    }
}
