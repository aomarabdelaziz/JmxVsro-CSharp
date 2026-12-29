using JmxVsro.BSLib.DB;
using JmxVsro.BSLib.Util;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Schedules;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.Tests;

// The game schedule jobs (CGame_ScheduleExecutor and the IGame_ScheduleJob classes): the default
// jobs, the shard manager's 0x34FE begin / update / end, the schedule log rows.
internal static partial class GameServerTests
{
    // 0x34FE {group, schedule ID, begin, end, state, define} and the job's fields.
    private static Msg ScheduleMsg(uint dwScheduleID, int nState, string define, params byte[] payload)
    {
        Msg msg = new(GameScheduleExecutor.MsgScheduleNotify);
        msg.WriteUInt32(7).WriteUInt32(dwScheduleID).WriteUInt32(1000).WriteUInt32(2000).WriteUInt32(unchecked((uint)nState));
        msg.WriteString(define);
        msg.WriteBytes(payload);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    private static byte[] SystemTimeBytes(ushort y, ushort mo, ushort d, ushort h) =>
        Concat(Bytes(y), Bytes(mo), Bytes((ushort)0), Bytes(d), Bytes(h), Bytes((ushort)0), Bytes((ushort)0), Bytes((ushort)0));

    public static void ScheduleJobs()
    {
        using DiagScope diag = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData { GameServerRules = true });
        Game game = new(services, () => 1000u);
        List<ScheduleLogEntry> rows = [];
        services.Log.SchedulePoster = job => { rows.Add((ScheduleLogEntry)job.Entry!); return true; };

        // InitializeGame: the job list and the twenty default jobs in the original's order.
        Check(game.Schedules.Initialize(true) && game.Schedules.LogLevel == 0x2000001u, "initialize, log level fatal");
        Check(game.Schedules.JobList!.Count == 20, "twenty default jobs: " + game.Schedules.JobList.Count);
        Check(game.Schedules.FindRegisteredJob("SCHEDULE_DEF_BATTLE_ARENA_JOB") is BattleArenaScheduleJob
              && game.Schedules.FindRegisteredJob("SCHEDULE_DEF_BATTLE_ARENA_GUILD_PARTICIPATION") is BattleArenaParticipationJob
              && game.Schedules.FindRegisteredJob("SCHEDULE_DEF_EVENT_EUBUSINESS") is EUBusinessEventJob, "the defines");

        // The tax period: begin sets bTaxPeriod, the end clears it; one schedule row each.
        ShardInfo info = game.Siege.ShardInfo;
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(11, 1, "SCHEDULE_DEF_SIEGE_TAX_PERIOD")), "tax begin");
        Check(info.TaxPeriod == 1 && game.Schedules.FindJob(11) is SiegeTaxPeriodJob, "tax period on, the job runs");
        Check(diag.Logs.Any(l => l.Contains("Scheduleing : CGame_SiegeTaxPeriod is Start !")), "start line");
        Check(rows.Count == 1 && rows[0].Define == "SCHEDULE_DEF_SIEGE_TAX_PERIOD" && rows[0].ScheduleID == 11 && rows[0].State == "Start"
              && rows[0].Module == "SR_GameServer", "start row");
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(11, 0, "SCHEDULE_DEF_SIEGE_TAX_PERIOD")), "tax end");
        Check(info.TaxPeriod == 0 && game.Schedules.FindJob(11) == null && rows.Count == 2 && rows[1].State == "End", "tax period off, end row");

        // The request period: the end message's two SYSTEMTIMEs become the shard's period.
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(12, 1, "SCHEDULE_DEF_SIEGE_REQUEST_PERIOD")) && info.RequestPeriod == 1, "request begin");
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(12, 0, "SCHEDULE_DEF_SIEGE_REQUEST_PERIOD",
            Concat(SystemTimeBytes(2026, 12, 30, 20), SystemTimeBytes(2026, 12, 30, 22)))), "request end");
        Check(info.RequestPeriod == 0 && info.PeriodBegin.Year == 2026 && info.PeriodBegin.Hour == 20 && info.PeriodEnd.Hour == 22, "request period and times");

        // The EU business event: both exp ratios 1.2 while it runs.
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(13, 1, "SCHEDULE_DEF_EVENT_EUBUSINESS")), "EU begin");
        Check(game.Config.ExpRatio == 1.2f && game.Config.ExpRatioParty == 1.2f, "exp ratios 1.2");
        Check(diag.Logs.Any(l => l.Contains("CHANGE_EXP_RATIO (1.200000)")), "the %f of the ratio");
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(13, 0, "SCHEDULE_DEF_EVENT_EUBUSINESS")) && game.Config.ExpRatio == 1.0f
              && game.Config.ExpRatioParty == 1.0f, "EU end: ratios 1.0");

        // The battle arena: the begin message gives the kind of the log line.
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(14, 1, "SCHEDULE_DEF_BATTLE_ARENA_RANDOM", [1, 3]))
              && game.Schedules.FindJob(14) is BattleArenaScheduleJob { Type: 1, Kind: 3 }, "arena begin");
        Check(diag.Logs.Any(l => l.Contains("Scheduleing : CGame_BattleArenaSchedule (3) is Start !!")), "arena start line");

        // Unknown define, update / end of a job that does not run, a second begin of a running ID.
        int nLogs = diag.Logs.Count;
        Check(!game.Schedules.OnMsg34FE(ScheduleMsg(15, 1, "SCHEDULE_DEF_NOTHING")), "unknown define: false");
        Check(diag.Logs.Skip(nLogs).Any(l => l.Contains("ScheduleExecutor : Don't Exist ScheduleJob - SCHEDULE_DEF_NOTHING")), "logged");
        Check(!game.Schedules.OnMsg34FE(ScheduleMsg(99, 2, "SCHEDULE_DEF_FLAG_WORLD", [14])), "update without the job: false");
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(14, 1, "SCHEDULE_DEF_BATTLE_ARENA_RANDOM", [1, 4]))
              && game.Schedules.FindJob(14) is BattleArenaScheduleJob { Kind: 3 }, "a second begin of ID 14 is dropped");
        Check(diag.Logs.Any(l => l.Contains("Instance Schedule Job Insert FAiled - SCHEDULE_DEF_BATTLE_ARENA_RANDOM")), "insert failed logged");

        // The special goods: the sale starts 30 minutes after the begin, on the tick.
        int tBegin = new DateTime32(2026, 12, 30, 20, 0, 0).Time;
        Msg goods = new(GameScheduleExecutor.MsgScheduleNotify);
        goods.WriteUInt32(7).WriteUInt32(16).WriteUInt32(unchecked((uint)tBegin)).WriteUInt32(unchecked((uint)tBegin + 7200)).WriteUInt32(1u)
             .WriteString("SCHEDULE_DEF_SPECIAL_GOODS_SELL");
        goods.ReadPos = Msg.HeaderSize;
        Check(game.Schedules.OnMsg34FE(goods), "goods begin");
        SpecialGoodsSellingJob sell = (SpecialGoodsSellingJob)game.Schedules.FindJob(16)!;
        Check(sell.SellBegin.Time == tBegin + 1800 && !sell.Selling, "the sale begin: +30 minutes");
        Check(sell.OnTick(new DateTime32(tBegin + 1800)) && !sell.Selling && info.B05 == 0, "not at the sale begin");
        Check(sell.OnTick(new DateTime32(tBegin + 1801)) && sell.Selling && info.B05 == 1, "after it: the sale and b05");
        Check(diag.Logs.Any(l => l.Contains("Started Selling Special Goods")), "the sale line");
        Check(game.Schedules.OnMsg34FE(ScheduleMsg(16, 0, "SCHEDULE_DEF_SPECIAL_GOODS_SELL")) && info.B05 == 0, "goods end: b05 0");

        // A dispatched schedule without a message: the "Msg is NULL" lines.
        game.Schedules.Dispatch(new BSLib.NewSchedule.ScheduleInfo { Define = "SCHEDULE_DEF_MEET_ROC", ScheduleID = 17, State = 1 });
        Check(diag.Logs.Any(l => l.Contains("ScheduleJob : Msg is NULL - Start(State) SCHEDULE_DEF_MEET_ROC(Define)")), "Roc without the message");
        Check(game.Schedules.FindJob(17) is RocJob { Layer: 0 }, "the Roc runs with layer 0");

        // The tick of the frame reaches the running jobs.
        game.Schedules.TickAllJobs();
    }
}
