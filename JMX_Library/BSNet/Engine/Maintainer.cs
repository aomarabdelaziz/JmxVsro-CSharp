namespace OpenVSRO.BSNet;

/// <summary>
/// The engine's housekeeping worker (CMaintainer): session reaping and keep-alive reconnects on
/// timers, ticked by the time spent waiting.
/// </summary>
internal sealed class Maintainer(NetEngine engine) : ServiceObject
{
    private sealed class Schedule(uint period, Action callback)
    {
        public uint Elapsed;
        public uint Period { get; } = period;
        public Action Callback { get; } = callback;
    }

    private readonly AutoResetEvent _stop = new(false);
    private readonly List<Schedule> _schedules = [];
    private MaintainerConfig _config = new();

    public override bool Initialize(ProcessTask owner, object? param)
    {
        base.Initialize(owner, param);
        _config = (MaintainerConfig)param!;
        MaintainerJob reap = _config.Jobs[0];
        if ((_config.Flags & MaintainerConfig.JobFlags.ReapSessions) != 0)
            _schedules.Add(new Schedule(reap.Period, () => engine.ReapExpiredSessions(reap.Param)));
        if ((_config.Flags & MaintainerConfig.JobFlags.KeepAlive) != 0)
            _schedules.Add(new Schedule(_config.Jobs[2].Period, engine.TryKeepAliveConnect));
        return true;
    }

    public override void Run(ProcessTask task, int nIndex)
    {
        int nWait = (int)Math.Min(_config.WaitTimeout, int.MaxValue);
        while (!task.IsStopping)
        {
            long qwStart = Environment.TickCount64;
            if (_stop.WaitOne(nWait))
                break;
            Tick((uint)(Environment.TickCount64 - qwStart));
        }
    }

    /// <summary>Adds the elapsed time to every entry and runs the ones that reached their period.</summary>
    private void Tick(uint dwElapsed)
    {
        if (dwElapsed == 0)
            return;
        foreach (Schedule s in _schedules)
        {
            s.Elapsed += dwElapsed;
            if (s.Elapsed < s.Period)
                continue;
            s.Elapsed -= s.Period;
            try
            {
                s.Callback();
            }
            catch (Exception e)
            {
                NetEngineLog.Fatal($"maintainer job failed: {e.Message}");
            }
        }
    }

    public override void SignalStop() => _stop.Set();
}
