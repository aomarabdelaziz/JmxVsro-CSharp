using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OpenVSRO.GlobalManager.Billing;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.GlobalManager;

// Users page of the window (--gui): the content users of the division (ContentUserManager), the
// user counts of the shards, and the online users with a search.
internal sealed class UsersPage : IModulePage
{
    private const int MaxRows = 5000;

    private readonly Grid _view = Ui.Grid("380,*", "Auto,*");
    private readonly StackPanel _summary = new();
    private readonly TableView _shards = new([("ID", 46), ("Shard", 0), ("Users", 62), ("Max", 62), ("Mgr", 52)],
        emptyText: "No shard: the shards are known after the certification");
    private readonly TableView _users = new([("JID", 90), ("Account", 150), ("Shard", 140), ("IP", 130), ("MAC", 150), ("Login", 150), ("Play", 80), ("Agent", 0)],
        emptyText: "No user is logged in");
    private readonly TextBox _search = Ui.Input("Search account, JID or IP", 280);
    private readonly TextBlock _count = Ui.T("", "small", "muted");
    private bool _built;
    private string? _lastKey;

    public string Title => "Users";
    public string Tip => "Content users of the division and the shards";

    public FrameworkElement View
    {
        get
        {
            if (_built)
                return _view;
            _built = true;
            SroBorder summary = Ui.Card("Content users", new ScrollViewer { Content = _summary }, out _);
            summary.Margin = new Thickness(16, 16, 8, 8);
            _view.Children.Add(summary);
            SroBorder shards = Ui.Card("Shards", _shards, out _);
            shards.Margin = new Thickness(16, 8, 8, 16);
            Grid.SetRow(shards, 1);
            _view.Children.Add(shards);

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
        ContentUserManager m = ContentUserManager.Instance;
        List<ContentUser> users;
        int userCount, ipCount, franchise, daily, total;
        uint registered, unregistered;
        DateTime lastLogin;
        lock (m.Sync)
        {
            users = [.. m.UserMap.Values];
            userCount = m.UserCount;
            ipCount = m.OccupiedIPCount;
            franchise = m.FranchiseIPCount;
            daily = m.DailyVisited;
            total = m.TotalVisited;
            lastLogin = m.LastLogin;
            registered = m.Registered;
            unregistered = m.Unregistered;
        }
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(
        [
            ("Online", Ui.T(userCount.ToString("N0", CultureInfo.InvariantCulture))),
            ("Addresses", Ui.T($"{ipCount:N0} ({franchise:N0} franchise)")),
            ("Per address", Ui.T(ContentUserManager.MaxUserPerIP < 0 ? "unlimited" : ContentUserManager.MaxUserPerIP.ToString(CultureInfo.InvariantCulture))),
            ("Visited today", Ui.T(daily.ToString("N0", CultureInfo.InvariantCulture))),
            ("Visited", Ui.T($"{total:N0} since the start")),
            ("Last login", Ui.T(lastLogin == default ? "—" : lastLogin.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))),
            ("Logins", Ui.T($"{registered} in · {unregistered} out (graph period)")),
        ], 110));

        CertShard[] shards = [.. ServerArch.Shards ?? []];
        string q = _search.Text?.Trim() ?? "";
        string key = string.Join(";", shards.Select(s => $"{s.Id}:{s.CurrentUsers}:{s.MaxUser}:{s.Name}")) + "|" + q + "|"
                     + string.Join(";", users.Select(u => $"{u.JID}:{u.ShardId}"));
        if (key == _lastKey)
            return;
        _lastKey = key;
        _shards.SetRows([.. shards.OrderBy(s => s.Id).Select(s => new string?[]
        {
            s.Id.ToString(CultureInfo.InvariantCulture), s.Name, s.CurrentUsers.ToString(CultureInfo.InvariantCulture),
            s.MaxUser.ToString(CultureInfo.InvariantCulture), s.ManagerId.ToString(CultureInfo.InvariantCulture),
        })]);

        IEnumerable<ContentUser> shown = users;
        if (q.Length > 0)
        {
            shown = users.Where(u => u.ID.Contains(q, StringComparison.OrdinalIgnoreCase)
                                     || u.JID.ToString(CultureInfo.InvariantCulture) == q
                                     || GmUtil.FormatIP(u.IP).StartsWith(q, StringComparison.Ordinal));
        }
        List<ContentUser> list = [.. shown.OrderBy(u => u.ID, StringComparer.OrdinalIgnoreCase)];
        _count.Text = list.Count > MaxRows ? $"{MaxRows:N0} of {list.Count:N0} shown" : $"{list.Count:N0} user(s)";
        _users.SetRows([.. list.Take(MaxRows).Select(u => new string?[]
        {
            u.JID.ToString(CultureInfo.InvariantCulture), u.ID,
            ServerArch.FindShard(u.ShardId)?.Name ?? (u.ShardId != 0 ? $"#{u.ShardId}" : "—"),
            GmUtil.FormatIP(u.IP) + (u.IPType == 3 ? " (franchise)" : ""), u.MAC.Length > 0 ? u.MAC : "—",
            u.Login.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            u.PlayTime.Time != 0 ? TimeSpan.FromSeconds(Math.Max(0, u.PlayTime.GetPlayTime())).ToString(@"h\:mm", CultureInfo.InvariantCulture) : "—",
            ServerArch.FindBody(u.AgentBodyId) is { } a ? $"{a.Id}-{a.Module?.Name}" : u.AgentBodyId.ToString(CultureInfo.InvariantCulture),
        })]);
    }
}

