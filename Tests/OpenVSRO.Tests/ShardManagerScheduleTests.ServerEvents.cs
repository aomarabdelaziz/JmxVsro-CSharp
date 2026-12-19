using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Util;
using OpenVSRO.ServerFramework;
using OpenVSRO.ShardManager;
using OpenVSRO.ShardManager.Admin;
using OpenVSRO.ShardManager.Events;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.Tests;

/// <summary>
/// The server events of SR_ShardManager (ServerEventMgr.cpp, ServerEvent.cpp,
/// ServerEventProcessing.cpp, AQServerEvent.cpp, ShardLogJobs.cpp): the message builders, the
/// state machine of the events and rewards, the delayed jobs, the AQ requests and the SQL texts.
/// No database: the DB jobs are collected and their statements answered by a delegate.
/// </summary>
internal static partial class ShardManagerScheduleTests
{
    private static void EvCheck(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static string EvHex(Msg msg) => Convert.ToHexString(msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize));

    private static string EvLe32(int n) => Convert.ToHexString(BitConverter.GetBytes(n));

    private static string EvStr(string text) =>
        Convert.ToHexString(BitConverter.GetBytes((ushort)text.Length)) + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(text));

    /// <summary>The server events: messages, state machine, delayed jobs, AQ requests and SQL.</summary>
    public static void ServerEvents()
    {
        EvMessages();
        EvDelayJobOrder();
        EvStateMachine();
        EvQueries();
    }

    // ---- messages -------------------------------------------------------------------------------

    private static void EvMessages()
    {
        EvCheck(ShardOpcodes.ServerEvent == 0x34F2 && ServerEventMessages.RewardListBegin().Opcode == 0x34F2, "opcode 0x34F2");
        EvCheck(EvHex(ServerEventMessages.RewardListBegin()) == "07", "reward list begin");
        EvCheck(EvHex(ServerEventMessages.RollbackReward(11, 100)) == "04" + EvLe32(11) + EvLe32(100), "rollback");
        EvCheck(EvHex(ServerEventMessages.Register(12, 1, 300)) == "05" + EvLe32(12) + "01" + EvLe32(300), "register with condition");
        EvCheck(EvHex(ServerEventMessages.Register(12, 0, 300)) == "05" + EvLe32(12) + "00", "register without condition");
        EvCheck(EvHex(ServerEventMessages.End(10, 0, 500)) == "06" + EvLe32(10) + "00" + EvLe32(500), "end with target");
        EvCheck(EvHex(ServerEventMessages.End(10, 1, 500)) == "06" + EvLe32(10) + "01", "end without target");
        EvCheck(EvHex(ServerEventMessages.Completion(10, 1, 0, 102)) == "03" + EvLe32(10) + "02" + EvLe32(102), "completion with condition");
        EvCheck(EvHex(ServerEventMessages.Completion(10, 1, 1, 102)) == "03" + EvLe32(10) + "00", "completion, fixed condition");
        EvCheck(EvHex(ServerEventMessages.Completion(10, 0, 0, 102)) == "03" + EvLe32(10) + "00", "completion, no progress event");
        EvCheck(EvHex(ServerEventMessages.CompletionAndReward(11, 2, 7, "Hero", 1, 0, 4, 9)) ==
                "01" + EvLe32(11) + "02" + EvLe32(7) + EvStr("Hero") + "03" + EvLe32(4) + EvLe32(9), "completion and reward, user, variable condition");
        EvCheck(EvHex(ServerEventMessages.CompletionAndReward(11, 1, 7, null, 1, 1, 4, 9)) ==
                "01" + EvLe32(11) + "01" + "01" + EvLe32(4), "completion and reward, everybody, fixed condition");
        EvCheck(EvHex(ServerEventMessages.CompletionAndReward(11, 0, 7, null, 0, 0, 4, 9)) == "01" + EvLe32(11) + "00" + "00", "completion and reward, no progress");
        EvCheck(EvHex(ServerEventMessages.SyncProgress([(10, 5), (12, 6)])) == "020101" + EvLe32(2) + EvLe32(10) + EvLe32(5) + EvLe32(12) + EvLe32(6), "sync progress");
        EvCheck(EvHex(ServerEventMessages.RewardProgress([(11, 100, 50)])) == "09" + EvLe32(1) + EvLe32(11) + EvLe32(100) + EvLe32(50), "reward progress");

        // 0x3CF1: the count only with type 2; a finished target skips the message.
        HashSet<uint> finished = [9];
        Msg m1 = new Msg(ShardOpcodes.ServerEventDetecting).WriteUInt32(500).WriteByte(1).WriteUInt32(7).WriteUInt32(99);
        EvCheck(ServerEventMessages.ReadDetecting(m1, finished, out ServerEventDetecting d1) &&
                d1 == new ServerEventDetecting(500, 1, 7, 1) && m1.ReadUInt32() == 99, "detecting type 1: count 1, rest unread");
        Msg m2 = new Msg(ShardOpcodes.ServerEventDetecting).WriteUInt32(500).WriteByte(2).WriteUInt32(0).WriteUInt32(3);
        EvCheck(ServerEventMessages.ReadDetecting(m2, finished, out ServerEventDetecting d2) && d2.Count == 3, "detecting type 2: count read");
        Msg m3 = new Msg(ShardOpcodes.ServerEventDetecting).WriteUInt32(9).WriteByte(2).WriteUInt32(0).WriteUInt32(3);
        EvCheck(!ServerEventMessages.ReadDetecting(m3, finished, out _) && m3.ReadPos == m3.WritePos, "finished target skipped");
    }

    // ---- scope ----------------------------------------------------------------------------------

    private static readonly DateTime EvLocal = new(2026, 6, 1, 12, 0, 0);
    private const long EvT0 = 1_000_000;

    private static DBCell EvI(long n) => new() { Int = n };
    private static DBCell EvS(string s) => new() { Text = s };
    private static DBCell EvTs(DateTime t) => new() { Time = DBTimestamp.FromDateTime(t) };

    // Service, ID, b08, dw0C, str10, begin, end, b4C, b4D, w4E, (dropped), b50, dw54, b58.
    private static DBRow EvEventRow(int nID, int nB08, int nTarget, DateTime begin, DateTime end, int nB4C, int nB4D, int nW4E,
                                    int nB50, int nDw54, int nB58) =>
        DBRow.FromValues(EvI(1), EvI(nID), EvI(nB08), EvI(nTarget), EvS("EV"), EvTs(begin), EvTs(end), EvI(nB4C), EvI(nB4D), EvI(nW4E),
                         EvI(0), EvI(nB50), EvI(nDw54), EvI(nB58));

    private static RefTableEntry EvEntry(RefTableSlot slot, params DBRow[] rows)
    {
        DBTable table = new();
        EvCheck(table.Open(RefTables.Get(slot)!, null), "open " + slot);
        return new RefTableEntry(table, rows);
    }

    // Event 10: target 500 (kill monster), step 2, completion right away, progress event.
    // Event 11: target event 10 (event completion), fixed condition, reward to everybody after 30 s
    //           (exp-up reward 100 for 60 s, spawn reward 101 ignored).
    // Event 12: begins in an hour.
    private static ReferenceData EvRefData()
    {
        ReferenceData data = new() { LocalNow = () => EvLocal };
        DateTime begin = EvLocal.AddDays(-10), end = EvLocal.AddDays(1);
        List<RefTableEntry?> tables = [.. new RefTableEntry?[RefTables.SlotCount]];
        tables[(int)RefTableSlot.ServerEvent] = EvEntry(RefTableSlot.ServerEvent,
            EvEventRow(10, 0, 500, begin, end, 1, 0, 2, 0, 0, 1),
            EvEventRow(11, 1, 10, begin, end, 2, 1, 0, 1, 30, 1),
            EvEventRow(12, 1, 600, EvLocal.AddHours(1), end, 1, 0, 0, 0, 0, 1));
        tables[(int)RefTableSlot.ServerEventReward] = EvEntry(RefTableSlot.ServerEventReward,
            DBRow.FromValues(EvI(1), EvI(100), EvI(11), EvI(0), EvI(0), EvI(RefServerEventReward.TypeExpUpForPlayers), EvI(0)),
            DBRow.FromValues(EvI(1), EvI(101), EvI(11), EvI(0), EvI(0), EvI(RefServerEventReward.TypeSpawnMonster), EvI(0)));
        tables[(int)RefTableSlot.ServerEventReward_ExpUPForPlayers] = EvEntry(RefTableSlot.ServerEventReward_ExpUPForPlayers,
            DBRow.FromValues(EvI(100), EvI(60), EvI(50), EvI(50)));
        tables[(int)RefTableSlot.ServerEventReward_SpawnMonster] = EvEntry(RefTableSlot.ServerEventReward_SpawnMonster,
            DBRow.FromValues(EvI(101), EvI(1), new DBCell { Real = 0 }, new DBCell { Real = 0 }, new DBCell { Real = 0 }));
        EvCheck(data.BuildAllTables(tables), "reference data");
        return data;
    }

    private sealed class EvScope : IDisposable
    {
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;

        public readonly List<string> Asserts = [];
        public readonly List<Msg> Sent = [];
        public readonly List<AdminQueryJob> Jobs = [];
        public readonly ShardServices Services;
        public long Now = EvT0;

        public EvScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
            EvCheck(db.RegisterInstanceTables(), "register the instance tables");
            Services = new ShardServices(db, EvRefData());
            _ = new ShardMainProcess(Services);
            Mgr.SentMessages = Sent.Add;
            Mgr.PostJob = job => { Jobs.Add(job); return true; };
            Mgr.Now = () => Now;
            Mgr.LocalNow = () => EvLocal;
        }

        public ServerEventManager Mgr => Services.ServerEvents;

        public void Dispose() => ServerCommonDiagnostics.AssertHandler = _oldAssert;

        public InstanceServerEvent Record(int nID, int nCompletion, int nCondition, int nProgress)
        {
            InstanceServerEvent record = Services.Db.GetTable(ShardTableSlot.ServerEvent)!.CreateRecord<InstanceServerEvent>();
            record.ID = nID;
            record.CompletionValue = nCompletion;
            record.AchievementCondition = nCondition;
            record.ProgressCount = nProgress;
            return record;
        }

        // The statements of the jobs posted since the last call.
        public List<string> TakeQueries()
        {
            List<string> list = [];
            foreach (AdminQueryJob job in Jobs)
                list.Add(job switch { ServerEventQuery q => q.Query, ServerEventLogQuery l => l.Query, _ => "?" });
            Jobs.Clear();
            return list;
        }

        public List<string> TakeSent()
        {
            List<string> list = [.. Sent.Select(EvHex)];
            Sent.Clear();
            return list;
        }
    }

    private static Msg EvDetect(uint dwTarget, byte byType, uint dwJID, uint dwCount)
    {
        Msg msg = new Msg(ShardOpcodes.ServerEventDetecting).WriteUInt32(dwTarget).WriteByte(byType).WriteUInt32(dwJID);
        if (byType == 2)
            msg.WriteUInt32(dwCount);
        return msg;
    }

    // ---- delayed jobs ---------------------------------------------------------------------------

    private static void EvDelayJobOrder()
    {
        using EvScope scope = new();
        ServerEventManager mgr = scope.Mgr;
        mgr.AppendDelayJobForRollbackReward(1, 50, 501, false);
        mgr.AppendDelayJobForRollbackReward(1, 10, 502, false);
        mgr.AppendDelayJobForRollbackReward(1, 30, 503, false);
        mgr.AppendDelayJobForRollbackReward(1, 10, 504, false);
        mgr.AppendDelayJobForRollbackReward(1, -5, 505, true);
        EvCheck(mgr.DelayJobCount == 4 && mgr.PendingDelayJobCount == 1, "pending job waits outside the heap");
        string order = string.Join(",", mgr.DelayJobsInOrder().Select(j => ((ServerEventRollbackRewardJob)j).RewardID));
        EvCheck(order == "502,504,503,501", "earliest deadline first, ties in insertion order (SM-137): " + order);
        ServerEventDelayJob first = mgr.DelayJobsInOrder().First();
        EvCheck(!first.IsDue(EvT0 + 9) && first.IsDue(EvT0 + 10) && first.Deadline == EvT0 + 10, "due at start + delay");

        // A run at T0+30: the jobs of 10 and 30 s run (unknown rewards: logged failures), 50 s waits,
        // then the pending job joins the heap.
        scope.Now = EvT0 + 30;
        mgr.Run();
        EvCheck(mgr.DelayJobCount == 2 && mgr.PendingDelayJobCount == 0, "three ran, pending flushed: " + mgr.DelayJobCount);
        EvCheck(string.Join(",", mgr.DelayJobsInOrder().Select(j => ((ServerEventRollbackRewardJob)j).RewardID)) == "505,501", "flushed job due at once first");
        EvCheck(scope.Sent.Count == 0, "unknown rewards send nothing");
    }

    // ---- state machine --------------------------------------------------------------------------

    private static void EvStateMachine()
    {
        using EvScope scope = new();
        ServerEventManager mgr = scope.Mgr;
        User user = new(scope.Services) { State = UserStates.InGame };
        user.LoginInfo.JID = 7;
        user.LoginInfo.CharName = "Hero";
        user.GameWorld.RegionID = 0x62A8;
        user.GameWorld.X = 1.5f;
        user.GameWorld.Y = 2f;
        user.GameWorld.Z = -3.254f;
        scope.Services.Users.AddUserForTest(user);

        // Loading: 13 has no reference (freed), 12 waits for its begin, 10 and 11 run.
        List<InstanceServerEvent> rows = [scope.Record(10, 0, 3, 0), scope.Record(13, 0, 0, 0), scope.Record(11, 0, 1, 0), scope.Record(12, 0, 300, 0)];
        EvCheck(mgr.LoadServerEvents(rows), "load");
        EvCheck(string.Join(",", mgr.Events.Keys) == "10,11", "running events");
        EvCheck(mgr.GetDetectingEvents(500).SequenceEqual([10u]) && mgr.GetDetectingEvents(10).SequenceEqual([11u]), "detecting targets");
        EvCheck(mgr.DelayJobCount == 3, "wait job of 12 and the end jobs of 10 and 11");
        EvCheck(string.Join(",", mgr.DelayJobsInOrder().Select(j => j.Type + ":" + j.ServerEventID + ":" + (j.Deadline - EvT0))) ==
                "4:12:3600,3:10:86400,3:11:86400", "job order: begin of 12, ends in load order");
        List<string> queries = scope.TakeQueries();
        EvCheck(queries.Count == 2 &&
                queries[0] == "INSERT _LogServerEvent VALUES( GetDate(), 10, 1, 'Detecting[500]_KillMonster CompletionValue[0] AchievementCondition[3] ProgressCount[0]' )" &&
                queries[1] == "INSERT _LogServerEvent VALUES( GetDate(), 11, 1, 'Detecting[10]_EventCompletion CompletionValue[0] AchievementCondition[1] ProgressCount[0]' )",
                "detecting log rows: " + string.Join(" | ", queries));
        EvCheck(!mgr.LoadServerEvents(), "a second load fails (already loaded)");
        scope.Asserts.Clear();

        // Two kills of target 500: progress 2 of 3, nothing else.
        mgr.OnDetectingNotify(EvDetect(500, 1, 7, 0));
        mgr.OnDetectingNotify(EvDetect(500, 2, 7, 5));
        mgr.OnDetectingNotify(EvDetect(500, 1, 7, 0));
        ServerEvent ev10 = mgr.FindServerEvent(10)!;
        EvCheck(ev10.GetProgressCount() == 2 && scope.Sent.Count == 0 && scope.Jobs.Count == 0, "progress below the condition (type 2 ignored by a kill event)");
        EvCheck(ev10.IsDirty(), "dirty after progress");

        // The third kill completes 10: condition 1 user * 2 + 100, update, completion message;
        // reward and detecting logs; 10 completes 11 (fixed condition, reward job after 30 s).
        mgr.OnDetectingNotify(EvDetect(500, 1, 7, 0));
        EvCheck(ev10.GetCompletionValue() == 1 && ev10.GetProgressCount() == 0 && ev10.GetAchievementCondition() == 102 && !ev10.IsDirty(), "10 completed");
        ServerEvent ev11 = mgr.FindServerEvent(11)!;
        EvCheck(ev11.GetCompletionValue() == 1 && ev11.GetProgressCount() == 0 && ev11.GetAchievementCondition() == 1, "11 completed by 10");
        queries = scope.TakeQueries();
        string[] expected =
        [
            "{?=CALL _UpdateServerEvent(10, 1, 102, 0)}",
            "INSERT _LogServerEvent VALUES( GetDate(), 10, 3, 'CharName[Hero] RegionXZ[168,98] Position[1.50, 2.00, -3.25]' )",
            "INSERT _LogServerEvent VALUES( GetDate(), 10, 1, 'Detecting[500]_KillMonster CompletionValue[1] AchievementCondition[102] ProgressCount[0]' )",
            "{?=CALL _UpdateServerEvent(11, 1, 1, 0)}",
            "INSERT _LogServerEvent VALUES( GetDate(), 11, 3, 'By ServerEvent[10]' )",
            "INSERT _LogServerEvent VALUES( GetDate(), 11, 1, 'Detecting[10]_EventCompletion CompletionValue[1] AchievementCondition[1] ProgressCount[0]' )",
        ];
        EvCheck(queries.SequenceEqual(expected), "completion jobs: " + string.Join(" | ", queries));
        EvCheck(scope.TakeSent().SequenceEqual(["03" + EvLe32(10) + "02" + EvLe32(102)]), "completion of 10 (11 waits for its reward job)");
        EvCheck(mgr.DelayJobCount == 4 && mgr.DelayJobsInOrder().First().Type == ServerEventDelayJobTypes.CompletionAndReward, "reward job of 11 first");

        // T0+30: the completion and reward of 11 to everybody; reward 100 granted (insert), its
        // rollback pending until the jobs ran.
        scope.Now = EvT0 + 30;
        mgr.Run();
        EvCheck(scope.TakeSent().SequenceEqual(["01" + EvLe32(11) + "01" + "01" + EvLe32(0)]), "completion and reward of 11");
        EvCheck(scope.TakeQueries().SequenceEqual(["{?=CALL _InsertServerEventReward(11, 100, 60)}"]), "reward insert");
        ServerEventReward reward = mgr.FindServerEventReward(100)!;
        EvCheck(reward.LastUpdate == EvT0 + 30 && reward.GetRemainRewardTime() == 60 && mgr.FindServerEventReward(101) == null, "reward 100 granted, spawn reward skipped");
        EvCheck(mgr.DelayJobCount == 4 && mgr.PendingDelayJobCount == 0, "rollback flushed into the heap");

        // T0+40: the remaining time sync (60 - 10).
        scope.Now = EvT0 + 40;
        mgr.SendRewardProgressSync();
        EvCheck(scope.TakeQueries().SequenceEqual(["{?=CALL _UpdateServerEventReward(11, 100, 50)}"]), "reward update");
        EvCheck(scope.TakeSent().SequenceEqual(["09" + EvLe32(1) + EvLe32(11) + EvLe32(100) + EvLe32(50)]), "reward progress");
        mgr.SendRewardListOnce();
        EvCheck(mgr.RewardListSent && scope.TakeSent().SequenceEqual(["07"]) && mgr.DelayJobCount == 5, "reward list once, with a rollback job");
        mgr.SendRewardListOnce();
        EvCheck(scope.Sent.Count == 0 && mgr.DelayJobCount == 5, "the reward list goes out once");

        // SyncData: one more kill dirties 10 (a progress event).
        mgr.OnDetectingNotify(EvDetect(500, 1, 7, 0));
        mgr.SyncData();
        EvCheck(scope.TakeQueries().SequenceEqual(["{?=CALL _UpdateServerEvent(10, 1, 102, 1)}"]), "sync update");
        EvCheck(scope.TakeSent().SequenceEqual(["020101" + EvLe32(1) + EvLe32(10) + EvLe32(1)]), "sync progress");
        mgr.SyncData();
        EvCheck(scope.Sent.Count == 0 && scope.Jobs.Count == 0, "nothing dirty");

        // T0+90: the rollback of reward 100 (delete, message); the rollback of the reward list
        // (remaining 50 from T0+40) at T0+90 finds no reward any more.
        scope.Now = EvT0 + 90;
        scope.Asserts.Clear();
        mgr.Run();
        EvCheck(scope.TakeQueries().SequenceEqual(["{?=CALL _DeleteServerEventReward(11, 100)}"]), "reward delete");
        EvCheck(scope.TakeSent().SequenceEqual(["04" + EvLe32(11) + EvLe32(100)]), "rollback message");
        EvCheck(mgr.Rewards.Count == 0 && !reward.InUse && reward.Record == null, "reward released");
        EvCheck(scope.Asserts.Count > 0, "the second rollback asserts (unknown reward)");

        // T0+3600: 12 begins (register with its condition, detecting log, end job pending).
        scope.Now = EvT0 + 3600;
        mgr.Run();
        EvCheck(scope.TakeSent().SequenceEqual(["05" + EvLe32(12) + "01" + EvLe32(300)]), "register of 12");
        EvCheck(scope.TakeQueries().Count == 1 && mgr.FindServerEvent(12) != null && mgr.DelayJobCount == 3, "12 running with its end job");

        // T0+86400: 10 and 11 end (12 ends one hour later).
        scope.Now = EvT0 + 86400;
        mgr.Run();
        EvCheck(scope.TakeSent().SequenceEqual(["06" + EvLe32(10) + "00" + EvLe32(500), "06" + EvLe32(11) + "01"]), "end messages");
        EvCheck(scope.TakeQueries().SequenceEqual(
        [
            "INSERT _LogServerEvent VALUES( GetDate(), 10, 2, 'CompletionValue[1] AchievementCondition[102] ProgressCount[1]' )",
            "{?=CALL _UpdateServerEvent(10, 1, 102, 1)}",
            "INSERT _LogServerEvent VALUES( GetDate(), 11, 2, 'CompletionValue[1] AchievementCondition[1] ProgressCount[0]' )",
            "{?=CALL _UpdateServerEvent(11, 1, 1, 0)}",
        ]), "end jobs");
        EvCheck(string.Join(",", mgr.Events.Keys) == "12" && mgr.FinishedTargets.Contains(500) && !mgr.FinishedTargets.Contains(10) && !ev10.InUse,
                "10 and 11 gone, target 500 finished");
        mgr.OnDetectingNotify(EvDetect(500, 1, 7, 0));
        EvCheck(scope.Sent.Count == 0 && scope.Jobs.Count == 0, "a finished target is ignored");
        ev10.Release();
        EvCheck(scope.Asserts.Contains("ServerEventPool_Release CServerEvent"), "double release asserts");

        // Rewards loaded from the DB: without reference freed, the others granted.
        using EvScope scope2 = new();
        DBTable rewardTable = scope2.Services.Db.GetTable(ShardTableSlot.ServerEventReward)!;
        InstanceServerEventReward r1 = rewardTable.CreateRecord<InstanceServerEventReward>();
        r1.ServerEventID = 11; r1.RewardID = 100; r1.RemainRewardTime = 20;
        InstanceServerEventReward r2 = rewardTable.CreateRecord<InstanceServerEventReward>();
        r2.ServerEventID = 11; r2.RewardID = 999; r2.RemainRewardTime = 20;
        EvCheck(scope2.Mgr.LoadServerEventRewards([r1, r2]) && scope2.Mgr.Rewards.Count == 1 && scope2.Mgr.FindServerEventReward(100)!.LastUpdate == 0,
                "loaded reward waits for the reward list");
        scope2.Mgr.SendRewardProgressSync();
        EvCheck(scope2.Sent.Count == 0 && scope2.Jobs.Count == 0, "no progress before the reward list");
        scope2.Mgr.SendRewardListOnce();
        EvCheck(scope2.Mgr.DelayJobsInOrder().Single().Deadline == EvT0 + 20, "rollback after the remaining time");
    }

    // ---- AQ jobs and SQL ------------------------------------------------------------------------

    private static void EvQueries()
    {
        using EvScope scope = new();
        static Msg Request(byte byLogType, string from, string to) =>
            new Msg(ShardOpcodes.AqServerEventLog) { SessionId = 5 }.WriteUInt32(77).WriteString("gm").WriteUInt32(40).WriteUInt32(10)
                .WriteByte(byLogType).WriteString(from).WriteString(to);

        ServerEventLogQuery job = AdminQueryJob.Create<ServerEventLogQuery>(scope.Services);
        EvCheck(job.ReadRequest(Request(1, "2026-01-01", "2026-02-01 o'clock"), 9), "log request read");
        EvCheck(job.Mode == ServerEventLogQuery.ModeSelect && job.RequestID == 77 && job.Operator == "gm" && job.Desc == " [ServerEvent] (Completion)", "log request fields");
        EvCheck(job.Query == "SELECT TOP 50 ID, EventTime, ServerEventID, LogType, strDesc FROM _LogServerEvent WITH (NOLOCK) " +
                "\t\t\t\t\t\t\t\t\t\t\t\t   WHERE ID > 40 AND ServerEventID = 10 AND ( EventTime >= '2026-01-01' AND EventTime <= '2026-02-01 o''clock' )" +
                "AND LogType = 3 ORDER BY EVENTTIME", "log select: " + job.Query);
        EvCheck(ServerEventLogQuery.BuildLogTypeFilter(0) == "AND LogType IN (1,2) ORDER BY EVENTTIME" &&
                ServerEventLogQuery.BuildLogTypeFilter(2) == "AND LogType = 4 ORDER BY EVENTTIME" &&
                ServerEventLogQuery.BuildLogTypeFilter(0xFF) == "AND ( LogType >= 1 AND LogType <= 4 ) ORDER BY EVENTTIME", "log type filters");
        EvCheck(ServerEventLogQuery.BuildDescription(0) == " [ServerEvent] (Start and End)" && ServerEventLogQuery.BuildDescription(2) == " [ServerEvent] (Reward)" &&
                ServerEventLogQuery.BuildDescription(0xFF) == " [ServerEvent] (All)" && ServerEventLogQuery.BuildDescription(5) == " [ServerEvent] (INVALID!!!)", "descriptions");

        ServerEventLogQuery shortJob = AdminQueryJob.Create<ServerEventLogQuery>(scope.Services);
        EvCheck(!shortJob.ReadRequest(new Msg(1) { SessionId = 5 }.WriteUInt32(77).WriteString("gm").WriteUInt32(40), 9) &&
                shortJob.Result == AdminQueryResults.Injection, "short request: result 5");
        ServerEventLogQuery noRelay = AdminQueryJob.Create<ServerEventLogQuery>(scope.Services);
        EvCheck(!noRelay.ReadRequest(Request(0, "a", "b"), 0) && noRelay.Result == AdminQueryResults.NoRelay, "no relay: result 9");
        ServerEventLogQuery longJob = AdminQueryJob.Create<ServerEventLogQuery>(scope.Services);
        EvCheck(!longJob.ReadRequest(Request(0, new string('1', 0xC00), "b"), 9), "a statement longer than the buffer fails");

        // The failure answer of a select: {description, 2, result}; an insert answers nothing.
        List<MassiveMsg> answers = [];
        job.ResponseSink = answers.Add;
        job.Result = AdminQueryResults.NoRow;
        job.BeginResponse(ShardOpcodes.AqServerEventLogAck);
        job.Response!.WriteString(job.Desc);
        job.OnFail();
        EvCheck(answers.Count == 1 && answers[0].Opcode == 0x8018, "select failure answered with 0x8018");

        // The insert of a log row: connection 5 of the log session, no return value.
        ServerEventLogQuery insert = AdminQueryJob.Create<ServerEventLogQuery>(scope.Services);
        insert.ResponseSink = answers.Add;
        EvCheck(insert.PrepareInsert("By ServerEvent[10]", 3, 11) && insert.Mode == ServerEventLogQuery.ModeInsert && insert.InsertLogType == 3, "insert prepared");
        EvCheck(insert.Query == "INSERT _LogServerEvent VALUES( GetDate(), 11, 3, 'By ServerEvent[10]' )", "insert text");
        List<(int Conn, string Sql)> executed = [];
        (int, long) answer = (0, 0);
        scope.Mgr.ExecHook = (nConn, sql) => { executed.Add((nConn, sql)); return answer; };
        EvCheck(insert.Execute() && executed.Single().Conn == 5 && insert.OnComplete() && insert.OnFail() && answers.Count == 1, "insert runs on connection 5, no answer");
        answer = (-1, 0);
        scope.Asserts.Clear();
        EvCheck(!insert.Execute() && scope.Asserts.Count == 1, "failed insert asserts");

        // AQ_ServerEvent: the statements and the return values.
        EvCheck(ServerEventQuery.BuildUpdateQuery(10, 1, 102, 3) == "{?=CALL _UpdateServerEvent(10, 1, 102, 3)}", "update text");
        EvCheck(ServerEventQuery.BuildInsertRewardQuery(11, 100, 60) == "{?=CALL _InsertServerEventReward(11, 100, 60)}", "insert reward text");
        EvCheck(ServerEventQuery.BuildDeleteRewardQuery(11, 100) == "{?=CALL _DeleteServerEventReward(11, 100)}", "delete reward text");
        EvCheck(ServerEventQuery.BuildUpdateRewardQuery(11, 100, 50) == "{?=CALL _UpdateServerEventReward(11, 100, 50)}", "update reward text");
        ServerEvent ev = new(scope.Mgr);
        EvCheck(ev.Attach(scope.Services.RefData.FindServerEvent(10), scope.Record(10, 4, 102, 7)), "attach");
        EvCheck(!ev.Attach(scope.Services.RefData.FindServerEvent(10), scope.Record(10, 0, 0, 0)), "attach once");
        ServerEventQuery update = AdminQueryJob.Create<ServerEventQuery>(scope.Services);
        EvCheck(update.InitUpdate(ev) && update.Query == "{?=CALL _UpdateServerEvent(10, 4, 102, 7)}" && update.EventType == 1, "update job");
        executed.Clear();
        foreach (((int Ret, long Value) ans, bool bOk) in new[] { ((0, 5L), true), ((1, 0L), true), ((0, -1000L), false), ((0, -1001L), false), ((0, -5L), true), ((-1, 0L), false) })
        {
            answer = ans;
            EvCheck(update.Execute() == bOk, $"update result {ans}");
        }
        EvCheck(executed.All(e => e.Conn == 0 && e.Sql == update.Query), "update on connection 0");
        EvCheck(update.OnComplete() && update.OnFail() && answers.Count == 1, "no answer");

        ServerEventReward reward = scope.Mgr.AllocNewServerEventReward(11, 100, 60)!;
        ServerEventQuery insReward = AdminQueryJob.Create<ServerEventQuery>(scope.Services);
        EvCheck(insReward.InitReward(reward, ServerEventQuery.TypeInsertReward) && insReward.Query == "{?=CALL _InsertServerEventReward(11, 100, 60)}", "insert reward job");
        ServerEventReward spawn = scope.Mgr.AllocNewServerEventReward(11, 101, 0)!;
        scope.Asserts.Clear();
        EvCheck(!AdminQueryJob.Create<ServerEventQuery>(scope.Services).InitReward(spawn, ServerEventQuery.TypeInsertReward) && scope.Asserts.Count == 1,
                "a spawn reward cannot be inserted");
        EvCheck(!AdminQueryJob.Create<ServerEventQuery>(scope.Services).InitReward(reward, 7), "unknown kind");
        EvCheck(scope.Mgr.AllocNewServerEventReward(11, 555, 0) == null, "unknown reward");

        // The log texts.
        EvCheck(ShardLogJobs.ServerEventDetectingText(500, 3, 1, 2, 3) == "Detecting[500]_ CompletionValue[1] AchievementCondition[2] ProgressCount[3]", "detecting text, other kind");
        EvCheck(ShardLogJobs.ServerEventRewardCharText("A", 0x0102, -0.25f, 10f, 1234.5f) == "CharName[A] RegionXZ[2,1] Position[-0.25, 10.00, 1234.50]", "reward text");
    }
}
