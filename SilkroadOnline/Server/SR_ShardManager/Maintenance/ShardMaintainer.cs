using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Maintenance;

/// <summary>
/// The deleted characters and their permanent deletion (CShardMaintainer, ShardMaintainer.cpp;
/// task 0x0100000C, g_pShardMaintainer). A temporarily deleted character is deleted for good 7
/// days after its deletion and can be restored before. The main process pushes 0x380E
/// {WORD type, ...} into its queue (type 4: a deleted character, the _DeletedChar record in
/// <see cref="Msg.Attachment"/>; type 2: a restore {JID, CharID, DWORD}); the maintainer answers
/// the main process with 0x380E type 1 (deleted for good) and type 3 (the restore result).
/// The entries wait in three buckets by the time left: within the hour (checked every minute),
/// within the day (moved to the hour bucket every hour) and later (moved every day).
/// </summary>
public sealed class ShardMaintainer : ServerProcessBase
{
    /// <summary>The time a deleted character is kept (7 days).</summary>
    public static readonly TimeSpan KeepTime = TimeSpan.FromDays(7);

    /// <summary>The 0x380E types of the maintainer.</summary>
    public static class Types
    {
        /// <summary>Answer: a character was deleted for good {JID, CharID, error code, name}.</summary>
        public const ushort NotifyDeleted = 1;
        /// <summary>Request: restore {JID, CharID, DWORD data}.</summary>
        public const ushort Revive = 2;
        /// <summary>Answer: the restore result {JID, CharID, BYTE 1 | BYTE 2 WORD code}.</summary>
        public const ushort NotifyRevived = 3;
        /// <summary>Request: a temporarily deleted character (the record attached).</summary>
        public const ushort DeletedTemp = 4;
    }

    /// <summary>REVIVE_RESULT_OK.</summary>
    public const ushort ReviveResultOk = 0x401;
    /// <summary>REVIVE_RESULT_FAILED.</summary>
    public const ushort ReviveResultFailed = 0x402;

    /// <summary>The bucket of the entries due within the hour (DELETE_BUCKET_HOUR).</summary>
    public const int BucketHour = 0;
    /// <summary>The bucket of the entries due within the day (DELETE_BUCKET_DAY).</summary>
    public const int BucketDay = 1;
    /// <summary>The bucket of the later entries (DELETE_BUCKET_LATER).</summary>
    public const int BucketLater = 2;
    private const int BucketCount = 3;

    // The schedule of LoadDeletedChars (m_Schedule): process timers.
    private const byte TimerExpired = 2;
    private const byte TimerDay = 3;
    private const byte TimerLater = 4;

    private readonly ShardServices _services;
    // The buckets (std::map by CharID: the deletion order follows the CharIDs).
    private readonly SortedDictionary<int, DeletedChar>[] _buckets = [new(), new(), new()];
    private readonly List<DeletedChar> _deleteList = [];
    // Not in the original: LoadDeletedChars runs on the overlap task while the maintainer's thread
    // may already handle messages; the buckets are guarded.
    private readonly Lock _lock = new();

