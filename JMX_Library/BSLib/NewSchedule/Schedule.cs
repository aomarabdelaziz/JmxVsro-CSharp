using OpenVSRO.BSLib.DB;
using OpenVSRO.BSLib.Util;
using OpenVSRO.BSNet;

namespace OpenVSRO.BSLib.NewSchedule;

/// <summary>SCHEDULE_DATA::nType: the rule classes <see cref="ScheduleRule.CreateByType"/> makes.</summary>
public static class ScheduleTypes
{
    public const int Everydays = 1;
    public const int Somedays = 2;
    public const int EveryweeksDayofweek = 3;
    public const int SomeweeksDayofweek = 4;
    public const int EverymonthsDayofweek = 5;
    public const int EverymonthsDate = 6;
    public const int SomemonthsDayofweek = 7;
    public const int SomemonthsDate = 8;
    public const int RepeatSometime = 9;
    public const int OnceDate = 10;
}

/// <summary>
/// A SYSTEMTIME of a <see cref="ScheduleData"/> row (eight WORDs). The rows come from the DB and
/// the console with TIMESTAMP_STRUCTs in these places (year, month, day, hour, minute, second,
/// DWORD fraction); the server reads them as SYSTEMTIMEs like the original, so <see cref="Day"/>
/// holds the hour of such a row and so on. <see cref="Word"/> reads the raw WORDs (RowDate of
/// AQScheduleJobs.cpp).
/// </summary>
public struct ScheduleDate
{
    public ushort Year;
    public ushort Month;
    public ushort DayOfWeek;
    public ushort Day;
    public ushort Hour;
    public ushort Minute;
    public ushort Second;
    public ushort Milliseconds;

    /// <summary>The size of the date in a row.</summary>
    public const int Size = 16;

    /// <summary>RowDate(st)[n]: the n-th WORD (0 .. 7).</summary>
    public readonly ushort Word(int n) => n switch
    {
        0 => Year,
        1 => Month,
        2 => DayOfWeek,
        3 => Day,
        4 => Hour,
        5 => Minute,
        6 => Second,
        _ => Milliseconds,
    };

    /// <summary>The eight WORDs of a row.</summary>
    public static ScheduleDate Read(ReadOnlySpan<byte> src) => new()
    {
        Year = BitConverter.ToUInt16(src),
        Month = BitConverter.ToUInt16(src[2..]),
        DayOfWeek = BitConverter.ToUInt16(src[4..]),
        Day = BitConverter.ToUInt16(src[6..]),
        Hour = BitConverter.ToUInt16(src[8..]),
        Minute = BitConverter.ToUInt16(src[10..]),
        Second = BitConverter.ToUInt16(src[12..]),
        Milliseconds = BitConverter.ToUInt16(src[14..]),
    };

    /// <summary>The mirror of <see cref="Read"/>.</summary>
    public readonly void Write(Span<byte> dst)
    {
        BitConverter.TryWriteBytes(dst, Year);
        BitConverter.TryWriteBytes(dst[2..], Month);
        BitConverter.TryWriteBytes(dst[4..], DayOfWeek);
        BitConverter.TryWriteBytes(dst[6..], Day);
        BitConverter.TryWriteBytes(dst[8..], Hour);
        BitConverter.TryWriteBytes(dst[10..], Minute);
        BitConverter.TryWriteBytes(dst[12..], Second);
        BitConverter.TryWriteBytes(dst[14..], Milliseconds);
    }

    /// <summary>CDateTime(wYear, wMonth, wDay, wHour, wMinute, wSecond).</summary>
    public readonly DateTime32 ToDateTime32() => new(Year, Month, Day, Hour, Minute, Second);
}

