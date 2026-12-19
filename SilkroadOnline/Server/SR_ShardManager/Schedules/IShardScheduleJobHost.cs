namespace OpenVSRO.ShardManager.Schedules;

/// <summary>
/// What the job bodies of the battle arena, the flag world and the temple gates (BattleArena.cpp,
/// FlagWorld.cpp, ShardTempleGate.cpp) use of their IShard_ScheduleJob (ShardScheduleJob.h): the
/// schedule info, the 0x34FE notice and the schedule log. The schedule port (wave 3d) implements
/// it on its job base and forwards OnBegin / OnTick / OnEnd of the job classes to the bodies
/// (Arena\BattleArenaJobs.cs, Arena\FlagWorldJobs.cs, Temples\TempleGateJobs.cs).
/// </summary>
public interface IShardScheduleJobHost
{
    /// <summary>m_Info.dwBegin: the begin of the period (time32).</summary>
    uint Begin { get; }

    /// <summary>m_Info.dwEnd: the end of the period (time32).</summary>
    uint End { get; }

    /// <summary>m_Info.strDefine: the _RefScheduleDefine code name.</summary>
    string Define { get; }

    /// <summary>m_Info.strName: the parameter text of the schedule ("KEY=VALUE/KEY=VALUE").</summary>
    string Param { get; }

    /// <summary>
    /// g_ShardScheduleExecutor.FindJobByName(m_Info.strDefine): another job of the define runs
    /// (the OnBegin of the jobs then refuses to begin).
    /// </summary>
    bool IsDefineRunning();

    /// <summary>
    /// IShard_ScheduleJob::BeginNotify_34FE (0x666130): a new 0x34FE message with the head of the
    /// job's schedule info; <paramref name="bTick"/> writes the copy of the info with state 2 (the
    /// notices of OnTick), otherwise the info itself.
    /// </summary>
    Msg BeginNotify(bool bTick);

    /// <summary>ShardSJ_BroadcastToGameServers (0x6661c0): the notice to every game server.</summary>
    void BroadcastNotify(Msg msg);

    /// <summary>
    /// IShard_ScheduleJob::LogSchedule: <paramref name="text"/> logged with
    /// <see cref="ShardScheduleLog.Flags"/> (null: no line), then the _LogSchedule row "Start" /
    /// "End".
    /// </summary>
    void LogSchedule(string? text);
}

/// <summary>The flags of the schedule progress logs (ShardScheduleLogFlags, ShardSchedule.h).</summary>
public static class ShardScheduleLog
{
    /// <summary>0x2000001 with EnableScheduleJobLogFatal (m_bVerboseLog 1), else 0.</summary>
    public static uint Flags(ShardServices services) =>
        services.ScheduleExecutor.VerboseLog ? LogFlags.FatalToFile : LogFlags.Notify;
}
