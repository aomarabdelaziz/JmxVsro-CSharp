namespace OpenVSRO.ShardManager.Util;

/// <summary>
/// The timers of the main process (CScheduledCallbacker&lt;CMainProcess, DWORD&gt;,
/// BSNet\ScheduledCallbacker.h; CMainProcess + 0x423C4). Every entry adds the elapsed
/// milliseconds of each <see cref="Tick"/> and runs its callback once it reached its period (once
/// per tick, the remainder is kept). The entries run in the order they were added.
/// </summary>
/// <remarks>
/// Not in the original: <see cref="Add"/> and <see cref="Tick"/> are guarded, since the shard
/// manager adds its timers in InitGameWorld on the overlap task while the main loop ticks.
/// </remarks>
public sealed class ScheduledCallbacker
{
    private sealed class Schedule(uint period, Action callback)
    {
        public uint Elapsed;
        public readonly uint Period = period;
        public readonly Action Callback = callback;
    }

    private readonly List<Schedule> _schedules = [];
    private readonly Lock _lock = new();
    private Schedule[] _snapshot = [];

    /// <summary>The number of entries.</summary>
    public int Count
    {
        get { lock (_lock) return _schedules.Count; }
    }

    /// <summary>CScheduledCallbacker::Add: appends an entry, the period unchecked.</summary>
    public void Add(uint dwPeriod, Action callback)
    {
        lock (_lock)
        {
            _schedules.Add(new Schedule(dwPeriod, callback));
            _snapshot = [.. _schedules];
        }
    }

    /// <summary>CScheduledCallbacker::Tick: nothing for 0 ms; otherwise every due entry runs once.</summary>
    public void Tick(uint dwElapsed)
    {
        if (dwElapsed == 0)
            return;
        Schedule[] schedules = Volatile.Read(ref _snapshot);
        foreach (Schedule s in schedules)
        {
            s.Elapsed += dwElapsed;
            if (s.Elapsed >= s.Period)
            {
                s.Elapsed -= s.Period;
                s.Callback();
            }
        }
    }

    /// <summary>Drops every entry.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _schedules.Clear();
            _snapshot = [];
        }
    }
}