    /// <summary>The maintainer of the shard (CShardMaintainer::ctor 0x430d40); the 1 s tick of the process drives its schedule.</summary>
    public ShardMaintainer(ShardServices services)
    {
        _services = services;
        UseTimer = true;
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => _services;

    /// <summary>The statements of the maintainer (replaceable in tests).</summary>
    internal MaintainerSql Sql { get; set; } = new();

    /// <summary>Not in the original: the clock of the maintainer (CDateTime::GetCurrent; tests set it).</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    /// <summary>Not in the original: the answers to the main process go here instead of its queue (tests).</summary>
    internal Action<Msg>? AnswerSink { get; set; }

    /// <summary>m_dtNow: the time of the last check (whole seconds).</summary>
    public DateTime Now { get; private set; }

    protected override string RuntimeClassName => "CShardMaintainer";

    /// <summary>A temporarily deleted character waiting for its permanent deletion (DeletedChar, 0x48 bytes).</summary>
    public sealed class DeletedChar
    {
        /// <summary>pRecord: the _DeletedChar row.</summary>
        public InstanceDeletedChar? Record { get; private set; }
        /// <summary>dtDeleted: the deletion time (seconds).</summary>
        public DateTime Deleted { get; private set; }
        /// <summary>strCharName: set by DeleteCharPermanently.</summary>
        public string CharName { get; set; } = string.Empty;

        /// <summary>DeletedChar_GetKey18 (0x430cc0): 0 without record.</summary>
        public int CharID => Record?.CharID ?? 0;
        /// <summary>DeletedChar_GetField1C (0x430cb0): 0 without record.</summary>
        public int JID => Record?.UserJID ?? 0;

        /// <summary>DeletedCharEntry_SetRecord (0x430c20): the record (asserted) and its deletion time.</summary>
        public void SetRecord(InstanceDeletedChar? record)
        {
            if (record == null)
            {
                Diagnostics.AssertFail("DeletedChar::SetRecord: no record");
                return;
            }
            Record = record;
            Deleted = ToDateTime(record.DeletedDate);
        }

        /// <summary>DeletedCharEntry_ReleaseRecord (0x430c60): the record goes back to its table.</summary>
        public void ReleaseRecord(ShardDb db)
        {
            if (Record != null)
                db.GetTable(ShardTableSlot.DeletedChar)?.FreeRecord(Record);
            Record = null;
        }
    }

    /// <summary>The CDateTime of a timestamp (year .. second; an invalid one is the minimum).</summary>
    private static DateTime ToDateTime(in DBTimestamp ts)
    {
        try
        {
            return new DateTime(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }

    /// <summary>CDateTime::GetCurrent: the clock without the fraction of a second.</summary>
    private DateTime GetCurrent()
    {
        DateTime now = Clock();
        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, now.Kind);
    }

    /// <summary>
    /// CShardMaintainer::GetRemainUntilPermanentDelete (0x430b00): the time left until 7 days
    /// after the deletion, 0 once that is past.
    /// </summary>
    public static TimeSpan GetRemainUntilPermanentDelete(DateTime now, DateTime deleted)
    {
        DateTime due = deleted + KeepTime;
        return now > due ? TimeSpan.Zero : due - now;
    }

    /// <summary>The CharIDs of a bucket (not in the original: tests).</summary>
    public IReadOnlyCollection<int> GetBucketCharIDs(int nBucket)
    {
        lock (_lock)
            return [.. _buckets[nBucket].Keys];
    }

    // -------------------------------------------------------------------------------------------
    // The thread

    /// <summary>0x430f50: the framework handlers and 0x380E.</summary>
    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        HandlePacket(ShardOpcodes.DeletedChar, OnMsg_380E);
    }

    /// <summary>
    /// vf03 (0x430fa0): the queue and the schedule until the stop flag, then "ShardMaintainer
    /// Thread Closed!". Deviation: the queue is waited on and the schedule runs on the 1 s tick
    /// of the process, instead of polling every millisecond.
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        base.Run(task, nIndex);
        Log.Printf(LogFlags.Fatal, "ShardMaintainer Thread Closed!");
    }

