using OpenVSRO.BSLib.DB;
using OpenVSRO.BSLib.NewSchedule;
using OpenVSRO.BSLib.Util;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Schedules;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The shared parts of the schedule jobs of the SMC console (AQScheduleJobs.cpp): the rows go to
/// the console as they come from the database; the jobs with a "Schedule Prepare" answer write
/// {BYTE 1, row} per row and BYTE 0 at the end. The queries run on connection 4 of the shard DB
/// (AQ_DBQuery::Setup(trigger, 4)).
/// </summary>
public static class ScheduleQueryText
{
    /// <summary>The connection of AQ_DBQuery.</summary>
    public const int Connection = 4;

    /// <summary>WriteSchedulePrepare: the "Schedule Prepare" head of the answers: the text and BYTE 1.</summary>
    public static void WriteSchedulePrepare(MassiveMsg msg) => msg.WriteString("Schedule Prepare").WriteByte(1);

    /// <summary>
    /// The '%d-%d-%d %d:%d:%d.000' text of a row date (RowDate: the six WORDs of the
    /// TIMESTAMP_STRUCT in the place of the SYSTEMTIME; the year as a short).
    /// </summary>
    public static string RowDateText(in ScheduleDate date) =>
        $"{(short)date.Word(0)}-{date.Word(1)}-{date.Word(2)} {date.Word(3)}:{date.Word(4)}:{date.Word(5)}.000";

    /// <summary>
    /// A query of the shard DB with a row buffer of <paramref name="nRowSize"/> bytes and a row
    /// callback (AQ_DBQuery with CClassTrigger; the buffer is cleared before each row,
    /// ResetRowBuffer).
    /// </summary>
    public static int Select(ShardServices services, string sql, int nRowSize, Action<ReadOnlySpan<byte>>? onRow)
    {
        DBQuery query = new(services.Db.Session, Connection, nRowSize);
        if (onRow != null)
        {
            query.Trigger = q =>
            {
                if (q.RowFetched)
                {
                    onRow(q.Buffer.AsSpan(q.BufferOffset, nRowSize));
                }
                else
                {
                    q.BufferOffset = 0;
                    q.Buffer.AsSpan(0, nRowSize).Clear();
                }
                return true;
            };
        }
        return query.ExecuteFormat(sql);
    }

    /// <summary>StringCchPrintfA into a buffer of <paramref name="nSize"/> bytes: the text cut to nSize - 1 characters.</summary>
    public static string Cut(string text, int nSize) => text.Length > nSize - 1 ? text[..(nSize - 1)] : text;
}

/// <summary>
/// AQ_ScheduleInit (0x4019, 0x54 bytes): every _RefScheduleDefine row (answer 0x8019 {"Schedule
/// Prepare", 1, DWORD time of the shard, (1, row of 0x850 bytes)..., 0}); the schedule manager logs
/// its queue when the answer is sent.
/// </summary>
public sealed class ScheduleInitQuery : AdminQueryJob
{
    /// <summary>+50 m_dwParam: the session of the request handler.</summary>
    public uint Param { get; set; }

    /// <summary>Not in the original: the time of the shard (time(NULL)) for tests.</summary>
    internal Func<uint>? Clock { get; set; }

    /// <summary>AQ_Base::vf09_wrap (0x472190): the request header, then the parameter; false releases the job without an answer.</summary>
    public bool ReadRequestParam(Msg msg, uint dwRelayID, uint dwParam)
    {
        if (!ReadRequest(msg, dwRelayID))
            return false;
        Param = dwParam;
        return true;
    }

