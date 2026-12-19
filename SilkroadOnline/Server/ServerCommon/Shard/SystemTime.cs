using OpenVSRO.BSNet;

namespace OpenVSRO.ServerCommon.Shard;

/// <summary>
/// A Win32 SYSTEMTIME (16 bytes: eight WORDs) as it goes into the shard messages
/// (<see cref="ShardInfo.Write"/>, the siege schedule).
/// </summary>
public struct SystemTime
{
    /// <summary>wYear.</summary>
    public ushort Year;
    /// <summary>wMonth (1..12).</summary>
    public ushort Month;
    /// <summary>wDayOfWeek (0 Sunday).</summary>
    public ushort DayOfWeek;
    /// <summary>wDay.</summary>
    public ushort Day;
    /// <summary>wHour.</summary>
    public ushort Hour;
    /// <summary>wMinute.</summary>
    public ushort Minute;
    /// <summary>wSecond.</summary>
    public ushort Second;
    /// <summary>wMilliseconds.</summary>
    public ushort Milliseconds;

    /// <summary>The size on the wire.</summary>
    public const int Size = 16;

    /// <summary>The parts of <paramref name="time"/> (GetLocalTime of a given moment).</summary>
    public static SystemTime FromDateTime(DateTime time) => new()
    {
        Year = (ushort)time.Year,
        Month = (ushort)time.Month,
        DayOfWeek = (ushort)time.DayOfWeek,
        Day = (ushort)time.Day,
        Hour = (ushort)time.Hour,
        Minute = (ushort)time.Minute,
        Second = (ushort)time.Second,
        Milliseconds = (ushort)time.Millisecond,
    };

    /// <summary>The eight WORDs in their order.</summary>
    public readonly void Write(Msg msg)
    {
        msg.WriteUInt16(Year).WriteUInt16(Month).WriteUInt16(DayOfWeek).WriteUInt16(Day)
           .WriteUInt16(Hour).WriteUInt16(Minute).WriteUInt16(Second).WriteUInt16(Milliseconds);
    }

    /// <summary>The mirror of <see cref="Write"/>.</summary>
    public static SystemTime Read(Msg msg) => new()
    {
        Year = msg.ReadUInt16(),
        Month = msg.ReadUInt16(),
        DayOfWeek = msg.ReadUInt16(),
        Day = msg.ReadUInt16(),
        Hour = msg.ReadUInt16(),
        Minute = msg.ReadUInt16(),
        Second = msg.ReadUInt16(),
        Milliseconds = msg.ReadUInt16(),
    };
}
