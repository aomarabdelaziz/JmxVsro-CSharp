using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// AQ_TimedJob (AsyncQuery_TimedJob.cpp; job type 10): inserts the record of a new timed job of a
/// player; the procedure's return value is the record ID the answer gives the job
/// (<see cref="PlayerCharacter.OnTimedJobSaved"/>).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes a job per insert.</remarks>
public class TimedJobInsertJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_TIMED_JOB: the job type CGObjPC::OnQuerySucceeded / OnQueryFailed switch on.</summary>
    public const int QueryType = 10;

    /// <summary>The game.</summary>
    protected Game Game { get; } = game;
    /// <summary>+28 m_nResult: the procedure's return value (the record ID).</summary>
    public int Result { get; private set; }
    /// <summary>+30 m_dwJID: the player.</summary>
    public uint JID { get; protected set; }
    /// <summary>+38 m_pTimedJob: the timed job.</summary>
    public TimedJob? TimedJob { get; protected set; }
    /// <summary>+3C m_strQuery: the insert statement.</summary>
    public string Query { get; protected set; } = string.Empty;
    /// <summary>+58 m_dwReleaseIfNoPC: the timed job is released when the player is not found (AddGuildLeaveJob).</summary>
    public bool ReleaseIfNoPlayer { get; set; }

    /// <summary>
    /// AQ_TimedJob::vf12 (0x463150): the job of a player (asserted) for a timed job with a record
    /// and no record ID (asserted); false when the timed job builds no statement.
    /// </summary>
    public virtual bool Init(CharacterObject owner, TimedJob timedJob)
    {
        if (owner is not PlayerCharacter pc)
        {
            Diagnostics.AssertFail("AQ_TimedJob::Init: not a player");
            return false;
        }
        if (pc.CharID == 0 || timedJob.Record == null || timedJob.RecordID != 0)
        {
            Diagnostics.AssertFail("AQ_TimedJob::Init: the timed job");
            return false;
        }
        Init(Game.Services.HasMain ? Game.Services.Main.MainTask : null);
        AcquireId();
        if (timedJob.BuildInsertQuery() is not { } sql)
            return false;
        Query = sql;
        JID = pc.JID;
        TimedJob = timedJob;
        ReleaseIfNoPlayer = false;
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_TimedJob::vf06 (0x463200): false without a JID or a statement; the statement with its
    /// return value on connection 0; true when the value is above 0. An ODBC error is logged ("DB
    /// Query Error(%d): %s") and fails the job.
    /// </summary>
    public override bool Execute()
    {
        if (JID == 0 || Query.Length == 0)
            return false;
        Game.CountQuery();
        Result = 0;
        int nResult = Game.Services.Queries.ExecuteWithReturnValue(Query, out int nValue);
        Result = nValue;
        if ((nResult & ~1) == 0)
            return Result > 0;
        Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>
    /// AQ_TimedJob::vf07 (0x4632B0): the player of the JID gets the answer
    /// (<see cref="PlayerCharacter.OnTimedJobQueryResult"/>); without the player a job that
    /// releases (<see cref="ReleaseIfNoPlayer"/>) releases the timed job.
    /// </summary>
    public override bool OnComplete()
    {
        Answer(true);
        return true;
    }

    /// <summary>AQ_TimedJob::vf08 (0x4632F0): as <see cref="OnComplete"/>, with the failure.</summary>
    public override bool OnFail()
    {
        Answer(false);
        return true;
    }

    /// <summary>The answer to the owner (the player here, the pet in AQ_TimedJobForPet).</summary>
    protected virtual void Answer(bool bSucceeded)
    {
        if (Game.FindPlayerByJID(JID) is { } pc)
            pc.OnTimedJobQueryResult(Game, this, bSucceeded);
        else if (ReleaseIfNoPlayer)
            TimedJob?.Release();
    }

    /// <summary>sub_44E370: the player of the JID is busy.</summary>
    public void OnPost() => Game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);

    /// <summary>sub_44E390: the player of the JID is free again.</summary>
    public void OnUnpost() => Game.FindPlayerByJID(JID)?.SetAsyncQueryPending(0);

    /// <summary>AQ_TimedJob::vf02 (0x463130): the members are cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        JID = 0;
        Result = 0;
        TimedJob = null;
        Query = string.Empty;
    }
}
