using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Admin;
using OpenVSRO.ShardManager.Maintenance;

namespace OpenVSRO.Tests;

// The shard maintainer, the one-by-one processor and the integration rename job (wave 3e).
internal static partial class ShardManagerAdminTests
{
    // The maintainer's statements without a DB: every statement recorded, the answers given.
    private sealed class MntSql : ShardMaintainer.MaintainerSql
    {
        public readonly List<string> Statements = [];
        public readonly List<(int CharID, int JID, byte Event, int Data)> Logs = [];
        public Func<string, (int Ret, long Value)> Answer = _ => (0, 0);

        public override string SelectCharName(ShardDb db, int nCharID) => $"char{nCharID}";

        public override int ExecReturn(ShardDb db, int nConn, string sql, out long value)
        {
            Statements.Add(sql);
            (int nRet, value) = Answer(sql);
            return nRet;
        }

        public override void AddLogChar(ShardDb db, int nCharID, int nJID, byte byEventID, int nData) =>
            Logs.Add((nCharID, nJID, byEventID, nData));
    }

    private static InstanceDeletedChar MntRecord(AdmScope scope, int nCharID, int nJID, DateTime deleted)
    {
        InstanceDeletedChar record = scope.Services.Db.GetTable(ShardTableSlot.DeletedChar)!.CreateRecord<InstanceDeletedChar>();
        record.CharID = nCharID;
        record.UserJID = nJID;
        record.DeletedDate = DBTimestamp.FromDateTime(deleted);
        return record;
    }

