using JmxVsro.BSLib.DB;
using JmxVsro.BSLib.NewSchedule;
using JmxVsro.BSLib.Util;
using JmxVsro.ShardManager.Protocol;
using JmxVsro.ShardManager.Siege;

namespace JmxVsro.ShardManager.Schedules;

/// <summary>
/// The schedules of the shard (CShard_ScheduleManager g_ShardScheduleManager, vftable 0x7957c8;
/// ShardSchedule.cpp): the _RefScheduleDefine / _Schedule tables as schedule groups and the begin
/// / end event queue of the BSLib NewSchedule manager. Events go to the executor
/// (<see cref="ShardScheduleExecutor"/>); SCHEDULE_DEF_SPECIAL_GOODS_SELL goes straight to the
/// game servers.
/// </summary>
public sealed class ShardScheduleManager(ShardServices services) : ScheduleManager
{
    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>Not in the original: receives the 0x34FE broadcasts of the manager instead of the game servers (tests).</summary>
    internal Action<Msg>? BroadcastSink { get; set; }

    /// <summary>
    /// IsServerBodyReady (0x663cf0): the own server body is in state 5 or later; without one it is
    /// logged ("g_pServerBodyOfMyself is NULL") and false.
    /// </summary>
    public bool IsServerBodyReady()
    {
        if (ServerArch.SelfBody is not { } self)
        {
            Log.Printf(LogFlags.FatalToFile, "Schedule Manager : g_pServerBodyOfMyself is NULL !!");
            return false;
        }
        return self.State >= 5;
    }

    /// <summary>
    /// Slot 0 RebuildEventList (0x663660): CSiegeFortressMgr::InitSiegeScheduleTimes (the siege
    /// periods into the main process's siege times), then the queue.
    /// </summary>
    public override void RebuildEventList()
    {
        InitSiegeScheduleTimes();
        base.RebuildEventList();
    }