    /// <summary>Execute (0x4721b0): the answer head, the time and the rows; a failed select gives result 7.</summary>
    public override bool Execute()
    {
        BeginResponse(ShardOpcodes.AqScheduleInitAck);
        MassiveMsg response = Response!;
        ScheduleQueryText.WriteSchedulePrepare(response);
        response.WriteUInt32(Clock?.Invoke() ?? (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (ScheduleQueryText.Select(Services, "SELECT * FROM _RefScheduleDefine", ScheduleDefineData.Size,
                                     row => { response.WriteByte(1); response.Write(row); }) < 0)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        response.WriteByte(0);
        return true;
    }

    /// <summary>OnComplete (0x4723b0): the queue of the schedule manager into the log, then the answer.</summary>
    public override bool OnComplete()
    {
        Services.Schedules.DumpSchedules();
        return base.OnComplete();
    }
}

/// <summary>
/// AQ_ScheduleDefine (0x401A, 0x58 bytes): the _Schedule rows of one define (answer 0x801A
/// {"Schedule Prepare", 1, (1, row of 0x913 bytes)..., 0}).
/// </summary>
public sealed class ScheduleDefineQuery : AdminQueryJob
{
    /// <summary>+50 m_dwParam.</summary>
    public uint Param { get; set; }
    /// <summary>+54 m_dwDefineIdx.</summary>
    public uint DefineIdx { get; set; }

    /// <summary>ReadRequestDefine (0x4724b0): the request header, the parameter and {DWORD define index}.</summary>
    public bool ReadRequestDefine(Msg msg, uint dwRelayID, uint dwParam)
    {
        if (!ReadRequest(msg, dwRelayID))
            return false;
        Param = dwParam;
        DefineIdx = msg.ReadUInt32();
        return true;
    }

    /// <summary>The statement of <see cref="Execute"/>.</summary>
    public static string BuildQuery(uint dwDefineIdx) => $"SELECT * FROM _Schedule WHERE ScheduleDefineIdx = {(int)dwDefineIdx}";

    /// <summary>Execute (0x4724f0): the answer head and the rows; a failed select gives result 7.</summary>
    public override bool Execute()
    {
        BeginResponse(ShardOpcodes.AqScheduleDefineAck);
        MassiveMsg response = Response!;
        ScheduleQueryText.WriteSchedulePrepare(response);
        if (ScheduleQueryText.Select(Services, BuildQuery(DefineIdx), ScheduleData.Size,
                                     row => { response.WriteByte(1); response.Write(row); }) < 0)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        response.WriteByte(0);
        return true;
    }
}

/// <summary>
/// AQ_ScheduleChange (0x401B, 0x990 bytes): inserts (_InsertSchedule) or deletes one schedule
/// (answer 0x801B {"Schedule Prepare", 1, [DWORD new index of an insert], BYTE change, DWORD
/// define, DWORD schedule, row}); OnComplete applies the change to the schedule manager.
/// </summary>
public sealed class ScheduleChangeQuery : AdminQueryJob
{
    /// <summary>AQ_SCHEDULE_INSERT.</summary>
    public const byte Insert = 0;
    /// <summary>AQ_SCHEDULE_DELETE.</summary>
    public const byte Delete = 1;

    /// <summary>+50 m_dwDefineIdx.</summary>
    public uint DefineIdx { get; set; }
    /// <summary>+54 m_dwScheduleIdx.</summary>
    public uint ScheduleIdx { get; set; }
    /// <summary>+74 m_byChangeType (Insert / Delete; 2 neither inserts nor deletes but answers).</summary>
    public byte ChangeType { get; set; }
    /// <summary>
    /// +7C m_Row: the raw row as the console sends it (the dates are TIMESTAMP_STRUCTs in the
    /// places of the SYSTEMTIMEs).
    /// </summary>
    public byte[] Row { get; } = new byte[ScheduleData.Size];

    /// <summary>
    /// ReadRequestChange (0x472880): the request header, {BYTE change, DWORD define, DWORD
    /// schedule, row of 0x913 bytes}. Not in the original: a short request is refused (result 5).
    /// </summary>
    public bool ReadRequestChange(Msg msg, uint dwRelayID)
    {
        if (!ReadRequest(msg, dwRelayID))
            return false;
        try
        {
            ChangeType = msg.ReadByte();
            DefineIdx = msg.ReadUInt32();
            ScheduleIdx = msg.ReadUInt32();
            msg.ReadBytes(Row);
        }
        catch (MsgReadException)
        {
            Result = AdminQueryResults.Injection;
            return false;
        }
        return true;
    }

    /// <summary>The row parsed.</summary>
    public ScheduleData RowData => ScheduleData.Read(Row);

    /// <summary>
    /// The _InsertSchedule statement: the define, both dates (RowDate), the rule fields and the
    /// name and parameter texts with their quotes doubled (the original puts them in as they are).
    /// </summary>
    public static string BuildInsertQuery(uint dwDefineIdx, ScheduleData row) =>
        $"EXEC _InsertSchedule {(int)dwDefineIdx},'{ScheduleQueryText.RowDateText(row.Begin)}', '{ScheduleQueryText.RowDateText(row.End)}', " +
        $"{row.Type}, {row.Interval}, {row.DayOfWeek}, {row.Day}, {row.Week}, {row.Month}, {row.Hour}, {row.Minute}, {row.Second}, " +
        $"{row.Duration}, {row.RepeatInterval}, {row.RepeatLength}, '{AdminQueryText.EscapeSqlQuotes(row.Name)}', " +
        $"'{AdminQueryText.EscapeSqlQuotes(row.Param)}';";

    /// <summary>The delete statement.</summary>
    public static string BuildDeleteQuery(uint dwScheduleIdx) => $"DELETE FROM _Schedule WHERE ScheduleIdx = {(int)dwScheduleIdx}";

    /// <summary>The log line of an insert (OnComplete).</summary>
    public static string InsertLogText(uint dwDefineIdx, ScheduleData row) =>
        $"Scheduleing : Insert - {(int)dwDefineIdx}, '{ScheduleQueryText.RowDateText(row.Begin)}', '{ScheduleQueryText.RowDateText(row.End)}', " +
        $"{row.Type}, {row.Interval}, {row.DayOfWeek}, {row.Day}, {row.Week}, {row.Month}, {row.Hour}, {row.Minute}, {row.Second}, " +
        $"{row.Duration}, {row.RepeatInterval}, {row.RepeatLength}, '{row.Param}';";

    /// <summary>
    /// Execute (0x4729a0): the insert (the new index from _InsertSchedule, also written into the
    /// answer by the row callback, becomes the schedule index of the row) or the delete; a failed
    /// statement gives result 7. Then {change, define, schedule, row}.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ShardOpcodes.AqScheduleChangeAck);
        MassiveMsg response = Response!;
        ScheduleQueryText.WriteSchedulePrepare(response);
        uint dwNewIdx = 0;
        void OnRow(ReadOnlySpan<byte> row)
        {
            dwNewIdx = BitConverter.ToUInt32(row);
            response.Write(row);
        }
        if (ChangeType == Insert)
        {
            if (ScheduleQueryText.Select(Services, BuildInsertQuery(DefineIdx, RowData), 4, OnRow) < 0)
            {
                Result = AdminQueryResults.NoRow;
                return false;
            }
            ScheduleIdx = dwNewIdx;
            BitConverter.TryWriteBytes(Row.AsSpan(0, 4), dwNewIdx);
        }
        else if (ChangeType == Delete)
        {
            if (ScheduleQueryText.Select(Services, BuildDeleteQuery(ScheduleIdx), 4, OnRow) < 0)
            {
                Result = AdminQueryResults.NoRow;
                return false;
            }
        }
        response.WriteByte(ChangeType).WriteUInt32(DefineIdx).WriteUInt32(ScheduleIdx);
        response.Write(Row);
        return true;
    }

    /// <summary>OnComplete (0x472d40): the change into the schedule manager (main thread), logged; then the answer.</summary>
    public override bool OnComplete()
    {
        ScheduleData row = RowData;
        if (ChangeType == Insert)
        {
            Services.Schedules.AddSchedule(ShardScheduleManager.CopyScheduleRow(row));
            Log.Printf(LogFlags.FatalToFile, InsertLogText(DefineIdx, row));
        }
        else if (ChangeType == Delete)
        {
            row.DefineID = DefineIdx;
            row.ScheduleID = ScheduleIdx;
            Services.Schedules.RemoveSchedule(ShardScheduleManager.CopyScheduleRow(row));
            Log.Printf(LogFlags.FatalToFile, $"Scheduleing : Delete - {(int)row.DefineID}, {(int)row.ScheduleID}");
        }
        return base.OnComplete();
    }
}

/// <summary>
/// AQ_ScheduleLog (0x4020, 0x88 bytes): the _LogSchedule rows of a time range (answer 0x8020
/// {"Schedule Log", 1, (1, ID, ServerType, ServerBodyID, ScheduleDefine, ScheduleIdx, Type,
/// OccureTime)..., 0}).
/// </summary>
public sealed class ScheduleLogQuery : AdminQueryJob
{
    /// <summary>+50 m_strFrom (OccureTime range).</summary>
    public string From { get; set; } = string.Empty;
    /// <summary>+6C m_strTo.</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>ReadRequestRange (0x473020): the request header and {string from, string to}.</summary>
    public bool ReadRequestRange(Msg msg, uint dwRelayID)
    {
        if (!ReadRequest(msg, dwRelayID))
            return false;
        From = msg.ReadString();
        To = msg.ReadString();
        return true;
    }

