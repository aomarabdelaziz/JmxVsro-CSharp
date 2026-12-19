using OpenVSRO.BSLib.NewSchedule;
using OpenVSRO.BSLib.Util;

namespace OpenVSRO.Tests;

/// <summary>
/// The ten schedule rules of BSLib NewSchedule (Schedule.cpp) and their date helpers. Every
/// expected value is built with the component constructor of <see cref="DateTime32"/> (local
/// time), so the checks do not depend on the time zone; the dates avoid DST changes
/// (January / February / July / December of 2010 and 2011).
/// </summary>
internal static partial class ShardManagerScheduleTests
{
    private const uint RuleId = 77;
    private const string RuleName = "EVENT=TEST";

    /// <summary>The schedule rules: CreateByType, the helpers and every rule's four operations.</summary>
    public static void ScheduleRules()
    {
        RuleCreateByType();
        RuleHelpers();
        RuleEverydays();
        RuleSomedays();
        RuleEveryweeksDayofweek();
        RuleSomeweeksDayofweek();
        RuleEverymonthsDayofweek();
        RuleEverymonthsDate();
        RuleSomemonthsDayofweek();
        RuleSomemonthsDate();
        RuleRepeatSometime();
        RuleOnceDate();
    }

    private static void RuleCheck(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static DateTime32 RuleDate(int y, int mo, int d, int h = 0, int mi = 0, int s = 0) => new(y, mo, d, h, mi, s);

    private static ScheduleDate RuleStamp(int y, int mo, int d, int h = 0, int mi = 0, int s = 0) => new()
    {
        Year = (ushort)y, Month = (ushort)mo, Day = (ushort)d, Hour = (ushort)h, Minute = (ushort)mi, Second = (ushort)s,
    };

    /// <summary>A row valid from 2010-01-01 00:00 to 2011-12-31 23:59:59, daily start 20:00, one hour.</summary>
    private static ScheduleData RuleRow(int type) => new()
    {
        ScheduleID = RuleId,
        DefineID = 3,
        Type = type,
        Begin = RuleStamp(2010, 1, 1),
        End = RuleStamp(2011, 12, 31, 23, 59, 59),
        Hour = 20,
        Duration = 3600,
        Name = RuleName,
    };

    private static ScheduleRule RuleMake(ScheduleData data)
    {
        ScheduleRule? rule = ScheduleRule.CreateByType(data);
        RuleCheck(rule != null, "CreateByType type " + data.Type);
        rule!.Data = data;
        return rule;
    }

    /// <summary>Begin and end of a period (and the ID and the name when asked).</summary>
    private static void RuleExpect(ScheduleEntry p, DateTime32 begin, DateTime32 end, string what, bool withId = false)
    {
        RuleCheck(p.Begin == begin.Time, $"{what}: begin {new DateTime32(p.Begin)} expected {begin}");
        RuleCheck(p.End == end.Time, $"{what}: end {new DateTime32(p.End)} expected {end}");
        RuleCheck(p.Name == RuleName, what + ": name");
        if (withId)
            RuleCheck(p.ScheduleID == RuleId, what + ": schedule ID");
    }

    /// <summary>GetCurrentPeriod at t: the result, the running period (when expected) and the next one.</summary>
    private static void RuleCurrent(ScheduleRule rule, DateTime32 t, bool running, DateTime32 curBegin, DateTime32 curEnd,
                                    DateTime32 nextBegin, DateTime32 nextEnd, string what)
    {
        ScheduleEntry cur = new();
        ScheduleEntry next = new();
        bool ret = rule.GetCurrentPeriod(t, cur, next);
        RuleCheck(ret == running, $"{what}: GetCurrentPeriod at {t} returned {ret}");
        if (running)
            RuleExpect(cur, curBegin, curEnd, what + " (current)");
        RuleExpect(next, nextBegin, nextEnd, what + " (next)", true);
    }

    private static void RulePrev(ScheduleRule rule, DateTime32 t, DateTime32 begin, DateTime32 end, string what)
    {
        ScheduleEntry p = new();
        RuleCheck(rule.GetPrevPeriod(t, p), $"{what}: GetPrevPeriod at {t}");
        RuleExpect(p, begin, end, what + " (prev)", true);
    }

    private static void RuleNoPrev(ScheduleRule rule, DateTime32 t, string what)
    {
        ScheduleEntry p = new();
        RuleCheck(!rule.GetPrevPeriod(t, p), $"{what}: no GetPrevPeriod at {t}");
    }

    private static void RuleAdvance(ScheduleRule rule, DateTime32 from, DateTime32 begin, DateTime32 end, string what)
    {
        rule.Period.Begin = from.Time;
        rule.Period.End = from.Time + rule.Data.Duration;
        RuleCheck(rule.AdvanceToNextPeriod(from), what + ": AdvanceToNextPeriod");
        RuleCheck(rule.Period.Begin == begin.Time, $"{what}: advanced begin {new DateTime32(rule.Period.Begin)} expected {begin}");
        RuleCheck(rule.Period.End == end.Time, $"{what}: advanced end {new DateTime32(rule.Period.End)} expected {end}");
    }

    private static void RuleCreateByType()
    {
        RuleCheck(ScheduleRule.CreateByType(null) == null, "CreateByType(null)");
        RuleCheck(ScheduleRule.CreateByType(RuleRow(0)) == null, "type 0 refused");
        RuleCheck(ScheduleRule.CreateByType(RuleRow(11)) == null, "type 11 refused");

        Type[] classes =
        {
            typeof(ScheduleEverydays), typeof(ScheduleSomedays), typeof(ScheduleEveryweeksDayofweek),
            typeof(ScheduleSomeweeksDayofweek), typeof(ScheduleEverymonthsDayofweek), typeof(ScheduleEverymonthsDate),
            typeof(ScheduleSomemonthsDayofweek), typeof(ScheduleSomemonthsDate), typeof(ScheduleRepeatSometime),
            typeof(ScheduleOnceDate),
        };
        for (int type = 1; type <= 10; ++type)
        {
            ScheduleData row = RuleRow(type);
            row.DayOfWeek = 2;
            row.Interval = 2;
            row.RepeatInterval = 30;
            row.RepeatLength = 10;
            ScheduleRule? rule = ScheduleRule.CreateByType(row);
            RuleCheck(rule != null && rule.GetType() == classes[type - 1], "CreateByType class of type " + type);
            RuleCheck(rule!.Type == type, "Type of type " + type);
        }

        // Weekday rules refuse a weekday outside 1..7.
        foreach (int type in new[] { 3, 4, 5, 7 })
        {
            ScheduleData row = RuleRow(type);
            row.Interval = 2;
            row.DayOfWeek = 0;
            RuleCheck(ScheduleRule.CreateByType(row) == null, $"type {type} weekday 0 refused");
            row.DayOfWeek = 8;
            RuleCheck(ScheduleRule.CreateByType(row) == null, $"type {type} weekday 8 refused");
        }
        // "Some" rules refuse an interval of 0 or less.
        foreach (int type in new[] { 2, 4, 7, 8 })
        {
            ScheduleData row = RuleRow(type);
            row.DayOfWeek = 2;
            row.Interval = 0;
            RuleCheck(ScheduleRule.CreateByType(row) == null, $"type {type} interval 0 refused");
            row.Interval = -1;
            RuleCheck(ScheduleRule.CreateByType(row) == null, $"type {type} interval -1 refused");
        }
        // Everyweeks and Everymonths do not read the interval.
        ScheduleData noInterval = RuleRow(ScheduleTypes.EveryweeksDayofweek);
        noInterval.DayOfWeek = 3;
        RuleCheck(ScheduleRule.CreateByType(noInterval) != null, "Everyweeks without interval accepted");
        // Repeat_Sometime refuses a repeat interval, length or duration of 0 or less.
        for (int field = 0; field < 3; ++field)
        {
            ScheduleData row = RuleRow(ScheduleTypes.RepeatSometime);
            row.RepeatInterval = field == 0 ? 0 : 30;
            row.RepeatLength = field == 1 ? 0 : 10;
            row.Duration = field == 2 ? 0 : 3600;
            RuleCheck(ScheduleRule.CreateByType(row) == null, "Repeat_Sometime field " + field + " refused");
        }
    }

    private static void RuleHelpers()
    {
        // January 2010: Friday 1st, Sundays 3, 10, 17, 24, 31. February 2010: Monday 1st.
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2010, 1, 1, 12)) == 1, "week of 2010-01-01");
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2010, 1, 2, 23, 59, 59)) == 1, "week of 2010-01-02");
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2010, 1, 3)) == 2, "week of 2010-01-03");
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2010, 1, 9, 8)) == 2, "week of 2010-01-09");
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2010, 1, 31, 8)) == 6, "week of 2010-01-31");
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2010, 2, 1, 8)) == 1, "week of 2010-02-01");
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2010, 2, 7, 8)) == 2, "week of 2010-02-07");
        // May 2011 starts on a Sunday: day 1 does not open a second week.
        RuleCheck(ScheduleDates.GetWeekOfMonth(RuleDate(2011, 5, 1, 8)) == 1, "week of 2011-05-01");

        DateTime32 start = RuleDate(2010, 1, 15, 10);
        RuleCheck(ScheduleDates.CountMonths(start, RuleDate(2009, 12, 31)) == 0, "CountMonths before the start month");
        RuleCheck(ScheduleDates.CountMonths(start, RuleDate(2010, 1, 1)) == 1, "CountMonths first day of the start month");
        RuleCheck(ScheduleDates.CountMonths(start, RuleDate(2010, 1, 20)) == 1, "CountMonths in the start month");
        RuleCheck(ScheduleDates.CountMonths(start, RuleDate(2010, 2, 28, 23)) == 2, "CountMonths February");
        RuleCheck(ScheduleDates.CountMonths(start, RuleDate(2010, 7, 5)) == 7, "CountMonths July");
        RuleCheck(ScheduleDates.CountMonths(start, RuleDate(2011, 1, 1)) == 13, "CountMonths next January");

        DateTime32 wed = RuleDate(2010, 1, 6, 10);
        RuleCheck(ScheduleDates.CountWeeksBetween(wed, RuleDate(2010, 1, 6, 12)) == 1, "CountWeeksBetween same day");
        RuleCheck(ScheduleDates.CountWeeksBetween(wed, RuleDate(2010, 1, 10, 9)) == 1, "CountWeeksBetween Sunday before the start time");
        RuleCheck(ScheduleDates.CountWeeksBetween(wed, RuleDate(2010, 1, 10, 10)) == 2, "CountWeeksBetween Sunday");
        RuleCheck(ScheduleDates.CountWeeksBetween(wed, RuleDate(2010, 1, 24, 10)) == 4, "CountWeeksBetween three Sundays");
        DateTime32 sun = RuleDate(2010, 1, 3);
        RuleCheck(ScheduleDates.CountWeeksBetween(sun, RuleDate(2010, 1, 3, 12)) == 1, "CountWeeksBetween start on Sunday");
        RuleCheck(ScheduleDates.CountWeeksBetween(sun, RuleDate(2010, 1, 10)) == 2, "CountWeeksBetween next Sunday");

        ScheduleRule monday = RuleMake(RuleWeekdayRow(ScheduleTypes.EverymonthsDayofweek, 2, 2));
        RuleCheck(ScheduleDates.FindNthWeekdayOfMonth(RuleDate(2010, 1, 20, 9), monday, 1) == RuleDate(2010, 1, 4),
                  "FindNthWeekdayOfMonth week 1 without Monday");
        RuleCheck(ScheduleDates.FindNthWeekdayOfMonth(RuleDate(2010, 1, 20, 9), monday, 2) == RuleDate(2010, 1, 4),
                  "FindNthWeekdayOfMonth week 2");
        RuleCheck(ScheduleDates.FindNthWeekdayOfMonth(RuleDate(2010, 2, 20), monday, 1) == RuleDate(2010, 2, 1),
                  "FindNthWeekdayOfMonth February week 1");
        RuleCheck(ScheduleDates.FindNthWeekdayOfMonth(RuleDate(2010, 2, 20), monday, 3) == RuleDate(2010, 2, 15),
                  "FindNthWeekdayOfMonth February week 3");

        RuleCheck(ScheduleDates.FindNthWeekdayAfter(RuleDate(2010, 1, 5, 7), 0, 4) == RuleDate(2010, 1, 6, 7),
                  "FindNthWeekdayAfter week 0");
        RuleCheck(ScheduleDates.FindNthWeekdayAfter(RuleDate(2010, 1, 5, 7), 1, 4) == RuleDate(2010, 1, 13, 7),
                  "FindNthWeekdayAfter week 1");
        RuleCheck(ScheduleDates.FindNthWeekdayBefore(RuleDate(2010, 1, 15, 7), 0, 4) == RuleDate(2010, 1, 13, 7),
                  "FindNthWeekdayBefore week 0");
        RuleCheck(ScheduleDates.FindNthWeekdayBefore(RuleDate(2010, 1, 20, 7), 1, 4) == RuleDate(2010, 1, 13, 7),
                  "FindNthWeekdayBefore week 1");
        RuleCheck(ScheduleDates.ToStartOfWeek(RuleDate(2010, 1, 6, 7), default) == RuleDate(2010, 1, 3, 7),
                  "ToStartOfWeek Wednesday");
        RuleCheck(ScheduleDates.ToStartOfWeek(RuleDate(2010, 1, 3, 7), default) == RuleDate(2010, 1, 3, 7),
                  "ToStartOfWeek Sunday");
        RuleCheck(ScheduleDates.ToStartOfWeek(RuleDate(2010, 2, 2, 7), default) == RuleDate(2010, 1, 31, 7),
                  "ToStartOfWeek over the month end");
        RuleCheck(ScheduleDates.IsBetween(RuleDate(2010, 1, 2), RuleDate(2010, 1, 1), RuleDate(2010, 1, 2)), "IsBetween end inclusive");
        RuleCheck(!ScheduleDates.IsBetween(RuleDate(2010, 1, 3), RuleDate(2010, 1, 1), RuleDate(2010, 1, 2)), "IsBetween after");
    }

    private static ScheduleData RuleWeekdayRow(int type, int dayOfWeek, int week)
    {
        ScheduleData row = RuleRow(type);
        row.DayOfWeek = (byte)dayOfWeek;
        row.Week = (byte)week;
        return row;
    }

    private static void RuleEverydays()
    {
        ScheduleRule rule = RuleMake(RuleRow(ScheduleTypes.Everydays));
        const string w = "Everydays";
        RuleCurrent(rule, RuleDate(2010, 1, 5, 20, 30), true, RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21),
                    RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 20), true, RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21),
                    RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w + " at the start");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 10), false, default, default,
                    RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21), w + " before");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 21, 30), false, default, default,
                    RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w + " after");
        RuleCheck(!rule.GetCurrentPeriod(RuleDate(2010, 1, 5, 20, 30), null, new ScheduleEntry()), w + " without cur");
        RuleAdvance(rule, RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w);
        RuleAdvance(rule, RuleDate(2010, 1, 31, 20), RuleDate(2010, 2, 1, 20), RuleDate(2010, 2, 1, 21), w + " month end");
        RulePrev(rule, RuleDate(2010, 1, 5, 21, 30), RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21), w + " ended today");
        RulePrev(rule, RuleDate(2010, 1, 5, 20, 30), RuleDate(2010, 1, 4, 20), RuleDate(2010, 1, 4, 21), w + " running");
        RulePrev(rule, RuleDate(2010, 1, 5, 10), RuleDate(2010, 1, 4, 20), RuleDate(2010, 1, 4, 21), w + " before");
        RuleCheck(!rule.GetPrevPeriod(RuleDate(2010, 1, 5), null), w + " prev without period");
    }

    private static void RuleSomedays()
    {
        // Every 3 days from 2010-01-01, day 2 of the cycle: Jan 2, 5, 8, ...
        ScheduleData row = RuleRow(ScheduleTypes.Somedays);
        row.Interval = 3;
        row.Day = 2;
        ScheduleRule rule = RuleMake(row);
        const string w = "Somedays";
        RuleCurrent(rule, RuleDate(2010, 1, 5, 20, 30), true, RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21),
                    RuleDate(2010, 1, 8, 20), RuleDate(2010, 1, 8, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 10), false, default, default,
                    RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21), w + " matching day before");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 22), false, default, default,
                    RuleDate(2010, 1, 8, 20), RuleDate(2010, 1, 8, 21), w + " matching day after");
        RuleCurrent(rule, RuleDate(2010, 1, 6, 10), false, default, default,
                    RuleDate(2010, 1, 8, 20), RuleDate(2010, 1, 8, 21), w + " phase 3");
        RuleCurrent(rule, RuleDate(2010, 1, 4, 10), false, default, default,
                    RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21), w + " phase 1");
        RuleAdvance(rule, RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 8, 20), RuleDate(2010, 1, 8, 21), w);
        RulePrev(rule, RuleDate(2010, 1, 6, 10), RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21), w + " phase 3");
        RulePrev(rule, RuleDate(2010, 1, 4, 10), RuleDate(2010, 1, 2, 20), RuleDate(2010, 1, 2, 21), w + " phase 1");
        RulePrev(rule, RuleDate(2010, 1, 5, 20, 30), RuleDate(2010, 1, 2, 20), RuleDate(2010, 1, 2, 21), w + " running");
        RulePrev(rule, RuleDate(2010, 1, 5, 22), RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 21), w + " ended today");
    }

    private static void RuleEveryweeksDayofweek()
    {
        // Wednesdays (2010-01-06, 13, ...).
        ScheduleRule rule = RuleMake(RuleWeekdayRow(ScheduleTypes.EveryweeksDayofweek, 4, 0));
        const string w = "Everyweeks_Dayofweek";
        RuleCurrent(rule, RuleDate(2010, 1, 6, 20, 30), true, RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21),
                    RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 1, 6, 10), false, default, default,
                    RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w + " matching day before");
        RuleCurrent(rule, RuleDate(2010, 1, 8, 10), false, default, default,
                    RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " Friday");
        RuleCurrent(rule, RuleDate(2010, 1, 4, 10), false, default, default,
                    RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w + " Monday");
        RuleCurrent(rule, RuleDate(2010, 1, 31, 10), false, default, default,
                    RuleDate(2010, 2, 3, 20), RuleDate(2010, 2, 3, 21), w + " over the month end");
        RuleAdvance(rule, RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w);
        RulePrev(rule, RuleDate(2010, 1, 8, 10), RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w + " Friday");
        RulePrev(rule, RuleDate(2010, 1, 4, 10), RuleDate(2009, 12, 30, 20), RuleDate(2009, 12, 30, 21), w + " Monday");
        RulePrev(rule, RuleDate(2010, 1, 13, 20, 30), RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 21), w + " running");
        RulePrev(rule, RuleDate(2010, 1, 13, 22), RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " ended today");
    }

    private static void RuleSomeweeksDayofweek()
    {
        // Every 2 weeks from 2010-01-01 (week 1 = Jan 1-2, week 3 = Jan 10-16), Wednesday of the
        // first week of the cycle: Jan 13, Jan 27, ...
        ScheduleData row = RuleWeekdayRow(ScheduleTypes.SomeweeksDayofweek, 4, 1);
        row.Interval = 2;
        ScheduleRule rule = RuleMake(row);
        const string w = "Someweeks_Dayofweek";
        RuleCurrent(rule, RuleDate(2010, 1, 13, 20, 30), true, RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21),
                    RuleDate(2010, 1, 27, 20), RuleDate(2010, 1, 27, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 1, 13, 10), false, default, default,
                    RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " matching day before");
        RuleCurrent(rule, RuleDate(2010, 1, 11, 10), false, default, default,
                    RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " matching week Monday");
        RuleCurrent(rule, RuleDate(2010, 1, 15, 10), false, default, default,
                    RuleDate(2010, 1, 27, 20), RuleDate(2010, 1, 27, 21), w + " matching week Friday");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 10), false, default, default,
                    RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " other week");
        RuleAdvance(rule, RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 27, 20), RuleDate(2010, 1, 27, 21), w);
        RulePrev(rule, RuleDate(2010, 1, 15, 10), RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " Friday");
        RulePrev(rule, RuleDate(2010, 1, 20, 10), RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " other week");
        RulePrev(rule, RuleDate(2010, 1, 13, 22), RuleDate(2010, 1, 13, 20), RuleDate(2010, 1, 13, 21), w + " ended today");
        RulePrev(rule, RuleDate(2010, 1, 13, 20, 30), RuleDate(2009, 12, 30, 20), RuleDate(2009, 12, 30, 21), w + " running");
    }

    private static void RuleEverymonthsDayofweek()
    {
        // Monday of week 2: 2010-01-04, 2010-02-08, 2009-12-07.
        ScheduleRule rule = RuleMake(RuleWeekdayRow(ScheduleTypes.EverymonthsDayofweek, 2, 2));
        const string w = "Everymonths_Dayofweek";
        RuleCurrent(rule, RuleDate(2010, 1, 4, 20, 30), true, RuleDate(2010, 1, 4, 20), RuleDate(2010, 1, 4, 21),
                    RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 1, 4, 10), false, default, default,
                    RuleDate(2010, 1, 4, 20), RuleDate(2010, 1, 4, 21), w + " matching day before");
        RuleCurrent(rule, RuleDate(2010, 1, 2, 10), false, default, default,
                    RuleDate(2010, 1, 4, 20), RuleDate(2010, 1, 4, 21), w + " earlier in the month");
        RuleCurrent(rule, RuleDate(2010, 1, 20, 10), false, default, default,
                    RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " later in the month");
        RuleAdvance(rule, RuleDate(2010, 1, 4, 20), RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w);
        RulePrev(rule, RuleDate(2010, 1, 20, 10), RuleDate(2010, 1, 4, 20), RuleDate(2010, 1, 4, 21), w + " this month");
        RulePrev(rule, RuleDate(2010, 2, 3, 10), RuleDate(2010, 1, 4, 20), RuleDate(2010, 1, 4, 21), w + " last month");
        RulePrev(rule, RuleDate(2010, 2, 8, 21), RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " just ended");
        RuleNoPrev(rule, RuleDate(2010, 1, 2, 10), w + " before the first occurrence");
        RuleNoPrev(rule, RuleDate(2010, 1, 1, 0, 30), w + " before start + duration");
    }

    private static void RuleEverymonthsDate()
    {
        ScheduleData row = RuleRow(ScheduleTypes.EverymonthsDate);
        row.Day = 15;
        ScheduleRule rule = RuleMake(row);
        const string w = "Everymonths_Date";
        RuleCurrent(rule, RuleDate(2010, 1, 15, 20, 30), true, RuleDate(2010, 1, 15, 20), RuleDate(2010, 1, 15, 21),
                    RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 1, 15, 10), false, default, default,
                    RuleDate(2010, 1, 15, 20), RuleDate(2010, 1, 15, 21), w + " matching day before");
        RuleCurrent(rule, RuleDate(2010, 1, 10, 10), false, default, default,
                    RuleDate(2010, 1, 15, 20), RuleDate(2010, 1, 15, 21), w + " before the day");
        RuleCurrent(rule, RuleDate(2010, 1, 20, 10), false, default, default,
                    RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21), w + " after the day");
        RuleAdvance(rule, RuleDate(2010, 1, 15, 20), RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21), w);
        RuleAdvance(rule, RuleDate(2010, 12, 15, 20), RuleDate(2011, 1, 15, 20), RuleDate(2011, 1, 15, 21), w + " year end");
        RulePrev(rule, RuleDate(2010, 1, 20, 10), RuleDate(2010, 1, 15, 20), RuleDate(2010, 1, 15, 21), w + " after the day");
        RulePrev(rule, RuleDate(2010, 1, 10, 10), RuleDate(2009, 12, 15, 20), RuleDate(2009, 12, 15, 21), w + " before the day");
        RulePrev(rule, RuleDate(2010, 1, 15, 20, 30), RuleDate(2009, 12, 15, 20), RuleDate(2009, 12, 15, 21), w + " running");
        RulePrev(rule, RuleDate(2010, 1, 15, 22), RuleDate(2010, 1, 15, 20), RuleDate(2010, 1, 15, 21), w + " ended today");

        // Day 31 in a 30-day month: mktime normalises June 31 to July 1.
        row = RuleRow(ScheduleTypes.EverymonthsDate);
        row.Day = 31;
        rule = RuleMake(row);
        RuleCurrent(rule, RuleDate(2010, 6, 10, 10), false, default, default,
                    RuleDate(2010, 7, 1, 20), RuleDate(2010, 7, 1, 21), w + " day 31 normalised");
    }

    private static void RuleSomemonthsDayofweek()
    {
        // Every 5 months from January 2010, month 2 of the cycle (Feb, Jul, Dec 2010), Monday of
        // week 2: 2010-02-08, 2010-07-05, 2010-12-06, 2011-05-09.
        ScheduleData row = RuleWeekdayRow(ScheduleTypes.SomemonthsDayofweek, 2, 2);
        row.Interval = 5;
        row.Month = 2;
        ScheduleRule rule = RuleMake(row);
        const string w = "Somemonths_Dayofweek";
        RuleCurrent(rule, RuleDate(2010, 2, 8, 20, 30), true, RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21),
                    RuleDate(2010, 7, 5, 20), RuleDate(2010, 7, 5, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 2, 8, 10), false, default, default,
                    RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " matching day before");
        RuleCurrent(rule, RuleDate(2010, 2, 2, 10), false, default, default,
                    RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " matching month before the day");
        RuleCurrent(rule, RuleDate(2010, 2, 20, 10), false, default, default,
                    RuleDate(2010, 7, 5, 20), RuleDate(2010, 7, 5, 21), w + " matching month after the day");
        RuleCurrent(rule, RuleDate(2010, 1, 10, 10), false, default, default,
                    RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " phase 1");
        RuleCurrent(rule, RuleDate(2010, 7, 20, 10), false, default, default,
                    RuleDate(2010, 12, 6, 20), RuleDate(2010, 12, 6, 21), w + " July after the day");
        RuleCurrent(rule, RuleDate(2011, 1, 10, 10), false, default, default,
                    RuleDate(2011, 5, 9, 20), RuleDate(2011, 5, 9, 21), w + " phase 3");
        RuleAdvance(rule, RuleDate(2010, 2, 8, 20), RuleDate(2010, 7, 5, 20), RuleDate(2010, 7, 5, 21), w);
        RulePrev(rule, RuleDate(2010, 7, 20, 10), RuleDate(2010, 7, 5, 20), RuleDate(2010, 7, 5, 21), w + " this month");
        RulePrev(rule, RuleDate(2010, 7, 1, 10), RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " before the day");
        RulePrev(rule, RuleDate(2010, 6, 10, 10), RuleDate(2010, 2, 8, 20), RuleDate(2010, 2, 8, 21), w + " phase 1");
        RuleNoPrev(rule, RuleDate(2010, 2, 2, 10), w + " before the first occurrence");
    }

    private static void RuleSomemonthsDate()
    {
        // Every 5 months from January 2010, month 2 of the cycle, day 15: Feb 15, Jul 15, Dec 15.
        ScheduleData row = RuleRow(ScheduleTypes.SomemonthsDate);
        row.Interval = 5;
        row.Month = 2;
        row.Day = 15;
        ScheduleRule rule = RuleMake(row);
        const string w = "Somemonths_Date";
        RuleCurrent(rule, RuleDate(2010, 2, 15, 20, 30), true, RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21),
                    RuleDate(2010, 7, 15, 20), RuleDate(2010, 7, 15, 21), w + " running");
        RuleCurrent(rule, RuleDate(2010, 2, 15, 10), false, default, default,
                    RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21), w + " matching day before");
        RuleCurrent(rule, RuleDate(2010, 2, 10, 10), false, default, default,
                    RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21), w + " matching month before the day");
        RuleCurrent(rule, RuleDate(2010, 2, 20, 10), false, default, default,
                    RuleDate(2010, 7, 15, 20), RuleDate(2010, 7, 15, 21), w + " matching month after the day");
        RuleCurrent(rule, RuleDate(2010, 1, 10, 10), false, default, default,
                    RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21), w + " phase 1");
        RuleCurrent(rule, RuleDate(2010, 7, 20, 10), false, default, default,
                    RuleDate(2010, 12, 15, 20), RuleDate(2010, 12, 15, 21), w + " July after the day");
        RuleAdvance(rule, RuleDate(2010, 2, 15, 20), RuleDate(2010, 7, 15, 20), RuleDate(2010, 7, 15, 21), w);
        RulePrev(rule, RuleDate(2010, 7, 20, 10), RuleDate(2010, 7, 15, 20), RuleDate(2010, 7, 15, 21), w + " this month");
        RulePrev(rule, RuleDate(2010, 7, 10, 10), RuleDate(2010, 2, 15, 20), RuleDate(2010, 2, 15, 21), w + " before the day");
        RuleNoPrev(rule, RuleDate(2010, 2, 10, 10), w + " before the first occurrence");
    }

    private static void RuleRepeatSometime()
    {
        // Window 20:00 .. 22:00, a 10-minute slot every 30 minutes: 20:00, 20:30, 21:00, 21:30.
        ScheduleData row = RuleRow(ScheduleTypes.RepeatSometime);
        row.Duration = 7200;
        row.RepeatInterval = 30;
        row.RepeatLength = 10;
        ScheduleRule rule = RuleMake(row);
        const string w = "Repeat_Sometime";
        RuleCurrent(rule, RuleDate(2010, 1, 5, 20, 5), true, RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 20, 10),
                    RuleDate(2010, 1, 5, 20, 30), RuleDate(2010, 1, 5, 20, 40), w + " first slot");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 20, 15), false, default, default,
                    RuleDate(2010, 1, 5, 20, 30), RuleDate(2010, 1, 5, 20, 40), w + " between slots");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 21, 35), true, RuleDate(2010, 1, 5, 21, 30), RuleDate(2010, 1, 5, 21, 40),
                    RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 20, 10), w + " last slot");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 23), false, default, default,
                    RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 20, 10), w + " after the window");
        RuleCurrent(rule, RuleDate(2010, 1, 5, 10), false, default, default,
                    RuleDate(2010, 1, 5, 20), RuleDate(2010, 1, 5, 20, 10), w + " before the window");
        RuleCurrent(rule, RuleDate(2010, 1, 31, 21, 45), false, default, default,
                    RuleDate(2010, 2, 1, 20), RuleDate(2010, 2, 1, 20, 10), w + " over the month end");

        rule.Period.Begin = RuleDate(2010, 1, 5, 21).Time;
        RuleCheck(rule.AdvanceToNextPeriod(default), w + ": advance");
        RuleExpect(rule.Period, RuleDate(2010, 1, 5, 21, 30), RuleDate(2010, 1, 5, 21, 40), w + " advance in the window", true);
        RuleCheck(rule.AdvanceToNextPeriod(default), w + ": advance again");
        RuleExpect(rule.Period, RuleDate(2010, 1, 6, 20), RuleDate(2010, 1, 6, 20, 10), w + " advance to the next day", true);

        RulePrev(rule, RuleDate(2010, 1, 5, 20, 45), RuleDate(2010, 1, 5, 20, 30), RuleDate(2010, 1, 5, 20, 40), w + " in the window");
        RulePrev(rule, RuleDate(2010, 1, 5, 20, 5), RuleDate(2010, 1, 4, 21, 30), RuleDate(2010, 1, 4, 21, 40), w + " previous day");
        RulePrev(rule, RuleDate(2010, 1, 5, 23), RuleDate(2010, 1, 5, 21, 30), RuleDate(2010, 1, 5, 21, 40), w + " after the window");
    }

    private static void RuleOnceDate()
    {
        ScheduleData row = RuleRow(ScheduleTypes.OnceDate);
        row.Begin = RuleStamp(2010, 1, 10, 12);
        row.End = RuleStamp(2010, 1, 12, 18);
        row.Hour = 12;
        ScheduleRule rule = RuleMake(row);
        const string w = "Once_Date";
        RuleCurrent(rule, RuleDate(2010, 1, 11), true, RuleDate(2010, 1, 10, 12), RuleDate(2010, 1, 12, 18),
                    RuleDate(2010, 1, 12, 18, 30), RuleDate(2010, 1, 12, 18, 30), w + " running");
        RuleCurrent(rule, RuleDate(2010, 1, 5), false, default, default,
                    RuleDate(2010, 1, 10, 12), RuleDate(2010, 1, 12, 18), w + " before");
        RuleCurrent(rule, RuleDate(2010, 1, 13), false, default, default,
                    RuleDate(2010, 1, 12, 18, 30), RuleDate(2010, 1, 12, 18, 30), w + " after");
        ScheduleEntry cur = new();
        RuleCheck(rule.GetCurrentPeriod(RuleDate(2010, 1, 11), cur, null), w + " running without next");
        RuleExpect(cur, RuleDate(2010, 1, 10, 12), RuleDate(2010, 1, 12, 18), w + " running without next");

        RuleCheck(rule.AdvanceToNextPeriod(default), w + ": advance");
        RuleCheck(rule.Period.Begin == RuleDate(2010, 1, 12, 18, 30).Time && rule.Period.End == rule.Period.Begin,
                  w + ": advance 30 minutes after the end");

        RulePrev(rule, RuleDate(2010, 1, 11), RuleDate(2010, 1, 10, 12), RuleDate(2010, 1, 10, 13), w + " after the first hour");
        RulePrev(rule, RuleDate(2010, 1, 20), RuleDate(2010, 1, 10, 12), RuleDate(2010, 1, 10, 13), w + " after the end");
        RuleNoPrev(rule, RuleDate(2010, 1, 10, 12, 30), w + " in the first hour");
    }
}
