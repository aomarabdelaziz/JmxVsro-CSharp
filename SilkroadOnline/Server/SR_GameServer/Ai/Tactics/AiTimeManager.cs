namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>A timer of <see cref="AiTimeManager"/> (AI_TIMER).</summary>
public sealed class AiTimer
{
    /// <summary>+00 the ID.</summary>
    public byte ID;
    /// <summary>+01 due at the next check (a timer just set).</summary>
    public bool First;
    /// <summary>+04 the time of the last firing (or of the setting).</summary>
    public uint Time;
    /// <summary>+08 the interval (ms).</summary>
    public uint Interval;
}

/// <summary>
/// The timers of a tactics (CAITimeManager, AITimeManager.cpp): a first list of 9 timers (IDs 0..8)
/// and a second one of 3 (IDs 0, 10, 11: the index is the ID - 9). A timer set with "current"
/// becomes the current one: <see cref="CheckTimer"/> answers false while it is not due.
/// </summary>
/// <remarks>
/// GetTimer of the original reads the first list for an ID up to 9 (the count), so ID 9 would read
/// one past its end; no caller uses ID 9 (here it would throw).
/// </remarks>
public sealed class AiTimeManager
{
    private const int Count = 9;
    private AiTimer[] _timers = [];
    private AiTimer[] _timers2 = [];
    private AiTimer? _current;

    /// <summary>CAITimeManager::Initialize: 9 timers with their IDs, the second list IDs 0, 10, 11.</summary>
    public void Initialize()
    {
        _timers = new AiTimer[Count];
        for (int i = 0; i < Count; i++)
            _timers[i] = new AiTimer { ID = (byte)i };
        _timers2 = new AiTimer[3];
        _timers2[0] = new AiTimer();
        for (int i = 1; i < 3; i++)
            _timers2[i] = new AiTimer { ID = (byte)(i + Count) };
    }

    /// <summary>CAITimeManager::Reset: no current timer, the lists emptied.</summary>
    public void Reset()
    {
        _current = null;
        _timers = [];
        _timers2 = [];
    }

    /// <summary>CAITimeManager::GetTimer.</summary>
    public AiTimer GetTimer(int nID) => nID <= Count ? _timers[nID] : _timers2[nID - Count];

    /// <summary>
    /// CAITimeManager::SetTimer: the interval (+ abs(rand) % random + 1 with a random part; at least
    /// 1). A timer of the second list (ID above 9) fires first at now + rand % interval; one of the
    /// first list at the next check. <paramref name="bCurrent"/> makes it the current timer.
    /// </summary>
    public void SetTimer(uint nInterval, int nID, uint dwRandom, uint dwNow, bool bCurrent)
    {
        AiTimer timer;
        if (nID > Count)
        {
            timer = _timers2[nID - Count];
            if (dwRandom != 0)
                nInterval += (uint)AiRandom.Abs() % dwRandom + 1;
            if (nInterval <= 1)
                nInterval = 1;
            timer.Time = dwNow + (uint)AiRandom.Rand() % nInterval;
        }
        else
        {
            timer = _timers[nID];
            if (dwRandom != 0)
                nInterval += (uint)AiRandom.Abs() % dwRandom + 1;
            if (nInterval <= 1)
                nInterval = 1;
            timer.Time = 0;
            timer.First = true;
        }
        timer.Interval = nInterval;
        if (bCurrent)
            _current = timer;
    }

    /// <summary>
    /// CAITimeManager::CheckTimer: the current timer first (not due: false; else it fires and is
    /// no longer current), then the timer: due when just set or when now - interval is not below
    /// its time (unsigned); a due timer fires (its time is now).
    /// </summary>
    public bool CheckTimer(int nID, uint dwNow)
    {
        if (_current != null)
        {
            if (!_current.First && unchecked(dwNow - _current.Interval) < _current.Time)
                return false;
            _current.First = false;
            _current.Time = dwNow;
            _current = null;
        }
        AiTimer timer = GetTimer(nID);
        if (!timer.First && unchecked(dwNow - timer.Interval) < timer.Time)
            return false;
        timer.Time = dwNow;
        timer.First = false;
        return true;
    }
}

/// <summary>The C runtime's rand() as the AI uses it (0 .. 0x7FFF).</summary>
internal static class AiRandom
{
    /// <summary>rand().</summary>
    public static int Rand() => Random.Shared.Next(0x8000);

    /// <summary>abs(rand()) (rand is never negative).</summary>
    public static int Abs() => Rand();
}