/// <summary>
/// One row of _Schedule as the server reads it (SCHEDULE_DATA, 0x913 bytes, packed). The rule
/// fields are read differently per type: <see cref="Interval"/> is the cycle in days, weeks or
/// months, <see cref="Day"/> / <see cref="Week"/> / <see cref="Month"/> the position in that cycle
/// (or the day of the month), <see cref="Hour"/> .. <see cref="Second"/> the daily start and
/// <see cref="Duration"/> the length of a period in seconds.
/// </summary>
public sealed class ScheduleData
{
    /// <summary>sizeof(SCHEDULE_DATA).</summary>
    public const int Size = 0x913;
    /// <summary>szName[256].</summary>
    public const int NameSize = 256;
    /// <summary>szParam[2000].</summary>
    public const int ParamSize = 2000;

    /// <summary>+000 dwScheduleID (ScheduleIdx).</summary>
    public uint ScheduleID;
    /// <summary>+004 dwDefineID (ScheduleDefineIdx, the group).</summary>
    public uint DefineID;
    /// <summary>+008 stBegin: the rule is valid from.</summary>
    public ScheduleDate Begin;
    /// <summary>+018 stEnd: and up to.</summary>
    public ScheduleDate End;
    /// <summary>+028 nType (<see cref="ScheduleTypes"/>).</summary>
    public int Type;
    /// <summary>+02C nInterval.</summary>
    public int Interval;
    /// <summary>+030 byDayOfWeek (1 = Sunday).</summary>
    public byte DayOfWeek;
    /// <summary>+031 byDay.</summary>
    public byte Day;
    /// <summary>+032 byWeek.</summary>
    public byte Week;
    /// <summary>+033 byMonth.</summary>
    public byte Month;
    /// <summary>+034 byHour.</summary>
    public byte Hour;
    /// <summary>+035 byMinute.</summary>
    public byte Minute;
    /// <summary>+036 bySecond.</summary>
    public byte Second;
    /// <summary>+037 nDuration (seconds).</summary>
    public int Duration;
    /// <summary>+03B nRepeatInterval (minutes, Repeat_Sometime).</summary>
    public int RepeatInterval;
    /// <summary>+03F nRepeatLength (minutes, Repeat_Sometime).</summary>
    public int RepeatLength;
    /// <summary>+043 szName: the "Param" text of the console (KEY=VALUE/KEY=VALUE).</summary>
    public string Name = string.Empty;
    /// <summary>+143 szParam: the "Desc" text of the console.</summary>
    public string Param = string.Empty;

    /// <summary>A row from its 0x913 bytes.</summary>
    public static ScheduleData Read(ReadOnlySpan<byte> src)
    {
        if (src.Length < Size)
            throw new ArgumentException("SCHEDULE_DATA row too short", nameof(src));
        return new ScheduleData
        {
            ScheduleID = BitConverter.ToUInt32(src),
            DefineID = BitConverter.ToUInt32(src[4..]),
            Begin = ScheduleDate.Read(src[0x08..]),
            End = ScheduleDate.Read(src[0x18..]),
            Type = BitConverter.ToInt32(src[0x28..]),
            Interval = BitConverter.ToInt32(src[0x2C..]),
            DayOfWeek = src[0x30],
            Day = src[0x31],
            Week = src[0x32],
            Month = src[0x33],
            Hour = src[0x34],
            Minute = src[0x35],
            Second = src[0x36],
            Duration = BitConverter.ToInt32(src[0x37..]),
            RepeatInterval = BitConverter.ToInt32(src[0x3B..]),
            RepeatLength = BitConverter.ToInt32(src[0x3F..]),
            Name = Ansi.GetFixedString(src.Slice(0x43, NameSize)),
            Param = Ansi.GetFixedString(src.Slice(0x143, ParamSize)),
        };
    }

