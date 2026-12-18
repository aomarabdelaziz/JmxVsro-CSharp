using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Process timers: a 1 s tick (0x2007 in the process's own queue) runs the timers that are due on
// the process's thread.
public partial class ServerProcessBase
{
    /// <summary>The overlap timer (5 s), registered with the overlap jobs.</summary>
    public const byte TimerOverlap = 1;

    private sealed class ProcessTimer(uint period, ProcessTimerHandler handler)
    {
        public long LastTick = Environment.TickCount64;
        public uint Period = period;
        public ProcessTimerHandler Handler { get; } = handler;
    }

    // By ID: the timers run in ID order. Guarded: modules may register timers from another task
    // (the GlobalManager registers its punishment timer on the overlap task).
    private readonly SortedDictionary<byte, ProcessTimer> _timers = [];
    private readonly List<KeyValuePair<byte, ProcessTimer>> _dueTimers = [];
    private Timer? _tickTimer;

    private void StartTickTimer() =>
        _tickTimer = new Timer(_ => Owner?.Queue.Push(new Msg(MsgTimerTick)), null, 1000, 1000);

    /// <summary>0x2007: runs the due timers; a timer whose handler returns false is removed.</summary>
    private void RunDueTimers()
    {
        lock (_timers)
        {
            _dueTimers.Clear();
            _dueTimers.AddRange(_timers);
        }

        // Handlers run without the lock (they may register or erase timers).
        foreach ((byte byId, ProcessTimer timer) in _dueTimers)
        {
            if (Environment.TickCount64 - timer.LastTick < timer.Period)
                continue;
            timer.LastTick = Environment.TickCount64;
            if (!timer.Handler(byId))
            {
                lock (_timers)
                    _timers.Remove(byId);
            }
        }
    }

    /// <summary>Adds a timer (last tick now); an existing timer of the ID is kept.</summary>
    public void RegisterTimer(byte byTimerId, uint dwPeriod, ProcessTimerHandler handler)
    {
        lock (_timers)
            _timers.TryAdd(byTimerId, new ProcessTimer(dwPeriod, handler));
    }

    public void SetTimerPeriod(byte byTimerId, uint dwPeriod)
    {
        lock (_timers)
        {
            if (_timers.TryGetValue(byTimerId, out ProcessTimer? timer))
                timer.Period = dwPeriod;
        }
    }

    public void EraseTimer(byte byTimerId)
    {
        lock (_timers)
            _timers.Remove(byTimerId);
    }

    /// <summary>Removes every timer and stops the tick.</summary>
    public void ClearTimers()
    {
        lock (_timers)
        {
            if (_timers.Count == 0)
                return;
            _timers.Clear();
        }
        _tickTimer?.Dispose();
        _tickTimer = null;
    }

    /// <summary>The overlap timer does nothing and stays.</summary>
    protected bool OnOverlapTimer(byte byTimerId) => true;
}