    /// <summary>The maintainer: the buckets by the time left, the permanent deletion and the 0x380E answers.</summary>
    public static void MaintainerDeletion()
    {
        using AdmScope scope = new();
        DateTime now = new(2026, 12, 19, 12, 0, 0);
        Check(ShardMaintainer.ClassifyRemainTime(now, now - TimeSpan.FromDays(7)) == -1, "due now");
        Check(ShardMaintainer.ClassifyRemainTime(now, now - TimeSpan.FromDays(8)) == -1, "overdue");
        Check(ShardMaintainer.ClassifyRemainTime(now, now - TimeSpan.FromDays(7) + TimeSpan.FromMinutes(30)) == ShardMaintainer.BucketHour, "hour");
        Check(ShardMaintainer.ClassifyRemainTime(now, now - TimeSpan.FromDays(7) + TimeSpan.FromMinutes(60)) == ShardMaintainer.BucketHour, "60 min");
        Check(ShardMaintainer.ClassifyRemainTime(now, now - TimeSpan.FromDays(7) + TimeSpan.FromMinutes(61)) == ShardMaintainer.BucketDay, "61 min");
        Check(ShardMaintainer.ClassifyRemainTime(now, now - TimeSpan.FromDays(6) + TimeSpan.FromMinutes(30)) == ShardMaintainer.BucketDay, "24.5 h is 24 whole hours");
        Check(ShardMaintainer.ClassifyRemainTime(now, now - TimeSpan.FromDays(5)) == ShardMaintainer.BucketLater, "two days");

        ShardMaintainer maintainer = scope.Services.Maintainer;
        MntSql sql = new();
        sql.Answer = s => s.Contains("_DeleteCharPermanently (12)") ? (0, -3) : (0, 44);
        List<Msg> answers = [];
        maintainer.Sql = sql;
        maintainer.AnswerSink = answers.Add;
        DateTime clock = now;
        maintainer.Clock = () => clock;

        // Loaded: 11 and 12 due (12 fails), 13 within the hour, 14 within the day, 15 later.
        maintainer.AddLoadedRecords([
            MntRecord(scope, 11, 101, now - TimeSpan.FromDays(8)),
            MntRecord(scope, 12, 102, now - TimeSpan.FromDays(7)),
            MntRecord(scope, 13, 103, now - TimeSpan.FromDays(7) + TimeSpan.FromMinutes(10)),
            MntRecord(scope, 14, 104, now - TimeSpan.FromDays(7) + TimeSpan.FromHours(5)),
            MntRecord(scope, 15, 105, now - TimeSpan.FromDays(4)),
        ]);
        Check(sql.Statements.Count == 2 && sql.Statements[0] == "{?=CALL _DeleteCharPermanently (11)}", "permanent deletions");
        Check(answers.Count == 1 && AdmHex(answers[0]) == AdmLe16(1) + AdmLe32(101) + AdmLe32(11) + AdmLe32(44) + AdmStr("char11"), "deleted answer");
        Check(sql.Logs.Count == 1 && sql.Logs[0] == (11, 101, (byte)3, 11), "deletion log");
        Check(maintainer.GetBucketCharIDs(ShardMaintainer.BucketHour).SequenceEqual([13]) &&
              maintainer.GetBucketCharIDs(ShardMaintainer.BucketDay).SequenceEqual([14]) &&
              maintainer.GetBucketCharIDs(ShardMaintainer.BucketLater).SequenceEqual([15]), "buckets");

        // The minute check deletes 13 once due; the hour check moves 14, the day check 15.
        clock = now + TimeSpan.FromMinutes(5);
        maintainer.ProcessExpiredBucket();
        Check(answers.Count == 1, "13 not due yet");
        clock = now + TimeSpan.FromMinutes(10);
        maintainer.ProcessExpiredBucket();
        Check(answers.Count == 2 && maintainer.GetBucketCharIDs(ShardMaintainer.BucketHour).Count == 0, "13 deleted");
        clock = now + TimeSpan.FromHours(4) + TimeSpan.FromMinutes(1);
        maintainer.RebucketDayMap();
        Check(maintainer.GetBucketCharIDs(ShardMaintainer.BucketHour).SequenceEqual([14]), "14 moved to the hour");
        clock = now + TimeSpan.FromDays(2) + TimeSpan.FromHours(1);
        maintainer.RebucketHourMap();
        Check(maintainer.GetBucketCharIDs(ShardMaintainer.BucketDay).SequenceEqual([15]), "15 moved to the day");

        // 0x380E 4: a deleted character goes to the later bucket; 0x380E 2 restores it.
        answers.Clear();
        sql.Statements.Clear();
        sql.Logs.Clear();
        Msg deleted = new Msg(0x380E) { Attachment = MntRecord(scope, 20, 200, clock) }.WriteUInt16(4);
        maintainer.OnMsg_380E(deleted);
        Check(maintainer.GetBucketCharIDs(ShardMaintainer.BucketLater).SequenceEqual([20]), "temporarily deleted");
        sql.Answer = _ => (0, 1);
        maintainer.OnMsg_380E(new Msg(0x380E).WriteUInt16(2).WriteUInt32(200).WriteUInt32(20).WriteUInt32(77));
        Check(sql.Statements.SequenceEqual(["{?=CALL _ReviveChar (20)}"]) && sql.Logs[0] == (20, 200, (byte)7, 77), "revive statement and log");
        Check(maintainer.GetBucketCharIDs(ShardMaintainer.BucketLater).Count == 0, "revived out of its bucket");
        Check(AdmHex(answers[0]) == AdmLe16(3) + AdmLe32(200) + AdmLe32(20) + "01", "revive answer");
        sql.Answer = _ => (0, 0);
        maintainer.OnMsg_380E(new Msg(0x380E).WriteUInt16(2).WriteUInt32(200).WriteUInt32(21).WriteUInt32(0));
        Check(AdmHex(answers[1]) == AdmLe16(3) + AdmLe32(200) + AdmLe32(21) + "02" + AdmLe16(0x402), "revive failure answer");
        sql.Answer = _ => (-1, 5);
        maintainer.OnMsg_380E(new Msg(0x380E).WriteUInt16(2).WriteUInt32(1).WriteUInt32(2).WriteUInt32(0));
        Check(AdmHex(answers[2]).EndsWith("02" + AdmLe16(0x402), StringComparison.Ordinal), "failed statement");
        Check(ShardMaintainer.GetRemainUntilPermanentDelete(now, now) == TimeSpan.FromDays(7), "remain");
    }

