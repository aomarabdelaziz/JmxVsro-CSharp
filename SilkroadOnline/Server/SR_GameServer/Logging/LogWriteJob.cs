namespace JmxVsro.GameServer.Logging;

/// <summary>
/// The write of one log row on an overlap task (AQ_LogWriter, AsyncQuery_LogWriter.cpp): its
/// statement on the connection of its kind of the log session. Nothing is answered.
/// </summary>
/// <remarks>The original keeps the job in a class pool with a copy of each kind of row; the port makes a job per row.</remarks>
public sealed class LogWriteJob : OverlapJobLocal
{
    private readonly ILogQueries _db;
    private readonly Action? _countQuery;

    private LogWriteJob(ILogQueries db, LogEntry entry, Action? countQuery)
    {
        _db = db;
        Entry = entry;
        _countQuery = countQuery;
    }

    /// <summary>m_pLog: the row.</summary>
    public LogEntry? Entry { get; private set; }

    /// <summary>
    /// AQ_LogWriter::Alloc + InitChar: the job of a character row, owned by
    /// <paramref name="owner"/>; null for a row without CharID.
    /// </summary>
    public static LogWriteJob? Create(ProcessTask? owner, ILogQueries db, CharLogEntry entry, Action? countQuery = null)
    {
        if (entry.CharID == 0)
            return null;
        LogWriteJob job = new(db, entry, countQuery);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <summary>
    /// AQ_LogWriter::Alloc + InitItem: the job of an item row, owned by <paramref name="owner"/>;
    /// null for a row without CharID.
    /// </summary>
    public static LogWriteJob? Create(ProcessTask? owner, ILogQueries db, ItemLogEntry entry, Action? countQuery = null)
    {
        if (entry.CharID == 0)
            return null;
        LogWriteJob job = new(db, entry, countQuery);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <summary>
    /// AQ_LogWriter::Alloc + InitServerEvent (AsyncQuery_LogWriter.cpp:375): the job of a server
    /// event row, owned by <paramref name="owner"/>; null for a row without event ID.
    /// </summary>
    public static LogWriteJob? Create(ProcessTask? owner, ILogQueries db, ServerEventLogEntry entry, Action? countQuery = null)
    {
        if (entry.EventID == 0)
            return null;
        LogWriteJob job = new(db, entry, countQuery);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <summary>
    /// AQ_LogWriter::Alloc + InitSchedule (AsyncQuery_LogWriter.cpp:389): the job of a schedule row,
    /// owned by <paramref name="owner"/> (InitSchedule never fails).
    /// </summary>
    public static LogWriteJob Create(ProcessTask? owner, ILogQueries db, ScheduleLogEntry entry, Action? countQuery = null)
    {
        LogWriteJob job = new(db, entry, countQuery);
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
        string sql = Entry.MakeQuery();
        return (_db.Execute(Entry.Kind, sql) & ~1) == 0;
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
