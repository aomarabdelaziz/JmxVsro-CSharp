using OpenVSRO.BSLib.Util;
using static OpenVSRO.BSLib.NewSchedule.ScheduleDates;

namespace OpenVSRO.BSLib.NewSchedule;

/// <summary>
/// The date helpers of the schedule rules (free functions of BSLib NewSchedule\Schedule.cpp).
/// Every date is built with the component constructor of <see cref="DateTime32"/>, which lets
/// mktime normalise overflowing days, months and seconds (day 0, day 32, month 13) like the
/// JMX_FRAMEWORK_2011_08 CDateTime.
/// </summary>
internal static class ScheduleDates
{
    /// <summary>NextDay (static in Schedule.cpp): the same time of day one calendar day later.</summary>
    internal static DateTime32 NextDay(DateTime32 d)
    {
        int nSec = d.GetSecond();
        int nMin = d.GetMinute();
        int nHour = d.GetHour();
        int nDay = d.GetDay() + 1;
        int nMonth = d.GetMonth();
        int nYear = d.GetYear();
        return new DateTime32(nYear, nMonth, nDay, nHour, nMin, nSec);
    }

    /// <summary>IsBetween (0x6d7380): begin &lt;= t &lt;= end.</summary>
    internal static bool IsBetween(DateTime32 t, DateTime32 begin, DateTime32 end)
    {
        if (t.Time < begin.Time)
            return false;
        if (t.Time > end.Time)
            return false;
        return true;
    }

    /// <summary>
    /// CountMonths (0x6d73c0): months from the first day of the start month to t (1 for t in the
    /// start month, 0 for t before it).
    /// </summary>
    internal static int CountMonths(DateTime32 start, DateTime32 t)
    {
        int nMonth = start.GetMonth();
        int nYear = start.GetYear();
        DateTime32 cur = new(nYear, nMonth, 1, 0, 0, 0);
        int nCount = 0;
        while (cur.Time <= t.Time)
        {
            int nSec = cur.GetSecond();
            int nMin = cur.GetMinute();
            int nHour = cur.GetHour();
            int nDay = cur.GetDay();
            int nNextMonth = cur.GetMonth() + 1;
            int nCurYear = cur.GetYear();
            cur = new DateTime32(nCurYear, nNextMonth, nDay, nHour, nMin, nSec);
            ++nCount;
        }
        return nCount;
    }

    /// <summary>
    /// GetWeekOfMonth (0x6d74a0): the week of the month of t (1..6); weeks start on Sunday, the
    /// first (partial) week is week 1.
    /// </summary>
    internal static int GetWeekOfMonth(DateTime32 t)
    {
        int nSec = t.GetSecond();
        int nMin = t.GetMinute();
        int nHour = t.GetHour();
        int nMonth = t.GetMonth();
        int nYear = t.GetYear();
        DateTime32 d = new(nYear, nMonth, 1, nHour, nMin, nSec);
        int nWeek = 1;
        while (d.Time <= t.Time)
        {
            if (d.GetDayOfWeek() == 1 && d.GetDay() != 1)
                ++nWeek;
            d = NextDay(d);
        }
        return nWeek;
    }

    /// <summary>
    /// CountWeeksBetween (0x6d75b0): weeks from start to t, counting a new week at every Sunday
    /// after start (1 in the first).
    /// </summary>
    internal static int CountWeeksBetween(DateTime32 start, DateTime32 t)
    {
        DateTime32 d = new(start.Time);
        int nWeeks = 1;
        while (d.Time <= t.Time)
        {
            if (d.GetDayOfWeek() == 1 && d.Time != start.Time)
                ++nWeeks;
            d = NextDay(d);
        }
        return nWeeks;
    }

    /// <summary>
    /// FindNthWeekdayOfMonth (0x6d7690): the schedule's weekday (<see cref="ScheduleData.DayOfWeek"/>)
    /// in week <paramref name="nWeek"/> of the month of t (the next one after that week when the
    /// week has no such day), at midnight; day 1 of the next month at most.
    /// </summary>
    internal static DateTime32 FindNthWeekdayOfMonth(DateTime32 t, ScheduleRule schedule, int nWeek)
    {
        DateTime32 d = new(t.GetYear(), t.GetMonth(), 1, 0, 0, 0);
        int nNextMonth = t.GetMonth() + 1;
        DateTime32 next = new(t.GetYear(), nNextMonth, 1, 0, 0, 0);
        int nCur = 1;
        int tLimit = next.Time;
        while (d.Time <= tLimit)
        {
            if (d.GetDayOfWeek() == 1 && d.GetDay() != 1)
                ++nCur;
            if (nCur == nWeek)
                break;
            d = NextDay(d);
        }
        while (d.Time <= tLimit)
        {
            if (d.GetDayOfWeek() == schedule.Data.DayOfWeek)
                return d;
            d = NextDay(d);
        }
        return d;
    }

    /// <summary>
    /// FindNthWeekdayAfter (0x6d77f0): <paramref name="nDayOfWeek"/> in the
    /// <paramref name="nWeeks"/>-th week after t (the week of t for 0), at the time of day of t.
    /// </summary>
    internal static DateTime32 FindNthWeekdayAfter(DateTime32 t, int nWeeks, int nDayOfWeek)
    {
        DateTime32 d = new(t.Time);
        int nSec = d.GetSecond();
        int nMin = d.GetMinute();
        int nHour = d.GetHour();
        int nDay = d.GetDay() + 7 * (nWeeks + 1);
        int nMonth = d.GetMonth();
        int nYear = d.GetYear();
        DateTime32 limit = new(nYear, nMonth, nDay, nHour, nMin, nSec);
        int nCount = 0;
        int tLimit = limit.Time;
        while (d.Time <= tLimit)
        {
            if (d.GetDayOfWeek() == 1 && d.Time != t.Time)
                ++nCount;
            if (nCount == nWeeks)
                break;
            d = NextDay(d);
        }
        while (d.Time <= tLimit)
        {
            if (d.GetDayOfWeek() == nDayOfWeek)
                return d;
            d = NextDay(d);
        }
        return d;
    }

    /// <summary>
    /// FindNthWeekdayBefore (0x6d7980): <paramref name="nDayOfWeek"/> in the
    /// <paramref name="nWeeks"/>-th week before t (the week of t for 0; week zero starts on the
    /// Sunday of t, including when t itself is Sunday), at the time of day of t.
    /// </summary>
    internal static DateTime32 FindNthWeekdayBefore(DateTime32 t, int nWeeks, int nDayOfWeek)
    {
        int day = t.GetDay() - (t.GetDayOfWeek() - 1) - 7 * nWeeks + nDayOfWeek - 1;
        return new DateTime32(t.GetYear(), t.GetMonth(), day, t.GetHour(), t.GetMinute(), t.GetSecond());
    }

