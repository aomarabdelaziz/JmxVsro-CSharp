using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenVSRO.BSNet;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.FarmManager.Gui;

/// <summary>
/// The "Farm" page of the module window (<c>--gui</c>): the farm and its shards, the modules of
/// the farm with their states and routes, and the UDP ping service.
/// </summary>
internal sealed class FarmPage(FarmManagerApp app) : IModulePage
{
    private const int StateColumn = 5;

    private readonly StackPanel _farm = new();
    private readonly StackPanel _ping = new();
    private readonly TableView _shards = new(
        [("ID", 60), ("Shard", 0), ("Content", 80), ("Max users", 90), ("Users", 80), ("Manager", 80)],
        emptyText: "No shard: the farm is known after the certification");
    private readonly TableView _modules = new(
        [("Body", 60), ("Module", 150), ("Shard", 0), ("Machine", 130), ("Port", 70), ("State", 140), ("Route", 120)],
        emptyText: "No module: the farm is known after the certification");
    private readonly Dictionary<string?[], int> _stateOfRow = [];

    private Grid? _view;
    private string? _shownKey;

    public string Title => "Farm";
    public string Tip => "Farm, shards, farm modules and UDP ping";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        FarmOverview farm = FarmOverview.Capture();
        ShowFarm(farm);
        ShowPing(app.MainProcess?.UdpPing);
        ShowTables(farm);
    }

    private Grid BuildView()
    {
        Grid view = Ui.Grid("380,*", "*,*");
        view.Children.Add(Placed(Ui.Card("Farm", new ScrollViewer { Content = _farm }, out _), 0, 0, new Thickness(16, 16, 8, 8)));
        view.Children.Add(Placed(Ui.Card("UDP ping service", new ScrollViewer { Content = _ping }, out _), 1, 0, new Thickness(16, 8, 8, 16)));
        view.Children.Add(Placed(Ui.Card("Shards of the farm", _shards, out _), 0, 1, new Thickness(8, 16, 16, 8)));
        view.Children.Add(Placed(Ui.Card("Modules of the farm", _modules, out _), 1, 1, new Thickness(8, 8, 16, 16)));
        _modules.CellBrush = StateBrush;
        return view;
    }

    private static SroBorder Placed(SroBorder card, int row, int column, Thickness margin)
    {
        card.Margin = margin;
        Grid.SetRow(card, row);
        Grid.SetColumn(card, column);
        return card;
    }

    private Brush? StateBrush(string?[] row, int column) =>
        column == StateColumn && _stateOfRow.TryGetValue(row, out int state) ? BodyStates.Brush(state) : null;

    private void ShowFarm(FarmOverview farm)
    {
        int others = Math.Max(0, farm.Modules.Count - 1);
        _farm.Children.Clear();
        _farm.Children.Add(Ui.Kv(
        [
            ("Farm", Ui.T(farm.Farm is { } f ? $"{f.Name} (#{f.Id})" : "—")),
            ("Division", Ui.T(farm.Division is { } d ? $"{d.Name} (#{d.Id})" : "—")),
            ("Shards", Ui.T(Number(farm.Shards.Count))),
            ("Modules", Ui.T(farm.Modules.Count == 0 ? "—" : $"{farm.ModulesUp} of {farm.Modules.Count} up")),
            ("Cords up", Ui.T($"{farm.CordsUp} of {others} modules")),
        ], 100));
    }

    private void ShowPing(UdpPingServer? ping)
    {
        string state = ping is null ? "—" : ping.IsRunning ? "running" : ping.IsOpen ? "opened, not started" : "stopped";
        _ping.Children.Clear();
        _ping.Children.Add(Ui.Kv(
        [
            ("State", Ui.T(state)),
            ("Port", Ui.T($"UDP {(ping is { BoundPort: not 0 } ? ping.BoundPort : UdpPingServer.Port2007)}")),
            ("Answered", Ui.T((ping?.Answered ?? 0).ToString("N0", CultureInfo.InvariantCulture))),
            ("Last client", Ui.T(ping?.LastClient?.ToString() ?? "—")),
            ("Last ping", Ui.T(ping?.LastPing is { } time ? time.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "—")),
        ], 100));
    }

    // The tables are rebuilt only when something changed (they keep their scroll position otherwise).
    private void ShowTables(FarmOverview farm)
    {
        string key = string.Join(';', farm.Modules.Select(m => $"{m.BodyId}:{m.State}:{m.Route}"))
                     + "|" + string.Join(';', farm.Shards.Select(s => $"{s.Id}:{s.Name}:{s.MaxUser}:{s.CurrentUsers}"));
        if (key == _shownKey)
            return;
        _shownKey = key;

        _shards.SetRows([.. farm.Shards.Select(s => new string?[]
        {
            Number(s.Id), s.Name, Number(s.ContentId), Number(s.MaxUser), Number(s.CurrentUsers), Number(s.ManagerId),
        })]);

        _stateOfRow.Clear();
        List<string?[]> rows = [];
        foreach (FarmModule module in farm.Modules)
        {
            string?[] row =
            [
                Number(module.BodyId), module.Module, module.Shard, module.Machine, Number(module.Port),
                BodyStates.Long(module.State), RouteText(module),
            ];
            _stateOfRow[row] = module.State;
            rows.Add(row);
        }
        _modules.SetRows(rows);
    }

    private static string RouteText(FarmModule module) => module.Route switch
    {
        FarmModuleRoute.Self => "this module",
        FarmModuleRoute.CordUp => $"cord #{module.CordId} · up",
        FarmModuleRoute.CordDown => $"cord #{module.CordId} · down",
        _ => "—",
    };

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}
