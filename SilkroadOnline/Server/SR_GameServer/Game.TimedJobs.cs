using JmxVsro.GameServer.Items;

namespace JmxVsro.GameServer;

// The database jobs of the timed jobs (GameDBJob_Post (job, 1) and AQ_BrutalQuery::Post).
public sealed partial class Game
{
    /// <summary>The keepers of the timed job categories (CTimedJobManager::vf01; the player's: <see cref="Objects.TimedJobs.PlayerTimedJobKeepers"/>).</summary>
    public Objects.TimedJobs.TimedJobFactory TimedJobKeepers { get; } = Objects.TimedJobs.PlayerTimedJobKeepers.Register(new());

    /// <summary>The _TIMEDJOB table of the shard DB (TABLE_TIMEDJOB); null when it is not loaded.</summary>
    internal JmxVsro.BSLib.DB.DBTable? TimedJobTable => _services.Db.GetTable(ServerCommon.Db.ShardTableSlot.TimedJob);

    /// <summary>The poster of the timed job inserts; null posts to the second overlap task of the main process.</summary>
    public Func<OverlapJobLocal, bool>? TimedJobPoster { get; set; }

    /// <summary>GameDBJob_Post (job, 1): a timed job database job to the second overlap task.</summary>
    public bool PostTimedJob(OverlapJobLocal job)
    {
        if (TimedJobPoster != null)
            return TimedJobPoster(job);
        if (!_services.HasMain)
            return false;
        GameMainProcess main = _services.Main;
        return main.PostJobToTask(job, main.OverlapTasks[1]);
    }

    /// <summary>AQ_BrutalQuery::Post: a statement without an answer to the second overlap task; false for an empty one.</summary>
    public bool PostTimedJobBrutalQuery(string sql)
    {
        if (sql.Length == 0)
            return false;
        ProcessTask? owner = _services.HasMain ? _services.Main.MainTask : null;
        return PostTimedJob(BrutalQueryJob.Create(owner, _services.Queries, sql, CountQuery));
    }
}