    /// <summary>
    /// The statement of <see cref="Execute"/> (0x400 bytes; the dates with their quotes doubled,
    /// the original puts them in as they are).
    /// </summary>
    public static string BuildQuery(string from, string to) =>
        ScheduleQueryText.Cut($"SELECT * FROM _LogSchedule WITH (NOLOCK) WHERE OccureTime >= '{AdminQueryText.EscapeSqlQuotes(from)}' AND " +
                              $"OccureTime <= '{AdminQueryText.EscapeSqlQuotes(to)}'", 0x400);

    /// <summary>
    /// Execute (0x473060): the head, then the rows of the _LogSchedule table (connection 3); no
    /// table asserts (result 2), a failed select gives result 7. The rows go back to the table.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ShardOpcodes.AqScheduleLogAck);
        MassiveMsg response = Response!;
        response.WriteString("Schedule Log").WriteByte(1);
        DBTable? table = Services.Db.GetLogTable(ShardLogTableSlot.LogSchedule);
        if (table == null)
        {
            Diagnostics.AssertFail("AQ_ScheduleLog::Execute: no table");
            Result = AdminQueryResults.Failed;
            return false;
        }
        List<InstanceLogSchedule> rows = [];
        if (table.SelectCustom(BuildQuery(From, To), 3, rows, 1) == 0)
        {
            Result = AdminQueryResults.NoRow;
            table.FreeRecords(rows);
            return false;
        }
        WriteLogRows(response, rows);
        table.FreeRecords(rows);
        return true;
    }