    /// <summary>
    /// ToStartOfWeek (0x6d7b70): the Sunday of the week of <paramref name="src"/> (same time of
    /// day); <paramref name="current"/> (the unchanged *pOut of the C++) for a weekday of 0 or
    /// less.
    /// </summary>
    internal static DateTime32 ToStartOfWeek(DateTime32 src, DateTime32 current)
    {
        int nDayOfWeek = src.GetDayOfWeek();
        if (nDayOfWeek <= 0)
            return current;
        DateTime32 result = current;
        // Every pass rebuilds the result from src; the last one is the Sunday.
        for (int i = 0; i < nDayOfWeek; ++i)
        {
            int nSec = src.GetSecond();
            int nMin = src.GetMinute();
            int nHour = src.GetHour();
            int nDay = src.GetDay() - i;
            int nMonth = src.GetMonth();
            int nYear = src.GetYear();
            result = new DateTime32(nYear, nMonth, nDay, nHour, nMin, nSec);
        }
        return result;
    }

    /// <summary>
    /// FillPeriodIfBetween (0x6dca50): writes begin, end and the schedule's name into
    /// <paramref name="period"/> when begin &lt;= t &lt;= end; the result is that test.
    /// </summary>
    internal static bool FillPeriodIfBetween(ScheduleEntry period, DateTime32 begin, DateTime32 end,
                                             ScheduleRule schedule, DateTime32 t)
    {
        bool bRet = IsBetween(t, begin, end);
        if (bRet)
        {
            period.Begin = begin.Time;
            period.End = end.Time;
            period.Name = schedule.Data.Name;
        }
        return bRet;
    }

    /// <summary>SetPeriodRange (0x6db7c0): begin and end of the period when it is not null.</summary>
    internal static void SetPeriodRange(ScheduleEntry? period, int tBegin, int tEnd)
    {
        if (period != null)
        {
            period.Begin = tBegin;
            period.End = tEnd;
        }
    }

    /// <summary>
    /// FillPeriodNthWeekdayOfMonth (0x6dadf0): the period on the schedule's weekday of week
    /// <see cref="ScheduleData.Week"/>, <paramref name="nMonthOffset"/> months after the month of
    /// t, into <paramref name="period"/> (begin and end only; nothing for null).
    /// </summary>
    internal static void FillPeriodNthWeekdayOfMonth(ScheduleRule schedule, ScheduleEntry? period,
                                                     int nMonthOffset, DateTime32 t)
    {
        if (period == null)
            return;
        ScheduleData data = schedule.Data;
        int nMonth = t.GetMonth() + nMonthOffset;
        DateTime32 d = new(t.GetYear(), nMonth, 1, 0, 0, 0);
        d = FindNthWeekdayOfMonth(d, schedule, data.Week);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), data.Hour, data.Minute, data.Second);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + data.Duration);
    }
}

/// <summary>Every day at Hour:Minute:Second (CSchedule_Everydays).</summary>
public sealed class ScheduleEverydays : ScheduleRule
{
    /// <summary>CSchedule_Everydays::CSchedule_Everydays (0x6d6d60).</summary>
    public ScheduleEverydays() => Type = ScheduleTypes.Everydays;

    /// <summary>CSchedule_Everydays::GetCurrentPeriod (0x6dc750).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        bool bRet = FillPeriodIfBetween(cur, begin, end, this, t);
        if (t >= begin)
        {
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
            }
            SetPeriodRange(next, unchecked(tBegin + SecondsPerDay), unchecked(end.Time + SecondsPerDay));
        }
        else
        {
            SetPeriodRange(next, tBegin, end.Time);
        }
        return bRet;
    }

    /// <summary>CSchedule_Everydays::AdvanceToNextPeriod (0x6dc8b0): the next day at the daily start.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        DateTime32 d = new(Period.Begin);
        int nDay = d.GetDay() + 1;
        d = new DateTime32(d.GetYear(), d.GetMonth(), nDay, Data.Hour, Data.Minute, Data.Second);
        Period.Begin = d.Time;
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>CSchedule_Everydays::GetPrevPeriod (0x6dc930).</summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        SetPeriodIdAndName(period);
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        if (t > begin && !(t < end))
        {
            period.Begin = tBegin;
            period.End = end.Time;
            return true;
        }
        period.Begin = unchecked(tBegin - SecondsPerDay);
        period.End = unchecked(end.Time - SecondsPerDay);
        return true;
    }
}

/// <summary>Day Day of every cycle of Interval days counted from the start date (CSchedule_Somedays).</summary>
public sealed class ScheduleSomedays : ScheduleRule
{
    /// <summary>CSchedule_Somedays::CSchedule_Somedays (0x6d6e10).</summary>
    public ScheduleSomedays() => Type = ScheduleTypes.Somedays;

