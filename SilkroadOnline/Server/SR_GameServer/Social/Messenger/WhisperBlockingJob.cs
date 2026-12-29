using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// AQ_WhisperBlockingJob (AsyncQuery_WhisperBlockingJob.cpp; job type 25): adds (kind 1) or
/// removes (kind 2) a name of the player's blocked whisperers in the database
/// (_BlockedWhisperer_Add / _BlockedWhisperer_Remove). The procedure's return value is the result
/// the block list reads (<see cref="WhisperManager.OnJobDone"/>).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes a job per request.</remarks>
public sealed class WhisperBlockingJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_Base::m_nType: the job type CGObjPC::OnQuerySucceeded / OnQueryFailed switch on.</summary>
    public const int QueryType = 25;
    /// <summary>The size of m_szName (the name must be shorter).</summary>
    public const int NameSize = 0x80;

    /// <summary>+28 m_nResult: the procedure's return value.</summary>
    public int Result { get; private set; }
    /// <summary>+30 m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>+34 m_szName: the name.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>+B4 m_strQuery: the statement.</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>+D0 m_nKind: 1 add, 2 remove.</summary>
    public int Kind { get; private set; }

    /// <summary>
    /// AQ_WhisperBlockingJob::Init (sub_44E0F0): kind 1 "{?=CALL _BlockedWhisperer_Add (%d, '%s')}",
    /// 2 "{?=CALL _BlockedWhisperer_Remove (%d, '%s')}" with the player's CharID and the name; the
    /// JID and the name are kept. False (asserted) for CharID 0, a name of 0x80 characters or more,
    /// or another kind.
    /// </summary>
    public bool Init(int nKind, string name, PlayerCharacter pc)
    {
        if (pc.CharID == 0 || name.Length >= NameSize)
        {
            Diagnostics.AssertFail("AQ_WhisperBlockingJob::Init: player / name");
            return false;
        }
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        Kind = nKind;
        string proc;
        if (nKind == WhisperManager.KindAdd)
            proc = "_BlockedWhisperer_Add";
        else if (nKind == WhisperManager.KindRemove)
            proc = "_BlockedWhisperer_Remove";
        else
        {
            Diagnostics.AssertFail("AQ_WhisperBlockingJob::Init: kind " + nKind);
            return false;
        }
        Query = string.Create(CultureInfo.InvariantCulture, $"{{?=CALL {proc} ({unchecked((int)pc.CharID)}, '{name}')}}");
        JID = pc.JID;
        Name = name;
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_WhisperBlockingJob::Execute (0x44E250): false without a JID or a statement; the statement
    /// with its return value on connection 0; true when the value is above 0. An ODBC error is
    /// logged ("DB Query Error(%d): %s") and fails the job.
    /// </summary>
    public override bool Execute()
    {
        if (JID == 0 || Query.Length == 0)
            return false;
        game.CountQuery();
        Result = 0;
        int nResult = game.Services.Queries.ExecuteWithReturnValue(Query, out int nValue);
        Result = nValue;
        if ((nResult & ~1) == 0)
            return Result > 0;
        Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_WhisperBlockingJob::OnPost (sub_44E370): the player of the JID is busy.</summary>
    public void OnPost() => game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);

    /// <summary>AQ_WhisperBlockingJob::OnUnpost (sub_44E390): the player of the JID is free again.</summary>
    public void OnUnpost() => game.FindPlayerByJID(JID)?.SetAsyncQueryPending(0);

    /// <summary>
    /// AQ_WhisperBlockingJob::OnComplete (sub_44E310): CGObjPC::OnAsyncQueryResult (job, TRUE) of
    /// the player of the JID; OnQuerySucceeded (type 25): the block list's answer
    /// (<see cref="WhisperManager.OnJobDone"/>), then OnUnpost; a failed answer logs "AQ succeeded
    /// but AsyncQueryCompleted() error occurred [AQType: 25]" and disconnects (4).
    /// </summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is not { } pc)
            return true;
        if (WhisperManager.OnJobDone(pc, this))
        {
            OnUnpost();
            return true;
        }
        Diagnostics.Log(LogFlags.Warning, $"AQ succeeded but AsyncQueryCompleted() error occurred [AQType: {QueryType}]");
        game.DisconnectPlayer(pc, 4);
        return true;
    }

    /// <summary>
    /// AQ_WhisperBlockingJob::OnFail (sub_44E340): CGObjPC::OnAsyncQueryResult (job, FALSE);
    /// OnQueryFailed has no case for type 25: "AQ Failed! Log out!! [AQType: 25]" and the player is
    /// disconnected (4).
    /// </summary>
    public override bool OnFail()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {QueryType}]");
            game.DisconnectPlayer(pc, 4);
        }
        return true;
    }

    /// <summary>AQ_WhisperBlockingJob::ReleaseId (0x44E0C0): the members are cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        JID = 0;
        Result = 0;
        Name = string.Empty;
        Kind = 0;
        Query = string.Empty;
    }
}
