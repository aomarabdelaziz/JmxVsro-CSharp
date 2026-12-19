namespace OpenVSRO.ShardManager.Schedules;

/// <summary>The schedules of the shard (CShard_ScheduleManager g_ShardScheduleManager, ShardSchedule.cpp). Placeholder of wave 2.</summary>
public sealed class ShardScheduleManager(ShardServices services)
{
    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>m_bRunning: the schedules are loaded (OnTickScheduler loads them once the server body is ready).</summary>
    public bool Running { get; set; }

    /// <summary>CShard_ScheduleManager::IsServerBodyReady (OnTickScheduler): the schedules may run.</summary>
    public bool IsServerBodyReady()
    {
        // TODO(wave 3: ShardSchedule.cpp::CShard_ScheduleManager::IsServerBodyReady)
        return false;
    }

    /// <summary>CShard_ScheduleManager::ProcessDueEvents (OnTickScheduler, every loop pass while running).</summary>
    public void ProcessDueEvents()
    {
        // TODO(wave 3: ShardSchedule.cpp::CShard_ScheduleManager::ProcessDueEvents)
    }

    /// <summary>CShard_ScheduleManager::LoadFromDB (OnTickScheduler, while not running).</summary>
    public void LoadFromDB()
    {
        // TODO(wave 3: ShardSchedule.cpp::CShard_ScheduleManager::LoadFromDB)
    }

    /// <summary>CShard_ScheduleManager::RebuildEventList (OnTickScheduler, after LoadFromDB).</summary>
    public void RebuildEventList()
    {
        // TODO(wave 3: ShardSchedule.cpp::CShard_ScheduleManager::RebuildEventList)
    }

    /// <summary>
    /// CScheduleManager::GetNextPeriods(list, define, 1, now) (the temple gates, 0x7CDC): the first
    /// period of the define after <paramref name="dwNow"/> (time32); false without one. Added by
    /// wave 3c as the hook of the temple gates.
    /// </summary>
    public bool GetNextPeriod(string define, uint dwNow, out SchedulePeriod period)
    {
        // TODO(wave 3: BSLib NewSchedule CScheduleManager::GetNextPeriods)
        period = default;
        return false;
    }

    /// <summary>
    /// CScheduleManager::GetPrevPeriods(list, define, 1, now) (the temple gates, 0x7CDC): the last
    /// period of the define before <paramref name="dwNow"/> (time32); false without one. Added by
    /// wave 3c as the hook of the temple gates.
    /// </summary>
    public bool GetPrevPeriod(string define, uint dwNow, out SchedulePeriod period)
    {
        // TODO(wave 3: BSLib NewSchedule CScheduleManager::GetPrevPeriods)
        period = default;
        return false;
    }
}

/// <summary>
/// A period of a schedule as the temple gates read it (NewSchedule::sSchedulePeriod: tBegin,
/// tEnd, strName). Added by wave 3c; the schedule port may replace it with its own period type.
/// </summary>
/// <param name="Begin">tBegin (time32).</param>
/// <param name="End">tEnd (time32).</param>
/// <param name="Param">strName: the parameter text of the schedule.</param>
public readonly record struct SchedulePeriod(uint Begin, uint End, string Param);