    /// <summary>WriteLogRows (0x473360): per row {1, ID, ServerType, ServerBodyID, ScheduleDefine, ScheduleIdx, Type, OccureTime}, then 0.</summary>
    public static void WriteLogRows(MassiveMsg msg, List<InstanceLogSchedule> rows)
    {
        foreach (InstanceLogSchedule row in rows)
        {
            msg.WriteByte(1).WriteInt32(row.ID);
            msg.WriteString(row.ServerType);
            msg.WriteInt32(row.ServerBodyID);
            msg.WriteString(row.ScheduleDefine);
            msg.WriteInt32(row.ScheduleIdx);
            msg.WriteString(row.Type);
            AdminQueryText.WriteTimestamp(msg, row.OccureTime);
        }
        msg.WriteByte(0);
    }
}

/// <summary>
/// AQ_ScheduleInsertLog (0x6C bytes): runs a prepared _LogSchedule insert on the log database
/// (connection 6). No answer to the console (OnComplete and OnFail: 0x69bb10).
/// </summary>
public sealed class ScheduleInsertLogQuery : AdminQueryJob
{
    /// <summary>+50 m_strQuery.</summary>
    public string Query { get; set; } = string.Empty;

    /// <summary>
    /// DB_Insert_LogSchedule (0x4735b0): "INSERT INTO _LogSchedule VALUES( ... )" with the values
    /// and the local time of <paramref name="dt"/> (0x400 bytes; a row that does not fit is cut).
    /// </summary>
    public static string BuildQuery(string module, int nServerID, string define, uint dwScheduleID, string state, DateTime32 dt) =>
        ScheduleQueryText.Cut($"INSERT INTO _LogSchedule VALUES( '{module}', {nServerID}, '{define}', {(int)dwScheduleID}, '{state}', " +
                              $"'{dt.GetYear():00}-{dt.GetMonth():00}-{dt.GetDay():00} {dt.GetHour():00}:{dt.GetMinute():00}:{dt.GetSecond():00}')",
                              0x400);

