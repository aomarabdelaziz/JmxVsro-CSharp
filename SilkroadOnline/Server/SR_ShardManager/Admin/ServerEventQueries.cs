using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Events;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_ServerEvent (AQServerEvent.cpp; vftable 0x787940): a change of a server event of the shard
/// (1 update, 2 insert reward, 3 delete reward, 4 update reward) run on the shard overlap task.
/// The owner fills the fields (<see cref="InitUpdate"/>, <see cref="InitReward"/>); the job has
/// no console answer.
/// </summary>
public sealed class ServerEventQuery : AdminQueryJob
{
    /// <summary>The update of the _ServerEvent record.</summary>
    public const int TypeUpdate = 1;
    /// <summary>The insert of a reward.</summary>
    public const int TypeInsertReward = 2;
    /// <summary>The delete of a reward.</summary>
    public const int TypeDeleteReward = 3;
    /// <summary>The update of the remaining time of a reward.</summary>
    public const int TypeUpdateReward = 4;

    /// <summary>The return value of a failed procedure.</summary>
    public const int ResultFailed = -1001;
    /// <summary>The return value for a missing (update, delete) or existing (insert) row.</summary>
    public const int ResultRow = -1000;

    /// <summary>+50 the server event.</summary>
    public uint ServerEventID { get; private set; }
    /// <summary>+54 the reward.</summary>
    public uint RewardID { get; private set; }
    /// <summary>+58 the remaining reward time (seconds).</summary>
    public uint RemainRewardTime { get; private set; }
    /// <summary>+5C Type*.</summary>
    public int EventType { get; private set; }
    /// <summary>+60 the {?=CALL ...} statement.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>AQ_ServerEvent::InitUpdate (0x47a960): the event ID, type 1 and the update statement of the event record.</summary>
    public bool InitUpdate(ServerEvent serverEvent)
    {
        ServerEventID = (uint)serverEvent.GetID();
        RewardID = 0;
        EventType = TypeUpdate;
        // BuildUpdateQuery (0x47ab50): the fields are read last to first.
        int nProgress = serverEvent.GetProgressCount();
        int nCondition = serverEvent.GetAchievementCondition();
        int nCompletion = serverEvent.GetCompletionValue();
        Query = BuildUpdateQuery(ServerEventID, nCompletion, nCondition, nProgress);
        return true;
    }

    /// <summary>
    /// AQ_ServerEvent::InitReward (0x47a9d0): the event ID, the reward ID, the remaining time,
    /// the kind and its statement; another kind is logged and asserted.
    /// </summary>
    public bool InitReward(ServerEventReward reward, int nKind)
    {
        ServerEventID = (uint)reward.GetServerEventID();
        RewardID = (uint)reward.GetRewardID();
        RemainRewardTime = (uint)reward.GetRemainRewardTime();
        EventType = nKind;
        Query = string.Empty;
        switch (nKind)
        {
            case TypeInsertReward:
                return BuildInsertRewardQuery();
            case TypeDeleteReward:
                Query = BuildDeleteRewardQuery(ServerEventID, RewardID);
                return true;
            case TypeUpdateReward:
                Query = BuildUpdateRewardQuery(ServerEventID, RewardID, RemainRewardTime);
                return true;
        }
        Log.Printf(LogFlags.FatalToFile, $"Not supported AQ_ServerEventType[{nKind}]!!! ServerEvent[{(int)ServerEventID}] RewardID[{(int)RewardID}]");
        Diagnostics.AssertFail("AQ_ServerEvent::InitReward");
        return false;
    }

    /// <summary>BuildUpdateQuery (0x47ab50): "{?=CALL _UpdateServerEvent(id, completion, condition, progress)}".</summary>
    public static string BuildUpdateQuery(uint dwServerEventID, int nCompletion, int nCondition, int nProgress) =>
        $"{{?=CALL _UpdateServerEvent({(int)dwServerEventID}, {nCompletion}, {nCondition}, {nProgress})}}";

    /// <summary>
    /// BuildInsertRewardQuery (0x47ac40): an exp-up reward of the reference data as
    /// "{?=CALL _InsertServerEventReward(event, reward, duration)}"; an unknown reward or another
    /// class is logged and asserted.
    /// </summary>
    private bool BuildInsertRewardQuery()
    {
        RefServerEventReward? reference = Services.RefData.FindServerEventReward(RewardID);
        if (reference == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to AQ_ServerEventType[{EventType}]!! Not found Reward[{(int)RewardID}] ServerEventID[{(int)ServerEventID}]");
            Diagnostics.AssertFail("AQ_ServerEvent::BuildInsertRewardQuery");
            return false;
        }
        if (reference.Type != RefServerEventReward.TypeExpUpForPlayers || reference is not RefServerEventRewardExpUpForPlayers expUp)
        {
            Log.Printf(LogFlags.FatalToFile,
                $"Failed to AQ_ServerEventType[{EventType}]!! Not supported RewardClass[{reference.Type}] RewardID[{(int)RewardID}] ServerEventID[{(int)ServerEventID}]");
            Diagnostics.AssertFail("AQ_ServerEvent::BuildInsertRewardQuery: class");
            return false;
        }
        Query = BuildInsertRewardQuery(ServerEventID, reference.ID, expUp.Dw18);
        return true;
    }