// Service page of the window (--gui): the SMC consoles logged in, the patch upload and delivery,
// the billing manager, and the punishments.
internal sealed class ServicePage : IModulePage
{
    private readonly Grid _view = Ui.Grid("380,*", "*,*");
    private readonly StackPanel _patch = new();
    private readonly StackPanel _billing = new();
    private readonly TableView _consoles = new([("Session", 90), ("Account", 0), ("ID", 90), ("Security", 90)],
        emptyText: "No SMC is logged in");
    private readonly TableView _punishments = new([("JID", 100), ("Type", 70), ("State", 100), ("Begin", 170), ("End", 0)],
        emptyText: "No punishment is loaded");
    private bool _built;
    private string? _lastKey;

    public string Title => "Service";
    public string Tip => "SMC consoles, patches, billing and punishments";

    public FrameworkElement View
    {
        get
        {
            if (_built)
                return _view;
            _built = true;
            SroBorder patch = Ui.Card("Patches", new ScrollViewer { Content = _patch }, out _);
            patch.Margin = new Thickness(16, 16, 8, 8);
            _view.Children.Add(patch);
            SroBorder billing = Ui.Card("Billing", new ScrollViewer { Content = _billing }, out _);
            billing.Margin = new Thickness(16, 8, 8, 16);
            Grid.SetRow(billing, 1);
            _view.Children.Add(billing);
            SroBorder consoles = Ui.Card("SMC consoles", _consoles, out _);
            consoles.Margin = new Thickness(8, 16, 16, 8);
            Grid.SetColumn(consoles, 1);
            _view.Children.Add(consoles);
            SroBorder punishments = Ui.Card("Punishments", _punishments, out _);
            punishments.Margin = new Thickness(8, 8, 16, 16);
            Grid.SetColumn(punishments, 1);
            Grid.SetRow(punishments, 1);
            _view.Children.Add(punishments);
            return _view;
        }
    }

    public void Refresh()
    {
        _ = View;
        GlobalManagerMainProcess? main = GlobalManagerMainProcess.Instance;
        ServiceManagerProcess? sm = main?.SM;
        _patch.Children.Clear();
        _patch.Children.Add(Ui.Kv(
        [
            ("Upload", Ui.T(sm == null ? "—" : sm.PatchUploading
                ? $"{(sm.PatchStep == 0 ? "receiving" : "delivering")} module {sm.PatchModule.ModuleId} · {sm.PatchFilesLeft} of {sm.PatchFileCount} file(s) left"
                : "none")),
            ("By", Ui.T(sm?.PatchUser?.UserId ?? "—")),
            ("Targets", Ui.T(sm == null ? "—" : $"{sm.PatchTargets.Count} module(s) · {sm.PatchTargets.Values.Count(t => t.Sent)} sent")),
            ("Preparing", Ui.T(sm is { PreparingPatch: true } ? $"module {sm.PrepareModule} · {sm.PrepareBodies.Count} body(ies) to answer" : "no")),
            ("Patch files", Ui.T($"{ModuleVersion.Files?.Count ?? 0} file(s) · {ModuleVersion.Modules?.Count ?? 0} module version(s)")),
        ], 100));

        IBillingMgr? b = main?.BillingMgr;
        _billing.Children.Clear();
        _billing.Children.Add(Ui.Kv(
        [
            ("Manager", Ui.T(b == null ? "—" : b is DummyBillingMgr ? "none (no billing server)" : b.GetType().Name)),
            ("Ready", Ui.T(b == null ? "—" : b.IsReady() ? "yes" : "no")),
            ("Settings", Ui.T(GlobalManagerMainProcess.BillingIni)),
        ], 100));

        SMUser[] consoles = sm != null ? [.. sm.Users.Values] : [];
        List<(uint Jid, PunishmentInfo P)> punishments = [.. PunishmentMgr.Instance.Map.SelectMany(kv => kv.Value.Select(p => (kv.Key, p)))];
        string key = string.Join(";", consoles.Select(c => $"{c.SessionId}:{c.UserId}")) + "|"
                     + string.Join(";", punishments.Select(p => $"{p.Jid}:{p.P.Type}:{p.P.Active}:{p.P.End}"));
        if (key == _lastKey)
            return;
        _lastKey = key;
        _consoles.SetRows([.. consoles.OrderBy(c => c.SessionId).Select(c => new string?[]
        {
            c.SessionId.ToString(CultureInfo.InvariantCulture), c.UserId, c.Id.ToString(CultureInfo.InvariantCulture),
            c.Security.ToString(CultureInfo.InvariantCulture),
        })]);
        _punishments.SetRows([.. punishments.OrderBy(p => p.Jid).Select(p => new string?[]
        {
            p.Jid.ToString(CultureInfo.InvariantCulture), p.P.Type.ToString(CultureInfo.InvariantCulture), p.P.Active ? "active" : "waiting",
            Time(p.P.Begin), Time(p.P.End),
        })]);
    }

    private static string Time(long fileTime) =>
        fileTime <= 0 ? "—" : PunishmentMgr.FileTimeToDateTime(fileTime).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