    /// <summary>
    /// CSiegeFortressMgr::InitSiegeScheduleTimes (0x668920): the begin of the previous
    /// SCHEDULE_DEF_SIEGE_PERIOD, the next one and the next SCHEDULE_DEF_SIEGE_REQUEST_PERIOD at
    /// now (one period each; a zeroed period when there is none) into the main process's siege
    /// times (<see cref="SiegeFortressManager.InitSiegeScheduleTimes"/>).
    /// </summary>
    public void InitSiegeScheduleTimes()
    {
        if (!services.HasMain)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::InitSiegeScheduleTimes: no main process");
            return;
        }
        DateTime32 now = Clock();
        ScheduleEntry prev = FirstPeriod(true, ShardScheduleDefines.SiegePeriod, now);
        ScheduleEntry siege = FirstPeriod(false, ShardScheduleDefines.SiegePeriod, now);
        ScheduleEntry request = FirstPeriod(false, ShardScheduleDefines.SiegeRequestPeriod, now);
        SiegeFortressManager.InitSiegeScheduleTimes(services.Main.ShardInfo, prev.Begin, siege.Begin, siege.End,
                                                    request.Begin, request.End);
    }

    /// <summary>The first period of GetPrevPeriods / GetNextPeriods(define, 1, now); a zeroed period without one.</summary>
    private ScheduleEntry FirstPeriod(bool bPrev, string define, DateTime32 now)
    {
        List<ScheduleEntry> periods = [];
        if (bPrev)
            GetPrevPeriods(periods, define, 1, now);
        else
            GetNextPeriods(periods, define, 1, now);
        return periods.Count != 0 ? periods[0] : new ScheduleEntry();
    }

    /// <summary>
    /// Slot 2 OnServiceStartSchedule (0x663690): a period running at service start; the job runs
    /// when its define's WorkingStateWhenServiceStart is 0.
    /// </summary>
    public override void OnServiceStartSchedule(ScheduleEvent ev)
    {
        ScheduleGroup? group = ev.Group;
        if (group == null)
        {
            Log.Printf(LogFlags.FatalToFile, "Schedule Manager : Do not Found ScheduleDefine ");
            return;
        }
        ScheduleRule? rule = group.FindActiveSchedule(ev.ScheduleID);
        if (rule == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"Schedule Manager : Do not Found Schedule - {(int)ev.ScheduleID}");
            return;
        }
        ScheduleInfo info = ev.ToScheduleInfo();
        int nState = services.ScheduleExecutor.GetWorkingStateWhenServiceStart(group.GetDefineName());
        if (nState < 0)
            Log.Printf(LogFlags.FatalToFile, $"Schedule Manager : WorkingStateWhenServiceStart is not exist - {group.GetDefineName()}");
        if (nState == 0)
            services.ScheduleExecutor.Dispatch(info);
        Log.Printf(ShardScheduleLog.Flags(services),
                   $"Schedule Manager : Now working.. ! -  {group.GetDefineName()} - {(int)rule.Data.ScheduleID}");
    }

    /// <summary>
    /// Slot 3 OnScheduleEvent (0x663870): SCHEDULE_DEF_SPECIAL_GOODS_SELL goes straight to the game
    /// servers (0x34FE head), the rest to the executor; both logged.
    /// </summary>
    public override void OnScheduleEvent(ScheduleEvent ev)
    {
        ScheduleGroup? group = ev.Group;
        if (group == null)
        {
            Log.Printf(LogFlags.FatalToFile, "Schedule Manager : - Do not found ScheduleDefine !! ] - 0");
            return;
        }
        ScheduleInfo info = ev.ToScheduleInfo();
        if (group.GetDefineName() == ShardScheduleDefines.SpecialGoodsSell)
        {
            BroadcastSchedule(info);
            Log.Printf(ShardScheduleLog.Flags(services),
                       $"Schedule Manager : Schedule processing ({ev.IsBegin}) ! - {group.GetDefineName()} - {(int)ev.ScheduleID}");
        }
        else
        {
            services.ScheduleExecutor.Dispatch(info);
            Log.Printf(ShardScheduleLog.Flags(services),
                       $"Schedule Manager : Schedule processing ({ev.IsBegin}) ! -  {group.GetDefineName()} - {(int)ev.ScheduleID}");
        }
    }

    /// <summary>DumpSchedules (0x663aa0): the event queue into the log.</summary>
    public void DumpSchedules()
    {
        Log.Printf(LogFlags.Warning, "-------------------------------");
        foreach (ScheduleEvent ev in Events)
        {
            string state = ev.IsBegin == 1 ? "START" : "END";
            string time = new DateTime32((int)ev.DueTime).Format();
            Log.Printf(LogFlags.Warning,
                       $"Sschedule Define : {ev.Group!.GetDefineName()}, Schedule Idx : {(int)ev.ScheduleID}, Event Time : {time}, Event State : {state} ");
        }
        Log.Printf(LogFlags.Warning, "-------------------------------");
    }

    /// <summary>BroadcastSchedule (0x664030): 0x34FE {head of info} to every game server.</summary>
    public void BroadcastSchedule(ScheduleInfo info)
    {
        Msg msg = ScheduleMessages.BuildNotify(info);
        if (BroadcastSink != null)
            BroadcastSink(msg);
        else if (services.HasMain)
            services.Main.BroadcastToAllGameServers(msg);
        else
            Diagnostics.AssertFail("CShard_ScheduleManager::BroadcastSchedule: no main process");
    }

    // ---- loading ---------------------------------------------------------------------------------

    /// <summary>
    /// LoadFromDB (0x663d20, OnTickScheduler while not running): SELECT * FROM _RefScheduleDefine
    /// and _Schedule (connection 6, one raw row at a time) into the groups; false when one fails.
    /// Runs on the main thread like the original.
    /// </summary>
    public bool LoadFromDB()
    {
        if (!SelectRows("SELECT * FROM _RefScheduleDefine", ScheduleDefineData.Size, AddDefineRow))
            return false;
        return SelectRows("SELECT * FROM _Schedule", ScheduleData.Size, AddScheduleRow);
    }

    /// <summary>OnScheduleDefineRow (0x663f20): a _RefScheduleDefine row becomes a group.</summary>
    public void AddDefineRow(ReadOnlySpan<byte> row) => AddGroup(ScheduleDefineData.Read(row));

    /// <summary>OnScheduleRow (0x663f70): a _Schedule row (CopyScheduleRow) into its group, logged.</summary>
    public void AddScheduleRow(ReadOnlySpan<byte> row)
    {
        ScheduleData data = CopyScheduleRow(ScheduleData.Read(row));
        AddSchedule(data);
        Log.Printf(LogFlags.Warning, $"[ Schedule Data Inserting ... ] {(int)data.DefineID} - {(int)data.ScheduleID}");
    }

    /// <summary>
    /// The query of LoadFromDB (PrepareScheduleQuery): rows come one at a time into a buffer of
    /// <paramref name="nRowSize"/> bytes that is cleared before each row.
    /// </summary>
    private bool SelectRows(string sql, int nRowSize, RowHandler onRow)
    {
        DBQuery query = new(services.Db.Session, 6, nRowSize);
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
        return query.ExecuteFormat(sql) >= 0;
    }

    /// <summary>A row callback of <see cref="SelectRows"/>.</summary>
    private delegate void RowHandler(ReadOnlySpan<byte> row);

    /// <summary>
    /// sScheduleRow::Copy / CopyScheduleRow (0x663560): field by field into a cleared row; the
    /// weekdays and milliseconds of both dates stay 0.
    /// </summary>
    /// <remarks>
    /// As the original (upstream 1d836e82 / 99207c2a): the dates of the rows are TIMESTAMP_STRUCTs
    /// (year, month, day, hour, minute, second) in the places of the SYSTEMTIMEs, both from the
    /// database (SQL_C_TYPE_TIMESTAMP) and from the console. Copied as SYSTEMTIME fields, the day
    /// took the hour (almost always 0), which moved every begin and end date to the last day of the
    /// month before.
    /// </remarks>
    public static ScheduleData CopyScheduleRow(ScheduleData src)
    {
        ScheduleData dst = src.Clone();
        dst.Begin = FromRowDate(src.Begin);
        dst.End = FromRowDate(src.End);
        return dst;
    }

    /// <summary>
    /// RowDate: a row date read as a SYSTEMTIME whose WORDs are a TIMESTAMP_STRUCT, as a
    /// SYSTEMTIME (weekday and milliseconds 0).
    /// </summary>
    public static ScheduleDate FromRowDate(in ScheduleDate raw) => new()
    {
        Year = raw.Word(0),
        Month = raw.Word(1),
        Day = raw.Word(2),
        Hour = raw.Word(3),
        Minute = raw.Word(4),
        Second = raw.Word(5),
    };

    // ---- periods (the temple gates, 0x7CDC) -----------------------------------------------------

    /// <summary>
    /// GetNextPeriods(list, define, 1, now) (the temple gates, 0x7CDC): the first period of the
    /// define after <paramref name="dwNow"/> (time32); false without one.
    /// </summary>
    public bool GetNextPeriod(string define, uint dwNow, out SchedulePeriod period)
    {
        List<ScheduleEntry> periods = [];
        GetNextPeriods(periods, define, 1, new DateTime32((int)dwNow));
        return ToPeriod(periods, out period);
    }

    /// <summary>
    /// GetPrevPeriods(list, define, 1, now) (the temple gates, 0x7CDC): the last period of the
    /// define before <paramref name="dwNow"/> (time32); false without one.
    /// </summary>
    public bool GetPrevPeriod(string define, uint dwNow, out SchedulePeriod period)
    {
        List<ScheduleEntry> periods = [];
        GetPrevPeriods(periods, define, 1, new DateTime32((int)dwNow));
        return ToPeriod(periods, out period);
    }

    private static bool ToPeriod(List<ScheduleEntry> periods, out SchedulePeriod period)
    {
        if (periods.Count == 0)
        {
            period = default;
            return false;
        }
        ScheduleEntry first = periods[0];
        period = new SchedulePeriod((uint)first.Begin, (uint)first.End, first.Name);
        return true;
    }
}

/// <summary>
/// A period of a schedule as the temple gates read it (NewSchedule::sSchedulePeriod: tBegin,
/// tEnd, strName; the library's <see cref="ScheduleEntry"/>). Added by wave 3c.
/// </summary>
/// <param name="Begin">tBegin (time32).</param>
/// <param name="End">tEnd (time32).</param>
/// <param name="Param">strName: the parameter text of the schedule.</param>
public readonly record struct SchedulePeriod(uint Begin, uint End, string Param);