    /// <summary>The statement of BuildInsertRewardQuery: "{?=CALL _InsertServerEventReward(event, reward, duration)}".</summary>
    public static string BuildInsertRewardQuery(uint dwServerEventID, uint dwRewardID, uint dwDuration) =>
        $"{{?=CALL _InsertServerEventReward({(int)dwServerEventID}, {(int)dwRewardID}, {(int)dwDuration})}}";

    /// <summary>BuildDeleteRewardQuery (0x47ada0): "{?=CALL _DeleteServerEventReward(event, reward)}".</summary>
    public static string BuildDeleteRewardQuery(uint dwServerEventID, uint dwRewardID) =>
        $"{{?=CALL _DeleteServerEventReward({(int)dwServerEventID}, {(int)dwRewardID})}}";

    /// <summary>BuildUpdateRewardQuery (0x47ae60): "{?=CALL _UpdateServerEventReward(event, reward, remaining seconds)}".</summary>
    public static string BuildUpdateRewardQuery(uint dwServerEventID, uint dwRewardID, uint dwRemainSeconds) =>
        $"{{?=CALL _UpdateServerEventReward({(int)dwServerEventID}, {(int)dwRewardID}, {(int)dwRemainSeconds})}}";

    /// <summary>AQ_ServerEvent::Execute (0x47aad0): the statement of the type; an unknown type is logged and fails.</summary>
    public override bool Execute()
    {
        switch (EventType)
        {
            case TypeUpdate:
            case TypeInsertReward:
            case TypeDeleteReward:
            case TypeUpdateReward:
                int nExec = Services.ServerEvents.ExecDirect(false, 0, Query, true, out long value);
                return CheckResult(nExec, value);
            default:
                Log.Printf(LogFlags.FatalToFile, $"Not supported DoWork AQ_ServerEventType[{EventType}]!!!. ServerEventID[{(int)ServerEventID}]");
                Diagnostics.AssertFail("AQ_ServerEvent::Execute");
                return false;
        }
    }

    /// <summary>
    /// ExecUpdate (0x47af20), ExecInsertReward (0x47aff0), ExecDeleteOrUpdateReward (0x47b0d0): a
    /// failed statement fails silently; return value -1001 is logged as a failure and -1000 as a
    /// missing (or, for the insert, existing) row, both fail; any other value succeeds.
    /// </summary>
    public bool CheckResult(int nExec, long value)
    {
        if ((nExec & ~1) != 0)
            return false;
        int nResult = unchecked((int)value);
        if (nResult >= 0)
            return true;
        int nEventID = (int)ServerEventID;
        int nRewardID = (int)RewardID;
        if (nResult == ResultFailed)
        {
            Log.Printf(LogFlags.FatalToFile, EventType switch
            {
                TypeUpdate => $"Failed to UpdateServerEvent[{nEventID}]!! Query : {Query}",
                TypeInsertReward => $"Failed to InsertServerEventReward[{nRewardID}] ServerEventID[{nEventID}] RewardID[{nRewardID}]!! Query : {Query}",
                _ => $"Failed to DeleteServerEventReward[{nRewardID}] ServerEventID[{nEventID}] RewardID[{nRewardID}]!! Query : {Query}",
            });
            return false;
        }
        if (nResult == ResultRow)
        {
            Log.Printf(LogFlags.FatalToFile, EventType switch
            {
                TypeUpdate => $"AQ_Type[{EventType}]. Not exists ServerEvent[{nEventID}]!! Query : {Query}",
                TypeInsertReward => $"AQ_Type[{EventType}]. exists ServerEventReward[{nEventID}] and RewardID[{nRewardID}]!! Query : {Query}",
                _ => $"AQ_Type[{EventType}]. Not exists ServerEventReward[{nEventID}] and RewardID[{nRewardID}]!! Query : {Query}",
            });
            return false;
        }
        return true;
    }

    /// <summary>0x69bb10: no answer.</summary>
    public override bool OnComplete() => true;

    /// <summary>0x69bb10: no answer.</summary>
    public override bool OnFail() => true;

    /// <summary>ReleaseId (0x47a6e0): the request reset and the statement cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Query = string.Empty;
    }
}

