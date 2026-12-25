using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerGui;
using JmxVsro.SroUi.Wpf;
using JmxVsro.SroUi.Wpf.Controls;

namespace JmxVsro.GameServer.Gui;

/// <summary>
/// The "Game" page of the module window: the state of the game server, its loop, the game clock,
/// the rates and the game servers of the farm (what the original's display window showed).
/// </summary>
/// <remarks>The page reads the main process from the UI thread; the values are for display only.</remarks>
internal sealed class GamePage(GameServerApp app) : IModulePage
{
    private readonly StackPanel _summary = new();
    private readonly StackPanel _rates = new();
    private readonly TableView _servers = new(
        [("Pos", 46), ("Body", 70), ("State", 0)],
        emptyText: "No game server: the bodies are known after the certification");
    private Grid? _view;
    private string? _shownServers;

    public string Title => "Game";
    public string Tip => "Game server state, loop, clock and rates";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        GameMainProcess? main = app.MainProcess;
        ShowSummary(main);
        ShowRates(app.Services?.Config);
        ShowServers(main);
    }

    private Grid BuildView()
    {
        Grid view = Ui.Grid("420,*", "Auto,*");
        SroBorder summary = Ui.Card("Game server", _summary);
        summary.Margin = new Thickness(16, 16, 8, 8);
        view.Children.Add(summary);

        SroBorder rates = Ui.Card("Rates", _rates);
        rates.Margin = new Thickness(16, 8, 8, 16);
        Grid.SetRow(rates, 1);
        view.Children.Add(rates);

        SroBorder servers = Ui.Card("Game servers of the farm", _servers);
        servers.Margin = new Thickness(8, 16, 16, 16);
        Grid.SetColumn(servers, 1);
        Grid.SetRowSpan(servers, 2);
        view.Children.Add(servers);
        return view;
    }

    private void ShowSummary(GameMainProcess? main)
    {
        ServerBody? self = ServerArch.SelfBody;
        Game? game = main?.Game;
        ShardInfo? info = main?.ShardInfo;
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(
        [
            ("Body", Ui.T(self == null ? "not certified" : $"{self.Id} (position {Number(game?.SelfServerIndex ?? 0)})")),
            ("Shard", Ui.T(self?.Shard is { } shard ? $"{shard.Id} {shard.Name}" : "—")),
            ("State", Ui.T(self == null ? "—" : Number(self.State))),
            ("Shard manager", Ui.T(main == null ? "—" : main.ShardManagerSession != 0 ? $"session {main.ShardManagerSession}" : "not connected")),
            ("Shard info", Ui.T(info == null || main!.ShardInfoCount == 0 ? "not received" : ((ShardLocale)info.Locale).ToString())),
            ("Game time", Ui.T(game == null ? "—" : $"day {game.Time.Day}, {game.Time.Hour:00}:{game.Time.Minute:00}")),
            ("Frames", Ui.T(game == null ? "—" : $"{game.FrameCount:N0} at {game.Fps} FPS")),
            ("Update", Ui.T(game == null ? "—" : $"{game.UpdateStat.Average} ms, messages {game.MsgStat.Average} ms, slow pass {game.SlowPassStat.Average} ms")),
            ("DB queries", Ui.T(game == null ? "—" : $"{game.QueryCountShown:N0} per 10 s")),
            ("Timers", Ui.T(game == null ? "—" : Number(game.Timers.Count))),
        ], 110));
    }

    private void ShowRates(GameConfig? config)
    {
        _rates.Children.Clear();
        if (config == null)
        {
            _rates.Children.Add(Ui.T("—"));
            return;
        }
        _rates.Children.Add(Ui.Kv(
        [
            ("Exp", Ui.T($"{config.ExpRatio:0.##} (party {config.ExpRatioParty:0.##})")),
            ("Item drop", Ui.T($"{config.DropItemRatio:0.##}")),
            ("Gold amount", Ui.T($"{config.DropGoldAmountCoef:0.##}")),
            ("Hwan gain", Ui.T($"{config.HwanGainFactor:0.##}")),
            ("PC speed", Ui.T($"{config.PCSpeedRatio:0.##}")),
            ("Giant spawn", Ui.T(Number(config.GiantMonsterSpawnRatio))),
        ], 110));
    }

    private void ShowServers(GameMainProcess? main)
    {
        List<string?[]> rows = [];
        if (main != null)
        {
            IReadOnlyList<ushort> bodies = main.Game.ServerIndex.Bodies;
            for (int i = 0; i < bodies.Count; ++i)
            {
                ServerBody? body = ServerArch.FindBody(bodies[i]);
                rows.Add([Number(i + 1), Number(bodies[i]), body == null ? "—" : Number(body.State)]);
            }
        }
        string key = string.Join(';', rows.Select(r => string.Join(',', r)));
        if (key == _shownServers)
            return;
        _shownServers = key;
        _servers.SetRows(rows);
    }

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}
