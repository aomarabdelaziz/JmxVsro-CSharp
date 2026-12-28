using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// AQ_GuildQuery (vftable 0xAE3614, AsyncQuery.cpp:320): kind 0 only, the master election check
/// "{?=CALL _Guild_Master_Election_Available (%d,%d)}" of a guild (its master's CharID and 45) on
/// connection 1 with the return value. The answer goes to <see cref="GuildManager.OnQueryDone"/>
/// on the main thread.
/// </summary>
public sealed class GuildQueryJob : OverlapJobLocal
{
    /// <summary>The kind of the election check.</summary>
    public const int KindElectionCheck = 0;

    private readonly GuildManager _manager;
    private readonly IShardQueries _db;
    private readonly Action? _countQuery;

    private GuildQueryJob(GuildManager manager, IShardQueries db, Action? countQuery)
    {
        _manager = manager;
        _db = db;
        _countQuery = countQuery;
    }

    /// <summary>+28 m_nKind (0 the election check).</summary>
    public int Kind { get; private set; }
    /// <summary>+2C m_dwGuildID.</summary>
    public uint GuildID { get; private set; }
    /// <summary>+30 m_dw30: the JID of the requesting player.</summary>
    public uint JID { get; private set; }
    /// <summary>+38 m_nResult: the return value of the procedure.</summary>
    public int Result { get; set; }
    /// <summary>m_strQuery: the statement.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>AQ_GuildQuery::Alloc (sub_441900): a new job with its ID, owned by the task.</summary>
    public static GuildQueryJob Create(GuildManager manager, ProcessTask? owner, IShardQueries db, Action? countQuery)
    {
        GuildQueryJob job = new(manager, db, countQuery);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <summary>
    /// AQ_GuildQuery::InitElectionCheck (sub_441940): kind 0, the guild, the JID and the statement
    /// with the CharID of the guild's master record (the DWORD +0x1C of the record +0x08).
    /// </summary>
    public bool InitElectionCheck(Guild guild, uint dwJID)
    {
        Kind = KindElectionCheck;
        GuildID = guild.GetID();
        JID = dwJID;
        int nMasterCharID = guild.MasterRecord?.CharID ?? 0;
        Query = $"{{?=CALL _Guild_Master_Election_Available ({nMasterCharID},{45})}}";
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_GuildQuery::Execute (vf06, 0x441a30): false for an empty statement; another kind than 0
    /// asserts; the statement with its return value into <see cref="Result"/>; an ODBC error is
    /// logged ("AQ_GuildQuery::DB Query Error") and fails the job.
    /// </summary>
    public override bool Execute()
    {
        if (Query.Length == 0)
            return false;
        if (Kind != KindElectionCheck)
        {
            Diagnostics.AssertFail("AQ_GuildQuery::Execute: kind " + Kind);
            return false;
        }
        _countQuery?.Invoke();
        int nResult = _db.CallWithReturnValue(Query, false, out long nValue);
        Result = (int)nValue;
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(LogFlags.Fatal, $"AQ_GuildQuery::DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_GuildQuery::OnComplete (vf07, 0x441ac0): CGuildManager::OnQueryDone (true).</summary>
    public override bool OnComplete()
    {
        _manager.OnQueryDone(this, true);
        return true;
    }

    /// <summary>AQ_GuildQuery::OnFail (vf08, 0x441ae0): CGuildManager::OnQueryDone (false).</summary>
    public override bool OnFail()
    {
        _manager.OnQueryDone(this, false);
        return true;
    }

    /// <summary>AQ_GuildQuery::ReleaseId (vf02, 0x441a10): the values and the statement are cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        GuildID = 0;
        JID = 0;
        Result = 0;
        Query = string.Empty;
    }
}
