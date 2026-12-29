using System.Globalization;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// A schedule log row (_LogSchedule, kind 6; AsyncQuery_LogWriter.cpp:263): {CALL _AddLogSchedule
/// ('module', server ID, 'define', schedule ID, 'state', 'local time')}.
/// </summary>
public sealed class ScheduleLogEntry : LogEntry
{
    /// <inheritdoc/>
    public override int Kind => 6;
    /// <summary>m_strModule ("SR_GameServer").</summary>
    public string Module { get; set; } = string.Empty;
    /// <summary>m_dwServerID: the server body ID (-1 without the body).</summary>
    public uint ServerID { get; set; }
    /// <summary>m_strDefine: the define of the schedule.</summary>
    public string Define { get; set; } = string.Empty;
    /// <summary>m_dwScheduleID.</summary>
    public uint ScheduleID { get; set; }
    /// <summary>m_strState: "Start" or "End".</summary>
    public string State { get; set; } = string.Empty;
    /// <summary>The local time of the row (CDateTime(_time32(NULL)) when the statement is made). Not in the original: a test hook.</summary>
    public Func<DateTime> Clock { get; set; } = static () => DateTime.Now;

    /// <summary>_LogSchedule::MakeQuery: the statement with the current local time.</summary>
    public override string MakeQuery()
    {
        DateTime now = Clock();
        return Cut(string.Create(CultureInfo.InvariantCulture,
            $"{{CALL _AddLogSchedule ('{Module}', {unchecked((int)ServerID)}, '{Define}', {unchecked((int)ScheduleID)}, '{State}', " +
            $"'{now.Year:00}-{now.Month:00}-{now.Day:00} {now.Hour:00}:{now.Minute:00}:{now.Second:00}')}}"));
    }
}

public sealed partial class LogBuilder
{
    /// <summary>
    /// CMainProcess::PostJobToTask to m_apOverlapTask[6] (CLogBuilder::LogSchedule): posts the job;
    /// false without the task. Null: nothing is posted.
    /// </summary>
    public Func<LogWriteJob, bool>? SchedulePoster { get; set; }

    /// <summary>
    /// CLogBuilder::LogSchedule (Transaction.cpp:613): a schedule row of the module, server, define,
    /// schedule ID and state to the seventh overlap task.
    /// </summary>
    public void LogSchedule(string module, uint dwServerID, string define, uint dwScheduleID, string state)
    {
        ScheduleLogEntry entry = new() { Module = module, ServerID = dwServerID, Define = define, ScheduleID = dwScheduleID, State = state };
        LogWriteJob job = LogWriteJob.Create(Owner?.Invoke(), queries(), entry, CountQuery);
        if (SchedulePoster != null && SchedulePoster(job))
            return;
        job.ReturnToPool();
    }
}
