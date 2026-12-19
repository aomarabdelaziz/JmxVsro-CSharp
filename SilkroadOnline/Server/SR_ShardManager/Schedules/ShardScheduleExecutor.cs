namespace OpenVSRO.ShardManager.Schedules;

/// <summary>The schedule jobs (CShard_ScheduleExecutor g_ShardScheduleExecutor, ShardScheduleJob.cpp). Placeholder of wave 2.</summary>
public sealed class ShardScheduleExecutor(ShardServices services)
{
    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>m_bVerboseLog: EnableScheduleJobLogFatal of Server.cfg.</summary>
    public bool VerboseLog { get; set; }

    /// <summary>The number of jobs of the job list (m_pJobList->size()).</summary>
    public int JobCount
    {
        get
        {
            // TODO(wave 3: ShardScheduleJob.cpp::CShard_ScheduleExecutor m_pJobList)
            return 0;
        }
    }

    /// <summary>CShard_ScheduleExecutor::TickAllJobs (OnTickScheduler, every loop pass).</summary>
    public void TickAllJobs()
    {
        // TODO(wave 3: ShardScheduleJob.cpp::CShard_ScheduleExecutor::TickAllJobs)
    }

    /// <summary>CShard_ScheduleExecutor::CreateJobList (InitGameWorld): false ends the initialisation.</summary>
    public bool CreateJobList()
    {
        // TODO(wave 3: ShardScheduleJob.cpp::CShard_ScheduleExecutor::CreateJobList)
        return true;
    }

    /// <summary>CShard_ScheduleExecutor::RegisterDefaultJobs (InitGameWorld, for an empty job list).</summary>
    public void RegisterDefaultJobs()
    {
        // TODO(wave 3: ShardScheduleJob.cpp::CShard_ScheduleExecutor::RegisterDefaultJobs)
    }
}