/// <summary>
/// AQ_ServerEventLog (AQServerEvent.cpp; vftable 0x787970): the console query of the server event
/// log (_LogServerEvent, answer 0x8018) or, without an answer, one insert into it (the log rows
/// of the events, <see cref="Jobs.ShardLogJobs"/>).
/// </summary>
public sealed class ServerEventLogQuery : AdminQueryJob
{
    /// <summary>AQ_SERVER_EVENT_LOG_SELECT: the console query (<see cref="ReadRequest"/>).</summary>
    public const int ModeSelect = 3;
    /// <summary>AQ_SERVER_EVENT_LOG_INSERT: a prepared insert of a log row; also its connection.</summary>
    public const int ModeInsert = 5;
    /// <summary>The rows of one answer.</summary>
    public const int MaxRows = 50;
    /// <summary>The size of the statement buffers (0xC00, StringCchPrintfA).</summary>
    public const int QuerySize = 0xC00;

    /// <summary>+50 the rows after this ID.</summary>
    public uint AfterID { get; private set; }
    /// <summary>+54 the LogType of an insert.</summary>
    public byte InsertLogType { get; private set; }
    /// <summary>+58 the server event.</summary>
    public uint ServerEventID { get; private set; }
    /// <summary>+5C the statement.</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>+78 the begin of the EventTime range.</summary>
    public string From { get; private set; } = string.Empty;
    /// <summary>+94 the end of the EventTime range.</summary>
    public string To { get; private set; } = string.Empty;
    /// <summary>+B0 the description of the answer.</summary>
    public string Desc { get; private set; } = string.Empty;
    /// <summary>+CC the log type of the request (0 start and end, 1 completion, 2 reward, 0xFF all).</summary>
    public byte LogType { get; private set; }
    /// <summary>+D0 Mode*, -1 none.</summary>
    public int Mode { get; private set; } = -1;

    /// <summary>
    /// AQ_ServerEventLog_HandleRequest (0x47b580, 0x4018): a log job for the request, sent to the
    /// shard overlap task, or answered "Failed to Init" (0x8018) and released.
    /// </summary>
    public static void HandleRequest(ShardServices services, Msg msg, uint dwRelayID)
    {
        ServerEventLogQuery job = Create<ServerEventLogQuery>(services);
        if (job.ReadRequest(msg, dwRelayID))
        {
            services.ServerEvents.PostServerEventJob(job);
            return;
        }
        job.OnInitFailed(Protocol.ShardOpcodes.AqServerEventLogAck);
        job.ReturnToPool();
    }