    /// <summary>CSchedule_Somedays::GetCurrentPeriod (0x6dcab0).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        DateTime32 start = GetStartTime();
        int nDays = DateTime32.SpanDays(t - start) + 1;
        int nPhase = nDays % Data.Interval;
        if (nPhase == 0)
            nPhase = Data.Interval;
        bool bRet = CheckCurrentPeriod(start, t, nDays, cur);
        int nDay = Data.Day;
        if (nPhase == nDay)
        {
            GetPeriodOnMatchingDay(t, cur, next);
            return bRet;
        }
        if (nPhase < nDay)
            FillPeriodAtDayOffset(next, t, SecondsPerDay * (nDay - nPhase));
        else
            FillPeriodAtDayOffset(next, t, SecondsPerDay * (Data.Interval - nPhase + nDay));
        return bRet;
    }

    /// <summary>
    /// CSchedule_Somedays::GetPeriodOnMatchingDay (slot 4, 0x6dcbd0): the period of a day that
    /// matches the rule.
    /// </summary>
    public bool GetPeriodOnMatchingDay(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        int nStep = SecondsPerDay * Data.Interval;
        if (t >= begin)
        {
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
                SetPeriodRange(next, unchecked(tBegin + nStep), unchecked(end.Time + nStep));
                return true;
            }
            SetPeriodRange(next, unchecked(tBegin + nStep), unchecked(end.Time + nStep));
            return false;
        }
        SetPeriodRange(next, tBegin, end.Time);
        return false;
    }

    /// <summary>CSchedule_Somedays::AdvanceToNextPeriod (0x6dcce0): Interval days later.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        Period.Begin = unchecked(Period.Begin + SecondsPerDay * Data.Interval);
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>CSchedule_Somedays::GetPrevPeriod (0x6dcd00).</summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        t = ClampToEndTime(t);
        SetPeriodIdAndName(period);
        DateTime32 start = GetStartTime();
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        int nInterval = Data.Interval;
        int nPhase = (DateTime32.SpanDays(t - start) + 1) % nInterval;
        if (nPhase == 0)
            nPhase = nInterval;
        int nDay = Data.Day;
        if (nPhase == nDay)
        {
            int nStep = SecondsPerDay * nInterval;
            if (t > begin && !(t < end))
            {
                period.Begin = tBegin;
                period.End = end.Time;
            }
            else
            {
                period.Begin = unchecked(tBegin - nStep);
                period.End = unchecked(end.Time - nStep);
            }
        }
        else if (nPhase < nDay)
        {
            period.CopyFrom(MakePeriodAt(SecondsPerDay * (nDay - nInterval - nPhase), t));
        }
        else
        {
            period.CopyFrom(MakePeriodAt(SecondsPerDay * (nDay - nPhase), t));
        }
        return true;
    }

    /// <summary>
    /// CSchedule_Somedays::CheckCurrentPeriod (0x6dcf80): the period of the current cycle (counts
    /// include the first day; the last day still belongs to the current cycle) into
    /// <paramref name="cur"/> when t is inside it.
    /// </summary>
    private bool CheckCurrentPeriod(DateTime32 start, DateTime32 t, int nDays, ScheduleEntry cur)
    {
        int nInterval = Data.Interval;
        DateTime32 d = new(unchecked(start.Time + SecondsPerDay * (nInterval * ((nDays - 1) / nInterval))));
        int nDay = d.GetDay() + Data.Day - 1;
        d = new DateTime32(d.GetYear(), d.GetMonth(), nDay, Data.Hour, Data.Minute, Data.Second);
        DateTime32 begin = d;
        int nSec = begin.GetSecond() + Data.Duration;
        DateTime32 end = new(begin.GetYear(), begin.GetMonth(), begin.GetDay(), begin.GetHour(),
                             begin.GetMinute(), nSec);
        bool bRet = IsBetween(t, begin, end);
        if (bRet)
        {
            cur.Begin = begin.Time;
            cur.End = end.Time;
            SetPeriodName(cur);
        }
        return bRet;
    }

    /// <summary>
    /// CSchedule_Somedays::FillPeriodAtDayOffset (0x6dd0c0): the daily start of t plus
    /// <paramref name="nOffset"/> seconds (put into the second field) into the period.
    /// </summary>
    private void FillPeriodAtDayOffset(ScheduleEntry? period, DateTime32 t, int nOffset)
    {
        if (period == null)
            return;
        DateTime32 d = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second + nOffset);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
    }

    /// <summary>CSchedule_Somedays::MakePeriodAt (0x6dd130): a new period at the daily start of t plus nOffset seconds.</summary>
    private ScheduleEntry MakePeriodAt(int nOffset, DateTime32 t)
    {
        ScheduleEntry period = new();
        SetPeriodIdAndName(period);
        DateTime32 d = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second + nOffset);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
        return period;
    }
}

/// <summary>Every week on DayOfWeek (CSchedule_Everyweeks_Dayofweek).</summary>
public sealed class ScheduleEveryweeksDayofweek : ScheduleRule
{
    /// <summary>CSchedule_Everyweeks_Dayofweek::CSchedule_Everyweeks_Dayofweek (0x6d6e70).</summary>
    public ScheduleEveryweeksDayofweek() => Type = ScheduleTypes.EveryweeksDayofweek;

    /// <summary>CSchedule_Everyweeks_Dayofweek::GetCurrentPeriod (0x6dd1f0).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        bool bRet = CheckCurrentPeriod(t, cur);
        int nDayOfWeek = Data.DayOfWeek;
        if (t.GetDayOfWeek() == nDayOfWeek)
        {
            GetPeriodOnMatchingDay(t, cur, next);
            return bRet;
        }
        int nOffset;
        if (t.GetDayOfWeek() < nDayOfWeek)
            nOffset = SecondsPerDay * (nDayOfWeek - t.GetDayOfWeek());
        else
            nOffset = SecondsPerDay * (nDayOfWeek - t.GetDayOfWeek() + 7);
        FillPeriodAtDayOffset(next, nOffset, t);
        return bRet;
    }

    /// <summary>CSchedule_Everyweeks_Dayofweek::GetPeriodOnMatchingDay (slot 4, 0x6dd340).</summary>
    public bool GetPeriodOnMatchingDay(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        if (t >= begin)
        {
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
                SetPeriodRange(next, unchecked(tBegin + SecondsPerWeek), unchecked(end.Time + SecondsPerWeek));
                return true;
            }
            SetPeriodRange(next, unchecked(tBegin + SecondsPerWeek), unchecked(end.Time + SecondsPerWeek));
            return false;
        }
        SetPeriodRange(next, tBegin, end.Time);
        return false;
    }

    /// <summary>CSchedule_Everyweeks_Dayofweek::AdvanceToNextPeriod (0x6dd450): one week later.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        Period.Begin = unchecked(Period.Begin + SecondsPerWeek);
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>CSchedule_Everyweeks_Dayofweek::GetPrevPeriod (0x6dd470).</summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        SetPeriodIdAndName(period);
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        int nDayOfWeek = Data.DayOfWeek;
        if (t.GetDayOfWeek() == nDayOfWeek)
        {
            if (t > begin && !(t < end))
            {
                period.Begin = tBegin;
                period.End = end.Time;
            }
            else
            {
                period.Begin = unchecked(tBegin - SecondsPerWeek);
                period.End = unchecked(end.Time - SecondsPerWeek);
            }
        }
        else if (t.GetDayOfWeek() < nDayOfWeek)
        {
            period.CopyFrom(MakePeriodAt(SecondsPerDay * (nDayOfWeek - t.GetDayOfWeek() - 7), t));
        }
        else
        {
            period.CopyFrom(MakePeriodAt(SecondsPerDay * (nDayOfWeek - t.GetDayOfWeek()), t));
        }
        return true;
    }

    /// <summary>
    /// CSchedule_Everyweeks_Dayofweek::CheckCurrentPeriod (0x6dd6a0): the period of the week of t
    /// into <paramref name="cur"/> when t is inside it.
    /// </summary>
    private bool CheckCurrentPeriod(DateTime32 t, ScheduleEntry cur)
    {
        if (Data.DayOfWeek < 1 || Data.DayOfWeek > 7)
            return false;
        DateTime32 d = ToStartOfWeek(t, default);
        for (int day = 1; day < Data.DayOfWeek; ++day)
            d = NextDay(d);
        DateTime32 begin = new(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int nSec = begin.GetSecond() + Data.Duration;
        DateTime32 end = new(begin.GetYear(), begin.GetMonth(), begin.GetDay(), begin.GetHour(),
                             begin.GetMinute(), nSec);
        bool bRet = IsBetween(t, begin, end);
        if (bRet)
        {
            cur.Begin = begin.Time;
            cur.End = end.Time;
            SetPeriodName(cur);
        }
        return bRet;
    }

    /// <summary>CSchedule_Everyweeks_Dayofweek::FillPeriodAtDayOffset (0x6dd830).</summary>
    private void FillPeriodAtDayOffset(ScheduleEntry? period, int nOffset, DateTime32 t)
    {
        if (period == null)
            return;
        DateTime32 d = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second + nOffset);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
    }

    /// <summary>CSchedule_Everyweeks_Dayofweek::MakePeriodAt (0x6dd8a0).</summary>
    private ScheduleEntry MakePeriodAt(int nOffset, DateTime32 t)
    {
        ScheduleEntry period = new();
        SetPeriodIdAndName(period);
        DateTime32 d = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second + nOffset);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
        return period;
    }
}