    /// <summary>0x430f70: "CShardMaintainer::Unhandled Msg: 0x%x" with the opcode.</summary>
    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wOpcode = msg?.Opcode ?? massive?.Opcode ?? 0;
        Log.Printf(LogFlags.Warning, $"CShardMaintainer::Unhandled Msg: 0x{wOpcode:x}");
        msg?.SkipRemaining();
        massive?.ReleaseMsgs();
    }

    // -------------------------------------------------------------------------------------------
    // Loading and the schedule

    /// <summary>
    /// CShardMaintainer::LoadDeletedChars (0x4310d0, from CShardManager::vf11): the _DeletedChar
    /// rows (connection 3); the due ones are deleted, the others go to their bucket; then the
    /// schedule starts (every minute, hour and day). A failed select frees the rows and starts no
    /// schedule.
    /// </summary>
    public void LoadDeletedChars()
    {
        DBTable? table = _services.Db.GetTable(ShardTableSlot.DeletedChar);
        if (table == null)
        {
            Diagnostics.AssertFail("CShardMaintainer::LoadDeletedChars: no table");
            return;
        }
        List<InstanceDeletedChar> list = [];
        if (table.SelectAll(3, list) == 0)
        {
            table.FreeRecords(list);
            return;
        }
        AddLoadedRecords(list);
        StartSchedule();
    }

    /// <summary>The part of <see cref="LoadDeletedChars"/> after the select: the entries classified, the due ones deleted.</summary>
    internal void AddLoadedRecords(IEnumerable<InstanceDeletedChar> records)
    {
        lock (_lock)
        {
            Now = GetCurrent();
            foreach (InstanceDeletedChar record in records)
            {
                DeletedChar entry = new();
                entry.SetRecord(record);
                int nBucket = ClassifyRemainTime(entry);
                if (nBucket == -1)
                    _deleteList.Add(entry);
                else
                    InsertEntry(nBucket, entry);
            }
            FlushDeleteList();
        }
    }

    /// <summary>The schedule of LoadDeletedChars: 60000 / 3600000 / 86400000 ms.</summary>
    private void StartSchedule()
    {
        RegisterTimer(TimerExpired, 60000, _ => { ProcessExpiredBucket(); return true; });
        RegisterTimer(TimerDay, 3600000, _ => { RebucketDayMap(); return true; });
        RegisterTimer(TimerLater, 86400000, _ => { RebucketHourMap(); return true; });
    }

    /// <summary>CShardMaintainer::ClassifyRemainTime (0x4313e0) at <see cref="Now"/>.</summary>
    public int ClassifyRemainTime(DeletedChar entry) => ClassifyRemainTime(Now, entry.Deleted);

    /// <summary>
    /// ClassifyRemainTime: -1 due, <see cref="BucketLater"/> after more than 24 hours,
    /// <see cref="BucketDay"/> after more than 60 minutes, else <see cref="BucketHour"/> (whole
    /// hours / minutes / seconds, as CTimeSpan counts them).
    /// </summary>
    public static int ClassifyRemainTime(DateTime now, DateTime deleted)
    {
        TimeSpan span = GetRemainUntilPermanentDelete(now, deleted);
        if ((long)span.TotalSeconds == 0)
            return -1;
        if ((long)span.TotalHours > 24)
            return BucketLater;
        return (long)span.TotalMinutes > 60 ? BucketDay : BucketHour;
    }

    /// <summary>
    /// The map insert of an entry; an existing CharID keeps its entry (the original leaks the new
    /// one; here its record goes back to the table).
    /// </summary>
    private void InsertEntry(int nBucket, DeletedChar entry)
    {
        if (!_buckets[nBucket].TryAdd(entry.CharID, entry))
            entry.ReleaseRecord(_services.Db);
    }

    /// <summary>CShardMaintainer::ProcessExpiredBucket (0x431440, every minute): the due entries of the hour bucket are deleted.</summary>
    public void ProcessExpiredBucket()
    {
        lock (_lock)
        {
            Now = GetCurrent();
            if (_deleteList.Count != 0)
                Diagnostics.AssertFail("CShardMaintainer::ProcessExpiredBucket: delete list not empty");
            SortedDictionary<int, DeletedChar> bucket = _buckets[BucketHour];
            foreach (DeletedChar entry in bucket.Values)
            {
                if ((long)GetRemainUntilPermanentDelete(Now, entry.Deleted).TotalSeconds <= 0)
                    _deleteList.Add(entry);
            }
            foreach (DeletedChar entry in _deleteList)
                bucket.Remove(entry.CharID);
            FlushDeleteList();
        }
    }

    /// <summary>CShardMaintainer::RebucketDayMap (0x431570, every hour): day entries due within the hour move to the hour bucket.</summary>
    public void RebucketDayMap()
    {
        lock (_lock)
        {
            Now = GetCurrent();
            MoveEntries(BucketDay, BucketHour, span => (long)span.TotalMinutes < 60);
        }
    }

    /// <summary>CShardMaintainer::RebucketHourMap (0x431670, every day): later entries due within the day move to the day bucket.</summary>
    public void RebucketHourMap()
    {
        lock (_lock)
        {
            Now = GetCurrent();
            MoveEntries(BucketLater, BucketDay, span => (long)span.TotalHours < 24);
        }
    }

    private void MoveEntries(int nFrom, int nTo, Func<TimeSpan, bool> move)
    {
        SortedDictionary<int, DeletedChar> bucket = _buckets[nFrom];
        List<DeletedChar>? moved = null;
        foreach (DeletedChar entry in bucket.Values)
        {
            if (move(GetRemainUntilPermanentDelete(Now, entry.Deleted)))
                (moved ??= []).Add(entry);
        }
        if (moved == null)
            return;
        foreach (DeletedChar entry in moved)
        {
            bucket.Remove(entry.CharID);
            InsertEntry(nTo, entry);
        }
    }

    /// <summary>
    /// CShardMaintainer::FlushDeleteList (0x431770): every entry of the delete list is deleted for
    /// good (the main process learns of a success) and its record released.
    /// </summary>
    private void FlushDeleteList()
    {
        foreach (DeletedChar entry in _deleteList)
        {
            if (DeleteCharPermanently(out int nErrorCode, entry) == 1)
                SendCharDeletedNotify(entry, nErrorCode);
            entry.ReleaseRecord(_services.Db);
        }
        _deleteList.Clear();
    }

    /// <summary>The statement of <see cref="DeleteCharPermanently"/>.</summary>
    public static string BuildDeleteCharPermanently(int nCharID) => $"{{?=CALL _DeleteCharPermanently ({nCharID})}}";

    /// <summary>The statement of the restore.</summary>
    public static string BuildReviveChar(uint dwCharID) => $"{{?=CALL _ReviveChar ({(int)dwCharID})}}";

    /// <summary>
    /// CShardMaintainer::DeleteCharPermanently (0x4319c0): the name of the character (DB_Select_Char),
    /// then _DeleteCharPermanently (connection 2). 1 when it succeeded: logged, the code (the
    /// guild of the character) in <paramref name="nErrorCode"/> and a character log row (event 3).
    /// A negative code is logged as a failure.
    /// </summary>
    public int DeleteCharPermanently(out int nErrorCode, DeletedChar entry)
    {
        nErrorCode = 0;
        entry.CharName = Sql.SelectCharName(_services.Db, entry.CharID);
        int nResult = Sql.ExecReturn(_services.Db, 2, BuildDeleteCharPermanently(entry.CharID), out long value);
        if ((nResult & ~1) != 0)
            return 0;
        int nCode = (int)value;
        if (nCode < 0)
        {
            Log.Printf(LogFlags.FatalToFile,
                       $"failed to permanent removing of character ! [JID: {entry.JID}, CharID: {entry.CharID}, ErrorCode: {nCode}]");
            return 0;
        }
        Log.Printf(LogFlags.Notify, $"character deleted permanently! [JID: {entry.JID}, CharID: {entry.CharID}, ErrorCode: {nCode}]");
        nErrorCode = nCode;
        Sql.AddLogChar(_services.Db, entry.CharID, entry.JID, 3, entry.CharID);
        return 1;
    }

    /// <summary>The 0x380E answer of a permanent deletion: {WORD 1, JID, CharID, error code, name}.</summary>
    public static Msg BuildCharDeletedNotify(int nJID, int nCharID, int nErrorCode, string name) =>
        new Msg(ShardOpcodes.DeletedChar).WriteUInt16(Types.NotifyDeleted).WriteUInt32((uint)nJID).WriteUInt32((uint)nCharID)
            .WriteUInt32((uint)nErrorCode).WriteString(name);

    /// <summary>The 0x380E answer of a restore: {WORD 3, JID, CharID, BYTE 1 | BYTE 2 WORD code}.</summary>
    public static Msg BuildReviveResult(uint dwJID, uint dwCharID, ushort wCode)
    {
        Msg msg = new Msg(ShardOpcodes.DeletedChar).WriteUInt16(Types.NotifyRevived).WriteUInt32(dwJID).WriteUInt32(dwCharID);
        if (wCode == ReviveResultOk)
            msg.WriteByte(1);
        else
            msg.WriteByte(2).WriteUInt16(wCode);
        return msg;
    }

    /// <summary>CShardMaintainer::SendCharDeletedNotify (0x431850): the deletion to the main process.</summary>
    private void SendCharDeletedNotify(DeletedChar entry, int nErrorCode) =>
        SendToMain(BuildCharDeletedNotify(entry.JID, entry.CharID, nErrorCode, entry.CharName));

    /// <summary>A message into the main process's queue (nothing without a main task).</summary>
    private void SendToMain(Msg msg)
    {
        if (AnswerSink != null)
        {
            AnswerSink(msg);
            return;
        }
        if (!_services.HasMain)
        {
            Diagnostics.AssertFail("CShardMaintainer: no main process");
            return;
        }
        _services.Main.Owner?.Queue.Push(msg);
    }

    // -------------------------------------------------------------------------------------------
    // 0x380E

    /// <summary>CShardMaintainer::OnMsg_380E (0x431bf0): type 2 a restore, 4 a temporarily deleted character.</summary>
    internal void OnMsg_380E(Msg msg)
    {
        ushort wType = msg.ReadUInt16();
        lock (_lock)
        {
            if (wType == Types.Revive)
                OnReviveChar(msg);
            else if (wType == Types.DeletedTemp)
                OnCharDeletedTemp(msg);
        }
    }

    /// <summary>
    /// CShardMaintainer::OnReviveChar (0x431c30): {JID, CharID, DWORD data}: _ReviveChar
    /// (connection 2); a positive return takes the character out of its bucket, is logged and
    /// gets a character log row (event 7 with the data); the answer goes to the main process.
    /// </summary>
    private void OnReviveChar(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        uint dwData = msg.ReadUInt32();
        ushort wCode = ReviveResultFailed;
        int nResult = Sql.ExecReturn(_services.Db, 2, BuildReviveChar(dwCharID), out long value);
        int nReturn = (int)value;
        if ((nResult & ~1) == 0 && nReturn > 0)
        {
            wCode = ReviveResultOk;
            RemoveFromDeleteBuckets((int)dwCharID);
            Log.Printf(LogFlags.Notify, $"successfully character restored!!! [JID: {(int)dwJID}, CharID: {(int)dwCharID}, ErrorCode: {nReturn}]");
            Sql.AddLogChar(_services.Db, (int)dwCharID, (int)dwJID, 7, (int)dwData);
        }
        else
        {
            Log.Printf(LogFlags.FatalToFile,
                       $"failed to restore temporarily deleted character !!! [JID: {(int)dwJID}, CharID: {(int)dwCharID}, ErrorCode: {nReturn}]");
        }
        SendToMain(BuildReviveResult(dwJID, dwCharID, wCode));
    }

    /// <summary>CShardMaintainer::RemoveFromDeleteBuckets (0x431e10): the character out of the bucket that holds it.</summary>
    private void RemoveFromDeleteBuckets(int nCharID)
    {
        for (int nBucket = 0; nBucket < BucketCount; ++nBucket)
        {
            if (_buckets[nBucket].Remove(nCharID, out DeletedChar? entry))
            {
                entry.ReleaseRecord(_services.Db);
                return;
            }
        }
    }

    /// <summary>CShardMaintainer::OnCharDeletedTemp (0x431ef0): a new entry for the attached record (later bucket).</summary>
    private void OnCharDeletedTemp(Msg msg)
    {
        DeletedChar entry = new();
        entry.SetRecord(msg.Attachment as InstanceDeletedChar);
        if (entry.Record != null)
            InsertEntry(BucketLater, entry);
    }

    /// <summary>
    /// The statements of the maintainer: the character name (DB_Select_Char), the return value
    /// statements (CDatabase::ExecDirectWithReturnValue mode 3 on the shard DB) and the character
    /// log (DB_AddLogChar without a name). Tests replace it.
    /// </summary>
    internal class MaintainerSql
    {
        /// <summary>DB_Select_Char.</summary>
        public virtual string SelectCharName(ShardDb db, int nCharID) => ShardDbQueries.SelectCharName(db, nCharID);

        /// <summary>A {?=CALL ...} statement with an INT return value.</summary>
        public virtual int ExecReturn(ShardDb db, int nConn, string sql, out long value) =>
            Database.ExecDirectWithReturnValue(db.Session, nConn, sql, true, false, out value);

        /// <summary>DB_AddLogChar without a name.</summary>
        public virtual void AddLogChar(ShardDb db, int nCharID, int nJID, byte byEventID, int nData) =>
            ShardDbQueries.AddLogChar(db, nCharID, nJID, null, byEventID, nData);
    }
}
