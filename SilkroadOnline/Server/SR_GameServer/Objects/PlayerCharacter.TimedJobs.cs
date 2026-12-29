using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The answers of the timed job inserts (GObjPC.cpp: OnTimedJobSaved, CGObjPC::OnQueryFailed type 10).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC::OnAsyncQueryResult for an AQ_TimedJob (type 10). Succeeded (OnTimedJobSaved,
    /// GObjPC.cpp:985): a job that releases (<see cref="TimedJobInsertJob.ReleaseIfNoPlayer"/>)
    /// releases its timed job and keeps the player busy (QUERY_RETURN); otherwise the timed job
    /// gets its record ID (<see cref="TimedJobManager.OnJobInserted"/>) and the player is free
    /// again (QUERY_DONE). Failed: a job that releases only releases its timed job; otherwise "AQ
    /// Failed! Log out!! [AQType: 10]" and the player is cut off (4).
    /// </summary>
    public void OnTimedJobQueryResult(Game game, TimedJobInsertJob job, bool bSucceeded)
    {
        if (job.ReleaseIfNoPlayer && job.TimedJob != null)
        {
            job.TimedJob.Release();
            return;
        }
        if (bSucceeded)
        {
            TimedJobMgr.OnJobInserted(job.Result, job.TimedJob);
            job.OnUnpost();
            return;
        }
        Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {TimedJobInsertJob.QueryType}]");
        game.DisconnectPlayer(this, 4);
    }
}