    /// <summary>The 0x913 bytes of the row (the texts cut to their buffers, 0-terminated).</summary>
    public void Write(Span<byte> dst)
    {
        dst[..Size].Clear();
        BitConverter.TryWriteBytes(dst, ScheduleID);
        BitConverter.TryWriteBytes(dst[4..], DefineID);
        Begin.Write(dst[0x08..]);
        End.Write(dst[0x18..]);
        BitConverter.TryWriteBytes(dst[0x28..], Type);
        BitConverter.TryWriteBytes(dst[0x2C..], Interval);
        dst[0x30] = DayOfWeek;
        dst[0x31] = Day;
        dst[0x32] = Week;
        dst[0x33] = Month;
        dst[0x34] = Hour;
        dst[0x35] = Minute;
        dst[0x36] = Second;
        BitConverter.TryWriteBytes(dst[0x37..], Duration);
        BitConverter.TryWriteBytes(dst[0x3B..], RepeatInterval);
        BitConverter.TryWriteBytes(dst[0x3F..], RepeatLength);
        Ansi.SetFixedString(dst.Slice(0x43, NameSize), Name);
        Ansi.SetFixedString(dst.Slice(0x143, ParamSize), Param);
    }

    /// <summary>The bytes of <see cref="Write"/>.</summary>
    public byte[] ToBytes()
    {
        byte[] bytes = new byte[Size];
        Write(bytes);
        return bytes;
    }

    /// <summary>A field-by-field copy.</summary>
    public ScheduleData Clone() => (ScheduleData)MemberwiseClone();
}

/// <summary>
/// A period of a schedule (sSchedulePeriod, "ScheduleEntry" in the analysis): the schedule, the
/// begin and end (time32) and the name text of the schedule. A mutable class: the C++ copies it by
/// value, the C# with <see cref="CopyFrom"/> / <see cref="Clone"/>.
/// </summary>
public sealed class ScheduleEntry
{
    /// <summary>+00 dwScheduleID.</summary>
    public uint ScheduleID;
    /// <summary>+04 tBegin.</summary>
    public int Begin;
    /// <summary>+08 tEnd.</summary>
    public int End;
    /// <summary>+0C strName.</summary>
    public string Name = string.Empty;

    /// <summary>ZeroScheduleStruct.</summary>
    public void Clear()
    {
        ScheduleID = 0;
        Begin = End = 0;
        Name = string.Empty;
    }

    /// <summary>*this = other.</summary>
    public void CopyFrom(ScheduleEntry other)
    {
        ScheduleID = other.ScheduleID;
        Begin = other.Begin;
        End = other.End;
        Name = other.Name;
    }

    /// <summary>A copy.</summary>
    public ScheduleEntry Clone() => new() { ScheduleID = ScheduleID, Begin = Begin, End = End, Name = Name };

    /// <inheritdoc/>
    public override string ToString() => $"{ScheduleID}: {Begin} .. {End} {Name}";
}

/// <summary>
/// A schedule rule (ISchedule, vftable 0x79ab78; BSLib NewSchedule\Schedule.cpp): one row of
/// _Schedule turned into periods in local time. Weekdays count from 1 = Sunday; weeks of a month
/// start on Sunday, the first (partial) week is week 1. The rule classes are in
/// ScheduleRules.cs.
/// </summary>
public abstract partial class ScheduleRule
{
    /// <summary>One day in seconds.</summary>
    protected const int SecondsPerDay = 86400;
    /// <summary>One week in seconds.</summary>
    protected const int SecondsPerWeek = 604800;

    /// <summary>+004 m_nType: set by the rule constructors.</summary>
    public int Type { get; protected init; }

    /// <summary>+008 m_Period: the next period (kept by the schedule group).</summary>
    public ScheduleEntry Period { get; } = new();

    /// <summary>+030 m_Data: the row.</summary>
    public ScheduleData Data { get; set; } = new();

