using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.GlobalManager.Gui;

/// <summary>
/// The "Users" page of the module window: the content users of the division, the user counts of
/// the shards, and the online users with a search.
/// </summary>
internal sealed class UsersPage(GlobalManagerApp app) : IModulePage
{
    private const int MaxRows = 5000;
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    private readonly StackPanel _summary = new();
    private readonly TableView _shards = new(
        [("ID", 46), ("Shard", 0), ("Users", 62), ("Max", 62), ("Mgr", 52)],
        emptyText: "No shard: the shards are known after the certification");
    private readonly TableView _users = new(
        [("JID", 90), ("Account", 150), ("Shard", 140), ("IP", 130), ("MAC", 150), ("Login", 150), ("Play", 80), ("Agent", 0)],
        emptyText: "No user is logged in");
    private readonly TextBox _search = Ui.Input("Search account, JID or IP", 280);
    private readonly TextBlock _count = Ui.T("", "small", "muted");

    private Grid? _view;
    private string? _shownShardsKey;
    private (long Version, string Query)? _shownUsers;

    public string Title => "Users";
    public string Tip => "Content users of the division and the shards";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        if (app.MainProcess?.Users is not { } users)
            return;
        ShowSummary(users.GetStatistics(), users.MaxUsersPerAddress);
        ShowShards();
        ShowUsers(users);
    }

    private Grid BuildView()
    {
        Grid view = Ui.Grid("380,*", "Auto,*");
        SroBorder summary = Ui.Card("Content users", new ScrollViewer { Content = _summary }, out _);
        summary.Margin = new Thickness(16, 16, 8, 8);
        view.Children.Add(summary);

        SroBorder shards = Ui.Card("Shards", _shards, out _);
        shards.Margin = new Thickness(16, 8, 8, 16);
        Grid.SetRow(shards, 1);
        view.Children.Add(shards);

        Grid bar = Ui.Grid("Auto,*,Auto").With(g => g.Margin = new Thickness(0, 0, 0, 8));
        bar.Children.Add(_search);
        _count.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_count, 2);
        bar.Children.Add(_count);
        DockPanel usersBody = new();
        DockPanel.SetDock(bar, Dock.Top);
        usersBody.Children.Add(bar);
        usersBody.Children.Add(_users);
        SroBorder users = Ui.Card("Online users", usersBody, out _);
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

    private void ShowSummary(ContentUserStatistics s, int maxPerAddress)
    {
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(
        [
            ("Online", Ui.T(s.Online.ToString("N0", CultureInfo.InvariantCulture))),
            ("Addresses", Ui.T($"{s.Addresses:N0} ({s.FranchiseAddresses:N0} franchise)")),
            ("Per address", Ui.T(maxPerAddress < 0 ? "unlimited" : maxPerAddress.ToString(CultureInfo.InvariantCulture))),
            ("Visited today", Ui.T(s.VisitedToday.ToString("N0", CultureInfo.InvariantCulture))),
            ("Visited", Ui.T($"{s.VisitedTotal:N0} since the start")),
            ("Last login", Ui.T(s.LastLogin == default ? "—" : s.LastLogin.ToString(TimeFormat, CultureInfo.InvariantCulture))),
            ("Logins", Ui.T($"{s.Registered:N0} in · {s.Unregistered:N0} out")),
        ], 110));
    }

    private void ShowShards()
    {
        CertShard[] shards = [.. (ServerArch.Shards ?? []).OrderBy(s => s.Id)];
        string key = string.Join(';', shards.Select(s => $"{s.Id}:{s.CurrentUsers}:{s.MaxUser}:{s.Name}"));
        if (key == _shownShardsKey)
            return;
        _shownShardsKey = key;
        _shards.SetRows([.. shards.Select(s => new string?[]
        {
            Number(s.Id), s.Name, Number(s.CurrentUsers), Number(s.MaxUser), Number(s.ManagerId),
        })]);
    }

    // The list is rebuilt only after a login or logout, or a new search.
    private void ShowUsers(ContentUserRegistry users)
    {
        string query = _search.Text?.Trim() ?? string.Empty;
        (long, string) shown = (users.Version, query);
        if (_shownUsers == shown)
            return;
        _shownUsers = shown;

        IEnumerable<ContentUser> matches = users.GetUsers();
        if (query.Length > 0)
        {
            matches = matches.Where(u => u.ID.Contains(query, StringComparison.OrdinalIgnoreCase)
                                         || Number(u.JID) == query
                                         || GmUtil.FormatIP(u.IP).StartsWith(query, StringComparison.Ordinal));
        }
        List<ContentUser> list = [.. matches.OrderBy(u => u.ID, StringComparer.OrdinalIgnoreCase)];
        _count.Text = list.Count > MaxRows ? $"{MaxRows:N0} of {list.Count:N0} shown" : $"{list.Count:N0} user(s)";
        _users.SetRows([.. list.Take(MaxRows).Select(Row)]);
    }

    private static string?[] Row(ContentUser u) =>
    [
        Number(u.JID),
        u.ID,
        ServerArch.FindShard(u.ShardId)?.Name ?? (u.ShardId != 0 ? $"#{u.ShardId}" : "—"),
        GmUtil.FormatIP(u.IP) + (u.AddressKind == AddressKind.Franchise ? " (franchise)" : ""),
        u.MAC.Length > 0 ? u.MAC : "—",
        u.LoginTime.ToString(TimeFormat, CultureInfo.InvariantCulture),
        u.PlayTime.IsCounting
            ? TimeSpan.FromSeconds(Math.Max(0, u.PlayTime.TotalSeconds)).ToString(@"h\:mm", CultureInfo.InvariantCulture)
            : "—",
        ServerArch.FindBody(u.AgentBodyId) is { } agent ? $"{agent.Id}-{agent.Module?.Name}" : Number(u.AgentBodyId),
    ];

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}
