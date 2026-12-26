using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// AQ_BrutalQuery (vftable 0xAE367C, AsyncQuery.cpp:490 / 1031): one statement text on the shard
/// database (connection 0), without an answer to anybody.
/// </summary>
public sealed class BrutalQueryJob : OverlapJobLocal
{
    private readonly IShardQueries _db;
    private readonly Action? _countQuery;

    private BrutalQueryJob(IShardQueries db, string sql, Action? countQuery)
    {
        _db = db;
        Query = sql;
        _countQuery = countQuery;
    }

    /// <summary>+28 m_strQuery: the statement.</summary>
    public string Query { get; private set; }

    /// <summary>AQ_BrutalQuery::Alloc + Init (AsyncQuery.cpp:1031): the job of the statement, owned by <paramref name="owner"/>.</summary>
    public static BrutalQueryJob Create(ProcessTask? owner, IShardQueries db, string sql, Action? countQuery)
    {
        BrutalQueryJob job = new(db, sql, countQuery);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_BrutalQuery::Execute (vf06, 0x441fd0): false for an empty statement; the statement with
    /// ExecDirectWithReturnValue; an ODBC error is logged ("AQ_BrutalQuery::DB Query Error") and
    /// fails the job.
    /// </summary>
    public override bool Execute()
    {
        if (Query.Length == 0)
            return false;
        _countQuery?.Invoke();
        int nResult = _db.Execute(Query);
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(LogFlags.Fatal, $"AQ_BrutalQuery::DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <inheritdoc/>
    public override bool OnComplete() => true;

    /// <inheritdoc/>
    public override bool OnFail() => true;

    /// <summary>AQ_BrutalQuery::ReleaseId: the statement is cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Query = string.Empty;
    }
}
