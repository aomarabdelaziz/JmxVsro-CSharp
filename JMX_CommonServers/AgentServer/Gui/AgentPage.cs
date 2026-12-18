using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OpenVSRO.AgentServer.Tokens;
using OpenVSRO.AgentServer.Users;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.AgentServer.Gui;

/// <summary>
/// The "Agent" page of the module window (<c>--gui</c>): the users it relays, the login tokens,
/// the traffic filter and XTrap, the shard and its modules.
/// </summary>
internal sealed class AgentPage(AgentServerApp app) : IModulePage
{
    private const int MaxRows = 5000;
    private const int StateColumn = 2;

    private readonly StackPanel _summary = new();
    private readonly TableView _shard = new([("Body", 64), ("Module", 0), ("State", 120)],
        emptyText: "The shard is known after the certification");
    private readonly TableView _users = new(
        [("Session", 80), ("JID", 90), ("Account", 150), ("IP", 120), ("MAC", 150), ("Home", 150), ("Target", 150), ("Login", 60), ("Security", 0)],
        emptyText: "No user is connected");
    private readonly TextBox _search = Ui.Input("Search account, JID or IP", 280);
    private readonly TextBlock _count = Ui.T("", "small", "muted");
    private readonly Dictionary<string?[], int> _stateOfRow = [];

    private Grid? _view;
    private string? _shownShardKey;
    private (long Version, string Query)? _shownUsers;

    public string Title => "Agent";
    public string Tip => "Users, login tokens, traffic filter and XTrap";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        if (app.MainProcess is not { } main)
            return;
        ShowSummary(main);
        ShowShard();
        ShowUsers(main.Users);
    }

    private Grid BuildView()
    {
        Grid view = Ui.Grid("380,*", "Auto,*");
        SroBorder summary = Ui.Card("Agent server", new ScrollViewer { Content = _summary }, out _);
        summary.Margin = new Thickness(16, 16, 8, 8);
        view.Children.Add(summary);
        SroBorder shard = Ui.Card("Shard modules", _shard, out _);
        shard.Margin = new Thickness(16, 8, 8, 16);
        Grid.SetRow(shard, 1);
        view.Children.Add(shard);
        _shard.CellBrush = (row, column) => column == StateColumn && _stateOfRow.TryGetValue(row, out int state) ? BodyStates.Brush(state) : null;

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
        view.Children.Add(users);

        // The search applies 250 ms after the last key.
        DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(250) };
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            Refresh();
        };
        _search.TextChanged += (_, _) =>
        {
            delay.Stop();
            delay.Start();
        };
        return view;
    }

    private void ShowSummary(AgentMainProcess main)
    {
        TrafficFilterSettings filter = main.Users.TrafficFilter;
        (long messages, long bytes) = main.RelayedToClients;
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(
        [
            ("Users", Ui.T(main.Users.Count.ToString("N0", CultureInfo.InvariantCulture))),
            ("Sessions", Ui.T((NetEngine.Current?.GetStatistics().SessionUsed ?? 0).ToString(CultureInfo.InvariantCulture))),
            ("Tokens", Ui.T($"{main.Tokens.Count} waiting (expire after {LoginTokenStore.TimeoutMs / 1000} s)")),
            ("To clients", Ui.T($"{messages:N0} packets · {Ui.Bytes(bytes)}")),
            ("Traffic filter", Ui.T(filter.Enabled ? $"on · {filter.MaxPackets} packets per {filter.PeriodMs / 1000} s" : "off")),
            ("XTrap", Ui.T(main.XTrap.IsLoaded ? "loaded (XTrap4Server.dll)" : "off")),
            ("Shard", Ui.T(ServerArch.SelfBody?.Shard is { } s ? $"{s.Name} (#{s.Id})" : "—")),
        ], 110));
    }

    private void ShowShard()
    {
        ServerBody? self = ServerArch.SelfBody;
        ServerBody[] bodies = self is { ShardId: not 0 }
            ? [.. (ServerArch.Bodies ?? []).Where(b => b.ShardId == self.ShardId).OrderBy(b => b.Id)]
            : [];
        string key = string.Join(';', bodies.Select(b => $"{b.Id}:{b.State}"));
        if (key == _shownShardKey)
            return;
        _shownShardKey = key;
        _stateOfRow.Clear();
        List<string?[]> rows = [];
        foreach (ServerBody body in bodies)
        {
            string?[] row = [Number(body.Id) + (body.Id == self?.Id ? "*" : ""), body.Module?.Name ?? "?", BodyStates.Long(body.State)];
            _stateOfRow[row] = body.State;
            rows.Add(row);
        }
        _shard.SetRows(rows);
    }

    // The list is rebuilt only after a login, logout or move, or a new search.
    private void ShowUsers(AgentUserRegistry registry)
    {
        string query = _search.Text?.Trim() ?? string.Empty;
        (long, string) shown = (registry.Version, query);
        if (_shownUsers == shown)
            return;
        _shownUsers = shown;

        IEnumerable<AgentUser> users = registry.GetUsers();
        if (query.Length > 0)
        {
            users = users.Where(u => u.Account.Contains(query, StringComparison.OrdinalIgnoreCase)
                                     || Number(u.JID) == query
                                     || FormatIP(u.IP).StartsWith(query, StringComparison.Ordinal));
        }
        List<AgentUser> list = [.. users.OrderBy(u => u.SessionId)];
        _count.Text = list.Count > MaxRows ? $"{MaxRows:N0} of {list.Count:N0} shown" : $"{list.Count:N0} user(s)";
        _users.SetRows([.. list.Take(MaxRows).Select(u => new string?[]
        {
            Number(u.SessionId), Number(u.JID), u.Account.Length > 0 ? u.Account : "—", FormatIP(u.IP), Mac(u),
            BodyName(u.HomeBodyId), u.TargetBodyId == u.HomeBodyId ? "same" : BodyName(u.TargetBodyId),
            Number(u.LoginResult), $"{u.SecurityPrimary} / {u.SecurityContent}",
        })]);
    }

    private static string BodyName(ushort id) =>
        id == 0 ? "—" : ServerArch.FindBody(id) is { } body ? $"{body.Id}-{body.Module?.Name}" : Number(id);

    // Network order: first octet in the low byte.
    private static string FormatIP(uint ip) => $"{ip & 0xFF}.{(ip >> 8) & 0xFF}.{(ip >> 16) & 0xFF}.{ip >> 24}";

    private static string Mac(AgentUser user)
    {
        if (user.MacLow == 0 && user.MacHigh == 0)
            return "—";
        Span<byte> bytes = stackalloc byte[6];
        user.WriteMac(bytes);
        return string.Join('-', Convert.ToHexString(bytes).Chunk(2).Select(c => new string(c)));
    }

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}
