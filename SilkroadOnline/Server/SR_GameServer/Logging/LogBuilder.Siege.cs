using System.Globalization;

namespace JmxVsro.GameServer.Logging;

// The fortress log of the siege (Transaction.cpp CLogBuilder::LogSiegeFortress /
// PostSiegeFortressLog, AsyncQuery_LogWriter.cpp _LogSiegeFortress / AQ_LogWriter::InitSiegeFortress).
public sealed partial class LogBuilder
{
    /// <summary>
    /// CMainProcess::PostJobToTask to m_apOverlapTask[4]: posts the fortress log job; false without
    /// the task (the job then goes back to its pool). Null: nothing is posted. The siege fortress
    /// manager sets it when the game has its main process.
    /// </summary>
    public Func<SiegeFortressLogJob, bool>? SiegeFortressPoster { get; set; }

    /// <summary>
    /// CLogBuilder::LogSiegeFortress: nothing for FortressID 0; else the row {FortressID, operation,
    /// the three values, the text (null: empty)} to the fifth overlap task (PostSiegeFortressLog).
    /// </summary>
    public bool LogSiegeFortress(uint dwFortressID, string? desc, byte byOperation, uint dw10, uint dw14, uint dw18)
    {
        if (dwFortressID == 0)
            return false;
        SiegeFortressLogEntry entry = new()
        {
            FortressID = dwFortressID,
            Operation = byOperation,
            Data10 = dw10,
            Data14 = dw14,
            Data18 = dw18,
            Description = desc ?? string.Empty,
        };
        SiegeFortressLogJob? job = SiegeFortressLogJob.Create(Owner?.Invoke(), queries(), entry, CountQuery);
        if (job == null)
            return false;
        if (SiegeFortressPoster != null && SiegeFortressPoster(job))
            return true;
        job.ReturnToPool();
        return false;
    }
}

/// <summary>A fortress log row (_LogSiegeFortress, kind 4): {CALL _ADDLOGSIEGEFORTRESS (FortressID, operation, d10, d14, d18, 'desc')}.</summary>
public sealed class SiegeFortressLogEntry : LogEntry
{
    /// <inheritdoc/>
    public override int Kind => 4;
    /// <summary>m_dwFortressID.</summary>
    public uint FortressID { get; set; }
    /// <summary>m_byOperation.</summary>
    public byte Operation { get; set; }
    /// <summary>m_dw10.</summary>
    public uint Data10 { get; set; }
    /// <summary>m_dw14.</summary>
    public uint Data14 { get; set; }
    /// <summary>m_dw18.</summary>
    public uint Data18 { get; set; }
    /// <summary>m_strDesc.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>_LogSiegeFortress::MakeQuery: "{CALL _ADDLOGSIEGEFORTRESS (%d,%u,%d,%d,%d,'%s')}" (the text as it is).</summary>
    public override string MakeQuery() => Cut(string.Create(CultureInfo.InvariantCulture,
        $"{{CALL _ADDLOGSIEGEFORTRESS ({unchecked((int)FortressID)},{Operation},{unchecked((int)Data10)},{unchecked((int)Data14)},{unchecked((int)Data18)},'{Description}')}}"));
}

/// <summary>
/// The write of a fortress log row (AQ_LogWriter with its _LogSiegeFortress): the statement on
/// connection 4 of the log session. Nothing is answered.
/// </summary>
/// <remarks>
/// The port keeps the fortress row in its own job class next to <see cref="LogWriteJob"/> (the
/// original's AQ_LogWriter holds one copy of each kind of row).
/// </remarks>
public sealed class SiegeFortressLogJob : OverlapJobLocal
{
    private readonly ILogQueries _db;
    private readonly Action? _countQuery;

    private SiegeFortressLogJob(ILogQueries db, SiegeFortressLogEntry entry, Action? countQuery)
    {
        _db = db;
        Entry = entry;
        _countQuery = countQuery;
    }

    /// <summary>m_pLog: the row.</summary>
    public SiegeFortressLogEntry? Entry { get; private set; }

    /// <summary>
    /// AQ_LogWriter::Alloc + InitSiegeFortress: the job of the row, owned by
    /// <paramref name="owner"/>; null for a row without FortressID.
    /// </summary>
    public static SiegeFortressLogJob? Create(ProcessTask? owner, ILogQueries db, SiegeFortressLogEntry entry, Action? countQuery = null)
    {
        if (entry.FortressID == 0)
            return null;
        SiegeFortressLogJob job = new(db, entry, countQuery);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_LogWriter::Execute: the statement on the connection of the row's kind; true for the results 0 / 1.</summary>
    public override bool Execute()
    {
        if (Entry == null)
        {
            Util.Diagnostics.AssertFail("AQ_LogWriter::Execute: no row");
            return false;
        }
        _countQuery?.Invoke();
        return (_db.Execute(Entry.Kind, Entry.MakeQuery()) & ~1) == 0;
    }

    /// <inheritdoc/>
    public override bool OnComplete() => true;

    /// <inheritdoc/>
    public override bool OnFail() => true;

    /// <inheritdoc/>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Entry = null;
    }
}