    /// <summary>Execute (0x473810): the insert; a failure is logged and asserted.</summary>
    public override bool Execute()
    {
        int nResult = Database.ExecDirectWithReturnValue(Services.Db.LogSession, 6, Query, false, false, out _);
        if ((nResult & ~1) == 0)
            return true;
        Log.Printf(LogFlags.FatalToFile, $"AQ_ScheduleInsertLog Query Failed!! Query : {Query}");
        Diagnostics.AssertFail("AQ_ScheduleInsertLog::Execute");
        return false;
    }

    /// <summary>0x69bb10: nothing to answer.</summary>
    public override bool OnComplete() => true;

    /// <summary>0x69bb10: nothing to answer.</summary>
    public override bool OnFail() => true;
}

/// <summary>
/// A schedule of the standard shard (AQ_STANDARD_SCHEDULE_ROW, 0x98B bytes): the define name
/// (char[0x78]) and the _Schedule row (dates as TIMESTAMP_STRUCTs).
/// </summary>
public sealed class StandardScheduleRow
{
    /// <summary>sizeof(AQ_STANDARD_SCHEDULE_ROW).</summary>
    public const int Size = 0x78 + ScheduleData.Size;

    /// <summary>+000 szDefineName.</summary>
    public string DefineName = string.Empty;
    /// <summary>+078 Data.</summary>
    public ScheduleData Data = new();

    /// <summary>A row from its 0x98B bytes.</summary>
    public static StandardScheduleRow Read(ReadOnlySpan<byte> src) => new()
    {
        DefineName = BSNet.Ansi.GetFixedString(src[..0x78]),
        Data = ScheduleData.Read(src.Slice(0x78, ScheduleData.Size)),
    };

    /// <summary>
    /// CopyTo (0x474550): the row with the new schedule and define index; the dates as SYSTEMTIMEs
    /// from the six WORDs of the TIMESTAMP_STRUCTs (weekday and milliseconds 0).
    /// </summary>
    public ScheduleData CopyTo(uint dwScheduleIdx, uint dwDefineIdx)
    {
        ScheduleData dst = Data.Clone();
        dst.ScheduleID = dwScheduleIdx;
        dst.DefineID = dwDefineIdx;
        dst.Begin = FromRowDate(Data.Begin);
        dst.End = FromRowDate(Data.End);
        return dst;
    }

    private static ScheduleDate FromRowDate(in ScheduleDate raw) => new()
    {
        Year = raw.Word(0),
        Month = raw.Word(1),
        Day = raw.Word(2),
        Hour = raw.Word(3),
        Minute = raw.Word(4),
        Second = raw.Word(5),
    };
}

