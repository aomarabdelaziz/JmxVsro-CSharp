using OpenVSRO.ShardManager.Admin;
using OpenVSRO.ShardManager.Events;

namespace OpenVSRO.ShardManager.Jobs;

/// <summary>
/// The log rows of the server events (_LogServerEvent) and the schedules (_LogSchedule)
/// (ShardLogJobs.cpp). Each call fills an admin query job and posts it to the shard overlap task.
/// The server event log functions (CServerEvent::LogDetecting / LogCompletion / LogReward in the
/// original) are called through <see cref="ServerEvent"/>.
/// </summary>
public static class ShardLogJobs
{
    /// <summary>_LogServerEvent LogType: detecting.</summary>
    public const byte ServerEventLogDetecting = 1;
    /// <summary>_LogServerEvent LogType: completion.</summary>
    public const byte ServerEventLogCompletion = 2;
    /// <summary>_LogServerEvent LogType: reward.</summary>
    public const byte ServerEventLogReward = 3;

    /// <summary>The size of the _LogServerEvent texts (0xC00, StringCchPrintfA).</summary>
    public const int ServerEventLogTextSize = 0xC00;

    // ---- server events ------------------------------------------------------------------------
    // The log functions give the job back when they fail before the row is built (missing
    // reference or user, text too long); the original keeps it.

    /// <summary>
    /// AQ_ServerEventLog::Post (ShardLogJobs.cpp): the row (DB_Insert_LogServerEvent) into the job
    /// and the job to the shard overlap task; false (the job released) when the row cannot be built.
    /// </summary>
    public static bool PostServerEventLog(ServerEventLogQuery job, string desc, byte byType, ServerEvent serverEvent)
    {
        if (!job.PrepareInsert(desc, byType, (uint)serverEvent.GetID()))
        {
            job.ReturnToPool();
            return false;
        }
        return serverEvent.Manager.PostServerEventJob(job);
    }

    /// <summary>The text of <see cref="LogServerEventDetecting"/>: "Detecting[target]_&lt;KillMonster|EventCompletion&gt; CompletionValue[..] AchievementCondition[..] ProgressCount[..]".</summary>
    public static string ServerEventDetectingText(uint dwTarget, byte byB4C, int nCompletion, int nCondition, int nProgress)
    {
        string kind = byB4C switch
        {
            1 => "KillMonster",
            2 => "EventCompletion",
            _ => string.Empty,
        };
        return $"Detecting[{(int)dwTarget}]_{kind} CompletionValue[{nCompletion}] AchievementCondition[{nCondition}] ProgressCount[{nProgress}]";
    }

    /// <summary>The text of <see cref="LogServerEventCompletion"/>.</summary>
    public static string ServerEventCompletionText(int nCompletion, int nCondition, int nProgress) =>
        $"CompletionValue[{nCompletion}] AchievementCondition[{nCondition}] ProgressCount[{nProgress}]";

    /// <summary>The text of <see cref="LogServerEventReward"/> for everybody: "By ServerEvent[target]".</summary>
    public static string ServerEventRewardAllText(uint dwTarget) => $"By ServerEvent[{(int)dwTarget}]";

    /// <summary>
    /// The text of <see cref="LogServerEventReward"/> for a character: "CharName[..] RegionXZ[x,z]
    /// Position[x, y, z]" (region X / Z the low / high byte, the position with two decimals).
    /// </summary>
    public static string ServerEventRewardCharText(string charName, ushort wRegionID, float fX, float fY, float fZ)
    {
        System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
        return $"CharName[{charName}] RegionXZ[{wRegionID & 0xFF},{wRegionID >> 8}] " +
               $"Position[{((double)fX).ToString("F2", inv)}, {((double)fY).ToString("F2", inv)}, {((double)fZ).ToString("F2", inv)}]";
    }

