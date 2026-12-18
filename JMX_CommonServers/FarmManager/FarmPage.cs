using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.FarmManager;

// The FarmManager page of the window (--gui): its farm and the farm's shards, the modules of the
// farm with their states and routes, and the UDP ping echo service of the clients.
internal sealed class FarmPage(FarmManagerApp app) : IModulePage
{
    private readonly Grid _view = Ui.Grid("380,*", "*,*");
    private readonly StackPanel _farm = new();
    private readonly StackPanel _ping = new();
    private readonly TableView _shards = new([("ID", 60), ("Shard", 0), ("Content", 80), ("Max users", 90), ("Users", 80), ("Manager", 80)],
        emptyText: "No shard: the farm is known after the certification");
    private readonly TableView _modules = new([("Body", 60), ("Module", 150), ("Shard", 0), ("Machine", 130), ("Port", 70), ("State", 140), ("Route", 120)],
        emptyText: "No module: the farm is known after the certification");
    private readonly Dictionary<string?[], int> _states = [];
    private bool _built;
    private string? _lastKey;

    public string Title => "Farm";
    public string Tip => "Farm, shards, farm modules and UDP ping";

    public FrameworkElement View
    {
        get
        {
            if (_built)
                return _view;
            _built = true;
            SroBorder farm = Ui.Card("Farm", new ScrollViewer { Content = _farm }, out _);
            farm.Margin = new Thickness(16, 16, 8, 8);
            _view.Children.Add(farm);
            SroBorder ping = Ui.Card("UDP ping service", new ScrollViewer { Content = _ping }, out _);
            ping.Margin = new Thickness(16, 8, 8, 16);
            Grid.SetRow(ping, 1);
            _view.Children.Add(ping);
            SroBorder shards = Ui.Card("Shards of the farm", _shards, out _);
            shards.Margin = new Thickness(8, 16, 16, 8);
            Grid.SetColumn(shards, 1);
            _view.Children.Add(shards);
            SroBorder modules = Ui.Card("Modules of the farm", _modules, out _);
            modules.Margin = new Thickness(8, 8, 16, 16);
            Grid.SetColumn(modules, 1);
            Grid.SetRow(modules, 1);
            _view.Children.Add(modules);
            _modules.CellBrush = (row, col) => col == 5 && _states.TryGetValue(row, out int s) ? BodyStates.Brush(s) : null;
            return _view;
        }
    }

    public void Refresh()
    {
        _ = View;
        ServerBody? self = ServerArch.SelfBody;
        ServerBody[] bodies = [.. ServerArch.Bodies ?? []];
        CertShard[] shards = [.. ServerArch.Shards ?? []];
        byte farmId = self?.FarmId ?? 0;
        CertFarm? farm = ServerArch.Farms?.FirstOrDefault(f => f.Id == farmId);
        ServerBody[] farmBodies = [.. bodies.Where(b => b.FarmId == farmId && farmId != 0).OrderBy(b => b.Id)];
        CertShard[] farmShards = [.. shards.Where(s => s.FarmId == farmId && farmId != 0).OrderBy(s => s.Id)];

        int routed = farmBodies.Count(b => b.Id != self?.Id && ServerArch.FindRoute(b.Id) is { SessionId: not 0 });
        _farm.Children.Clear();
        _farm.Children.Add(Ui.Kv(
        [
            ("Farm", Ui.T(farm != null ? $"{farm.Name} (#{farm.Id})" : "—")),
            ("Division", Ui.T(self?.Division is { } d ? $"{d.Name} (#{d.Id})" : "—")),
            ("Shards", Ui.T(farmShards.Length.ToString(CultureInfo.InvariantCulture))),
            ("Modules", Ui.T(farmBodies.Length == 0 ? "—"
                : $"{farmBodies.Count(b => b.State is 4 or 5)} of {farmBodies.Length} up")),
            ("Cords up", Ui.T($"{routed} of {Math.Max(0, farmBodies.Length - 1)} modules")),
        ], 100));

        UdpPingServer? ping = app.MainProcess?.UdpPing;
        _ping.Children.Clear();
        _ping.Children.Add(Ui.Kv(
        [
            ("State", Ui.T(ping == null ? "—" : ping.IsRunning ? "running" : ping.IsOpen ? "opened, not started" : "stopped")),
            ("Port", Ui.T(ping is { BoundPort: not 0 } ? $"UDP {ping.BoundPort}" : $"UDP {UdpPingServer.Port2007}")),
            ("Answered", Ui.T(ping?.Answered.ToString("N0", CultureInfo.InvariantCulture) ?? "0")),
            ("Last client", Ui.T(ping?.LastClient?.ToString() ?? "—")),
            ("Last ping", Ui.T(ping?.LastPing is { } t ? t.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "—")),
        ], 100));

        // the tables only when something changed (they keep their scroll position otherwise)
        string key = string.Join(";", farmBodies.Select(b => $"{b.Id}:{b.State}:{ServerArch.FindRoute(b.Id)?.SessionId ?? 0}"))
                     + "|" + string.Join(";", farmShards.Select(s => $"{s.Id}:{s.Name}:{s.MaxUser}:{s.CurrentUsers}"));
        if (key == _lastKey)
            return;
        _lastKey = key;
        _shards.SetRows([.. farmShards.Select(s => new string?[]
        {
            s.Id.ToString(CultureInfo.InvariantCulture), s.Name, s.ContentId.ToString(CultureInfo.InvariantCulture),
            s.MaxUser.ToString(CultureInfo.InvariantCulture), s.CurrentUsers.ToString(CultureInfo.InvariantCulture),
            s.ManagerId.ToString(CultureInfo.InvariantCulture),
        })]);
        _states.Clear();
        List<string?[]> rows = [];
        foreach (ServerBody b in farmBodies)
        {
            string route = b.Id == self?.Id ? "this module"
                : ServerArch.FindRoute(b.Id) is { } cord ? cord.SessionId != 0 ? $"cord #{cord.Id} · up" : $"cord #{cord.Id} · down" : "—";
            string?[] row =
            [
                b.Id.ToString(CultureInfo.InvariantCulture), b.Module?.Name ?? "?", b.Shard?.Name ?? (b.ShardId != 0 ? $"#{b.ShardId}" : "—"),
                b.Machine?.Name ?? "?", b.Port.ToString(CultureInfo.InvariantCulture), BodyStates.Long(b.State), route,
            ];
            _states[row] = b.State;
            rows.Add(row);
        }
        _modules.SetRows(rows);
    }
}
