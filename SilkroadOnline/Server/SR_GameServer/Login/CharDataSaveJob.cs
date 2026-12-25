using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Login;

/// <summary>
/// The save of a player's data on an overlap task (AQ_CharDataSaver, AsyncQuery.cpp): the
/// statements are collected on the owner task when the job is made (<see cref="PlayerCharacter.CollectSaveQueries"/>),
/// run on the task, and the answer goes to the lobby (a player saved when leaving) or to the
/// player (a save while playing) on the owner task.
/// </summary>
/// <remarks>
/// The original keeps the job in a class pool and sets the player's async-query flag when the job
/// is posted (OnPost / OnUnpost); the port makes a job per save, and the flag and the player's
/// answer (OnAsyncQueryResult) come with the saves while playing (part 3).
/// </remarks>
public sealed class CharDataSaveJob : OverlapJobLocal
{
    private readonly List<string> _queries = [];
    private readonly IShardQueries _db;
    private readonly Lobby? _lobby;
    private readonly Func<uint, PlayerCharacter?> _findPlayer;
    private readonly Action? _countQuery;

    private CharDataSaveJob(IShardQueries db, Lobby? lobby, Func<uint, PlayerCharacter?> findPlayer, Action? countQuery)
    {
        _db = db;
        _lobby = lobby;
        _findPlayer = findPlayer;
        _countQuery = countQuery;
    }

    /// <summary>m_dwJID: the account of the player.</summary>
    public uint JID { get; private set; }
    /// <summary>m_nNotifyPC: the answer goes to the player (it was in the world), not the lobby.</summary>
    public bool NotifyPlayer { get; private set; }
    /// <summary>m_listQuery: the statements to run.</summary>
    public IReadOnlyList<string> Queries => _queries;
    /// <summary>m_nSaved: the statements that ran without error.</summary>
    public int Saved { get; private set; }

    /// <summary>
    /// AQ_CharDataSaver::Alloc + Init (sub_441200): the job owned by <paramref name="owner"/> with
    /// the statements of the parts <paramref name="nMask"/> of the player; null when there is
    /// nothing to save (the job goes back to its pool).
    /// </summary>
    /// <param name="owner">The owner task (the main task).</param>
    /// <param name="db">The shard queries.</param>
    /// <param name="lobby">The lobby (the answer of a player that left the world).</param>
    /// <param name="findPlayer">CGame::FindPCByJID (the answer of a player in the world).</param>
    /// <param name="player">The player.</param>
    /// <param name="nMask">The parts (<see cref="PlayerCharacter.SaveParts"/>), -1 for all.</param>
    /// <param name="countQuery">InterlockedIncrement(&amp;g_lQueryCount) per statement.</param>
    public static CharDataSaveJob? Create(ProcessTask? owner, IShardQueries db, Lobby? lobby,
                                          Func<uint, PlayerCharacter?> findPlayer, PlayerCharacter player,
                                          int nMask, Action? countQuery = null)
    {
        CharDataSaveJob job = new(db, lobby, findPlayer, countQuery)
        {
            NotifyPlayer = player.IsSpawnedForClient,
            JID = player.JID,
        };
        player.CollectSaveQueries(job._queries, nMask);
        if (job._queries.Count == 0)
            return null;
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_CharDataSaver::Execute: each statement (an empty one asserts) on connection 0; a result
    /// with a bit above bit 0 is logged, else counted as saved. The job always succeeds.
    /// </summary>
    public override bool Execute()
    {
        Saved = 0;
        foreach (string sql in _queries)
        {
            if (sql.Length == 0)
            {
                Diagnostics.AssertFail("AQ_CharDataSaver::Execute: empty statement");
                continue;
            }
            _countQuery?.Invoke();
            int nResult = _db.Execute(sql);
            if ((nResult & ~1) != 0)
                Diagnostics.Log(LogFlags.Fatal, $"AQ_CharDataSaver::DB Query Error({nResult}): {sql}");
            else
                ++Saved;
        }
        return true;
    }

    /// <summary>AQ_CharDataSaver::OnComplete: the answer, succeeded.</summary>
    public override bool OnComplete()
    {
        Report(true);
        return true;
    }

    /// <summary>AQ_CharDataSaver::OnFail: the answer, failed.</summary>
    public override bool OnFail()
    {
        Report(false);
        return true;
    }

    /// <summary>
    /// AQ_CharDataSaver::Report: the lobby gets the result of a player that left the world; a player
    /// in the world gets it if it is still there.
    /// </summary>
    private void Report(bool bSucceeded)
    {
        if (JID == 0)
            Diagnostics.AssertFail("AQ_CharDataSaver::Report: no JID");
        if (!NotifyPlayer)
        {
            if (_lobby == null)
                Diagnostics.AssertFail("AQ_CharDataSaver::Report: no lobby");
            _lobby?.OnCharDataSaved(JID, bSucceeded);
            return;
        }
        _findPlayer(JID)?.OnAsyncQueryResult(this, bSucceeded);
    }

    /// <inheritdoc/>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        JID = 0;
    }
}
