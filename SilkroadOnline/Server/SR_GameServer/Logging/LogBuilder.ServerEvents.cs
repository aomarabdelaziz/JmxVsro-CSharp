using System.Globalization;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// A server event log row (_LogServerEvent, kind 5): {CALL _AddLogServerEvent (event ID, type,
/// 'desc')}. The text goes into the statement as it is, as in the original.
/// </summary>
public sealed class ServerEventLogEntry : LogEntry
{
    /// <inheritdoc/>
    public override int Kind => 5;
    /// <summary>m_dwEventID: 0 makes AQ_LogWriter::InitServerEvent fail.</summary>
    public uint EventID { get; set; }
    /// <summary>m_byType (4 for CLogBuilder::LogServerEvent).</summary>
    public byte Type { get; set; }
    /// <summary>m_strDesc.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>_LogServerEvent::MakeQuery: "{CALL _AddLogServerEvent (%d,%d,'%s')}".</summary>
    public override string MakeQuery() => Cut(string.Create(CultureInfo.InvariantCulture,
        $"{{CALL _AddLogServerEvent ({unchecked((int)EventID)},{Type},'{Description}')}}"));
}

public sealed partial class LogBuilder
{
    /// <summary>
    /// CMainProcess::PostJobToTask to m_apOverlapTask[5] (CLogBuilder::PostServerEventLog): posts the
    /// job; false without the task. Null: nothing is posted.
    /// </summary>
    public Func<LogWriteJob, bool>? ServerEventPoster { get; set; }

    /// <summary>
    /// CLogBuilder::LogServerEvent (Transaction.cpp:601): a row of type 4 with the text; nothing for
    /// the event ID 0.
    /// </summary>
    public void LogServerEvent(uint dwEventID, string? desc)
    {
        if (dwEventID == 0)
            return;
        ServerEventLogEntry entry = new() { EventID = dwEventID, Type = 4, Description = desc ?? string.Empty };
        PostServerEventLog(entry);
    }

    /// <summary>CLogBuilder::PostServerEventLog (Transaction.cpp:564): the write job to the sixth overlap task; false when it is not posted.</summary>
    private bool PostServerEventLog(ServerEventLogEntry entry)
    {
        LogWriteJob? job = LogWriteJob.Create(Owner?.Invoke(), queries(), entry, CountQuery);
        if (job == null)
            return false;
        if (ServerEventPoster != null && ServerEventPoster(job))
            return true;
        job.ReturnToPool();
        return false;
    }
}