    /// <summary>The one-by-one processor: registration, one job at a time, results, cancels, relay failures and timeouts.</summary>
    public static void OneByOneQueue()
    {
        using AdmScope scope = new();
        OneByOneProcessor processor = scope.Services.OneByOne;
        long clock = 1000;
        processor.ClockMs = () => clock;
        processor.SelfDivision = () => 1;
        List<(Msg Msg, uint Ticket)> relays = [];
        bool bRelayOk = true;
        processor.RelaySink = (msg, ticket) => { relays.Add((msg, ticket)); return bRelayOk; };

        static Msg Request(byte byOp, uint dwSession, uint dw1, uint dw2) =>
            new Msg(0x791F).WriteUInt32(1).WriteByte(byOp).WriteUInt32(dwSession).WriteUInt32(dw1).WriteUInt32(dw2).WriteByte(9).WriteByte(byOp);
        static Msg Result(uint dwSession, uint dw1, uint dw2) =>
            new Msg(0xB91F) { SessionId = dwSession }.WriteUInt32(1).WriteByte(0xA0).WriteUInt32(dw1).WriteUInt32(dw2);

        processor.OnMsg_791F(Request(0, 5, 1, 2));
        processor.OnMsg_791F(Request(0, 6, 3, 4));
        processor.OnMsg_791F(Request(0, 7, 1, 2));
        Check(processor.Jobs.Count == 2 && processor.Pending.SequenceEqual([0x0000000200000001UL, 0x0000000400000003UL]), "registered, repeated key ignored");

        processor.Tick();
        Check(processor.Busy && relays.Count == 1 && relays[0].Ticket == 1 && processor.SilkRelayTicket == 1, "first started");
        Check(AdmHex(relays[0].Msg) == AdmLe32(1) + AdmLe16(0) + AdmLe32(5) + AdmLe32(1) + AdmLe32(2) + "09" + "00", "0x631A");
        processor.Tick();
        Check(relays.Count == 1, "one at a time");

        processor.OnMsg_B91F(Result(6, 1, 2));
        Check(processor.Busy, "result of another session ignored");
        processor.OnMsg_B91F(Result(5, 1, 2));
        Check(!processor.Busy && processor.Jobs.Count == 1 && processor.SilkRelayTicket == 0, "first completed");

        // The second: a failed relay of an old ticket is ignored, of the running one ends the job.
        processor.Tick();
        Check(relays.Count == 2 && relays[1].Ticket == 2, "second started");
        processor.NotifyRelayFailure(1);
        processor.CheckJobTimeouts();
        Check(processor.Busy, "old ticket");
        processor.NotifyRelayFailure(2);
        processor.CheckJobTimeouts();
        Check(!processor.Busy && processor.Jobs.Count == 0, "relay failure completes");

        // Cancels: a queued job of the session leaves the queue; another session's cancel is ignored.
        processor.OnMsg_791F(Request(0, 8, 10, 0));
        processor.OnMsg_791F(Request(0xFF, 9, 10, 0));
        Check(processor.Jobs.Count == 1, "cancel of another session");
        processor.OnMsg_791F(Request(0xFF, 8, 10, 0));
        Check(processor.Jobs.Count == 0 && processor.Pending.Count == 0, "cancelled");

        // Timeout after 60 s; a relay that cannot be sent completes without a queue.
        processor.OnMsg_791F(Request(0, 8, 11, 0));
        processor.Tick();
        clock += 60001;
        processor.CheckJobTimeouts();
        Check(!processor.Busy && processor.Jobs.Count == 0, "timed out");
        bRelayOk = false;
        processor.OnMsg_791F(Request(0, 8, 12, 0));
        processor.Tick();
        Check(!processor.Busy && processor.Jobs.Count == 0, "relay not sent");
        Check(AdmHex(OneByOneProcessor.BuildRelayFailedResult(8, 12)) == AdmLe32(1) + "A1" + AdmLe32(12) + AdmLe32(0), "relay failed result");
        Check(OneByOneProcessor.IsSelfDivisionInGroup3(27) && !OneByOneProcessor.IsSelfDivisionInGroup3(1), "group 3");

        // Group 3: no relay.
        processor.SelfDivision = () => 5;
        int nRelays = relays.Count;
        processor.OnMsg_791F(Request(0, 8, 13, 0));
        processor.Tick();
        Check(relays.Count == nRelays && processor.Jobs.Count == 0, "group 3 skips the relay");
    }

    /// <summary>AQ_CharDataEditor2: the rename statements and the result of Execute.</summary>
    public static void IntegrationRenameJob()
    {
        using AdmScope scope = new();
        Check(CharRenameJob.BuildQuery(1, 42, "new", "old") == "{?=CALL _RenameCharNameByID (42,'new')}", "char rename");
        Check(CharRenameJob.BuildQuery(2, 3, "new", "old") == "{?=CALL _RenameGuildName ('old','new')}", "guild rename");
        CharRenameJob job = CharRenameJob.Create(scope.Services);
        Check(job.Init("new", new Msg(0x7450) { SessionId = 9 }, 100, 1, 42, "old") && job.SessionID == 9 && job.Param == 100 &&
              job.CharID == 42, "init");
        job.SqlSink = _ => (0, 0);
        Check(job.Execute(), "renamed");
        job.SqlSink = _ => (1, -1);
        Check(!job.Execute(), "negative return");
        job.SqlSink = _ => (-2, 1);
        Check(!job.Execute(), "failed statement");
        job.ReturnToPool();
        Check(job.Type == 0xFF && job.Query.Length == 0, "released");
        CharRenameJob bad = CharRenameJob.Create(scope.Services);
        Check(!bad.Init("x", new Msg(0x7450), 1, 3, 1, "y") && scope.Asserts.Count == 1, "unknown type");
    }
}