/// <summary>
/// AQ_StandardShardScheduleInfo (0x4022, 0x54 bytes): every schedule with its define name as the
/// standard shard's list (answer 0x8022 {"Schedule Prepare", 1, (1, row of 0x98B bytes)..., 0}).
/// </summary>
public sealed class StandardShardScheduleInfoQuery : AdminQueryJob
{
    /// <summary>The statement of <see cref="Execute"/> (the tab is the original's).</summary>
    public const string Query =
        "SELECT R.ScheduleName,\tI.ScheduleIdx,I.DateStart,I.DateEnd,I.MainInterval_Type," +
        "I.MainInterval_TypeDate,I.SubInterval_DayOfWeek,I.SubInterval_Days," +
        "I.SubInterval_Weeks,I.SubInterval_Months,I.SubInterval_StartTimeHour," +
        "I.SubInterval_StartTimeMinute,I.SubInterval_StartTimeSecond," +
        "I.SubInterval_DurationSecond,I.SubInterval_RepititionTerm,I.SubInterval_MaintainTime," +
        "I.Param,I.Description FROM _RefScheduleDefine AS R, _Schedule AS I WHERE " +
        "I.ScheduleDefineIdx = R.ScheduleDefineIdx ORDER BY R.ScheduleName DESC, " +
        "I.ScheduleIdx ASC";

    /// <summary>+50 m_dwParam.</summary>
    public uint Param { get; set; }

    /// <summary>AQ_Base::vf09_wrap: the request header, then the parameter.</summary>
    public bool ReadRequestParam(Msg msg, uint dwRelayID, uint dwParam)
    {
        if (!ReadRequest(msg, dwRelayID))
            return false;
        Param = dwParam;
        return true;
    }

    /// <summary>Execute (0x473c10): the head and the rows; a failed select gives result 7.</summary>
    public override bool Execute()
    {
        BeginResponse(ShardOpcodes.AqStandardShardScheduleInfoAck);
        MassiveMsg response = Response!;
        ScheduleQueryText.WriteSchedulePrepare(response);
        if (ScheduleQueryText.Select(Services, Query, StandardScheduleRow.Size,
                                     row => { response.WriteByte(1); response.Write(row); }) < 0)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        response.WriteByte(0);
        return true;
    }
}

/// <summary>
/// AQ_ScheduleChangeStandardShard (0x4023 massive, 0x60 bytes): deletes every schedule and
/// inserts the list (_InsertSchedule_AllShard), each one also into the schedule manager (answer
/// 0x8023 {"Schedule Prepare", 1, (DWORD schedule, DWORD define)...}).
/// </summary>
/// <remarks>
/// Deviation: the original adds each inserted schedule to the schedule manager inside Execute
/// (on the overlap task); the C# collects them and adds them in OnComplete / OnFail on the main
/// thread, which owns the schedule manager.
/// </remarks>
public sealed class ScheduleChangeStandardShardQuery : AdminQueryJob
{
    /// <summary>+50 m_dw50: the session ID again.</summary>
    public uint Dw50 { get; set; }
    /// <summary>+54 m_listSchedule.</summary>
    public List<StandardScheduleRow> Schedules { get; } = [];
    /// <summary>The inserted schedules for the schedule manager (see the remarks).</summary>
    public List<ScheduleData> Inserted { get; } = [];

    /// <summary>
    /// ReadRequestList (0x473f30): owner task, session and relay ID (no AQ_Base header), then the
    /// schedules {BYTE 1, row of 0x98B bytes} each up to a BYTE other than 1. Always true. Not in
    /// the original: a list that ends early stops the reading.
    /// </summary>
    public bool ReadRequestList(MassiveMsg massive, uint dwRelayID, uint dwSessionID)
    {
        if (Services.HasMain)
            Init(Services.Main.Owner);
        SessionID = dwSessionID;
        RelayID = dwRelayID;
        Dw50 = dwSessionID;
        try
        {
            byte byMore = massive.ReadByte();
            while (byMore == 1)
            {
                Schedules.Add(StandardScheduleRow.Read(massive.ReadBytes(StandardScheduleRow.Size)));
                byMore = massive.ReadByte();
            }
        }
        catch (MsgReadException)
        {
        }
        return true;
    }