/// <summary>
/// DayOfWeek of week Week of every cycle of Interval weeks counted from the start date
/// (CSchedule_Someweeks_Dayofweek).
/// </summary>
public sealed class ScheduleSomeweeksDayofweek : ScheduleRule
{
    /// <summary>CSchedule_Someweeks_Dayofweek::CSchedule_Someweeks_Dayofweek (0x6d6ed0).</summary>
    public ScheduleSomeweeksDayofweek() => Type = ScheduleTypes.SomeweeksDayofweek;

    /// <summary>CSchedule_Someweeks_Dayofweek::GetCurrentPeriod (0x6dd960).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        DateTime32 start = GetStartTime();
        int nWeeks = CountWeeksBetween(start, t);
        int nPhase = nWeeks % Data.Interval;
        if (nPhase == 0)
            nPhase = Data.Interval;
        bool bRet = CheckCurrentPeriod(start, t, nWeeks, cur);
        int nWeek = Data.Week;
        int nDayOfWeek = Data.DayOfWeek;
        int nAhead;
        if (nPhase == nWeek)
        {
            if (t.GetDayOfWeek() == nDayOfWeek)
            {
                GetPeriodOnMatchingDay(t, cur, next);
                return bRet;
            }
            if (t.GetDayOfWeek() < nDayOfWeek)
            {
                start = FindNthWeekdayAfter(t, 0, nDayOfWeek);
                FillPeriodAtDayOffset(next, start);
                return bRet;
            }
            nAhead = Data.Interval;
        }
        else if (nPhase < nWeek)
        {
            nAhead = nWeek - nPhase;
        }
        else
        {
            nAhead = nWeek - nPhase + Data.Interval;
        }
        start = FindNthWeekdayAfter(t, nAhead, nDayOfWeek);
        FillPeriodAtDayOffset(next, start);
        return bRet;
    }

    /// <summary>CSchedule_Someweeks_Dayofweek::GetPeriodOnMatchingDay (slot 4, 0x6ddae0).</summary>
    public bool GetPeriodOnMatchingDay(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        if (t >= begin)
        {
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
                end = FindNthWeekdayAfter(t, Data.Interval, Data.DayOfWeek);
                FillPeriodAtDayOffset(next, end);
                return true;
            }
            end = FindNthWeekdayAfter(t, Data.Interval, Data.DayOfWeek);
            FillPeriodAtDayOffset(next, end);
            return false;
        }
        SetPeriodRange(next, tBegin, end.Time);
        return false;
    }

    /// <summary>CSchedule_Someweeks_Dayofweek::AdvanceToNextPeriod (0x6ddc30): Interval weeks later.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        Period.Begin = unchecked(Period.Begin + SecondsPerWeek * Data.Interval);
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>CSchedule_Someweeks_Dayofweek::GetPrevPeriod (0x6ddc50).</summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        SetPeriodIdAndName(period);
        DateTime32 start = GetStartTime();
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        DateTime32 end = new(unchecked(begin.Time + Data.Duration));
        int nInterval = Data.Interval;
        int nPhase = CountWeeksBetween(start, t) % nInterval;
        if (nPhase == 0)
            nPhase = nInterval;
        int nWeek = Data.Week;
        int nDayOfWeek = Data.DayOfWeek;
        int nBack;
        if (nPhase == nWeek)
        {
            if (t.GetDayOfWeek() == nDayOfWeek)
            {
                if (t > begin && !(t < end))
                    nBack = 0;
                else
                    nBack = nInterval;
            }
            else if (t.GetDayOfWeek() < nDayOfWeek)
            {
                nBack = nInterval;
            }
            else
            {
                nBack = 0;
            }
        }
        else if (nPhase < nWeek)
        {
            nBack = nInterval - nWeek + nPhase;
        }
        else
        {
            nBack = nPhase - nWeek;
        }
        begin = FindNthWeekdayBefore(t, nBack, nDayOfWeek);
        period.CopyFrom(MakePeriodAt(begin));
        return true;
    }

    /// <summary>
    /// CSchedule_Someweeks_Dayofweek::CheckCurrentPeriod (0x6de080): the period of the current
    /// cycle into <paramref name="cur"/> when t is inside it.
    /// </summary>
    private bool CheckCurrentPeriod(DateTime32 start, DateTime32 t, int nWeeks, ScheduleEntry cur)
    {
        int nInterval = Data.Interval;
        DateTime32 d = FindNthWeekdayAfter(start, nInterval * ((nWeeks - 1) / nInterval) + Data.Week - 1,
                                           Data.DayOfWeek);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int nSec = d.GetSecond() + Data.Duration;
        DateTime32 end = new(d.GetYear(), d.GetMonth(), d.GetDay(), d.GetHour(), d.GetMinute(), nSec);
        bool bRet = IsBetween(t, d, end);
        if (bRet)
        {
            cur.Begin = d.Time;
            cur.End = end.Time;
            SetPeriodName(cur);
        }
        return bRet;
    }

    /// <summary>CSchedule_Someweeks_Dayofweek::FillPeriodAtDayOffset (0x6de1b0): the daily start on the day of t.</summary>
    private void FillPeriodAtDayOffset(ScheduleEntry? period, DateTime32 t)
    {
        if (period == null)
            return;
        t = new DateTime32(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = t.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
    }

    /// <summary>CSchedule_Someweeks_Dayofweek::MakePeriodAt (0x6de220): a new period at the daily start on the day of t.</summary>
    private ScheduleEntry MakePeriodAt(DateTime32 t)
    {
        ScheduleEntry period = new();
        SetPeriodIdAndName(period);
        DateTime32 d = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
        return period;
    }
}

/// <summary>DayOfWeek of week Week of every month (CSchedule_Everymonths_Dayofweek).</summary>
public sealed class ScheduleEverymonthsDayofweek : ScheduleRule
{
    /// <summary>CSchedule_Everymonths_Dayofweek::CSchedule_Everymonths_Dayofweek (0x6d6f30).</summary>
    public ScheduleEverymonthsDayofweek() => Type = ScheduleTypes.EverymonthsDayofweek;

