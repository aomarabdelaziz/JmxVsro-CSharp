using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// Phase 6 core: the timed job framework (CTimedJob, CTimedJobManager(ForPC), AQ_TimedJob).
internal static partial class GameServerTests
{
    // A keeper that ends after the given seconds.
    private sealed class CountdownTimedJob(int nSeconds) : TimedJob
    {
        public override bool Start(Game game) => true;

        public override bool Update(Game game, float fElapsed)
        {
            Elapsed += fElapsed;
            return Elapsed < nSeconds;
        }
    }

    public static void TimedJobFramework()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db) = MessengerGame(() => 1000);
        game.UnixNow = () => 1_000_000;
        // The jobs run later (on the overlap task), as in the server: the manager adds a new job after the post.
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

        // The load: a job per known category; an unknown category asserts, logs and stays in the list.
        List<InstanceTimedJob> records =
        [
            new() { ID = 11, CharID = 900, Category = TimedJobCategory.Penalty, JobID = 7, TimeToKeep = 2_000_000 },
            new() { ID = 12, CharID = 900, Category = 8, JobID = 1 },
        ];
        Check(mgr.Init(game, a.Pc, records), "init");
        Check(mgr.Jobs.Count == 1 && mgr.HasJobWithID(TimedJobCategory.Penalty, 7) && mgr.HasJobOfCategory(TimedJobCategory.Penalty), "the penalty job");
        Check(records.Count == 1 && records[0].ID == 12, "the unknown record stays");
        Check(diag.Asserts.Contains("CTimedJobManager::CreateJob: category 8")
              && diag.Logs.Contains("Oops, there is an unknown TimedJob!!! [Job Category: 8]"), "unknown category logged");
        mgr.Start(game);
        Check(mgr.FindJobWithID(TimedJobCategory.Penalty, 7) is PenaltyKeeper { Active: true } && mgr.FindJobWithID(TimedJobCategory.Penalty, 7)!.Record!.TimeToKeep == 2_000_000,
              "the penalty keeper keeps the loaded time");

        // A new job: its record is inserted (the return value is the record ID) and it joins the list.
        game.TimedJobKeepers.Register(TimedJobCategory.CoolTime, (_, _, _) => new CountdownTimedJob(2));
        db.StorageResult = _ => (0, 77);
        Check(mgr.AddJob(game, TimedJobCategory.CoolTime, 3333, 100, 1, 2, 3, 4, 5, 0, 900), "add job");
        Check(a.Pc.AsyncQueryPending, "the player waits for the insert");
        RunPosted();
        Check(db.Statements.Contains("STRG {?=CALL _ADDTIMEDJOB (900,6,3333,100,1,2,3,4,5,0,0,0,0,900)}"), "insert statement");
        TimedJob? cool = mgr.FindJobWithID(TimedJobCategory.CoolTime, 3333);
        Check(cool is { RecordID: 77 } && !a.Pc.AsyncQueryPending, "record ID 77, player free");

        // The save (part 0x100): the update of a changed record.
        cool!.Record!.Data1 = 9;
        List<string> queries = [];
        a.Pc.CollectSaveQueries(queries, PlayerCharacter.SaveParts.TimedJobs);
        Check(queries.Count == 1 && queries[0].StartsWith("UPDATE _TIMEDJOB", StringComparison.Ordinal) && queries[0].Contains("77"), "save statement: " + string.Join(" | ", queries));

        // The 1 s ticks: the countdown job ends after two and its record is deleted.
        db.Statements.Clear();
        mgr.Update(game, 1f);
        Check(mgr.HasJob(cool) && db.Statements.Count == 0, "still running");
        mgr.Update(game, 1f);
        RunPosted();
        Check(!mgr.HasJob(cool) && cool.Record == null && db.Statements.SequenceEqual(["EXEC DELETE _TIMEDJOB WHERE ID = 77"]), "ended and deleted");

        // A guild leave penalty for another character: inserted (now + 3 days), then released (not in the list).
        db.Statements.Clear();
        int nBefore = mgr.Jobs.Count;
        Check(mgr.AddGuildLeaveJob(game, 4242), "guild leave job");
        RunPosted();
        Check(db.Statements.SequenceEqual(["STRG {?=CALL _ADDTIMEDJOB (4242,2,1,1259200,1,0,0,0,0,0,0,0,0,0)}"]) && mgr.Jobs.Count == nBefore, "guild leave insert");

        // The release: every job goes.
        mgr.Clear();
        Check(mgr.Jobs.Count == 0 && mgr.Owner == null, "cleared");
    }
}
