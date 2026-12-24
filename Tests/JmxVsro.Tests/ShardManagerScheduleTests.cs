using JmxVsro.BSLib.NewSchedule;
using JmxVsro.BSLib.Util;
using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;
using JmxVsro.ServerFramework;
using JmxVsro.ShardManager;
using JmxVsro.ShardManager.Admin;
using JmxVsro.ShardManager.Arena;
using JmxVsro.ShardManager.Jobs;
using JmxVsro.ShardManager.Protocol;
using JmxVsro.ShardManager.Schedules;
using JmxVsro.ShardManager.Worlds;

namespace JmxVsro.Tests;

/// <summary>
/// The schedules of SR_ShardManager (wave 3d): the BSLib NewSchedule manager and executor, the
/// shard's schedule manager, executor and jobs, the 0x34FE head and the schedule AQ jobs. The rule
/// classes are in ShardManagerScheduleTests.Rules.cs, the server events in
/// ShardManagerScheduleTests.ServerEvents.cs.
/// </summary>
internal static partial class ShardManagerScheduleTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static string SchHex(Msg msg) => Convert.ToHexString(msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize));

    private static string SchLe32(uint dw) => Convert.ToHexString(BitConverter.GetBytes(dw));

    private static string SchStr(string text) =>
        Convert.ToHexString(BitConverter.GetBytes((ushort)text.Length)) + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(text));

    private static DateTime32 SchAt(int y, int mo, int d, int h = 0, int mi = 0, int s = 0) => new(y, mo, d, h, mi, s);

    // A proper SYSTEMTIME date (Day in its place).
    private static ScheduleDate SchDate(int y, int mo, int d) => new() { Year = (ushort)y, Month = (ushort)mo, Day = (ushort)d };

    // An everyday schedule at hh:mm for nDuration seconds, valid 2010 .. 2012.
    private static ScheduleData SchEveryday(uint dwID, uint dwDefine, byte byHour, byte byMinute, int nDuration, string name = "") => new()
    {
        ScheduleID = dwID,
        DefineID = dwDefine,
        Begin = SchDate(2010, 1, 1),
        End = SchDate(2012, 1, 1),
        Type = ScheduleTypes.Everydays,
        Hour = byHour,
        Minute = byMinute,
        Duration = nDuration,
        Name = name,
    };

    private sealed class SchTestManager : ScheduleManager
    {
        public readonly List<string> Started = [];
        public readonly List<string> Fired = [];

        public override void OnServiceStartSchedule(ScheduleEvent ev) => Started.Add($"{ev.ScheduleID}:{ev.Begin}");

        public override void OnScheduleEvent(ScheduleEvent ev) => Fired.Add($"{ev.IsBegin}:{ev.ScheduleID}:{ev.DueTime}");
    }

    private static string SchQueue(ScheduleManager mgr)
    {
        List<string> list = [];
        foreach (ScheduleEvent ev in mgr.Events)
            list.Add($"{ev.IsBegin}:{ev.ScheduleID}:{ev.DueTime}");
        return string.Join(",", list);
    }

    private static uint U(DateTime32 t) => (uint)t.Time;

    /// <summary>The NewSchedule manager: groups, the queue at service start, due events, next / previous periods, changes while running.</summary>
    public static void ScheduleManagerQueue()
    {
        DateTime32 now = SchAt(2011, 1, 10, 10, 30);
        SchTestManager mgr = new() { Clock = () => now };
        mgr.AddGroup(new ScheduleDefineData { DefineID = 5, CodeName = "DEF_A" });
        mgr.AddGroup(new ScheduleDefineData { DefineID = 6, CodeName = "DEF_B" });
        mgr.AddSchedule(SchEveryday(1, 5, 10, 0, 3600, "P=1"));
        mgr.AddSchedule(SchEveryday(1, 5, 11, 0, 3600));
        mgr.AddSchedule(SchEveryday(9, 99, 11, 0, 3600));
        Check(mgr.FindGroup(5)!.Schedules.Count == 1 && mgr.FindGroup(99) == null, "the first rule of an ID owns the slot; no group, no rule");
        Check(mgr.Events.Count == 0 && !mgr.Running, "not running before the rebuild");

        mgr.RebuildEventList();
        Check(mgr.Running, "running after the rebuild");
        Check(mgr.Started.Count == 1 && mgr.Started[0] == $"1:{U(SchAt(2011, 1, 10, 10))}", "the running period starts at service start");
        string expected = $"0:1:{U(SchAt(2011, 1, 10, 11))},1:1:{U(SchAt(2011, 1, 11, 10))},0:1:{U(SchAt(2011, 1, 11, 11))}";
        Check(SchQueue(mgr) == expected, "queue after the rebuild: " + SchQueue(mgr));
        Check(mgr.Events[1].Name == "P=1", "the events carry the name text");
        ScheduleInfo info = mgr.Events[1].ToScheduleInfo();
        Check(info.Define == "DEF_A" && info.GroupID == 5 && info.State == 1 && info.Name == "P=1", "event as job info");

        List<ScheduleEntry> next = [];
        mgr.GetNextPeriods(next, "DEF_A", 2, now);
        Check(next.Count == 2 && next[0].Begin == SchAt(2011, 1, 11, 10).Time && next[1].Begin == SchAt(2011, 1, 12, 10).Time &&
              next[0].ScheduleID == 1, "next periods");
        List<ScheduleEntry> prev = [];
        mgr.GetPrevPeriods(prev, "DEF_A", 1, now);
        Check(prev.Count == 1 && prev[0].Begin == SchAt(2011, 1, 9, 10).Time, "previous period");
        List<ScheduleEntry> none = [];
        mgr.GetNextPeriods(none, "DEF_X", 1, now);
        Check(none.Count == 0, "no group, no period");

        now = SchAt(2011, 1, 10, 10, 59);
        mgr.ProcessDueEvents();
        Check(mgr.Fired.Count == 0, "nothing due yet");
        now = SchAt(2011, 1, 10, 11, 0);
        mgr.ProcessDueEvents();
        Check(mgr.Fired.Count == 1 && mgr.Fired[0] == $"0:1:{U(SchAt(2011, 1, 10, 11))}", "the end of the running period");
        now = SchAt(2011, 1, 11, 10, 0, 1);
        mgr.ProcessDueEvents();
        Check(mgr.Fired.Count == 2 && mgr.Fired[1] == $"1:1:{U(SchAt(2011, 1, 11, 10))}", "the begin");
        expected = $"0:1:{U(SchAt(2011, 1, 11, 11))},1:1:{U(SchAt(2011, 1, 12, 10))},0:1:{U(SchAt(2011, 1, 12, 11))}";
        Check(SchQueue(mgr) == expected, "after a begin the next period is queued: " + SchQueue(mgr));

        // A schedule added while running replaces the group's queued pair with the nearest period.
        mgr.AddSchedule(SchEveryday(2, 5, 9, 0, 600));
        expected = $"0:1:{U(SchAt(2011, 1, 11, 11))},1:2:{U(SchAt(2011, 1, 12, 9))},0:2:{U(SchAt(2011, 1, 12, 9, 10))}";
        Check(SchQueue(mgr) == expected, "an earlier schedule takes the queue: " + SchQueue(mgr));
        // Removing the queued schedule queues the group's next period; the running end event stays.
        mgr.RemoveSchedule(new ScheduleData { DefineID = 5, ScheduleID = 2 });
        expected = $"0:1:{U(SchAt(2011, 1, 11, 11))},1:1:{U(SchAt(2011, 1, 12, 10))},0:1:{U(SchAt(2011, 1, 12, 11))}";
        Check(SchQueue(mgr) == expected, "removing the queued schedule: " + SchQueue(mgr));
        Check(mgr.FindGroup(5)!.Schedules.Count == 1, "the rule left its group");

        // A rule that ended is not active; a group without active rules queues nothing.
        SchTestManager ended = new() { Clock = () => SchAt(2013, 1, 1) };
        ended.AddGroup(new ScheduleDefineData { DefineID = 1, CodeName = "OLD" });
        ended.AddSchedule(SchEveryday(3, 1, 10, 0, 60));
        ended.RebuildEventList();
        Check(ended.FindGroup(1)!.Active.Count == 0 && ended.Events.Count == 0, "ended rules queue nothing");

        // The stable order of std::list::sort.
        List<int> items = [3, 1, 2, 1];
        ScheduleGroup.StableSort(items, static (a, b) => a < b);
        Check(string.Join(",", items) == "1,1,2,3", "stable sort");
    }

    // ---------------------------------------------------------------------------------------------

    private sealed class SchFakeJob(string define, List<string> trace) : ScheduleJob
    {
        public bool Begins = true;

        public override ScheduleJob CreateInstance() => Instance = new SchFakeJob(define, trace) { Begins = Begins }.Init();
        public override void DeleteInstance() => Instance = null;
        public override bool CanBegin() => true;
        public override bool OnBegin() { trace.Add($"begin {Info.ScheduleID}"); return Begins; }
        public override bool OnTick(DateTime32 now) { trace.Add($"tick {Info.ScheduleID} {now.Time}"); return true; }
        public override void OnEnd(DateTime32 now) => trace.Add($"end {Info.ScheduleID} {now.Time}");

        public SchFakeJob Init() { SetDefineName(define); return this; }
    }

    private sealed class SchFakeExecutor : ScheduleExecutor
    {
        public override void Dispatch(ScheduleInfo info) { }
    }

    /// <summary>The NewSchedule executor: registration, AddJob / EndJob, ticks in schedule order.</summary>
    public static void ScheduleExecutorJobs()
    {
        List<string> trace = [];
        SchFakeExecutor exec = new() { Clock = () => new DateTime32(500) };
        Check(!exec.RegisterJob(new SchFakeJob("A", trace).Init()), "no list, no registration");
        exec.CreateJobList();
        exec.RegisterJob(new SchFakeJob("A", trace).Init());
        Check(exec.FindRegisteredJob("A") != null && exec.FindRegisteredJob("B") == null, "registered prototypes");
        ScheduleJob a7 = exec.FindRegisteredJob("A")!.CreateInstance();
        ScheduleJob a3 = exec.FindRegisteredJob("A")!.CreateInstance();
        Check(exec.AddJob(a7, new ScheduleInfo { ScheduleID = 7, Define = "A" }), "job 7 begins");
        Check(exec.AddJob(a3, new ScheduleInfo { ScheduleID = 3, Define = "A" }), "job 3 begins");
        SchFakeJob refused = new SchFakeJob("A", trace).Init();
        refused.Begins = false;
        Check(!exec.AddJob(refused, new ScheduleInfo { ScheduleID = 4 }) && exec.FindJob(4) == null, "a job that does not begin does not run");
        Check(exec.FindJobByName("A") == a3, "the first running job of the define (schedule order)");
        exec.TickAllJobs();
        exec.EndJob(7, new ScheduleInfo { ScheduleID = 7, State = 0 });
        exec.EndJob(8, new ScheduleInfo { ScheduleID = 8 });
        Check(string.Join("|", trace) == "begin 7|begin 3|begin 4|tick 3 500|tick 7 500|end 7 500", "trace: " + string.Join("|", trace));
        Check(exec.FindJob(7) == null && exec.FindJob(3) == a3 && a7.Info.State == 0, "the ended job left");
    }

    // ---------------------------------------------------------------------------------------------

    private sealed class SchScope : IDisposable
    {
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;

        public readonly List<string> Asserts = [];
        public readonly List<Msg> Notices = [];
        public readonly List<ScheduleInsertLogQuery> LogRows = [];
        public readonly ShardServices Services;
        public DateTime32 Now = new(1_000_000);

        public SchScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
            Check(db.RegisterInstanceTables(), "register the instance tables");
            Services = new ShardServices(db, new ReferenceData());
            _ = new ShardMainProcess(Services);
            Services.ScheduleExecutor.NotifySink = Notices.Add;
            Services.ScheduleExecutor.Clock = () => Now;
            Services.Schedules.Clock = () => Now;
            Services.Schedules.BroadcastSink = Notices.Add;
            ShardLogJobs.ScheduleLogSink = LogRows.Add;
            Services.ScheduleExecutor.CreateJobList();
            Services.ScheduleExecutor.RegisterDefaultJobs();
        }

        public ShardScheduleExecutor Exec => Services.ScheduleExecutor;

        public List<string> TakeNotices()
        {
            List<string> list = [];
            foreach (Msg msg in Notices)
                list.Add(SchHex(msg));
            Notices.Clear();
            return list;
        }

        public void Dispose()
        {
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
            ShardLogJobs.ScheduleLogSink = null;
        }
    }

    private static string SchHead(uint dwGroup, uint dwSchedule, uint dwBegin, uint dwEnd, uint dwState, string define) =>
        SchLe32(dwGroup) + SchLe32(dwSchedule) + SchLe32(dwBegin) + SchLe32(dwEnd) + SchLe32(dwState) + SchStr(define);

    /// <summary>The shard executor and its jobs: registration, begin / tick / end forwarding, notices and _LogSchedule rows.</summary>
    public static void ShardScheduleJobs()
    {
        // The 0x34FE head.
        ScheduleInfo head = new() { GroupID = 1, ScheduleID = 2, Begin = 3, End = 4, State = 1, Define = "D" };
        Msg headMsg = ScheduleMessages.BuildNotify(head);
        Check(headMsg.Opcode == ShardOpcodes.ScheduleNotify && SchHex(headMsg) == SchHead(1, 2, 3, 4, 1, "D"), "0x34FE head");
        headMsg.ReadPos = Msg.HeaderSize;
        ScheduleInfo read = ScheduleMessages.ReadHead(headMsg);
        Check(read.GroupID == 1 && read.ScheduleID == 2 && read.End == 4 && read.State == 1 && read.Define == "D", "0x34FE head read");

        using SchScope scope = new();
        ShardScheduleExecutor exec = scope.Exec;
        Check(exec.JobCount == 24, "24 default jobs");
        Check(exec.GetWorkingStateWhenServiceStart(ShardScheduleDefines.SiegePeriod) == 1 &&
              exec.GetWorkingStateWhenServiceStart(ShardScheduleDefines.MentorHonorUpdate) == 0 &&
              exec.GetWorkingStateWhenServiceStart(BattleArenaDefines.Guild) == 1 &&
              exec.GetWorkingStateWhenServiceStart(BattleArenaDefines.GuildParticipation) == 0 &&
              exec.GetWorkingStateWhenServiceStart(ShardScheduleDefines.ChinsTomb) == 0 &&
              exec.GetWorkingStateWhenServiceStart("SCHEDULE_DEF_EGYPT_TEMPLE_OF_SELKIS_AND_NEITH") == 1 &&
              exec.GetWorkingStateWhenServiceStart("NOPE") == -1, "service-start flags");
        Check(exec.FindRegisteredJob(BattleArenaDefines.JobParticipation) is BattleArenaParticipationScheduleJob { Kind: 3 } p &&
              p.ClassName == "CShard_BattleArenaJobParticipation", "battle arena participation prototype");

        // EU business: begin and end notices, the _LogSchedule rows.
        ScheduleInfo eu = new() { GroupID = 7, ScheduleID = 9, Begin = 100, End = 200, State = 1, Define = ShardScheduleDefines.EventEUBusiness };
        exec.Dispatch(eu);
        Check(exec.FindJob(9) is EUBusinessEventUpdateScheduleJob, "the job runs");
        Check(!exec.BeginScheduleJob(eu, 0, 0), "a running schedule does not begin twice");
        List<string> notices = scope.TakeNotices();
        Check(notices.Count == 1 && notices[0] == SchHead(7, 9, 100, 200, 1, ShardScheduleDefines.EventEUBusiness), "begin notice");
        Check(scope.LogRows.Count == 1 &&
              scope.LogRows[0].Query.StartsWith($"INSERT INTO _LogSchedule VALUES( 'SR_ShardManager', -1, '{ShardScheduleDefines.EventEUBusiness}', 9, 'Start', '"),
              "the Start row: " + (scope.LogRows.Count > 0 ? scope.LogRows[0].Query : ""));
        ScheduleInfo euEnd = eu.Clone();
        euEnd.State = 0;
        exec.Dispatch(euEnd);
        Check(exec.FindJob(9) == null && scope.TakeNotices()[0] == SchHead(7, 9, 100, 200, 0, ShardScheduleDefines.EventEUBusiness), "end notice");
        Check(scope.LogRows.Count == 2 && scope.LogRows[1].Query.Contains("'End'"), "the End row");
        Check(!exec.EndScheduleJob(euEnd, 0, 0), "a job that does not run does not end");
        Check(!exec.BeginScheduleJob(new ScheduleInfo { ScheduleID = 1, Define = "NOPE", State = 1 }, 0, 0), "no registered job");

        // The siege period: stages once each, several in one tick.
        uint dwBegin = 1_000_000;
        uint dwEnd = dwBegin + 7200;
        exec.Dispatch(new ScheduleInfo { GroupID = 2, ScheduleID = 30, Begin = dwBegin, End = dwEnd, State = 1, Define = ShardScheduleDefines.SiegePeriod });
        Check(scope.Services.Main.ShardInfo.SiegeRunning == 1, "the siege runs");
        scope.TakeNotices();
        scope.Now = new DateTime32((int)dwBegin + 1800);
        exec.TickAllJobs();
        Check(scope.Notices.Count == 0, "the start stage fires after its time");
        scope.Now = new DateTime32((int)dwBegin + 1801);
        exec.TickAllJobs();
        exec.TickAllJobs();
        notices = scope.TakeNotices();
        Check(notices.Count == 1 && notices[0] == SchHead(2, 30, dwBegin, dwEnd, 2, ShardScheduleDefines.SiegePeriod) + "02", "stage 1 once, state 2");
        scope.Now = new DateTime32((int)dwEnd);
        exec.TickAllJobs();
        notices = scope.TakeNotices();
        Check(notices.Count == 4 && notices[0].EndsWith("03") && notices[1].EndsWith("04") && notices[2].EndsWith("05") && notices[3].EndsWith("09"),
              "the other stages in one tick");
        Check(((SiegePeriodScheduleJob)exec.FindJob(30)!).Stage == 5, "all stages announced");
        exec.Dispatch(new ScheduleInfo { GroupID = 2, ScheduleID = 30, Begin = dwBegin, End = dwEnd, State = 0, Define = ShardScheduleDefines.SiegePeriod });
        Check(scope.Services.Main.ShardInfo.SiegeRunning == 0 && scope.Notices.Count == 0, "the siege ends; no next period, no notice");

        // The bodies of wave 3c: the match job forwards to its body.
        exec.Dispatch(new ScheduleInfo { ScheduleID = 40, State = 1, Define = BattleArenaDefines.MatchFlag });
        Check(exec.FindJob(40) is BattleArenaMatchScheduleJob { MatchType: BattleArenaMatchJob.MatchFlag } match &&
              match.Body.MatchType == BattleArenaMatchJob.MatchFlag, "match flag job runs its body");
        // The Selkis and Neith gate clears its layers when the info is set.
        SelkisAndNeithGateScheduleJob gate = new(scope.Services);
        gate.Body.LayerSelkis = new GameWorldLayer(3);
        Check(gate.SetScheduleInfo(new ScheduleInfo { ScheduleID = 41, Name = "WORLD_OPEN_TIME=30" }) && gate.Body.LayerSelkis == null &&
              gate.Param == "WORLD_OPEN_TIME=30" && gate.Info.ScheduleID == 41, "SetScheduleInfo of the gate");
        Check(gate.CreateInstance() is SelkisAndNeithGateScheduleJob copy && copy != gate && gate.Instance == copy, "running copy");

        // The shard schedule manager: goods sell straight to the game servers; other events to the executor.
        ShardScheduleManager mgr = scope.Services.Schedules;
        mgr.AddGroup(new ScheduleDefineData { DefineID = 50, CodeName = ShardScheduleDefines.SpecialGoodsSell });
        mgr.AddGroup(new ScheduleDefineData { DefineID = 51, CodeName = ShardScheduleDefines.EventEUBusiness });
        mgr.OnScheduleEvent(new ScheduleEvent { Group = mgr.FindGroup(50), ScheduleID = 60, Begin = 1, End = 2, IsBegin = 1 });
        Check(scope.TakeNotices()[0] == SchHead(50, 60, 1, 2, 1, ShardScheduleDefines.SpecialGoodsSell), "goods sell broadcast");
        mgr.OnScheduleEvent(new ScheduleEvent { Group = mgr.FindGroup(51), ScheduleID = 61, Begin = 1, End = 2, IsBegin = 1 });
        Check(exec.FindJob(61) is EUBusinessEventUpdateScheduleJob, "other events go to the executor");

        // Periods of the temple gates and the siege times.
        scope.Now = SchAt(2011, 1, 10, 10, 30);
        mgr.AddGroup(new ScheduleDefineData { DefineID = 52, CodeName = ShardScheduleDefines.SiegePeriod });
        mgr.AddSchedule(SchEveryday(70, 52, 20, 0, 7200, "N"));
        Check(mgr.GetNextPeriod(ShardScheduleDefines.SiegePeriod, U(scope.Now), out SchedulePeriod nextPeriod) &&
              nextPeriod.Begin == U(SchAt(2011, 1, 10, 20)) && nextPeriod.End == U(SchAt(2011, 1, 10, 22)) && nextPeriod.Param == "N",
              "next period of a define");
        Check(mgr.GetPrevPeriod(ShardScheduleDefines.SiegePeriod, U(scope.Now), out SchedulePeriod prevPeriod) &&
              prevPeriod.Begin == U(SchAt(2011, 1, 9, 20)), "previous period of a define");
        Check(!mgr.GetNextPeriod("NOPE", U(scope.Now), out _), "no define, no period");
        mgr.InitSiegeScheduleTimes();
        ServerCommon.Shard.ShardInfo shard = scope.Services.Main.ShardInfo;
        Check(shard.SiegeBegin.Day == 10 && shard.SiegeBegin.Hour == 20 && shard.SiegeBegin.Minute == 30 && shard.SiegeEnd.Hour == 22 &&
              shard.PrevSiegeBegin.Day == 9 && shard.PrevSiegeBegin.Hour == 20, "siege schedule times");
    }

    // ---------------------------------------------------------------------------------------------

    /// <summary>The schedule AQ jobs: request reading, the row conversions and the SQL / log texts.</summary>
    public static void ScheduleQueries()
    {
        using SchScope scope = new();

        // A raw console row: the dates are TIMESTAMP_STRUCTs (year, month, day, hour, minute, second, fraction).
        ScheduleData raw = new()
        {
            ScheduleID = 0,
            DefineID = 0,
            Begin = new ScheduleDate { Year = 2011, Month = 2, DayOfWeek = 3, Day = 4, Hour = 5, Minute = 6 },
            End = new ScheduleDate { Year = 2012, Month = 1, DayOfWeek = 1 },
            Type = 3,
            Interval = 1,
            DayOfWeek = 2,
            Hour = 20,
            Duration = 3600,
            Name = "A='B'",
            Param = "desc",
        };
        Msg request = new Msg(ShardOpcodes.AqScheduleChange) { SessionId = 5 }.WriteUInt32(77).WriteString("gm").WriteByte(0).WriteUInt32(12)
            .WriteUInt32(0);
        request.WriteBytes(raw.ToBytes());
        ScheduleChangeQuery change = AdminQueryJob.Create<ScheduleChangeQuery>(scope.Services);
        Check(change.ReadRequestChange(request, 9) && change.ChangeType == 0 && change.DefineIdx == 12 && change.RequestID == 77 &&
              change.RowData.Name == "A='B'", "0x401B request");
        Check(ScheduleChangeQuery.BuildInsertQuery(12, change.RowData) ==
              "EXEC _InsertSchedule 12,'2011-2-3 4:5:6.000', '2012-1-1 0:0:0.000', 3, 1, 2, 0, 0, 0, 20, 0, 0, 3600, 0, 0, 'A=''B''', 'desc';",
              "insert statement: " + ScheduleChangeQuery.BuildInsertQuery(12, change.RowData));
        Check(ScheduleChangeQuery.BuildDeleteQuery(33) == "DELETE FROM _Schedule WHERE ScheduleIdx = 33", "delete statement");
        Check(ScheduleChangeQuery.InsertLogText(12, change.RowData).StartsWith("Scheduleing : Insert - 12, '2011-2-3 4:5:6.000'") &&
              ScheduleChangeQuery.InsertLogText(12, change.RowData).EndsWith(", 3600, 0, 0, 'desc';"), "insert log line");
        ScheduleChangeQuery shortChange = AdminQueryJob.Create<ScheduleChangeQuery>(scope.Services);
        Check(!shortChange.ReadRequestChange(new Msg(1) { SessionId = 5 }.WriteUInt32(77).WriteString("gm").WriteByte(0), 9) &&
              shortChange.Result == AdminQueryResults.Injection, "a short 0x401B request is refused");

        // CopyScheduleRow (0x663560) reads the six TIMESTAMP_STRUCT words, as the original: the day is
        // the third word, not the hour (upstream 99207c2a).
        ScheduleData copied = ShardScheduleManager.CopyScheduleRow(change.RowData);
        Check(copied.Begin.Year == 2011 && copied.Begin.Month == 2 && copied.Begin.Day == 3 && copied.Begin.Hour == 4 &&
              copied.Begin.Minute == 5 && copied.Begin.Second == 6 && copied.Begin.DayOfWeek == 0 && copied.Begin.Milliseconds == 0 &&
              copied.End.Day == 1 && copied.End.Hour == 0, "CopyScheduleRow");
        // The standard shard rows convert the TIMESTAMP_STRUCT words.
        StandardScheduleRow std = new() { DefineName = "SCHEDULE_DEF_X", Data = raw };
        ScheduleData converted = std.CopyTo(101, 102);
        Check(converted.ScheduleID == 101 && converted.DefineID == 102 && converted.Begin.Day == 3 && converted.Begin.Hour == 4 &&
              converted.Begin.Minute == 5 && converted.Begin.Second == 6 && converted.Begin.DayOfWeek == 0, "standard row CopyTo");
        Check(ScheduleChangeStandardShardQuery.BuildInsertQuery(std).StartsWith("EXEC _InsertSchedule_AllShard 'SCHEDULE_DEF_X', '2011-2-3 4:5:6.000', "),
              "all shard insert statement");
        byte[] stdBytes = new byte[StandardScheduleRow.Size];
        System.Text.Encoding.ASCII.GetBytes("SCHEDULE_DEF_Y").CopyTo(stdBytes, 0);
        raw.Write(stdBytes.AsSpan(0x78));
        Check(StandardScheduleRow.Read(stdBytes) is { DefineName: "SCHEDULE_DEF_Y" } r && r.Data.Duration == 3600, "standard row read");

        // The other requests and statements.
        ScheduleDefineQuery define = AdminQueryJob.Create<ScheduleDefineQuery>(scope.Services);
        Check(define.ReadRequestDefine(new Msg(1) { SessionId = 5 }.WriteUInt32(1).WriteString("gm").WriteUInt32(44), 9, 5) &&
              define.DefineIdx == 44 && ScheduleDefineQuery.BuildQuery(44) == "SELECT * FROM _Schedule WHERE ScheduleDefineIdx = 44", "0x401A");
        ScheduleLogQuery log = AdminQueryJob.Create<ScheduleLogQuery>(scope.Services);
        Check(log.ReadRequestRange(new Msg(1) { SessionId = 5 }.WriteUInt32(1).WriteString("gm").WriteString("a").WriteString("b'"), 9) &&
              log.From == "a" && log.To == "b'", "0x4020");
        Check(ScheduleLogQuery.BuildQuery("a", "b'") ==
              "SELECT * FROM _LogSchedule WITH (NOLOCK) WHERE OccureTime >= 'a' AND OccureTime <= 'b'''", "log select");
        ScheduleInitQuery init = AdminQueryJob.Create<ScheduleInitQuery>(scope.Services);
        Check(!init.ReadRequestParam(new Msg(1) { SessionId = 0 }.WriteUInt32(1).WriteString("gm"), 9, 0) &&
              init.Result == AdminQueryResults.NoSession, "no session: result 8");
        Check(ScheduleInsertLogQuery.BuildQuery("SR_ShardManager", 3, "D", 4, "Start", SchAt(2011, 2, 3, 4, 5, 6)) ==
              "INSERT INTO _LogSchedule VALUES( 'SR_ShardManager', 3, 'D', 4, 'Start', '2011-02-03 04:05:06')", "_LogSchedule insert");
        Check(ScheduleQueryText.Cut(new string('x', 0x500), 0x400).Length == 0x3FF, "texts are cut to the buffer");

        // The 0x4023 list.
        MassiveMsg list = new(MassiveMode.Write) { Opcode = ShardOpcodes.AqScheduleChangeStandardShard };
        list.WriteByte(1);
        list.Write(stdBytes);
        list.WriteByte(0);
        list.BeginRead();
        MassiveMsg readList = list;
        ScheduleChangeStandardShardQuery all = AdminQueryJob.Create<ScheduleChangeStandardShardQuery>(scope.Services);
        Check(all.ReadRequestList(readList, 9, 5) && all.Schedules.Count == 1 && all.Dw50 == 5 && all.Schedules[0].DefineName == "SCHEDULE_DEF_Y",
              "0x4023 list");
    }
}