    /// <summary>
    /// ISchedule::CreateByType (0x6d7c10): the rule of <paramref name="data"/>'s type (1..10); null
    /// for another type, a null row or a row the scheduler editor would refuse (weekday outside
    /// 1..7 of a weekday rule, interval 0 or less of a "some" rule, repeat interval, length or
    /// duration 0 or less of Repeat_Sometime). The row itself is set by the caller
    /// (ScheduleGroup.AddSchedule).
    /// </summary>
    public static ScheduleRule? CreateByType(ScheduleData? data)
    {
        if (data == null)
            return null;
        int nType = data.Type;
        if ((nType == ScheduleTypes.EveryweeksDayofweek || nType == ScheduleTypes.SomeweeksDayofweek ||
             nType == ScheduleTypes.EverymonthsDayofweek || nType == ScheduleTypes.SomemonthsDayofweek) &&
            (data.DayOfWeek < 1 || data.DayOfWeek > 7))
            return null;
        if ((nType == ScheduleTypes.Somedays || nType == ScheduleTypes.SomeweeksDayofweek ||
             nType == ScheduleTypes.SomemonthsDayofweek || nType == ScheduleTypes.SomemonthsDate) && data.Interval <= 0)
            return null;
        if (nType == ScheduleTypes.RepeatSometime &&
            (data.RepeatInterval <= 0 || data.RepeatLength <= 0 || data.Duration <= 0))
            return null;
        return nType switch
        {
            ScheduleTypes.Everydays => new ScheduleEverydays(),
            ScheduleTypes.Somedays => new ScheduleSomedays(),
            ScheduleTypes.EveryweeksDayofweek => new ScheduleEveryweeksDayofweek(),
            ScheduleTypes.SomeweeksDayofweek => new ScheduleSomeweeksDayofweek(),
            ScheduleTypes.EverymonthsDayofweek => new ScheduleEverymonthsDayofweek(),
            ScheduleTypes.EverymonthsDate => new ScheduleEverymonthsDate(),
            ScheduleTypes.SomemonthsDayofweek => new ScheduleSomemonthsDayofweek(),
            ScheduleTypes.SomemonthsDate => new ScheduleSomemonthsDate(),
            ScheduleTypes.RepeatSometime => new ScheduleRepeatSometime(),
            ScheduleTypes.OnceDate => new ScheduleOnceDate(),
            _ => null,
        };
    }

    /// <summary>Slot 0 ClampToEndTime (0x6d7320): min(t, end of validity).</summary>
    public virtual DateTime32 ClampToEndTime(DateTime32 t)
    {
        DateTime32 end = Data.End.ToDateTime32();
        return end > t ? t : end;
    }

    /// <summary>
    /// Slot 1 GetCurrentPeriod: the period running at <paramref name="t"/> into
    /// <paramref name="cur"/> (the result: one is running) and the next one into
    /// <paramref name="next"/>; false without <paramref name="cur"/>.
    /// </summary>
    public abstract bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next);

    /// <summary>Slot 2 AdvanceToNextPeriod: moves <see cref="Period"/> to the following period.</summary>
    public abstract bool AdvanceToNextPeriod(DateTime32 t);

    /// <summary>
    /// Slot 3 GetPrevPeriod: the last period before <paramref name="t"/> (for most rules the last
    /// one that ended by t) into <paramref name="period"/>.
    /// </summary>
    public abstract bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period);

    /// <summary>GetStartTime (0x6d7200): the begin of validity.</summary>
    public DateTime32 GetStartTime() => Data.Begin.ToDateTime32();

    /// <summary>IsAfterStart (0x6d7230): t later than the begin of validity.</summary>
    public bool IsAfterStart(DateTime32 t) => t.Time > GetStartTime().Time;

    /// <summary>IsAfterEnd (0x6d7280): t later than the end of validity.</summary>
    public bool IsAfterEnd(DateTime32 t) => t.Time > Data.End.ToDateTime32().Time;

    /// <summary>IsPeriodExpired (0x6d72d0): the begin or the end of <see cref="Period"/> after the end of validity.</summary>
    public bool IsPeriodExpired() => IsAfterEnd(new DateTime32(Period.Begin)) || IsAfterEnd(new DateTime32(Period.End));

    /// <summary>SetPeriodIdAndName: the schedule ID and the name into the period.</summary>
    protected void SetPeriodIdAndName(ScheduleEntry period)
    {
        period.ScheduleID = Data.ScheduleID;
        SetPeriodName(period);
    }

    /// <summary>SetPeriodName: the name of the row into the period.</summary>
    protected void SetPeriodName(ScheduleEntry period) => period.Name = Data.Name;
}