    /// <summary>
    /// ReadRequest (0x47b390): after AQ_Base {DWORD after ID, DWORD event, BYTE log type, string
    /// from, string to}; a short message is logged (result 5). The statement takes the dates with
    /// their quotes doubled (the original puts them in as they are); a statement longer than the
    /// buffer asserts and fails.
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        Query = string.Empty;
        try
        {
            AfterID = msg.ReadUInt32();
            ServerEventID = msg.ReadUInt32();
            LogType = msg.ReadByte();
            From = msg.ReadString();
            To = msg.ReadString();
        }
        catch (MsgReadException)
        {
            Log.Printf(LogFlags.FatalToFile, "ServerEvent Log Request Message is invalid!!");
            Result = AdminQueryResults.Injection;
            return false;
        }
        string select = BuildSelect(AfterID, ServerEventID, From, To);
        if (select.Length >= QuerySize)
        {
            Diagnostics.AssertFail("AQ_ServerEventLog::ReadRequest: query");
            return false;
        }
        Query = select + BuildLogTypeFilter(LogType);
        Mode = ModeSelect;
        Desc += BuildDescription(LogType);
        return true;
    }

    /// <summary>The SELECT of <see cref="ReadRequest"/>: the TOP 50 rows of the event after the ID in the range (quotes doubled).</summary>
    public static string BuildSelect(uint dwAfterID, uint dwServerEventID, string from, string to) =>
        $"SELECT TOP {MaxRows} ID, EventTime, ServerEventID, LogType, strDesc FROM _LogServerEvent WITH (NOLOCK) " +
        $"\t\t\t\t\t\t\t\t\t\t\t\t   WHERE ID > {(int)dwAfterID} AND ServerEventID = {(int)dwServerEventID} AND " +
        $"( EventTime >= '{AdminQueryText.EscapeSqlQuotes(from)}' AND EventTime <= '{AdminQueryText.EscapeSqlQuotes(to)}' )";

    /// <summary>BuildLogTypeFilter (0x47bde0): the LogType condition of the log type.</summary>
    public static string BuildLogTypeFilter(byte byLogType) => byLogType switch
    {
        0 => "AND LogType IN (1,2) ORDER BY EVENTTIME",
        1 => "AND LogType = 3 ORDER BY EVENTTIME",
        2 => "AND LogType = 4 ORDER BY EVENTTIME",
        _ => "AND ( LogType >= 1 AND LogType <= 4 ) ORDER BY EVENTTIME",
    };

    /// <summary>BuildDescription (0x47c040): " [ServerEvent] (&lt;log type&gt;)".</summary>
    public static string BuildDescription(byte byLogType) => " [ServerEvent]" + byLogType switch
    {
        0 => " (Start and End)",
        1 => " (Completion)",
        2 => " (Reward)",
        0xFF => " (All)",
        _ => " (INVALID!!!)",
    };

    /// <summary>
    /// DB_Insert_LogServerEvent (0x47b2b0): the log type and the event into the job and
    /// "INSERT _LogServerEvent VALUES( GetDate(), event, type, 'text' )" as the statement (mode 5);
    /// false (assert) when the statement does not fit the buffer.
    /// </summary>
    public bool PrepareInsert(string desc, byte byType, uint dwServerEventID)
    {
        Query = string.Empty;
        InsertLogType = byType;
        ServerEventID = dwServerEventID;
        string insert = BuildInsert(desc, byType, dwServerEventID);
        if (insert.Length >= QuerySize)
        {
            Diagnostics.AssertFail("DB_Insert_LogServerEvent");
            return false;
        }
        Query = insert;
        Mode = ModeInsert;
        return true;
    }

    /// <summary>The statement of <see cref="PrepareInsert"/> (the text as it is).</summary>
    public static string BuildInsert(string desc, byte byType, uint dwServerEventID) =>
        $"INSERT _LogServerEvent VALUES( GetDate(), {(int)dwServerEventID}, {byType}, '{desc}' )";

    /// <summary>
    /// Execute (0x47bb80): the select answers {description, 1, BYTE log type, BYTE count, rows}
    /// (connection 3; a failed select gives result 7); the insert runs on connection 5 of the log
    /// session (a failure is logged and asserted). The selected rows go back to their table (the
    /// original keeps them).
    /// </summary>
    public override bool Execute()
    {
        if (Mode == ModeSelect)
        {
            BeginResponse(Protocol.ShardOpcodes.AqServerEventLogAck);
            Response!.WriteString(Desc);
            DBTable? table = Services.Db.GetLogTable(ShardLogTableSlot.LogServerEvent);
            if (table == null)
            {
                Diagnostics.AssertFail("AQ_ServerEventLog::Execute: no table");
                Result = AdminQueryResults.Failed;
                return false;
            }
            List<InstanceLogServerEvent> rows = [];
            if (table.SelectCustom(Query, 3, rows, 1) == 0)
            {
                Result = AdminQueryResults.NoRow;
                table.FreeRecords(rows);
                return false;
            }
            Response.WriteByte(1).WriteByte(LogType).WriteByte((byte)rows.Count);
            WriteLogRows(Response, rows);
            table.FreeRecords(rows);
            return true;
        }
        if (Mode == ModeInsert)
        {
            int nResult = Services.ServerEvents.ExecDirect(true, Mode, Query, false, out _);
            if ((nResult & ~1) == 0)
                return true;
            Log.Printf(LogFlags.FatalToFile, $"AQ_ServerEventLog Query Failed!! Query : {Query}");
            Diagnostics.AssertFail("AQ_ServerEventLog::Execute: insert");
            return false;
        }
        Log.Printf(LogFlags.FatalToFile, "Failed to AQ_ServerEventLog Work!!");
        Diagnostics.AssertFail("AQ_ServerEventLog::Execute");
        return false;
    }

    /// <summary>OnComplete (0x47bb40): the answer of a select; an insert has none.</summary>
    public override bool OnComplete() => Mode != ModeSelect || base.OnComplete();

    /// <summary>OnFail (0x47bb60): the failure answer of a select; an insert has none.</summary>
    public override bool OnFail() => Mode != ModeSelect || base.OnFail();

    /// <summary>
    /// WriteLogRows (0x47bec0): per row {ID, EventTime (16 bytes), ServerEventID, BYTE LogType,
    /// description}, then the time of the last row as text.
    /// </summary>
    public static void WriteLogRows(MassiveMsg msg, IReadOnlyList<InstanceLogServerEvent> rows)
    {
        InstanceLogServerEvent? last = null;
        foreach (InstanceLogServerEvent row in rows)
        {
            last = row;
            msg.WriteInt32(row.ID);
            AdminQueryText.WriteTimestamp(msg, row.EventTime);
            msg.WriteInt32(row.ServerEventID);
            msg.WriteByte((byte)row.LogType);
            msg.WriteString(row.strDesc);
        }
        if (last != null)
            AdminQueryText.WriteTimeText(msg, last.EventTime);
    }

    /// <summary>ReleaseId (0x47a810): the request reset; the description is cleared too (the original keeps it and the next request appends to it).</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Desc = string.Empty;
        Query = string.Empty;
    }
}