    /// <summary>CSchedule_Everymonths_Dayofweek::GetCurrentPeriod (0x6de2e0).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        bool bRet = CheckCurrentPeriod(t, cur);
        DateTime32 day = FindNthWeekdayOfMonth(t, this, Data.Week);
        if (day.GetMonth() == t.GetMonth() && day.GetDay() == t.GetDay())
            GetPeriodOnMatchingDay(t, cur, next);
        else
            FillPeriodNthWeekdayOfMonth(this, next, day > t ? 0 : 1, t);
        return bRet;
    }

    /// <summary>CSchedule_Everymonths_Dayofweek::GetPeriodOnMatchingDay (slot 4, 0x6de430).</summary>
    public bool GetPeriodOnMatchingDay(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        if (t >= begin)
        {
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
                FillPeriodNthWeekdayOfMonth(this, next, 1, t);
                return true;
            }
            FillPeriodNthWeekdayOfMonth(this, next, 1, t);
            return false;
        }
        SetPeriodRange(next, tBegin, end.Time);
        return false;
    }

    /// <summary>CSchedule_Everymonths_Dayofweek::AdvanceToNextPeriod (0x6de540): the matching day of the next month.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        DateTime32 d = new(Period.Begin);
        int nMonth = d.GetMonth() + 1;
        d = new DateTime32(d.GetYear(), nMonth, 1, 0, 0, 0);
        d = FindNthWeekdayOfMonth(d, this, Data.Week);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        Period.Begin = d.Time;
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>
    /// CSchedule_Everymonths_Dayofweek::GetPrevPeriod (0x6de600): the latest completed occurrence
    /// (even if the activity continued past midnight); false before the start of validity or when
    /// that occurrence is not completed inside it.
    /// </summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        long latest = (long)t.Time - Data.Duration;
        DateTime32 start = GetStartTime();
        if (latest < start.Time)
            return false;
        DateTime32 cutoff = new(unchecked((int)latest));
        int interval = 1;
        int offset = 0;
        period.CopyFrom(MakePeriodAt(offset, cutoff));
        if (period.Begin > cutoff.Time)
            period.CopyFrom(MakePeriodAt(offset - interval, cutoff));
        return period.Begin >= start.Time && period.End <= t.Time;
    }

    /// <summary>
    /// CSchedule_Everymonths_Dayofweek::CheckCurrentPeriod (0x6de900): the period of the month of
    /// t into <paramref name="cur"/> when t is inside it.
    /// </summary>
    private bool CheckCurrentPeriod(DateTime32 t, ScheduleEntry cur)
    {
        DateTime32 d = FindNthWeekdayOfMonth(t, this, Data.Week);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int nSec = d.GetSecond() + Data.Duration;
        DateTime32 end = new(d.GetYear(), d.GetMonth(), d.GetDay(), d.GetHour(), d.GetMinute(), nSec);
        bool bRet = IsBetween(t, d, end);
        if (bRet)
        {
            cur.Begin = d.Time;
            cur.End = end.Time;
            SetPeriodName(cur);
        }
        return bRet;
    }

    /// <summary>CSchedule_Everymonths_Dayofweek::MakePeriodAt (0x6dea10): a new period nMonthOffset months after the month of t.</summary>
    private ScheduleEntry MakePeriodAt(int nMonthOffset, DateTime32 t)
    {
        ScheduleEntry period = new();
        SetPeriodIdAndName(period);
        int nMonth = t.GetMonth() + nMonthOffset;
        DateTime32 d = new(t.GetYear(), nMonth, 1, 0, 0, 0);
        d = FindNthWeekdayOfMonth(d, this, Data.Week);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
        return period;
    }
}

/// <summary>Day Day of every month (CSchedule_Everymonths_Date).</summary>
public sealed class ScheduleEverymonthsDate : ScheduleRule
{
    /// <summary>
    /// CSchedule_Everymonths_Date::CSchedule_Everymonths_Date (0x6d6f90). The original sets the
    /// type of Everyweeks_Dayofweek here (nothing reads it); the port sets its own type like the
    /// C++ source.
    /// </summary>
    public ScheduleEverymonthsDate() => Type = ScheduleTypes.EverymonthsDate;

    /// <summary>CSchedule_Everymonths_Date::GetCurrentPeriod (0x6d9e40).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        bool bRet = CheckCurrentPeriod(t, cur);
        if (t.GetDay() == Data.Day)
        {
            GetPeriodOnMatchingDay(t, cur, next);
            return bRet;
        }
        int nDay = Data.Day;
        DateTime32 d;
        if (t.GetDay() < nDay)
            d = new DateTime32(t.GetYear(), t.GetMonth(), nDay, Data.Hour, Data.Minute, Data.Second);
        else
            d = new DateTime32(t.GetYear(), t.GetMonth() + 1, nDay, Data.Hour, Data.Minute, Data.Second);
        int tBegin = d.Time;
        SetPeriodRange(next, tBegin, unchecked(tBegin + Data.Duration));
        return bRet;
    }

    /// <summary>CSchedule_Everymonths_Date::GetPeriodOnMatchingDay (slot 4, 0x6d9f70).</summary>
    public bool GetPeriodOnMatchingDay(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        if (t >= begin)
        {
            bool bRet = false;
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
                bRet = true;
            }
            DateTime32 nextDate = new(tBegin);
            int nDay = nextDate.GetDay();
            int nMonth = nextDate.GetMonth() + 1;
            nextDate = new DateTime32(nextDate.GetYear(), nMonth, nDay, Data.Hour, Data.Minute, Data.Second);
            int tNext = nextDate.Time;
            SetPeriodRange(next, tNext, unchecked(tNext + Data.Duration));
            return bRet;
        }
        SetPeriodRange(next, tBegin, end.Time);
        return false;
    }

    /// <summary>CSchedule_Everymonths_Date::AdvanceToNextPeriod (0x6da120): the same day and time one month later.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        DateTime32 d = new(Period.Begin);
        int nSec = d.GetSecond();
        int nMin = d.GetMinute();
        int nHour = d.GetHour();
        int nDay = d.GetDay();
        int nMonth = d.GetMonth() + 1;
        d = new DateTime32(d.GetYear(), nMonth, nDay, nHour, nMin, nSec);
        Period.Begin = d.Time;
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>CSchedule_Everymonths_Date::GetPrevPeriod (0x6da1b0).</summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        SetPeriodIdAndName(period);
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        DateTime32 d;
        if (t.GetDay() == Data.Day)
        {
            d = new DateTime32(tBegin);
            int nDay = d.GetDay();
            int nMonth = d.GetMonth();
            if (!(t > begin) || t < end)
                --nMonth;
            d = new DateTime32(d.GetYear(), nMonth, nDay, Data.Hour, Data.Minute, Data.Second);
        }
        else
        {
            int nDay = Data.Day;
            int nMonth = t.GetMonth();
            if (t.GetDay() < nDay)
                --nMonth;
            d = new DateTime32(t.GetYear(), nMonth, nDay, Data.Hour, Data.Minute, Data.Second);
        }
        int tPrev = d.Time;
        period.Begin = tPrev;
        period.End = unchecked(tPrev + Data.Duration);
        return true;
    }

    /// <summary>
    /// CSchedule_Everymonths_Date::CheckCurrentPeriod (0x6da3a0): the period of the month of t
    /// into <paramref name="cur"/> when t is inside it.
    /// </summary>
    private bool CheckCurrentPeriod(DateTime32 t, ScheduleEntry cur)
    {
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), Data.Day, Data.Hour, Data.Minute, Data.Second);
        int nSec = begin.GetSecond() + Data.Duration;
        DateTime32 end = new(begin.GetYear(), begin.GetMonth(), begin.GetDay(), begin.GetHour(),
                             begin.GetMinute(), nSec);
        bool bRet = IsBetween(t, begin, end);
        if (bRet)
        {
            cur.Begin = begin.Time;
            cur.End = end.Time;
            SetPeriodName(cur);
        }
        return bRet;
    }
}

