using System.Globalization;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using OpenVSRO.Certification.Data;
using OpenVSRO.Certification.Portal.Shell;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Modules;

// The editor of Certification.xml: databases, billing, server options. Saving keeps the file's
// comments and unknown elements; a running server is restarted when asked.
internal sealed class ConfigurationModule : IPortalModule
{
    private static readonly string[] s_securityModes = ["None", "Basic"];

    private readonly PortalContext _ctx;
    private readonly DockPanel _view = new();
    private readonly TextBlock _path = Ui.T("", "small", "muted");
    private readonly Button _save;
    private readonly Button _saveRestart;
    private readonly Button _reload;
    private readonly StackPanel _form = new() { MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Dictionary<string, FrameworkElement> _sections = [];
    private readonly ScrollViewer _scroll;

    private readonly TextBox _certCs = Field();
    private readonly TextBox _certDriver = Field("auto-detect when empty");
    private readonly ToggleButton _billingOn = Ui.Switch(true);
    private readonly TextBox _billingIP = Field();
    private readonly TextBox _billingPort = Field();
    private readonly TextBox _billingCs = Field();
    private readonly TextBox _billingDriver = Field("auto-detect when empty");
    private readonly TextBox _hosts = Field("comma separated, e.g. localhost");
    private readonly TextBox _ips = Field("comma separated, e.g. 127.0.0.1, 192.168.1.120");
    private readonly TextBox _keySource = Field("path of SR_GameServer.exe (relative to the file)");
    private readonly PasswordBox _key = new();
    private readonly TextBlock _keyState = Ui.T("", "hint");
    private readonly TextBox _module = Field("Certification");
    private readonly Button _security = Ui.Btn("None  ▾", "sro");
    private readonly TextBox _listenIP = Field("PrivateIP of the certification machine");
    private readonly TextBox _listenPort = Field("BindPort of the certification body");
    private readonly StackPanel _billingFields = new();
    private int _securityIndex;
    private bool _dirty;
    private bool _loading;
    // The form values as loaded; the form is changed when they differ.
    private string _loaded = "";

    public ConfigurationModule(PortalContext ctx)
    {
        _ctx = ctx;
        _reload = Ui.Btn("Reload", "sro", () => _ = ReloadFromFile()).Tip("Read the file again (discards changes)");
        _save = Ui.Btn("Save", "primary", () => _ = Save(restart: false)).Tip("Write Certification.xml (Ctrl+S)");
        _saveRestart = Ui.Btn("Save & restart", "primary", () => _ = Save(restart: true)).Tip("Write the file and restart the server with it");

        // the security mode: a button with a menu (the theme has no drop-down template)
        _security.HorizontalAlignment = HorizontalAlignment.Left;
        _security.MinWidth = 160;
        ContextMenu securityMenu = new();
        for (int i = 0; i < s_securityModes.Length; i++)
        {
            int index = i;
            MenuItem item = new() { Header = s_securityModes[i] };
            item.Click += (_, _) =>
            {
                SetSecurity(index);
                MarkDirty();
            };
            securityMenu.Items.Add(item);
        }
        _security.WithMenu(securityMenu);

        // ---------- header ----------
        TextBlock h1 = Ui.T("Configuration", "h1");
        h1.FontSize = 20;
        StackPanel title = new() { Children = { h1, _path } };
        StackPanel buttons = Ui.Row(8, _reload, _save, _saveRestart);
        buttons.VerticalAlignment = VerticalAlignment.Center;
        Grid head = Ui.Grid("*,Auto");
        head.Margin = new Thickness(0, 0, 0, 12);
        head.Children.Add(title);
        head.Children.Add(buttons.At(0, 1));

        // ---------- form ----------
        Section("Certification database",
            Label("Certification connection string"), _certCs,
            Hint("ADO.NET form, like Replace.Certification: Data Source=.\\SQLEXPRESS;Initial Catalog=SRO_CERTIFICATION;User ID=…;Password=…"),
            Label("Certification ODBC driver"), DriverRow(_certDriver),
            Ui.Row(8, Ui.Btn("Test connection", "sro", () => _ = Test(_certCs, _certDriver))).With(r => r.Margin = new Thickness(0, 10, 0, 0)));

        _billingFields.Children.Add(Grid2(
            (Label("Billing IP"), _billingIP, 3),
            (Label("Billing port"), _billingPort, 1)));
        _billingFields.Children.Add(Label("Billing connection string (account database)"));
        _billingFields.Children.Add(_billingCs);
        _billingFields.Children.Add(Label("Billing ODBC driver"));
        _billingFields.Children.Add(DriverRow(_billingDriver));
        _billingFields.Children.Add(Ui.Row(8, Ui.Btn("Test connection", "sro", () => _ = Test(_billingCs, _billingDriver)))
            .With(r => r.Margin = new Thickness(0, 10, 0, 0)));
        _billingFields.Children.Add(Label("Whitelist hosts"));
        _billingFields.Children.Add(_hosts);
        _billingFields.Children.Add(Label("Whitelist IPs"));
        _billingFields.Children.Add(_ips);
        _billingFields.Children.Add(Hint("Only these clients may call the billing pages; host names are resolved on each request."));
        _billingFields.Children.Add(Label("Silk hash key source"));
        Grid keyRow = Ui.Grid("*,Auto");
        keyRow.Children.Add(_keySource);
        Button browse = Ui.Btn("Browse", "sro", BrowseGameServer);
        browse.Margin = new Thickness(8, 0, 0, 0);
        keyRow.Children.Add(browse.At(0, 1));
        _billingFields.Children.Add(keyRow);
        _billingFields.Children.Add(Label("Silk hash key"));
        _billingFields.Children.Add(_key);
        _billingFields.Children.Add(Ui.Row(8, Ui.Btn("Check key", "sro", CheckKey)).With(r => r.Margin = new Thickness(0, 10, 0, 0)));
        _billingFields.Children.Add(_keyState);
        Section("Billing",
            Ui.Row(10, _billingOn, Ui.T("Serve the billing pages (billing_serverstate.asp, billing_silkdatacall.asp)")),
            _billingFields);

        Section("Server",
            Label("Certification module (row of table Module)"), _module,
            Label("Handshake security"), _security,
            Hint("None is what Replace.Certification sends. Basic turns on Blowfish and the count/CRC bytes like a JMX server module."),
            Grid2((Label("Listen IP (override)"), _listenIP, 3), (Label("Listen port (override)"), _listenPort, 1)),
            Hint("Empty: the PrivateIP of the certification body's machine and its BindPort, from the certification tables."));

        // ---------- side navigation ----------
        StackPanel side = new() { Width = 190, Margin = new Thickness(0, 0, 16, 0) };
        foreach (string name in _sections.Keys)
        {
            string n = name;
            side.Children.Add(Ui.Btn(n, "side", () => _sections[n].BringIntoView()));
        }
        side.Children.Add(new Border { Height = 12 });
        side.Children.Add(Ui.P("Ctrl+S saves. The file keeps its comments and the elements this editor does not know.", "hint"));

        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(0, 0, 14, 20), Child = _form } };
        Grid body = Ui.Grid("Auto,*");
        body.Children.Add(side);
        body.Children.Add(_scroll.At(0, 1));

