using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.AgentServer;

// The AgentServer page of the window (--gui): the users it relays, the login tokens of the
// GatewayServer, the traffic filter and XTrap, the shard and its game modules.
internal sealed class AgentPage : IModulePage
{
    private const int MaxRows = 5000;

    private readonly Grid _view = Ui.Grid("380,*", "Auto,*");
    private readonly StackPanel _summary = new();
    private readonly TableView _shard = new([("Body", 64), ("Module", 0), ("State", 120)],
        emptyText: "The shard is known after the certification");
    private readonly TableView _users = new([("Session", 80), ("JID", 90), ("Account", 150), ("IP", 120), ("MAC", 150), ("Home", 150), ("Target", 150), ("Login", 60), ("Security", 0)],
        emptyText: "No user is connected");
    private readonly TextBox _search = Ui.Input("Search account, JID or IP", 280);
    private readonly TextBlock _count = Ui.T("", "small", "muted");
    private readonly Dictionary<string?[], int> _states = [];
    private bool _built;
    private string? _lastKey;

    public string Title => "Agent";
    public string Tip => "Users, login tokens, traffic filter and XTrap";

    public FrameworkElement View
    {
        get
        {
            if (_built)
                return _view;
            _built = true;
            SroBorder summary = Ui.Card("Agent server", new ScrollViewer { Content = _summary }, out _);
            summary.Margin = new Thickness(16, 16, 8, 8);
            _view.Children.Add(summary);
            SroBorder shard = Ui.Card("Shard modules", _shard, out _);
            shard.Margin = new Thickness(16, 8, 8, 16);
            Grid.SetRow(shard, 1);
            _view.Children.Add(shard);
            _shard.CellBrush = (row, col) => col == 2 && _states.TryGetValue(row, out int s) ? BodyStates.Brush(s) : null;

            Grid bar = Ui.Grid("Auto,*,Auto").With(g => g.Margin = new Thickness(0, 0, 0, 8));
            bar.Children.Add(_search);
            _count.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_count, 2);
            bar.Children.Add(_count);
            DockPanel usersBody = new();
            DockPanel.SetDock(bar, Dock.Top);
            usersBody.Children.Add(bar);
            usersBody.Children.Add(_users);
            SroBorder users = Ui.Card("Users", usersBody, out _);
            users.Margin = new Thickness(8, 16, 16, 16);
            Grid.SetColumn(users, 1);
            Grid.SetRowSpan(users, 2);
            _view.Children.Add(users);
            DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(250) };
            delay.Tick += (_, _) =>
            {
                delay.Stop();
                _lastKey = null;
                Refresh();
            };
            _search.TextChanged += (_, _) =>
            {
                delay.Stop();
                delay.Start();
            };
            return _view;
        }
    }

    public void Refresh()
    {
        _ = View;
        UserManager um = UserManager.Instance;
        User[] users = [.. um.Users];
        ServerBody? self = ServerArch.SelfBody;
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(
        [
            ("Users", Ui.T(users.Length.ToString("N0", CultureInfo.InvariantCulture))),
            ("Sessions", Ui.T((NetEngine.Current?.GetStatistics().SessionUsed ?? 0).ToString(CultureInfo.InvariantCulture))),
            ("Tokens", Ui.T($"{TokenManager.Instance.Count} waiting (expire after {TokenManager.TimeoutMs / 1000} s)")),
            ("Traffic filter", Ui.T(um.TrafficFilter ? $"on · {um.TrafficMaxPackets} packets per {um.TrafficPeriod / 1000} s" : "off")),
            ("XTrap", Ui.T(XTrap.IsLoaded ? "loaded (XTrap4Server.dll)" : "off")),
            ("Shard", Ui.T(self?.Shard is { } s ? $"{s.Name} (#{s.Id})" : "—")),
        ], 110));

        ServerBody[] shardBodies = [.. (ServerArch.Bodies ?? []).Where(b => self != null && b.ShardId == self.ShardId && b.ShardId != 0).OrderBy(b => b.Id)];
        string q = _search.Text?.Trim() ?? "";
        string key = string.Join(";", shardBodies.Select(b => $"{b.Id}:{b.State}")) + "|" + q + "|"
                     + string.Join(";", users.Select(u => $"{u.SessionId}:{u.TargetBodyId}"));
        if (key == _lastKey)
            return;
        _lastKey = key;

        _states.Clear();
        List<string?[]> rows = [];
        foreach (ServerBody b in shardBodies)
        {
            string?[] row = [b.Id.ToString(CultureInfo.InvariantCulture) + (b.Id == self?.Id ? "*" : ""), b.Module?.Name ?? "?", BodyStates.Long(b.State)];
            _states[row] = b.State;
            rows.Add(row);
        }
        _shard.SetRows(rows);

        IEnumerable<User> shown = users;
        if (q.Length > 0)
        {
            shown = users.Where(u => u.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
                                     || u.JID.ToString(CultureInfo.InvariantCulture) == q
                                     || FormatIP(u.IP).StartsWith(q, StringComparison.Ordinal));
        }
        List<User> list = [.. shown.OrderBy(u => u.SessionId)];
        _count.Text = list.Count > MaxRows ? $"{MaxRows:N0} of {list.Count:N0} shown" : $"{list.Count:N0} user(s)";
        _users.SetRows([.. list.Take(MaxRows).Select(u => new string?[]
        {
            u.SessionId.ToString(CultureInfo.InvariantCulture), u.JID.ToString(CultureInfo.InvariantCulture), u.Id.Length > 0 ? u.Id : "—",
            FormatIP(u.IP), Mac(u), BodyName(u.HomeBodyId), u.TargetBodyId == u.HomeBodyId ? "same" : BodyName(u.TargetBodyId),
            u.LoginResult.ToString(CultureInfo.InvariantCulture), $"{u.SecPrimary} / {u.SecContent}",
        })]);
    }

    private static string BodyName(ushort id) =>
        id == 0 ? "—" : ServerArch.FindBody(id) is { } b ? $"{b.Id}-{b.Module?.Name}" : id.ToString(CultureInfo.InvariantCulture);

    // Network byte order: first octet in the low byte.
    private static string FormatIP(uint ip) => $"{ip & 0xFF}.{(ip >> 8) & 0xFF}.{(ip >> 16) & 0xFF}.{ip >> 24}";

    private static string Mac(User u)
    {
        if (u.MacLow == 0 && u.MacHigh == 0)
            return "—";
        Span<byte> b = stackalloc byte[6];
        u.WriteMac(b);
        return Convert.ToHexString(b).Chunk(2).Select(c => new string(c)).Aggregate((a, c) => a + "-" + c);
    }
}
