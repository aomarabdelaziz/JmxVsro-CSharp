using System.Globalization;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using OpenVSRO.Certification.Data;
using OpenVSRO.Certification.Portal.Controls;
using OpenVSRO.Certification.Portal.Shell;

using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Modules;

// The billing pages: their settings and counters, a test call, and the last requests.
internal sealed class BillingModule : IPortalModule
{
    private const int KeptRequests = 500;

    private readonly PortalContext _ctx;
    private readonly Grid _view = Ui.Grid("*,*", "Auto,*");
    private readonly StackPanel _settings = new();
    private readonly TextBox _jid = Ui.Input("JID", 120);
    private readonly TextBlock _answer = Ui.T("", "mono");
    private readonly TableView _requests = new([("Time", 160), ("Client", 150), ("Page", 320), ("Status", 70), ("Answer", 0)],
        emptyText: "No request since the server started");
    private readonly List<string?[]> _rows = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private BillingServer? _subscribed;

    public BillingModule(PortalContext ctx)
    {
        _ctx = ctx;
        SroBorder settings = Ui.Card("Billing pages", new ScrollViewer { Content = _settings }, out _);
        settings.Margin = new Thickness(16, 16, 8, 8);
        _view.Children.Add(settings);

        _answer.TextWrapping = TextWrapping.Wrap;
        StackPanel tryPanel = new StackPanel
        {
            Children =
            {
                Ui.P("Calls the pages the game servers use, from this machine. The answer is what SR_GameServer would read; " +
                     "a 403 means this machine's address is not on a white list.", "small", "muted"),
                Ui.Row(8, Ui.Btn("billing_serverstate.asp", "sro", () => _ = Call("/billing_serverstate.asp"))),
                Ui.Row(8, _jid, Ui.Btn("billing_silkdatacall.asp", "sro", () => _ = CallSilk())),
                new Border
                {
                    Child = _answer, Padding = new Thickness(10, 8, 10, 8), MinHeight = 38, Background = Palette.Brush("#080706"),
                    BorderBrush = Palette.Brush("#4a4436"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2),
                },
            },
        }.SpaceOut(10);
        SroBorder test = Ui.Card("Try a page", tryPanel, out _);
        test.Margin = new Thickness(8, 16, 16, 8);
        Grid.SetColumn(test, 1);
        _view.Children.Add(test);

        SroBorder requests = Ui.Card("Recent requests", _requests, out _);
        requests.Margin = new Thickness(16, 8, 16, 16);
        Grid.SetRow(requests, 1);
        Grid.SetColumnSpan(requests, 2);
        _view.Children.Add(requests);

        _ctx.ServerChanged += () =>
        {
            Subscribe();
            Refresh();
        };
        _ctx.ConfigChanged += Refresh;
        _timer.Tick += (_, _) => Refresh();
        _jid.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                _ = CallSilk();
        };
    }

    public string Title => "Billing";
    public string Tip => "Silk data pages of the game servers";
    public FrameworkElement View => _view;

    public void Activated()
    {
        Subscribe();
        Refresh();
        _timer.Start();
    }

    public void Deactivated() => _timer.Stop();

    public bool OnKey(KeyEventArgs e) => false;

    private void Subscribe()
    {
        BillingServer? b = _ctx.Host.Billing;
        if (b == _subscribed)
            return;
        if (_subscribed != null)
            _subscribed.Answered -= OnAnswered;
        _subscribed = b;
        if (b != null)
            b.Answered += OnAnswered;
    }

    private void OnAnswered(IPAddress peer, string target, int status, string body) => Ui.Post(() =>
    {
        _rows.Insert(0, [DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), peer.ToString(), target,
            status.ToString(CultureInfo.InvariantCulture), body]);
        if (_rows.Count > KeptRequests)
            _rows.RemoveAt(_rows.Count - 1);
        _requests.SetRows([.. _rows]);
    });

    private void Refresh()
    {
        CertificationHost host = _ctx.Host;
        BillingConfig? b = _ctx.Config.Billing;
        List<(string, UIElement)> kv = [];
        if (b == null)
        {
            kv.Add(("State", Ui.T("off (no <Billing> in the configuration)")));
        }
        else
        {
            BillingServer? live = host.Billing;
            kv.Add(("Address", Ui.T(host.BillingEndPoint is { } ep ? $"http://{ep}/" : $"http://{b.IP}:{b.Port}/ (not listening)")));
            kv.Add(("Account DB", Ui.T($"{ConnectionStrings.DatabaseName(b.ConnectionString)} @ {ConnectionStrings.ServerName(b.ConnectionString)}")));
            kv.Add(("ODBC driver", Ui.T(string.IsNullOrWhiteSpace(b.OdbcDriver) ? $"{ConnectionStrings.PickDriver()} (auto)" : b.OdbcDriver)));
            kv.Add(("Silk hash key", Ui.T(live == null ? "loaded at start"
                : live.HasSilkHashKey ? "loaded" : "missing: silk calls answer -5")));
            kv.Add(("White hosts", Ui.T(b.WhitelistHosts.Count > 0 ? string.Join(", ", b.WhitelistHosts) : "—")));
            kv.Add(("White IPs", Ui.T(b.WhitelistIPs.Count > 0 ? string.Join(", ", b.WhitelistIPs) : "—")));
            kv.Add(("Requests", Ui.T(live != null ? $"{live.Requests} ({live.SilkCalls} silk calls, {live.Denied} denied)" : "—")));
        }
        _settings.Children.Clear();
        _settings.Children.Add(Ui.Kv(kv, 120));
    }

    private async Task CallSilk()
    {
        if (!int.TryParse(_jid.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int jid))
        {
            _answer.Text = "Enter a JID (a number)";
            return;
        }
        await Call($"/billing_silkdatacall.asp?JID={jid}");
    }

    private async Task Call(string page)
    {
        if (_ctx.Host.BillingEndPoint is not { } ep)
        {
            _answer.Text = "The billing pages are not listening (server stopped or no <Billing>)";
            return;
        }
        string host = ep.Address.Equals(IPAddress.Any) ? "127.0.0.1" : ep.Address.ToString();
        string url = $"http://{host}:{ep.Port}{page}";
        _answer.Text = "GET " + url + " …";
        try
        {
            using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
            using HttpResponseMessage r = await http.GetAsync(url);
            string body = await r.Content.ReadAsStringAsync();
            _answer.Text = $"GET {page}\n{(int)r.StatusCode} {r.ReasonPhrase}\n{body}";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            _answer.Text = $"GET {page}\nfailed: {e.Message}";
        }
    }
}
