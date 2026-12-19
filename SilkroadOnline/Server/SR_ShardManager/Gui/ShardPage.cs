using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.ShardManager.Gui;

/// <summary>
/// The "Shard" page of the module window: the state of the shard, its game servers, the users and
/// the suspected user commands of the original's server window.
/// </summary>
internal sealed class ShardPage(ShardManagerApp app) : IModulePage
{
    private const int MaxRows = 5000;

    private readonly StackPanel _summary = new();
    private readonly TableView _servers = new(
        [("Pos", 46), ("Body", 70), ("State", 70), ("Session", 0)],
        emptyText: "No game server: the bodies are known after the certification");
    private readonly TableView _users = new(
        [("JID", 90), ("Account", 150), ("Character", 150), ("CharID", 90), ("State", 110), ("Agent", 70), ("Game", 70), ("Play", 0)],
        emptyText: "No user is logged in");
    private Grid? _view;
    private string? _shownUsers;
    private string? _shownServers;

    public string Title => "Shard";
    public string Tip => "Shard state, game servers and users";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        ShardMainProcess? main = app.MainProcess;
        ShowSummary(main);
        ShowServers(main);
        ShowUsers(main);
    }

    private Grid BuildView()
    {
        Grid view = Ui.Grid("400,*", "Auto,*");
        StackPanel commands = Ui.Row(8,
            Ui.Btn("Register suspects", null, () => app.OnSuspectedUserCommand(0, 0)),
            Ui.Btn("Unregister suspects", null, () => app.OnSuspectedUserCommand(0, 1)),
            Ui.Btn("Log suspects", null, () => app.OnSuspectedUserCommand(0, 2)));
        SroBorder summary = Ui.Card("Shard", Ui.Column(12, _summary, commands));
        summary.Margin = new Thickness(16, 16, 8, 8);
        view.Children.Add(summary);

        SroBorder servers = Ui.Card("Game servers", _servers);
        servers.Margin = new Thickness(16, 8, 8, 16);
        Grid.SetRow(servers, 1);
        view.Children.Add(servers);

        SroBorder users = Ui.Card("Users", _users);
        users.Margin = new Thickness(8, 16, 16, 16);
        Grid.SetColumn(users, 1);
        Grid.SetRowSpan(users, 2);
        view.Children.Add(users);
        return view;
    }

    private void ShowSummary(ShardMainProcess? main)
    {
        ServerBody? self = ServerArch.SelfBody;
        ShardInfo? info = main?.ShardInfo;
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(
        [
            ("Shard", Ui.T(self?.Shard is { } shard ? $"{shard.Id} {shard.Name}" : "—")),
            ("State", Ui.T(self == null ? "not certified" : self.State.ToString(CultureInfo.InvariantCulture))),
            ("Users", Ui.T(main == null ? "—" : $"{main.Users.Count:N0} of {self?.Shard?.MaxUser ?? 0:N0}")),
            ("Locale", Ui.T(info == null ? "—" : ((ShardLocale)info.Locale).ToString())),
            ("Climates", Ui.T(main == null ? "—" : main.Climates.Climates.Count.ToString(CultureInfo.InvariantCulture))),
            ("Timers", Ui.T(main == null ? "—" : main.Timers.Count.ToString(CultureInfo.InvariantCulture))),
            ("Suspects", Ui.T(main == null ? "—" : main.SuspectedUsers.Count.ToString(CultureInfo.InvariantCulture))),
        ], 100));
    }

    private void ShowServers(ShardMainProcess? main)
    {
        List<string?[]> rows = [];
        if (main != null)
        {
            int nPos = 1;
            foreach (ushort id in main.GameServers.BodyIds.ToArray())
            {
                ServerBody? body = ServerArch.FindBody(id);
                rows.Add([Number(nPos++), Number(id), body == null ? "—" : Number(body.State), Number(ShardMainProcess.GetBodySession(id))]);
            }
        }
        string key = string.Join(';', rows.Select(r => string.Join(',', r)));
        if (key == _shownServers)
            return;
        _shownServers = key;
        _servers.SetRows(rows);
    }

    private void ShowUsers(ShardMainProcess? main)
    {
        UserView[] users = main?.Users.GetSnapshot() ?? [];
        string key = string.Join(';', users.Select(u => $"{u.JID}:{u.State}:{u.CharID}"));
        if (key == _shownUsers)
            return;
        _shownUsers = key;
        _users.SetRows([.. users.OrderBy(u => u.JID).Take(MaxRows).Select(u => new string?[]
        {
            Number(u.JID), u.Account, u.CharName.Length != 0 ? u.CharName : "—", Number(u.CharID), StateText(u.State),
            Number(u.AgentBodyID), Number(u.GameServerBodyID), TimeSpan.FromSeconds(u.PlayTime).ToString(@"h\:mm", CultureInfo.InvariantCulture),
        })]);
    }

    private static string StateText(uint dwState) => dwState switch
    {
        UserStates.Lobby => "lobby",
        UserStates.InGame => "in game",
        UserStates.StepPrepare => "preparing",
        UserStates.StepEnter => "entering",
        UserStates.StepSwitch => "switching",
        UserStates.StepLogout => "logging out",
        UserStates.StepRestore => "restoring",
        UserStates.StepRename => "renaming",
        _ => $"0x{dwState:X8}",
    };

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}