        DockPanel frameBody = new();
        frameBody.Children.Add(head.Docked(Dock.Top));
        frameBody.Children.Add(body);
        SroBorder frame = SroBorder.Frame(frameBody);
        frame.Padding = new Thickness(22, 18, 22, 10);
        frame.Margin = new Thickness(16);
        _view.Children.Add(frame);

        foreach (TextBox t in new[] { _certCs, _certDriver, _billingIP, _billingPort, _billingCs, _billingDriver, _hosts, _ips, _keySource, _module, _listenIP, _listenPort })
            t.TextChanged += (_, _) => MarkDirty();
        _key.PasswordChanged += (_, _) => MarkDirty();
        _billingOn.Checked += (_, _) => BillingToggled();
        _billingOn.Unchecked += (_, _) => BillingToggled();
        _ctx.ConfigChanged += () => LoadFrom(_ctx.Config);
        _ctx.ServerChanged += UpdateButtons;
        LoadFrom(_ctx.Config);
    }

    public string Title => "Configuration";
    public string Tip => "Certification.xml · Ctrl+S saves";
    public FrameworkElement View => _view;

    public void Activated() => UpdateButtons();

    public void Deactivated()
    {
    }

    public bool OnKey(KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _ = Save(restart: false);
            return true;
        }
        return false;
    }

    private void BillingToggled()
    {
        _billingFields.IsEnabled = _billingOn.IsChecked == true;
        MarkDirty();
    }

    private void SetSecurity(int index)
    {
        _securityIndex = index;
        ((TextBlock)_security.Content).Text = s_securityModes[index] + "  ▾";
    }

    // ---------- form helpers ----------

    private static TextBox Field(string? watermark = null) => Ui.Input(watermark, field: true);

    private static TextBlock Label(string text) => Ui.T(Ui.Upper(text), "fieldlabel");

    private static TextBlock Hint(string text) => Ui.P(text, "hint");

    private void Section(string title, params UIElement[] children)
    {
        StackPanel panel = new();
        SroBorder strip = Ui.Strip(title);
        panel.Children.Add(strip);
        foreach (UIElement c in children)
            panel.Children.Add(c);
        _sections[title] = strip;
        _form.Children.Add(panel);
    }

    private static Grid Grid2(params (UIElement Label, UIElement Field, int Weight)[] cells)
    {
        Grid g = Ui.Grid(string.Join(",", cells.Select(c => $"{c.Weight}*")));
        for (int i = 0; i < cells.Length; ++i)
        {
            StackPanel s = new() { Children = { cells[i].Label, cells[i].Field } };
            if (i < cells.Length - 1)
                s.Margin = new Thickness(0, 0, 12, 0);
            g.Children.Add(s.At(0, i));
        }
        return g;
    }

    // A driver field with a list of the installed SQL Server drivers.
    private static UIElement DriverRow(TextBox field)
    {
        Button pick = Ui.Btn("Installed ▾", "sro");
        pick.Margin = new Thickness(8, 0, 0, 0);
        pick.Click += (_, _) =>
        {
            ContextMenu menu = new();
            List<string> drivers = ConnectionStrings.InstalledDrivers();
            MenuItem auto = new() { Header = $"Auto-detect ({ConnectionStrings.PickDriver()})" };
            auto.Click += (_, _) => field.Text = "";
            menu.Items.Add(auto);
            menu.Items.Add(new Separator());
            foreach (string d in drivers)
            {
                MenuItem item = new() { Header = d };
                item.Click += (_, _) => field.Text = d;
                menu.Items.Add(item);
            }
            if (drivers.Count == 0)
                menu.Items.Add(new MenuItem { Header = "no SQL Server ODBC driver found", IsEnabled = false });
            menu.PlacementTarget = pick;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        Grid row = Ui.Grid("*,Auto");
        row.Children.Add(field);
        row.Children.Add(pick.At(0, 1));
        return row;
    }

    // ---------- load / save ----------

    private void LoadFrom(CertificationConfig c)
    {
        _loading = true;
        _path.Text = c.Path + (_ctx.ConfigExists ? "" : "   (not saved yet)");
        _certCs.Text = c.CertificationConnectionString;
        _certDriver.Text = c.CertificationOdbcDriver ?? "";
        BillingConfig b = c.Billing ?? new BillingConfig();
        _billingOn.IsChecked = c.Billing != null;
        _billingFields.IsEnabled = c.Billing != null;
        _billingIP.Text = b.IP;
        _billingPort.Text = b.Port.ToString(CultureInfo.InvariantCulture);
        _billingCs.Text = b.ConnectionString;
        _billingDriver.Text = b.OdbcDriver ?? "";
        _hosts.Text = string.Join(", ", b.WhitelistHosts);
        _ips.Text = string.Join(", ", b.WhitelistIPs);
        _keySource.Text = b.SilkHashKeySource ?? "";
        _key.Password = b.SilkHashKey ?? "";
        _keyState.Text = "";
        _module.Text = c.CertificationModule == "Certification" ? "" : c.CertificationModule;
        SetSecurity(c.SecurityMode == CertSecurityMode.Basic ? 1 : 0);
        _listenIP.Text = c.ListenIP ?? "";
        _listenPort.Text = c.ListenPort?.ToString(CultureInfo.InvariantCulture) ?? "";
        _loading = false;
        _loaded = Snapshot();
        _dirty = !_ctx.ConfigExists;
        UpdateButtons();
    }

    private string Snapshot() => string.Join("\u0001", new[]
    {
        _certCs.Text, _certDriver.Text, _billingOn.IsChecked == true ? "1" : "0", _billingIP.Text, _billingPort.Text, _billingCs.Text,
        _billingDriver.Text, _hosts.Text, _ips.Text, _keySource.Text, _key.Password, _module.Text,
        _securityIndex.ToString(CultureInfo.InvariantCulture), _listenIP.Text, _listenPort.Text,
    }.Select(s => s ?? ""));

    private void MarkDirty()
    {
        if (_loading)
            return;
        _dirty = !_ctx.ConfigExists || Snapshot() != _loaded;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _save.IsEnabled = _dirty;
        _saveRestart.IsEnabled = _dirty || !_ctx.Host.IsRunning;
        _saveRestart.Content = new TextBlock { Text = Ui.Spaced(Ui.Upper(_ctx.Host.IsRunning ? "Save & restart" : "Save & start"), 1.4) };
        _reload.IsEnabled = _ctx.ConfigExists;
    }

    private static List<string> SplitList(string? text) =>
        [.. (text ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    // The configuration of the form; null with the reason when a value is invalid.
    private (CertificationConfig?, string?) Build()
    {
        CertificationConfig c = new()
        {
            Path = _ctx.Config.Path,
            CertificationConnectionString = _certCs.Text?.Trim() ?? "",
            CertificationOdbcDriver = Empty(_certDriver.Text),
            CertificationModule = Empty(_module.Text) ?? "Certification",
            SecurityMode = _securityIndex == 1 ? CertSecurityMode.Basic : CertSecurityMode.None,
            SecurityConstantsSource = _ctx.Config.SecurityConstantsSource,
            ListenIP = Empty(_listenIP.Text),
            CrashReportDsn = _ctx.Config.CrashReportDsn,
        };
        if (c.CertificationConnectionString.Length == 0)
            return (null, "The certification connection string is empty.");
        if (c.ListenIP != null && !IPAddress.TryParse(c.ListenIP, out _))
            return (null, $"Listen IP '{c.ListenIP}' is not an IP address.");
        if (Empty(_listenPort.Text) is { } lp)
        {
            if (!ushort.TryParse(lp, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort p) || p == 0)
                return (null, $"Listen port '{lp}' is not a port (1-65535).");
            c.ListenPort = p;
        }
        if (_billingOn.IsChecked == true)
        {
            if (!ushort.TryParse(_billingPort.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort bp) || bp == 0)
                return (null, $"Billing port '{_billingPort.Text}' is not a port (1-65535).");
            string ip = _billingIP.Text?.Trim() ?? "";
            if (!IPAddress.TryParse(ip, out _))
                return (null, $"Billing IP '{ip}' is not an IP address.");
            List<string> ips = SplitList(_ips.Text);
            if (ips.FirstOrDefault(i => !IPAddress.TryParse(i, out _)) is { } bad)
                return (null, $"Whitelist IP '{bad}' is not an IP address.");
            c.Billing = new BillingConfig
            {
                IP = ip,
                Port = bp,
                ConnectionString = _billingCs.Text?.Trim() ?? "",
                OdbcDriver = Empty(_billingDriver.Text),
                WhitelistHosts = SplitList(_hosts.Text),
                WhitelistIPs = ips,
                SilkHashKeySource = Empty(_keySource.Text),
                SilkHashKey = Empty(_key.Password),
            };
        }
        return (c, null);
    }

    private static string? Empty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private async Task Save(bool restart)
    {
        (CertificationConfig? c, string? error) = Build();
        if (c == null)
        {
            await _ctx.Dialogs.Info("Configuration", error!);
            return;
        }
        try
        {
            c.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            await _ctx.Dialogs.Info("Configuration", $"{c.Path} could not be written:\n{e.Message}");
            return;
        }
        Log.Info("Program", "configuration saved: " + c.Path);
        _loaded = Snapshot();
        _dirty = false;
        bool running = _ctx.Host.IsRunning;
        await _ctx.ApplyConfigAsync(c, restart);
        if (restart && !running)
            await _ctx.StartServerAsync();
        _ctx.Toast("Saved " + Path.GetFileName(c.Path));
        UpdateButtons();
    }

    private async Task ReloadFromFile()
    {
        if (_dirty && !await _ctx.Dialogs.Confirm("Configuration", "Discard the changes and read the file again?", "Reload"))
            return;
        try
        {
            CertificationConfig c = CertificationConfig.Load(_ctx.Config.Path);
            c.Path = _ctx.Config.Path;
            await _ctx.ApplyConfigAsync(c, restart: false);
            LoadFrom(c);
        }
        catch (ConfigException e)
        {
            await _ctx.Dialogs.Info("Configuration", e.Message);
        }
    }

    private async Task Test(TextBox cs, TextBox driver)
    {
        string text = cs.Text?.Trim() ?? "";
        if (text.Length == 0)
        {
            _ctx.Toast("The connection string is empty", error: true);
            return;
        }
        using SqlDatabase db = new(text, Empty(driver.Text));
        _ctx.Toast($"Connecting to {db.Name} on {db.Server} ({db.Driver})…");
        try
        {
            string version = await Task.Run(db.Test);
            await _ctx.Dialogs.Info("Connection test", $"{db.Name} on {db.Server}: connected.\n\nDriver: {db.Driver}\n{version}");
        }
        catch (OdbcException e)
        {
            await _ctx.Dialogs.Info("Connection test", $"{db.Name} on {db.Server}: failed.\n\nDriver: {db.Driver}\n{e.Message}");
        }
    }

    private void BrowseGameServer()
    {
        Microsoft.Win32.OpenFileDialog dlg = new() { Title = "SR_GameServer.exe", Filter = "SR_GameServer.exe|*.exe" };
        if (dlg.ShowDialog(_ctx.Window) != true)
            return;
        string path = dlg.FileName;
        // Relative to the configuration file when it is on the same drive.
        string rel = Path.GetRelativePath(_ctx.Config.BaseDirectory, path);
        _keySource.Text = Path.IsPathRooted(rel) ? path : rel;
        CheckKey();
    }

    private void CheckKey()
    {
        if (Empty(_key.Password) is { } k)
        {
            _keyState.Text = $"key given in the file ({k.Length} characters)";
            return;
        }
        if (Empty(_keySource.Text) is not { } src)
        {
            _keyState.Text = "no key: billing_silkdatacall.asp answers -5";
            return;
        }
        string path = Path.IsPathRooted(src) ? src : Path.GetFullPath(Path.Combine(_ctx.Config.BaseDirectory, src));
        try
        {
            string key = SilkHashKey.Load(path);
            _keyState.Text = $"key read from {Path.GetFileName(path)} ({key.Length} characters)";
        }
        catch (InvalidDataException e)
        {
            _keyState.Text = e.Message;
        }
    }
}
