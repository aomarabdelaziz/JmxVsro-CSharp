namespace OpenVSRO.ShardManager.Jobs;

/// <summary>
/// The log rows of the server events (_LogServerEvent) and the schedules (_LogSchedule)
/// (ShardLogJobs.cpp). Each call fills an admin query job and posts it to the shard overlap task.
/// The server event log functions are members of the server event classes (wave 3).
/// </summary>
public static class ShardLogJobs
{
    /// <summary>_LogServerEvent LogType: detecting.</summary>
    public const byte ServerEventLogDetecting = 1;
    /// <summary>_LogServerEvent LogType: completion.</summary>
    public const byte ServerEventLogCompletion = 2;
    /// <summary>_LogServerEvent LogType: reward.</summary>
    public const byte ServerEventLogReward = 3;

    /// <summary>Schedule_InsertLogAsync (0x473880): a _LogSchedule row with the current time.</summary>
    public static void InsertScheduleLog(ShardServices services, string module, int nServerID, string define,
                                         uint dwScheduleID, string state)
    {
        // TODO(wave 3: ShardLogJobs.cpp::Schedule_InsertLogAsync with AQ_ScheduleInsertLog / DB_Insert_LogSchedule
        // (AQScheduleJobs.cpp); post the job with services.Main.PostShardOverlapJob).
    }
}