    /// <summary>The _InsertSchedule_AllShard statement of a schedule (texts with their quotes doubled; the original puts them in as they are).</summary>
    public static string BuildInsertQuery(StandardScheduleRow row)
    {
        ScheduleData d = row.Data;
        return $"EXEC _InsertSchedule_AllShard '{AdminQueryText.EscapeSqlQuotes(row.DefineName)}', '{ScheduleQueryText.RowDateText(d.Begin)}', " +
               $"'{ScheduleQueryText.RowDateText(d.End)}', {d.Type}, {d.Interval}, {d.DayOfWeek}, {d.Day}, {d.Week}, {d.Month}, {d.Hour}, " +
               $"{d.Minute}, {d.Second}, {d.Duration}, {d.RepeatInterval}, {d.RepeatLength}, " +
               $"'{AdminQueryText.EscapeSqlQuotes(d.Name)}', '{AdminQueryText.EscapeSqlQuotes(d.Param)}';";
    }

    /// <summary>
    /// Execute (0x474020): DELETE FROM _Schedule (a failure gives result 7), then every schedule
    /// with _InsertSchedule_AllShard (the answered {schedule, define} go into the answer; a failed
    /// insert gives result 7 and the next one goes on). True after the delete.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ShardOpcodes.AqScheduleChangeStandardShardAck);
        MassiveMsg response = Response!;
        ScheduleQueryText.WriteSchedulePrepare(response);
        if (ScheduleQueryText.Select(Services, "DELETE FROM _Schedule", 4, null) < 0)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        foreach (StandardScheduleRow row in Schedules)
        {
            uint dwScheduleIdx = 0;
            uint dwDefineIdx = 0;
            Log.Printf(LogFlags.Warning, $" {row.DefineName}, {(int)row.Data.DefineID}");
            int nRet = ScheduleQueryText.Select(Services, BuildInsertQuery(row), 8, r =>
            {
                dwScheduleIdx = BitConverter.ToUInt32(r);
                dwDefineIdx = BitConverter.ToUInt32(r[4..]);
                response.Write(r);
            });
            if (nRet >= 0)
                Inserted.Add(row.CopyTo(dwScheduleIdx, dwDefineIdx));
            else
                Result = AdminQueryResults.NoRow;
        }
        return true;
    }

    /// <summary>The inserted schedules into the schedule manager (main thread; see the remarks).</summary>
    private void ApplyInserted()
    {
        foreach (ScheduleData data in Inserted)
            Services.Schedules.AddSchedule(data);
        Inserted.Clear();
    }

    /// <summary>OnComplete (0x4744a0): the answer (none asserts), logged.</summary>
    public override bool OnComplete()
    {
        ApplyInserted();
        if (Response == null)
        {
            Diagnostics.AssertFail("AQ_ScheduleChangeStandardShard::OnComplete: no response");
            return true;
        }
        SendAnswer();
        Log.Printf(LogFlags.Warning, "Scheduleing : All Shard Scheduleing is Successed !!");
        return true;
    }

    /// <summary>OnFail (0x474500): logged, then the answer as it is (no result appended).</summary>
    public override bool OnFail()
    {
        ApplyInserted();
        Log.Printf(LogFlags.Warning, "Scheduleing : All Shard Scheduleing is Failed !!");
        SendAnswer();
        return true;
    }

    /// <summary>SendRelayReplyMassive of the response; the job no longer holds it.</summary>
    private void SendAnswer()
    {
        MassiveMsg? response = Response;
        Response = null;
        if (response == null)
            return;
        if (ResponseSink != null)
            ResponseSink(response);
        else if (Services.HasMain)
            Services.Main.SendRelayReplyMassive(SessionID, RelayID, response);
    }

    /// <inheritdoc/>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Schedules.Clear();
        Inserted.Clear();
    }
}