    /// <summary>ServerEventLog_LogDetecting (0x47b600): the start row (type 1) of the event; false (assert) without reference.</summary>
    public static bool LogServerEventDetecting(ServerEvent serverEvent)
    {
        ServerEventLogQuery job = AdminQueryJob.Create<ServerEventLogQuery>(serverEvent.Manager.Services);
        if (serverEvent.Ref is not { } reference)
        {
            Diagnostics.AssertFail("ServerEventLog_LogDetecting");
            job.ReturnToPool();
            return false;
        }
        int nProgress = serverEvent.GetProgressCount();
        int nCondition = serverEvent.GetAchievementCondition();
        int nCompletion = serverEvent.GetCompletionValue();
        string desc = ServerEventDetectingText(reference.Dw0C, reference.B4C, nCompletion, nCondition, nProgress);
        if (!FitsServerEventLog(desc, job))
            return false;
        return PostServerEventLog(job, desc, ServerEventLogDetecting, serverEvent);
    }

    /// <summary>ServerEventLog_LogCompletion (0x47b7f0): the values of the event when it ends (type 2).</summary>
    public static bool LogServerEventCompletion(ServerEvent serverEvent)
    {
        ServerEventLogQuery job = AdminQueryJob.Create<ServerEventLogQuery>(serverEvent.Manager.Services);
        int nProgress = serverEvent.GetProgressCount();
        int nCondition = serverEvent.GetAchievementCondition();
        int nCompletion = serverEvent.GetCompletionValue();
        string desc = ServerEventCompletionText(nCompletion, nCondition, nProgress);
        if (!FitsServerEventLog(desc, job))
            return false;
        return PostServerEventLog(job, desc, ServerEventLogCompletion, serverEvent);
    }

    /// <summary>
    /// ServerEventLog_LogReward (0x47b980): a reward of the event (type 3), with JID 0 to everybody
    /// ("By ServerEvent[target]"), otherwise to the character of the user online (with its region
    /// and position); false (assert) without reference or user.
    /// </summary>
    public static bool LogServerEventReward(ServerEvent serverEvent, uint dwJID)
    {
        ShardServices services = serverEvent.Manager.Services;
        ServerEventLogQuery job = AdminQueryJob.Create<ServerEventLogQuery>(services);
        string desc;
        if (dwJID == 0)
        {
            if (serverEvent.Ref is not { } reference)
            {
                Diagnostics.AssertFail("ServerEventLog_LogReward: reference");
                job.ReturnToPool();
                return false;
            }
            desc = ServerEventRewardAllText(reference.Dw0C);
        }
        else
        {
            if (services.Users.FindUserByJID(dwJID) is not { } user)
            {
                Diagnostics.AssertFail("ServerEventLog_LogReward: user");
                job.ReturnToPool();
                return false;
            }
            desc = ServerEventRewardCharText(user.CharName, user.GameWorld.RegionID, user.GameWorld.X, user.GameWorld.Y, user.GameWorld.Z);
        }
        if (!FitsServerEventLog(desc, job))
            return false;
        return PostServerEventLog(job, desc, ServerEventLogReward, serverEvent);
    }

    /// <summary>The StringCchPrintfA check of the log texts: a text that does not fit asserts and releases the job.</summary>
    private static bool FitsServerEventLog(string desc, ServerEventLogQuery job)
    {
        if (desc.Length < ServerEventLogTextSize)
            return true;
        Diagnostics.AssertFail("ServerEventLog: text");
        job.ReturnToPool();
        return false;
    }

    /// <summary>Schedule_InsertLogAsync (0x473880): a _LogSchedule row with the current time.</summary>
    public static void InsertScheduleLog(ShardServices services, string module, int nServerID, string define,
                                         uint dwScheduleID, string state)
    {
        ScheduleInsertLogQuery job = AdminQueryJob.Create<ScheduleInsertLogQuery>(services);
        job.Query = ScheduleInsertLogQuery.BuildQuery(module, nServerID, define, dwScheduleID, state, BSLib.Util.DateTime32.Now);
        if (ScheduleLogSink != null)
        {
            ScheduleLogSink(job);
            return;
        }
        if (!services.HasMain || !services.Main.PostShardOverlapJob(job))
            job.ReturnToPool();
    }

    /// <summary>Not in the original: receives the _LogSchedule jobs instead of the overlap task (tests).</summary>
    internal static Action<ScheduleInsertLogQuery>? ScheduleLogSink { get; set; }
}