/// <summary>
/// DayOfWeek of week Week of month Month of every cycle of Interval months
/// (CSchedule_Somemonths_Dayofweek).
/// </summary>
public sealed class ScheduleSomemonthsDayofweek : ScheduleRule
{
    /// <summary>CSchedule_Somemonths_Dayofweek::CSchedule_Somemonths_Dayofweek (0x6d6ff0).</summary>
    public ScheduleSomemonthsDayofweek() => Type = ScheduleTypes.SomemonthsDayofweek;

    /// <summary>CSchedule_Somemonths_Dayofweek::GetCurrentPeriod (0x6da4a0).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        DateTime32 start = GetStartTime();
        int nMonths = CountMonths(start, t);
        int nPhase = nMonths % Data.Interval;
        if (nPhase == 0)
            nPhase = Data.Interval;
        bool bRet = CheckCurrentPeriod(nMonths, start, t, cur);
        int nMonth = Data.Month;
        if (nPhase == nMonth)
        {
            DateTime32 day = FindNthWeekdayOfMonth(t, this, Data.Week);
            if (day.GetMonth() == t.GetMonth() && day.GetDay() == t.GetDay())
                GetPeriodOnMatchingDay(t, cur, next);
            else
                FillPeriodNthWeekdayOfMonth(this, next, day > t ? 0 : Data.Interval, t);
            return bRet;
        }
        if (nPhase < nMonth)
            FillPeriodNthWeekdayOfMonth(this, next, nMonth - nPhase, t);
        else
            FillPeriodNthWeekdayOfMonth(this, next, nMonth - nPhase + Data.Interval, t);
        return bRet;
    }

    /// <summary>CSchedule_Somemonths_Dayofweek::GetPeriodOnMatchingDay (slot 4, 0x6da6a0).</summary>
    public bool GetPeriodOnMatchingDay(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        if (t >= begin)
        {
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
                FillPeriodNthWeekdayOfMonth(this, next, Data.Interval, t);
                return true;
            }
            FillPeriodNthWeekdayOfMonth(this, next, Data.Interval, t);
            return false;
        }
        SetPeriodRange(next, tBegin, end.Time);
        return false;
    }

    /// <summary>CSchedule_Somemonths_Dayofweek::AdvanceToNextPeriod (0x6da7b0): the matching day Interval months later.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        DateTime32 d = new(Period.Begin);
        int nMonth = d.GetMonth() + Data.Interval;
        d = new DateTime32(d.GetYear(), nMonth, 1, 0, 0, 0);
        d = FindNthWeekdayOfMonth(d, this, Data.Week);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        Period.Begin = d.Time;
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>
    /// CSchedule_Somemonths_Dayofweek::GetPrevPeriod (0x6da870): the latest completed occurrence
    /// (even if the activity continued past midnight); false before the start of validity or when
    /// that occurrence is not completed inside it.
    /// </summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        long latest = (long)t.Time - Data.Duration;
        DateTime32 start = GetStartTime();
        if (latest < start.Time)
            return false;
        DateTime32 cutoff = new(unchecked((int)latest));
        int interval = Data.Interval;
        int phase = (CountMonths(start, cutoff) - 1) % interval + 1;
        int offset = Data.Month - phase;
        if (offset > 0)
            offset -= interval;
        period.CopyFrom(MakePeriodAt(offset, cutoff));
        if (period.Begin > cutoff.Time)
            period.CopyFrom(MakePeriodAt(offset - interval, cutoff));
        return period.Begin >= start.Time && period.End <= t.Time;
    }

    /// <summary>
    /// CSchedule_Somemonths_Dayofweek::CheckCurrentPeriod (0x6dac70): the period of the current
    /// cycle into <paramref name="cur"/> when t is inside it; false for 0 months.
    /// </summary>
    private bool CheckCurrentPeriod(int nMonths, DateTime32 start, DateTime32 t, ScheduleEntry cur)
    {
        if (nMonths <= 0)
            return false;
        int nCycles = (nMonths - 1) / Data.Interval;
        int nMonth = start.GetMonth() + Data.Month + Data.Interval * nCycles - 1;
        DateTime32 d = new(start.GetYear(), nMonth, 1, 0, 0, 0);
        d = FindNthWeekdayOfMonth(d, this, Data.Week);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int nSec = d.GetSecond() + Data.Duration;
        DateTime32 end = new(d.GetYear(), d.GetMonth(), d.GetDay(), d.GetHour(), d.GetMinute(), nSec);
        bool bRet = IsBetween(t, d, end);
        if (bRet)
        {
            cur.Begin = d.Time;
            cur.End = end.Time;
            SetPeriodName(cur);
        }
        return bRet;
    }

    /// <summary>CSchedule_Somemonths_Dayofweek::MakePeriodAt (0x6daea0): a new period nMonthOffset months after the month of t.</summary>
    private ScheduleEntry MakePeriodAt(int nMonthOffset, DateTime32 t)
    {
        ScheduleEntry period = new();
        SetPeriodIdAndName(period);
        int nMonth = t.GetMonth() + nMonthOffset;
        DateTime32 d = new(t.GetYear(), nMonth, 1, 0, 0, 0);
        d = FindNthWeekdayOfMonth(d, this, Data.Week);
        d = new DateTime32(d.GetYear(), d.GetMonth(), d.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
        return period;
    }
}

/// <summary>Day Day of month Month of every cycle of Interval months (CSchedule_Somemonths_Date).</summary>
public sealed class ScheduleSomemonthsDate : ScheduleRule
{
    /// <summary>CSchedule_Somemonths_Date::CSchedule_Somemonths_Date (0x6d7050).</summary>
    public ScheduleSomemonthsDate() => Type = ScheduleTypes.SomemonthsDate;

