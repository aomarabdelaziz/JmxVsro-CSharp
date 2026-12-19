namespace OpenVSRO.BSLib.Util;

/// <summary>
/// A point in time as a 32-bit time value (CDateTime, BSLib\Util\TimeSpan.h; _mktime32 /
/// _localtime32_s / _time32). The component getters read the local time; a value the CRT cannot
/// convert (before 1970) gives the parts of an all-zero struct tm (year 1900, month 1, day 0,
/// weekday 1), as LocalTmOrZero of the C++. Spans are plain seconds (CTimeSpan).
/// </summary>
public readonly struct DateTime32 : IEquatable<DateTime32>, IComparable<DateTime32>
{
    /// <summary>Seconds of a day.</summary>
    public const int SecondsPerDay = 86400;

    /// <summary>m_time.</summary>
    public readonly int Time;

    /// <summary>CDateTime(__time32_t).</summary>
    public DateTime32(int nTime) => Time = nTime;

    /// <summary>
    /// CDateTime(year, month, day, hour, min, sec) of the August 2011 build (SR_ShardManager
    /// 0x6c1e50): no range checks, mktime normalises overflowing parts (day 0, day 32, month 13,
    /// minute 75); -1 when the result does not fit.
    /// </summary>
    public DateTime32(int nYear, int nMonth, int nDay, int nHour, int nMinute, int nSecond) =>
        Time = MkTime(nYear, nMonth, nDay, nHour, nMinute, nSecond);

    /// <summary>CDateTime::GetCurrent (_time32(NULL)).</summary>
    public static DateTime32 Now => new(unchecked((int)DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    /// <summary>
    /// _mktime32 of local time parts with tm_isdst -1: the parts are normalised (months, then
    /// days, hours, minutes, seconds); -1 outside 1970 .. 2038.
    /// </summary>
    public static int MkTime(int nYear, int nMonth, int nDay, int nHour, int nMinute, int nSecond)
    {
        if (nYear < 1 || nYear > 9998)
            return -1;
        DateTime local;
        try
        {
            local = new DateTime(nYear, 1, 1).AddMonths(nMonth - 1).AddDays(nDay - 1).AddHours(nHour)
                                              .AddMinutes(nMinute).AddSeconds(nSecond);
        }
        catch (ArgumentOutOfRangeException)
        {
            return -1;
        }
        long nTime = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToUnixTimeSeconds();
        return nTime < 0 || nTime > int.MaxValue ? -1 : (int)nTime;
    }

    /// <summary>GetLocalTm: the local time, null when _localtime32_s rejects the value (negative).</summary>
    public DateTime? ToLocalDateTime() =>
        Time < 0 ? null : DateTimeOffset.FromUnixTimeSeconds(Time).LocalDateTime;

    /// <summary>tm_year + 1900 (1900 for a value that cannot be converted).</summary>
    public int GetYear() => ToLocalDateTime()?.Year ?? 1900;

    /// <summary>tm_mon + 1.</summary>
    public int GetMonth() => ToLocalDateTime()?.Month ?? 1;

    /// <summary>tm_mday.</summary>
    public int GetDay() => ToLocalDateTime()?.Day ?? 0;

    /// <summary>tm_hour.</summary>
    public int GetHour() => ToLocalDateTime()?.Hour ?? 0;

    /// <summary>tm_min.</summary>
    public int GetMinute() => ToLocalDateTime()?.Minute ?? 0;

    /// <summary>tm_sec.</summary>
    public int GetSecond() => ToLocalDateTime()?.Second ?? 0;

    /// <summary>tm_wday + 1: 1 = Sunday.</summary>
    public int GetDayOfWeek() => ToLocalDateTime() is { } t ? (int)t.DayOfWeek + 1 : 1;

    /// <summary>
    /// CDateTime::Format (0x4b5310): the local time as "YYYY-MM-DD hh:mm:ss" (month, day and time
    /// with two digits).
    /// </summary>
    public string Format()
    {
        DateTime? t = ToLocalDateTime();
        if (t == null)
            return "1900-01-00 00:00:00";
        DateTime v = t.Value;
        return $"{v.Year}-{v.Month:00}-{v.Day:00} {v.Hour:00}:{v.Minute:00}:{v.Second:00}";
    }

    /// <summary>CDateTime - CDateTime: the span in seconds.</summary>
    public static int operator -(DateTime32 left, DateTime32 right) => unchecked(left.Time - right.Time);

    /// <summary>CDateTime + CTimeSpan (seconds).</summary>
    public static DateTime32 operator +(DateTime32 t, int nSeconds) => new(unchecked(t.Time + nSeconds));

    /// <summary>CDateTime - CTimeSpan (seconds).</summary>
    public static DateTime32 operator -(DateTime32 t, int nSeconds) => new(unchecked(t.Time - nSeconds));

    /// <summary>CTimeSpan::GetDays of a span: whole days, truncated towards 0.</summary>
    public static int SpanDays(int nSpan) => nSpan / SecondsPerDay;

    public static bool operator ==(DateTime32 left, DateTime32 right) => left.Time == right.Time;
    public static bool operator !=(DateTime32 left, DateTime32 right) => left.Time != right.Time;
    public static bool operator <(DateTime32 left, DateTime32 right) => left.Time < right.Time;
    public static bool operator >(DateTime32 left, DateTime32 right) => left.Time > right.Time;
    public static bool operator <=(DateTime32 left, DateTime32 right) => left.Time <= right.Time;
    public static bool operator >=(DateTime32 left, DateTime32 right) => left.Time >= right.Time;

    /// <inheritdoc/>
    public bool Equals(DateTime32 other) => Time == other.Time;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is DateTime32 other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Time;

    /// <inheritdoc/>
    public int CompareTo(DateTime32 other) => Time.CompareTo(other.Time);

    /// <inheritdoc/>
    public override string ToString() => Format();
}
