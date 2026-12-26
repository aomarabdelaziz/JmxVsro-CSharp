using JmxVsro.GameServer.Items;

namespace JmxVsro.GameServer;

/// <summary>The database jobs of the NPC services (the chest of a storage NPC).</summary>
public sealed partial class Game
{
    /// <summary>
    /// The post of a job of the NPC services (GameDBJob_Post (job, 0): the first overlap task); the
    /// main process sets it, tests run the job by hand. Null: nothing is posted.
    /// </summary>
    public Func<OverlapJobLocal, bool>? NpcJobPoster { get; set; }

    /// <summary>
    /// GameDBJob_Post (job, 0) of an AQ_CharDataLoader of the chest: OnPost holds the player, then
    /// the job goes to the first overlap task; a job that is not posted lets the player go again
    /// (the original's PostJobToTask runs OnPost / OnUnpost itself).
    /// </summary>
    public bool PostChestLoadJob(ChestLoadJob job)
    {
        job.OnPost();
        if (NpcJobPoster?.Invoke(job) == true)
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }
}