    /// <summary>CSchedule_Somemonths_Date::GetCurrentPeriod (0x6dafb0).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        DateTime32 start = GetStartTime();
        int nMonths = CountMonths(start, t);
        int nPhase = nMonths % Data.Interval;
        if (nPhase == 0)
            nPhase = Data.Interval;
        bool bRet = CheckCurrentPeriod(nMonths, start, t, cur);
        int nMonth = Data.Month;
        if (nPhase == nMonth)
        {
            if (t.GetDay() == Data.Day)
            {
                GetPeriodOnMatchingDay(t, cur, next);
                return bRet;
            }
            if (t.GetDay() < Data.Day)
                FillPeriodAtMonthOffset(next, 0, t);
            else
                FillPeriodAtMonthOffset(next, Data.Interval, t);
            return bRet;
        }
        if (nPhase < nMonth)
            FillPeriodAtMonthOffset(next, nMonth - nPhase, t);
        else
            FillPeriodAtMonthOffset(next, nMonth - nPhase + Data.Interval, t);
        return bRet;
    }

    /// <summary>CSchedule_Somemonths_Date::GetPeriodOnMatchingDay (slot 4, 0x6db140).</summary>
    public bool GetPeriodOnMatchingDay(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        DateTime32 begin = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        DateTime32 end = new(unchecked(tBegin + Data.Duration));
        if (t >= begin)
        {
            if (t < end)
            {
                cur.Begin = tBegin;
                cur.End = end.Time;
                FillPeriodAtMonthOffset(next, Data.Interval, t);
                return true;
            }
            FillPeriodAtMonthOffset(next, Data.Interval, t);
            return false;
        }
        SetPeriodRange(next, tBegin, end.Time);
        return false;
    }

    /// <summary>CSchedule_Somemonths_Date::AdvanceToNextPeriod (0x6db250): day Day Interval months later.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        DateTime32 d = new(Period.Begin);
        int nMonth = d.GetMonth() + Data.Interval;
        d = new DateTime32(d.GetYear(), nMonth, Data.Day, Data.Hour, Data.Minute, Data.Second);
        Period.Begin = d.Time;
        Period.End = unchecked(Period.Begin + Data.Duration);
        return true;
    }

    /// <summary>
    /// CSchedule_Somemonths_Date::GetPrevPeriod (0x6db2d0): the latest completed occurrence (even
    /// if the activity continued past midnight); false before the start of validity or when that
    /// occurrence is not completed inside it.
    /// </summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        long latest = (long)t.Time - Data.Duration;
        DateTime32 start = GetStartTime();
        if (latest < start.Time)
            return false;
        DateTime32 cutoff = new(unchecked((int)latest));
        int interval = Data.Interval;
        int phase = (CountMonths(start, cutoff) - 1) % interval + 1;
        int offset = Data.Month - phase;
        if (offset > 0)
            offset -= interval;
        period.CopyFrom(MakePeriodAt(offset, cutoff));
        if (period.Begin > cutoff.Time)
            period.CopyFrom(MakePeriodAt(offset - interval, cutoff));
        return period.Begin >= start.Time && period.End <= t.Time;
    }

    /// <summary>
    /// CSchedule_Somemonths_Date::CheckCurrentPeriod (0x6db640): the period of the current cycle
    /// into <paramref name="cur"/> when t is inside it; false for 0 months.
    /// </summary>
    private bool CheckCurrentPeriod(int nMonths, DateTime32 start, DateTime32 t, ScheduleEntry cur)
    {
        if (nMonths <= 0)
            return false;
        int nCycles = (nMonths - 1) / Data.Interval;
        int nMonth = start.GetMonth() + Data.Month + Data.Interval * nCycles - 1;
        DateTime32 begin = new(start.GetYear(), nMonth, Data.Day, Data.Hour, Data.Minute, Data.Second);
        int nSec = begin.GetSecond() + Data.Duration;
        DateTime32 end = new(begin.GetYear(), begin.GetMonth(), begin.GetDay(), begin.GetHour(),
                             begin.GetMinute(), nSec);
        bool bRet = IsBetween(t, begin, end);
        if (bRet)
        {
            cur.Begin = begin.Time;
            cur.End = end.Time;
            SetPeriodName(cur);
        }
        return bRet;
    }

    /// <summary>
    /// CSchedule_Somemonths_Date::FillPeriodAtMonthOffset (0x6db750): day Day at the daily start,
    /// nMonthOffset months after the month of t, into the period (begin and end only).
    /// </summary>
    private void FillPeriodAtMonthOffset(ScheduleEntry? period, int nMonthOffset, DateTime32 t)
    {
        if (period == null)
            return;
        int nMonth = t.GetMonth() + nMonthOffset;
        DateTime32 d = new(t.GetYear(), nMonth, Data.Day, Data.Hour, Data.Minute, Data.Second);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
    }

    /// <summary>CSchedule_Somemonths_Date::MakePeriodAt (0x6db7d0): a new period nMonthOffset months after the month of t.</summary>
    private ScheduleEntry MakePeriodAt(int nMonthOffset, DateTime32 t)
    {
        ScheduleEntry period = new();
        SetPeriodIdAndName(period);
        int nMonth = t.GetMonth() + nMonthOffset;
        DateTime32 d = new(t.GetYear(), nMonth, Data.Day, Data.Hour, Data.Minute, Data.Second);
        int tBegin = d.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
        return period;
    }
}

/// <summary>
/// Every RepeatInterval minutes for RepeatLength minutes, inside a daily window that starts at
/// Hour:Minute:Second and lasts Duration seconds (CSchedule_Repeat_Sometime). A slot must start
/// inside the window; the last one may finish after it.
/// </summary>
public sealed class ScheduleRepeatSometime : ScheduleRule
{
    /// <summary>CSchedule_Repeat_Sometime::CSchedule_Repeat_Sometime (0x6d70b0).</summary>
    public ScheduleRepeatSometime() => Type = ScheduleTypes.RepeatSometime;

    /// <summary>CSchedule_Repeat_Sometime::GetCurrentPeriod (0x6db890).</summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null || Data.RepeatInterval <= 0 || Data.RepeatLength <= 0 || Data.Duration <= 0)
            return false;
        DateTime32 start = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        if (t < start)
        {
            next?.CopyFrom(MakePeriodAt(0, start));
            return false;
        }

