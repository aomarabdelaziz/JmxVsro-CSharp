using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Servers;
using JmxVsro.GameServer.Timing;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.Tests;

// The process parts of SR_GameServer (Phase 1): the settings of Server.cfg, the game clock, the
// endless loop checker, the game server positions, the frame update and the shard information.
internal static partial class GameServerTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    // The log lines of ServerCommon (and the game server) and its asserts while the scope is open.
    private sealed class DiagScope : IDisposable
    {
        private readonly Action<uint, string>? _oldLog = ServerCommonDiagnostics.LogHandler;
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;
        public readonly List<string> Logs = [];
        public readonly List<string> Asserts = [];

        public DiagScope()
        {
            ServerCommonDiagnostics.LogHandler = (_, t) => Logs.Add(t);
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
        }

        public void Dispose()
        {
            ServerCommonDiagnostics.LogHandler = _oldLog;
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
        }
    }

    public static void ConfigRates()
    {
        using DiagScope diag = new();
        Dictionary<string, string> keys = new()
        {
            ["ExpRatio"] = "100", ["ExpRatioParty"] = "150", ["DropItemRatio"] = "0,1", ["DropGoldAmountCoef"] = "400",
            ["GiantMonster_SpawnRatio"] = "50", ["WINTER_EVENT_2009"] = "event_on", ["SET_FEE_RATE"] = "0,5,5,5",
        };
        GameConfig config = new();
        config.Load(k => keys.GetValueOrDefault(k));
        Check(config.ExpRatio == 1.0f && config.ExpRatioParty == 1.5f, "exp rates");
        Check(config.DropItemRatio == 1.0f && config.DropGoldAmountCoef == 2.5f, "atol(\"0,1\") is 0 -> default; 4.0 -> the limit 2.5");
        Check(config.HwanGainFactor == 10.0f, "a missing HwanGainFactor: 100.0 clamped to 10.0, as in the original");
        Check(config.GiantMonsterSpawnRatio == 14 && config.PCSpeedRatio == 1.0f && config.MonsterAggroLinkDecreaseRatio == 0.5f, "defaults");
        Check(config.WinterEvent2009 && config.SetFeeRates == "0,5,5,5" && config.SellFeeRates == null, "event and fees");
        string[] expected =
        [
            "Individual Exp Gain Ratio: system default", "Party Exp Gain Ratio: 150", "Item Drop Ratio: system default",
            "Gold Drop Amount Factor: 250", "WINTER EVENT 2009 START",
        ];
        Check(diag.Logs.SequenceEqual(expected), "log lines: " + string.Join(" | ", diag.Logs));

        diag.Logs.Clear();
        config.Load(_ => null);
        Check(config.ExpRatio == 1.0f && !config.WinterEvent2009 && diag.Logs[^1] == "There is no WINTER_EVENT_2009 info !!! is it ok?", "no keys");
        Check(Game.ParseLocale("LOCALE_VIETNAM") == 5 && Game.ParseLocale("locale_english") == 4 && Game.ParseLocale(null) == 0
              && Game.ParseLocale("LOCALE_MARS") == null, "game locales");
    }

    public static void GameClock()
    {
        uint dwTick = 1000;
        GameTime time = new(() => dwTick);
        time.Start();
        Check(time.Rate == 30, "a game day lasts 30 minutes");
        dwTick += 72000;                          // 3600 game seconds (20 ms each)
        time.Restart();
        time.Advance();
        Check(time.Day == 0 && time.Hour == 1 && time.Minute == 0, "one game hour");
        dwTick += 1728000 + 20 * 60 * 5;          // one day and five minutes more
        time.Advance();
        Check(time.Day == 1 && time.Hour == 1 && time.Minute == 5, $"day {time.Day} {time.Hour}:{time.Minute}");
        time.SetTime(3, 23, 59);
        dwTick += 20 * 60;
        time.Advance();
        Check(time.Day == 4 && time.Hour == 0 && time.Minute == 0, "SetTime base");
        Msg msg = new(0x3027);
        time.Write(msg);
        msg.ReadPos = Msg.HeaderSize;
        Check(msg.ReadUInt16() == 4 && msg.ReadByte() == 0 && msg.ReadByte() == 0 && msg.UnreadSize == 0, "0x3027 layout");
    }

    public static void LoopChecker()
    {
        using DiagScope diag = new();
        uint dwLoop = 0;
        uint dwNow = 1000;
        List<string> log = [];
        EndlessLoopChecker checker = new(() => dwLoop, log.Add, () => dwNow, () => false);
        Check(checker.Step() == LoopCheckStep.Sleep && log.Count == 0, "the loop has not turned yet");

        dwLoop = 1000;
        dwNow = 31000;
        Check(checker.Step() == LoopCheckStep.Sleep && log.Count == 0, "30 s is still fine");
        dwNow = 31001;
        Check(checker.Step() == LoopCheckStep.Sleep && checker.TraceCount == 1, "first trace");
        Check(log[0] == "EndlessLoop Check!!" && log[^1] == "[Startup] endless loop or serious lag detected [updatetime-30001,lastprocesstime-1000]", log[^1]);
        Check(diag.Asserts.Count == 1, "asserted");

        // Every 10 s more is traced, the fifth stuck check shuts down.
        for (uint n = 1; n <= 3; ++n)
        {
            dwNow += 10001;
            Check(checker.Step() == LoopCheckStep.Sleep && checker.TraceCount == n + 1, "trace " + n);
            Check(log[^1].StartsWith($"[Trace Count {n}] endless loop", StringComparison.Ordinal), log[^1]);
        }
        dwNow += 5000;
        Check(checker.Step() == LoopCheckStep.Sleep, "10 s after the last trace is needed");
        dwNow += 5001;
        Check(checker.Step() == LoopCheckStep.Shutdown && log[^1] == "[Shutdown] endless loop or serious lag detected", "shutdown");

        // A loop that turns again resets the traces.
        log.Clear();
        EndlessLoopChecker second = new(() => dwLoop, log.Add, () => dwNow, () => false);
        dwLoop = 1000;
        dwNow = 40000;
        second.Step();
        Check(second.TraceCount == 1, "traced");
        dwLoop = 39000;
        Check(second.Step() == LoopCheckStep.CheckAgain && second.TraceCount == 0, "reset");
        Check(log[^1] == "[Reset] endless loop or serious lag detected!!! [count-1,lastdumptime-1000,lastprocesstime-39000", log[^1]);
        Check(second.Step() == LoopCheckStep.Sleep, "back to normal");

        // Under a debugger only the history is written.
        log.Clear();
        EndlessLoopChecker debugged = new(() => 1000, log.Add, () => 99999, () => true);
        Check(debugged.Step() == LoopCheckStep.Sleep && debugged.TraceCount == 0 && log.Count == 12, "debugger");
    }

    public static void ServerPositions()
    {
        using DiagScope diag = new();
        GameServerIndex index = new();
        index.Collect([(5, "SR_GameServer"), (3, "sr_gameserver"), (4, "AgentServer"), (9, "SR_GameServer"), (7, null)]);
        Check(index.Bodies.SequenceEqual(new ushort[] { 3, 5, 9 }), "game servers in ID order");
        Check(index.GetIndex(3) == 1 && index.GetIndex(5) == 2 && index.GetIndex(9) == 3, "positions from 1");
        Check(index.GetIndex(4) == 0xFF && diag.Asserts.Count == 1, "not a game server");
        Check(index.GetBodyID(3) == 9 && index.GetBodyID(0) == 0 && index.GetBodyID(4) == 0, "body of a position");
    }

    public static void FrameUpdate()
    {
        uint dwTick = 5000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData { GameServerRules = true });
        Game game = new(services, () => dwTick);
        game.Time.Start();
        List<uint> ticks = [];
        game.Timers.Add(1, () => ticks.Add(1));

        game.Update(0.0f);
        game.Update(0.02f);
        Check(game.FrameCount == 0 && ticks.Count == 0, "no frame before 1/30 s");
        game.Update(0.02f);
        Check(game.FrameCount == 1 && ticks.Count == 1 && Math.Abs(game.FrameElapsed - (0.04f - Game.DefaultFrameTime)) < 1e-6, "one frame, the rest kept");
        game.Update(5.0f);
        Check(game.FrameCount == 2 && game.FrameElapsed > 0.97f && game.FrameElapsed < 0.98f, "elapsed clamped to 1 s, one frame per update");
        game.Update(-1.0f);
        Check(game.FrameCount == 3, "a negative elapsed counts as 0 (the frame left over still runs)");
    }

    public static void ShardInfoMessage()
    {
        ShardInfo sent = new()
        {
            Locale = 4, Teenage = 1, CrestFtpUrl = "ftp://crest/", SiegeRunning = 1, BillingServerUrl = "http://billing/",
            MeterRateFirstHour = 22, MeterRateSecondHour = 23, FlagEvent = 1, BattleArenaGuild = 1, BattleArenaFlags = 4, ServerEventSystem = 1,
        };
        sent.SiegeBegin.Year = 2026;
        Msg msg = new(0x3C06);
        sent.Write(msg);
        msg.ReadPos = Msg.HeaderSize;

        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData());
        GameMainProcess main = new(services);
        main.OnShardInfo(msg);
        ShardInfo got = main.ShardInfo;
        Check(msg.UnreadSize == 0, "read to the end");
        Check(got.Locale == 4 && got.Teenage == 1 && got.CrestFtpUrl == "ftp://crest/" && got.SiegeRunning == 1 && got.SiegeBegin.Year == 2026, "fields");
        Check(got.BillingServerUrl == "http://billing/" && got.FlagEvent == 1 && got.BattleArenaFlags == 4 && got.ServerEventSystem == 1, "tail fields");
        Check(got.IsBattleArenaEnabled && services.MeterRate.FirstHour == 22 && services.MeterRate.SecondHour == 23, "arena and meter rate");

        sent.MeterRateFirstHour = 23;
        sent.MeterRateSecondHour = 22;
        msg = new Msg(0x3C06);
        sent.Write(msg);
        msg.ReadPos = Msg.HeaderSize;
        main.OnShardInfo(msg);
        Check(services.MeterRate.FirstHour == 22 && main.ShardInfoCount == 2, "hours out of order are not taken");
    }
}
