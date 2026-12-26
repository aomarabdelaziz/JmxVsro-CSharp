namespace JmxVsro.GameServer.Timing;

/// <summary>
/// The clock of the game world (CGameTime, GameTime.cpp; CGame + 0x10): a game day lasts
/// <see cref="Rate"/> real minutes (30), so the day, hour and minute follow the real tick count
/// from the start. The GetTickCount wrap after 49.7 days is counted as in the original.
/// </summary>
public sealed class GameTime
{
    private readonly Func<uint> _tickCount;

    /// <summary>A clock on <see cref="Environment.TickCount64"/> (GetTickCount).</summary>
    public GameTime() : this(static () => (uint)Environment.TickCount64)
    {
    }

    /// <summary>A clock on the given tick source (tests).</summary>
    public GameTime(Func<uint> tickCount)
    {
        _tickCount = tickCount;
    }

    /// <summary>+00 m_dwRate: the real minutes of a game day (30 after a start).</summary>
    public uint Rate { get; private set; }
    /// <summary>+04 m_dwStartTick.</summary>
    public uint StartTick { get; private set; }
    /// <summary>+08 m_dwLastTick.</summary>
    public uint LastTick { get; private set; }
    /// <summary>+0C m_dwWrapCount.</summary>
    public uint WrapCount { get; private set; }
    /// <summary>+10 m_wDay.</summary>
    public ushort Day { get; private set; }
    /// <summary>+12 m_byHour (CGame::SetHour writes it directly).</summary>
    public byte Hour { get; set; }
    /// <summary>+13 m_byMinute.</summary>
    public byte Minute { get; private set; }
    /// <summary>+14 m_dwUpdateTick: the tick of the last <see cref="Advance"/>.</summary>
    public uint UpdateTick { get; private set; }
    /// <summary>+18 m_qwBaseSeconds: the game seconds at the start.</summary>
    public ulong BaseSeconds { get; private set; }

    // The milliseconds of a game second (1000 * rate / 1440).
    private uint TicksPerSecond => 1000 * Rate / 1440;

    /// <summary>GetTickCount_wrap_3 (0x427660): starts at day 0, 00:00.</summary>
    public void Start()
    {
        StartTick = _tickCount();
        LastTick = 0;
        WrapCount = 0;
        BaseSeconds = 0;
        Rate = 30;
    }

    /// <summary>sub_427690: starts at the day, hour and minute (the base is computed in 32 bits and sign-extended).</summary>
    public void SetTime(ushort wDay, byte byHour, byte byMinute)
    {
        StartTick = _tickCount();
        LastTick = 0;
        WrapCount = 0;
        int nSeconds = unchecked(60 * (byMinute + 60 * (byHour + 24 * wDay)));
        BaseSeconds = unchecked((ulong)(long)nSeconds);
        Rate = 30;
    }

    /// <summary>GetTickCount_wrap_4 (0x4276E0): the last tick and the wrap count.</summary>
    public void Restart()
    {
        uint dwNow = _tickCount();
        if (StartTick == dwNow)
        {
            if (LastTick != 0 && LastTick < StartTick)
            {
                ++WrapCount;
                LastTick = dwNow;
                return;
            }
        }
        else if (StartTick > dwNow && LastTick != 0 && LastTick >= StartTick)
        {
            dwNow = unchecked(dwNow + (0xFFFFFFFF - LastTick));
            ++WrapCount;
        }
        LastTick = dwNow;
    }

    /// <summary>
    /// sub_427720: the day, hour and minute of the current tick. A clock that was never started
    /// stays at day 0, 00:00 (the original divides by zero).
    /// </summary>
    public void Advance()
    {
        uint dwNow = _tickCount();
        uint dwPerSecond = TicksPerSecond;
        if (dwPerSecond == 0)
            return;
        uint dwSeconds;
        unchecked
        {
            if (WrapCount != 0)
            {
                if (dwNow == StartTick && LastTick < StartTick)
                    dwSeconds = 0xFFFFFFFF / dwPerSecond * WrapCount;
                else if (dwNow > StartTick)
                    dwSeconds = (dwNow - StartTick) / dwPerSecond + 0xFFFFFFFF / dwPerSecond * WrapCount;
                else
                    dwSeconds = (dwNow - LastTick - StartTick - 1) / dwPerSecond + 0xFFFFFFFF / dwPerSecond * WrapCount;
            }
            else
            {
                if (dwNow == StartTick && LastTick < StartTick)
                    dwSeconds = 0xFFFFFFFF / dwPerSecond;
                else if (dwNow >= StartTick)
                    dwSeconds = (dwNow - StartTick) / dwPerSecond;
                else
                    dwSeconds = (dwNow - LastTick - StartTick - 1) / dwPerSecond;
            }
        }
        ulong qwSeconds = dwSeconds + BaseSeconds;
        Minute = (byte)(qwSeconds / 60 % 60);
        Hour = (byte)(qwSeconds / 3600 % 24);
        Day = unchecked((ushort)(qwSeconds / 86400));
        UpdateTick = _tickCount();
    }

    /// <summary>sub_4F8240: day, hour, minute (the 0x3027 message).</summary>
    public void Write(Msg msg) => msg.WriteUInt16(Day).WriteByte(Hour).WriteByte(Minute);
}