        // A start must fall inside the daily window. The last slot may finish after it.
        int elapsed = t - start;
        int last = (Data.Duration - 1) / 60;
        int minutes = elapsed / 60;
        if (minutes > last)
            minutes = last;
        int offset = minutes - minutes % Data.RepeatInterval;
        ScheduleEntry candidate = new();
        CheckCurrentPeriod(candidate, next, offset, start);
        if (t.Time >= candidate.End)
            return false;
        cur.CopyFrom(candidate);
        return true;
    }

    /// <summary>CSchedule_Repeat_Sometime::AdvanceToNextPeriod (0x6dbb20): the next slot (the first of the next day after the window).</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        if (Data.RepeatInterval <= 0 || Data.Duration <= 0)
            return false;
        DateTime32 begin = new(Period.Begin);
        Period.CopyFrom(MakePeriodAt(Data.RepeatInterval, begin));
        FillPeriod(Period, begin);
        return true;
    }

    /// <summary>
    /// CSchedule_Repeat_Sometime::GetPrevPeriod (0x6dbc30): the slot of the latest start whose full
    /// active time (RepeatLength minutes) has elapsed by t.
    /// </summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null || Data.RepeatInterval <= 0 || Data.RepeatLength <= 0 || Data.Duration <= 0)
            return false;
        t = ClampToEndTime(t);
        long latest = (long)t.Time - 60L * Data.RepeatLength;
        if (latest < 0)
            return false;
        period.CopyFrom(MakePeriodAt(0, AlignToSlot(new DateTime32((int)latest))));
        return true;
    }

    /// <summary>
    /// CSchedule_Repeat_Sometime::CheckCurrentPeriod (0x6dbf30): the slot nOffset minutes after the
    /// window start into <paramref name="cur"/> and the following one into <paramref name="next"/>.
    /// </summary>
    private void CheckCurrentPeriod(ScheduleEntry cur, ScheduleEntry? next, int nOffset, DateTime32 start)
    {
        cur.CopyFrom(MakePeriodAt(nOffset, start));
        if (next != null)
        {
            next.CopyFrom(MakePeriodAt(Data.RepeatInterval, new DateTime32(cur.Begin)));
            FillPeriod(next, start);
        }
    }

    /// <summary>
    /// CSchedule_Repeat_Sometime::FillPeriod (0x6dc0f0): a period starting after the daily window
    /// of t moves to the first slot of the next day (directly, without querying the rule again).
    /// </summary>
    private void FillPeriod(ScheduleEntry? period, DateTime32 t)
    {
        if (period == null)
            return;
        DateTime32 start = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        DateTime32 tomorrow = new(t.GetYear(), t.GetMonth(), t.GetDay() + 1, Data.Hour, Data.Minute, Data.Second);
        if ((long)period.Begin >= (long)start.Time + Data.Duration || period.Begin >= tomorrow.Time)
            period.CopyFrom(MakePeriodAt(0, tomorrow));
    }

    /// <summary>
    /// CSchedule_Repeat_Sometime::MakePeriodAt (0x6dc260): a new slot nOffset minutes after t,
    /// RepeatLength minutes long (both ends capped at 0x7FFFFFFF).
    /// </summary>
    private ScheduleEntry MakePeriodAt(int nOffset, DateTime32 t)
    {
        ScheduleEntry period = new();
        SetPeriodIdAndName(period);
        long begin = (long)t.Time + 60L * nOffset;
        long end = begin + 60L * Data.RepeatLength;
        period.Begin = unchecked((int)(begin > 0x7FFFFFFF ? 0x7FFFFFFF : begin));
        period.End = unchecked((int)(end > 0x7FFFFFFF ? 0x7FFFFFFF : end));
        return period;
    }

    /// <summary>
    /// CSchedule_Repeat_Sometime::AlignToSlot (0x6dc380): the start of the slot of t (the window of
    /// the previous day before the daily start; at most the last start inside the window).
    /// </summary>
    private DateTime32 AlignToSlot(DateTime32 t)
    {
        DateTime32 start = new(t.GetYear(), t.GetMonth(), t.GetDay(), Data.Hour, Data.Minute, Data.Second);
        if (t < start)
            start = new DateTime32(t.GetYear(), t.GetMonth(), t.GetDay() - 1, Data.Hour, Data.Minute, Data.Second);
        int minutes = (t - start) / 60;
        int last = (Data.Duration - 1) / 60;
        if (minutes > last)
            minutes = last;
        return new DateTime32(unchecked(start.Time + (minutes - minutes % Data.RepeatInterval) * 60));
    }
}

/// <summary>
/// Once, from the begin of validity (with the daily start Hour..Second for GetPrevPeriod) to the
/// end of validity (CSchedule_Once_Date).
/// </summary>
public sealed class ScheduleOnceDate : ScheduleRule
{
    /// <summary>CSchedule_Once_Date::CSchedule_Once_Date (0x6d7110).</summary>
    public ScheduleOnceDate() => Type = ScheduleTypes.OnceDate;

    /// <summary>
    /// CSchedule_Once_Date::GetCurrentPeriod (0x6dc490): the validity range is the period; after
    /// its begin the next "period" is the empty one 30 minutes after the end.
    /// </summary>
    public override bool GetCurrentPeriod(DateTime32 t, ScheduleEntry? cur, ScheduleEntry? next)
    {
        if (cur == null)
            return false;
        if (next != null)
            SetPeriodIdAndName(next);
        DateTime32 begin = GetStartTime();
        DateTime32 end = Data.End.ToDateTime32();
        bool bRet = FillPeriodIfBetween(cur, begin, end, this, t);
        if (next == null)
            return bRet;
        if (t > begin)
        {
            int nSec = end.GetSecond();
            int nMin = end.GetMinute() + 30;
            int nHour = end.GetHour();
            DateTime32 after = new(end.GetYear(), end.GetMonth(), end.GetDay(), nHour, nMin, nSec);
            int tAfter = after.Time;
            next.Begin = tAfter;
            next.End = tAfter;
            return bRet;
        }
        next.Begin = begin.Time;
        next.End = end.Time;
        return bRet;
    }

    /// <summary>CSchedule_Once_Date::AdvanceToNextPeriod (0x6dc610): the empty period 30 minutes after the end of validity.</summary>
    public override bool AdvanceToNextPeriod(DateTime32 t)
    {
        ScheduleDate e = Data.End;
        DateTime32 after = new(e.Year, e.Month, e.Day, e.Hour, e.Minute + 30, e.Second);
        int tAfter = after.Time;
        Period.Begin = tAfter;
        Period.End = tAfter;
        return true;
    }

    /// <summary>
    /// CSchedule_Once_Date::GetPrevPeriod (0x6dc660): the begin date at the daily start for Duration
    /// seconds, once it ended by t.
    /// </summary>
    public override bool GetPrevPeriod(DateTime32 t, ScheduleEntry? period)
    {
        if (period == null)
            return false;
        t = ClampToEndTime(t);
        SetPeriodIdAndName(period);
        ScheduleDate b = Data.Begin;
        DateTime32 begin = new(b.Year, b.Month, b.Day, Data.Hour, Data.Minute, Data.Second);
        DateTime32 end = new(unchecked(begin.Time + Data.Duration));
        if (t < end)
            return false;
        begin = new DateTime32(b.Year, b.Month, b.Day, Data.Hour, Data.Minute, Data.Second);
        int tBegin = begin.Time;
        period.Begin = tBegin;
        period.End = unchecked(tBegin + Data.Duration);
        return true;
    }
}
