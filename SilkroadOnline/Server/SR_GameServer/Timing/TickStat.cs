namespace JmxVsro.GameServer.Timing;

/// <summary>
/// The average duration of a timed pass (GAME_TICK_STAT and the g_dwUpdate* / g_dwMsg* globals of
/// Game.cpp): the milliseconds of every pass are summed, and after <see cref="Period"/> passes their
/// average replaces <see cref="Average"/> and the sum starts over.
/// </summary>
public sealed class TickStat(uint period = 100)
{
    private uint _startTick;
    private uint _sum;
    private uint _count;

    /// <summary>dwPeriod: the passes of an average (100).</summary>
    public uint Period { get; } = period;

    /// <summary>dwAverage: the last average in milliseconds (0 until the first period ended).</summary>
    public uint Average { get; private set; }

    /// <summary>dwStartTick = GetTickCount(): the start of a pass.</summary>
    public void Begin(uint dwNow) => _startTick = dwNow;

    /// <summary>GAME_TICK_STAT::End (GetTickCount_wrap_2, 0x41D3C0): the end of a pass.</summary>
    public void End(uint dwNow)
    {
        ++_count;
        _sum = unchecked(_sum + (dwNow - _startTick));
        if (_count >= Period)
        {
            Average = _sum / Period;
            _sum = 0;
            _count = 0;
        }
    }
}
