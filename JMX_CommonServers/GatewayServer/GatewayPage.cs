using System.Buffers.Binary;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.GatewayServer;

// The GatewayServer page of the window (--gui): the clients (sessions, captcha, privileged
// addresses, client versions), the shard list the clients get, the DownloadServers and
// FarmManagers they are sent to, and the notices shown at login.
internal sealed class GatewayPage : IModulePage
{
    private readonly Grid _view = Ui.Grid("380,*", "*,*,*");
    private readonly StackPanel _clients = new();
    private readonly TableView _shards = new([("ID", 50), ("Shard", 0), ("Service", 110), ("Ready", 70), ("Users", 110), ("Agents", 90)],
        emptyText: "No shard in service: the shards are known after the certification");
    private readonly TableView _targets = new([("Kind", 120), ("Body / farm", 0), ("Address", 160), ("State", 140)],
        emptyText: "No DownloadServer or FarmManager known yet");
    private readonly TableView _notices = new([("Type", 60), ("Date", 150), ("Title", 0)],
        emptyText: "No notice: they are read from the database after the certification");
    private bool _built;
    private string? _lastKey;

    public string Title => "Gateway";
    public string Tip => "Clients, shard list, patch and ping targets, notices";

    public FrameworkElement View
    {
        get
        {
            if (_built)
                return _view;
            _built = true;
            SroBorder clients = Ui.Card("Clients", new ScrollViewer { Content = _clients }, out _);
            clients.Margin = new Thickness(16, 16, 8, 16);
            Grid.SetRowSpan(clients, 3);
            _view.Children.Add(clients);
            Add(Ui.Card("Shard list", _shards, out _), 0);
            Add(Ui.Card("Download servers and farm managers", _targets, out _), 1);
            Add(Ui.Card("Notices", _notices, out _), 2);
            return _view;
        }
    }

    private void Add(SroBorder card, int row)
    {
        card.Margin = new Thickness(8, row == 0 ? 16 : 8, 16, row == 2 ? 16 : 8);
        Grid.SetColumn(card, 1);
        Grid.SetRow(card, row);
        _view.Children.Add(card);
    }

    public void Refresh()
    {
        _ = View;
        IBUVProcess? captcha = IBUVProcess.Instance;
        IBUVIPBlockMgr block = IBUVIPBlockMgr.Instance;
        string versions = GatewayData.LastFullVersion.Count == 0 ? "—"
            : string.Join(", ", GatewayData.LastFullVersion.Select(kv => $"{kv.Key} {kv.Value}"));
        _clients.Children.Clear();
        _clients.Children.Add(Ui.Kv(
        [
            ("Sessions", Ui.T((NetEngine.Current?.GetStatistics().SessionUsed ?? 0).ToString(CultureInfo.InvariantCulture))),
            ("Created", Ui.T($"{GatewayData.SessionCreated:N0} · lost {GatewayData.SessionLost:N0}")),
            ("Captcha", Ui.T(captcha != null ? "on (ImageTrans.dll)" : "off")),
            ("Captcha waits", Ui.T(IBUVTemporalCertParamMgr.Instance.Count.ToString(CultureInfo.InvariantCulture))),
            ("Failed IPs", Ui.T(block.FailureIPTolerance == 0 ? $"{block.FailureCount} (no block)"
                : $"{block.FailureCount} · blocked after {block.FailureIPTolerance} for {block.FailureExpirySeconds} s")),
            ("Privileged", Ui.T($"{PrivilegedIPManager.Instance.Count:N0} address(es)")),
            ("Full versions", Ui.T(versions)),
            ("Notices", Ui.T(ArticleManager.Instance.Count.ToString(CultureInfo.InvariantCulture))),
        ], 110));

        ShardCondition[] shards = [.. ShardConditionManager.Shards.Values];
        ServerBody[] downloads = [.. GatewayData.DownloadServers];
        FarmManagerAddr[] farms = [.. GatewayData.FarmManagerAddrs];
        List<Article> articles = ArticleManager.Instance.Snapshot();
        string key = string.Join(";", shards.Select(s => $"{s.Shard.Id}:{s.ServiceType}:{s.Shard.B556}:{s.Shard.CurrentUsers}:{string.Join(",", s.Agents.Select(a => a.State))}"))
                     + "|" + string.Join(";", downloads.Select(d => $"{d.Id}:{d.State}")) + "|" + farms.Length + "|" + articles.Count;
        if (key == _lastKey)
            return;
        _lastKey = key;

        _shards.SetRows([.. shards.OrderBy(s => s.Shard.Id).Select(s => new string?[]
        {
            s.Shard.Id.ToString(CultureInfo.InvariantCulture), s.Shard.Name,
            s.ServiceType switch
            {
                ShardCondition.ServiceOperating => "operating",
                ShardCondition.ServiceExamination => "examination",
                ShardCondition.ServiceHidden => "hidden",
                byte b => b.ToString(CultureInfo.InvariantCulture),
            },
            s.Shard.B556 != 0 ? "ready" : "not ready",
            $"{s.Shard.CurrentUsers} / {s.Shard.MaxUser}",
            $"{s.Agents.Count(a => a.State is 4 or 5)} of {s.Agents.Count} up",
        })]);

        List<string?[]> targets = [];
        foreach (ServerBody d in downloads.OrderBy(d => d.Id))
        {
            targets.Add(["DownloadServer", $"{d.Id}-{d.Module?.Name}", $"{d.Machine?.PublicIP}:{d.Port}", BodyStates.Long(d.State)]);
        }
        foreach (FarmManagerAddr f in farms.OrderBy(f => f.FarmId))
        {
            string farm = ServerArch.Farms?.FirstOrDefault(x => x.Id == f.FarmId)?.Name ?? $"farm {f.FarmId}";
            targets.Add(["FarmManager", farm, $"{FormatIP(f.IP)} (UDP ping)", "—"]);
        }
        _targets.SetRows(targets);

        _notices.SetRows([.. articles.Select(a => new string?[]
        {
            a.Type.ToString(CultureInfo.InvariantCulture), FormatTime(a.Time), Ansi.Encoding.GetString(a.Title),
        })]);
    }

    // Network byte order: first octet in the low byte.
    private static string FormatIP(uint ip) => $"{ip & 0xFF}.{(ip >> 8) & 0xFF}.{(ip >> 16) & 0xFF}.{ip >> 24}";

    // The 16-byte SQL timestamp of the row (year, month, day, hour, minute, second, fraction).
    private static string FormatTime(byte[] t)
    {
        if (t.Length < 12)
            return "—";
        int year = BinaryPrimitives.ReadInt16LittleEndian(t);
        int month = BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(2));
        int day = BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(4));
        int hour = BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(6));
        int minute = BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(8));
        return year > 0 ? $"{year:0000}-{month:00}-{day:00} {hour:00}:{minute:00}" : "—";
    }
}
