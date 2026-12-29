using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// Phase 6: the timed job keepers of a player (CTJ_*Keeper) and their requests.
internal static partial class GameServerTests
{
    public static void TimedJobKeepers()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        long nNow = 1_000_000;
        var (game, services, db) = MessengerGame(() => 1000);
        game.UnixNow = () => nNow;
        game.LocalNow = () => new DateTime(2026, 5, 1, 12, 0, 0);
        List<OverlapJobLocal> posted = [];
        game.TimedJobPoster = job => { posted.Add(job); return true; };
        void RunPosted()
        {
            foreach (var job in posted.ToArray())
            {
                if (job.Prepare() && job.Execute())
                    job.OnComplete();
                else
                    job.OnFail();
            }
            posted.Clear();
        }
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 0);
        TimedJobManagerForPC mgr = a.Pc.TimedJobMgr;
        Check(mgr.Init(game, a.Pc, new List<JmxVsro.ServerCommon.Records.InstanceTimedJob>()), "init");
        mgr.Start(game);

        // The keepers of the categories (CTimedJobManager::vf01).
        TimedJobFactory keepers = game.TimedJobKeepers;
        Check(keepers.Create(game, a.Pc, TimedJobCategory.Penalty, 1) is PenaltyKeeper, "2: penalty");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.Premium, 1) is PremiumKeeper
              && keepers.Create(game, a.Pc, TimedJobCategory.Premium9, 1) is PremiumKeeper, "3 / 9: premium");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.NoneSkillExpDate, 1) is NoneSkillExpDateJob, "4: none skill exp date");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.CompositeItem, 1) is CompositeItemKeeper, "5: composite item");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.CoolTime, 100) is CoolTimeKeeper, "6: cool time");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.CharParam, 1) is CharParamKeeper, "10: char param");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.OpenMarketTicket, 1) is OpenMarketTicketKeeper, "11: open market ticket");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.EnterWorldGroup, 1) is EnterWorldGroupKeeper, "12: enter world group");
        Check(keepers.Create(game, a.Pc, TimedJobCategory.Skill, 123456) == null, "0: no keeper for a skill that cannot engage");

        // A training camp penalty (JobID 8): now + 1 day, then it ends at that time.
        db.StorageResult = _ => (0, 501);
        Check(mgr.AddJob(game, TimedJobCategory.Penalty, 8, 0, 0, 0, 0, 0, 0, 0, 0), "camp penalty job");
        RunPosted();
        Check(db.Statements.Contains("STRG {?=CALL _ADDTIMEDJOB (900,2,8,1086400,0,0,0,0,0,0,0,0,0,0)}"),
              "penalty insert (now + 86400): " + string.Join(" | ", db.Statements));
        Check(mgr.FindJobWithID(TimedJobCategory.Penalty, 8) is PenaltyKeeper { RecordID: 501 }, "the penalty keeper runs");
        db.Statements.Clear();
        mgr.Update(game, 10f);
        Check(mgr.HasJobWithID(TimedJobCategory.Penalty, 8), "before its end: running");
        nNow = 1_086_400;
        mgr.Update(game, 10f);
        RunPosted();
        Check(!mgr.HasJobWithID(TimedJobCategory.Penalty, 8) && db.Statements.Contains("EXEC DELETE _TIMEDJOB WHERE ID = 501"),
              "at its end: ended and deleted: " + string.Join(" | ", db.Statements));

        // An item cool time of 5 minutes: a cool time job (category 6, JobID 100) keeps it.
        db.Statements.Clear();
        db.StorageResult = _ => (0, 502);
        services.RefData.AddRefObj(new JmxVsro.ServerCommon.Reference.RefObjItem
        {
            ID = 9280, CodeName128 = "ITEM_COOLTIME_TEST", TypeID = JmxVsro.ServerCommon.Reference.RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 1,
        });
        a.Pc.CoolTimes.StartItemCoolTime(9280, 0, 300000, 0, 1000, game, a.Pc);
        RunPosted();
        Check(mgr.FindJobWithID(TimedJobCategory.CoolTime, JmxVsro.GameServer.Objects.Player.CoolTimeBlock.JobItem) is CoolTimeKeeper { RecordID: 502 }
              && a.Pc.CoolTimes.FindItem(9280) != null, "the cool time keeper and the entry: " + string.Join(" | ", db.Statements));
        Check(db.Statements.Any(s => s.StartsWith("STRG {?=CALL _ADDTIMEDJOB (900,6,100,1,9280,1086400,300000,0,0,", StringComparison.Ordinal)), "cool time insert: " + string.Join(" | ", db.Statements));

        // Leaving the world saves the running short cool times (two items a row); the recorded one of
        // 5 minutes and one with less than 5 s left are not written.
        uint dwTick = game.TickCount;
        a.Pc.CoolTimes.StartItemCoolTime(9281, 0, 60000, 0, dwTick);
        a.Pc.CoolTimes.StartItemCoolTime(9282, 0, 4000, 0, dwTick);
        a.Pc.CoolTimes.StartItemCoolTime(9283, 0, 20000, 0, dwTick);
        a.Pc.CoolTimes.StartItemCoolTime(9284, 0, 30000, 0, dwTick);
        RunPosted();
        db.Statements.Clear();
        a.Pc.CoolTimes.SaveRunningCoolTimes(game, a.Pc);
        RunPosted();
        Check(db.Statements.Count == 2
              && db.Statements[0].Contains("_AddTimedJob 900,6,100,3,9281,1086400,60000,0,0,9283,1086400,20000,0,0", StringComparison.OrdinalIgnoreCase)
              && db.Statements[1].Contains("_AddTimedJob 900,6,100,1,9284,1086400,30000,0,0,0,0,0,0,0", StringComparison.OrdinalIgnoreCase),
              "running cool times saved: " + string.Join(" | ", db.Statements));

        // The requests without their jobs.
        TradeClient(a);
        TradeSend(game, a, TimedJobCommands.ServiceUseReq, [.. BitConverter.GetBytes(1u), .. BitConverter.GetBytes(2u)]);
        Check(Only(TradeClient(a), TimedJobCommands.ServiceUseAck, "service use").SequenceEqual(new byte[] { 2, 2, 0 }), "0x715F without a job: error 2");
        TradeSend(game, a, TimedJobCommands.ServiceUse2Req, [.. BitConverter.GetBytes(1u), .. BitConverter.GetBytes(2u)]);
        Check(Only(TradeClient(a), TimedJobCommands.ServiceUse2Ack, "service use 2").SequenceEqual(new byte[] { 2, 2, 0 }), "0x7160 without a job: error 2");
        TradeSend(game, a, TimedJobCommands.ServiceEntryReq, 3, 1);
        Check(TradeClient(a).Count == 0, "0x74BF without a premium job: nothing");

        mgr.Clear();
    }
}
