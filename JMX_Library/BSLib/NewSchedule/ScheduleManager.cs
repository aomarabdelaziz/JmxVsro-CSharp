using OpenVSRO.BSLib.Util;

namespace OpenVSRO.BSLib.NewSchedule;

/// <summary>
/// One row of _RefScheduleDefine as the server reads it (SCHEDULE_DEFINE_DATA, 0x850 bytes):
/// the ID and the code name (char[0x84C]; the columns after the name are not known).
/// </summary>
public sealed class ScheduleDefineData
{
    /// <summary>sizeof(SCHEDULE_DEFINE_DATA).</summary>
    public const int Size = 0x850;

    /// <summary>+000 dwDefineID.</summary>
    public uint DefineID;
    /// <summary>+004 szCodeName.</summary>
    public string CodeName = string.Empty;

    /// <summary>A row from its 0x850 bytes (the code name up to the first 0).</summary>
    public static ScheduleDefineData Read(ReadOnlySpan<byte> src) => new()
    {
        DefineID = BitConverter.ToUInt32(src),
        CodeName = BSNet.Ansi.GetFixedString(src.Slice(4, Size - 4)),
    };
}

/// <summary>What a job gets for a schedule event (sScheduleInfo, 0x4C bytes).</summary>
public sealed class ScheduleInfo
{
    /// <summary>+00 strDefine: the code name of the group.</summary>
    public string Define = string.Empty;
    /// <summary>+1C dwGroupID.</summary>
    public uint GroupID;
    /// <summary>+20 dwScheduleID.</summary>
    public uint ScheduleID;
    /// <summary>+24 dwBegin (time32).</summary>
    public uint Begin;
    /// <summary>+28 dwEnd (time32).</summary>
    public uint End;
    /// <summary>+2C bBegin: 1 begin, 0 end (2 tick in the 0x34FE notices of the shard).</summary>
    public int State;
    /// <summary>+30 strName: the name text of the schedule.</summary>
    public string Name = string.Empty;

    /// <summary>ZeroScheduleStruct.</summary>
    public void Clear()
    {
        Define = Name = string.Empty;
        GroupID = ScheduleID = 0;
        Begin = End = 0;
        State = 0;
    }

    /// <summary>A copy (the C++ copies the struct).</summary>
    public ScheduleInfo Clone() => (ScheduleInfo)MemberwiseClone();
}

/// <summary>
/// An entry of the event queue (sScheduleEvent, 0x30 bytes): the begin (<see cref="IsBegin"/> 1)
/// or the end (0) of a period.
/// </summary>
public sealed class ScheduleEvent
{
    /// <summary>+00 dwBegin.</summary>
    public uint Begin;
    /// <summary>+04 dwEnd.</summary>
    public uint End;
    /// <summary>+08 bBegin.</summary>
    public byte IsBegin;
    /// <summary>+0C dwScheduleID.</summary>
    public uint ScheduleID;
    /// <summary>+10 pGroup.</summary>
    public ScheduleGroup? Group;
    /// <summary>+14 strName.</summary>
    public string Name = string.Empty;

    /// <summary>The time the event is due: the begin of a begin event, the end of an end event.</summary>
    public uint DueTime => IsBegin == 1 ? Begin : End;

    /// <summary>
    /// sScheduleEvent::ToScheduleInfo (0x6c0310): the event as job info with the group's code name
    /// and ID, state 1 for a begin event.
    /// </summary>
    public ScheduleInfo ToScheduleInfo() => new()
    {
        GroupID = Group!.DefineID,
        ScheduleID = ScheduleID,
        State = IsBegin == 1 ? 1 : 0,
        Begin = Begin,
        End = End,
        Define = Group.GetDefineName(),
        Name = Name,
    };

    /// <summary>A copy.</summary>
    public ScheduleEvent Clone() => (ScheduleEvent)MemberwiseClone();
}

/// <summary>
/// The schedules (rules) of one _RefScheduleDefine entry (CScheduleGroup, 0x60 bytes;
/// BSLib NewSchedule\ScheduleManager.cpp 0x6c77f0..0x6c8430).
/// </summary>
public sealed class ScheduleGroup
{
    /// <summary>+00 m_Period: the group's next period.</summary>
    public ScheduleEntry Period { get; } = new();
    /// <summary>+28 m_mapSchedule: every rule by schedule ID (ordered as std::map).</summary>
    public SortedDictionary<uint, ScheduleRule> Schedules { get; } = [];
    /// <summary>+34 m_mapActive: the rules that have not ended (ordered as std::map).</summary>
    public SortedDictionary<uint, ScheduleRule> Active { get; } = [];
    /// <summary>+40 m_dwDefineID.</summary>
    public uint DefineID { get; set; }
    /// <summary>+44 m_strName: the code name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>GetDefineName: the code name.</summary>
    public string GetDefineName() => Name;

    /// <summary>
    /// AddSchedule (0x6c7870): the first rule with an ID owns the slot; a rule that has not ended
    /// at <paramref name="now"/> is also active.
    /// </summary>
    public void AddSchedule(ScheduleData? data, DateTime32 now)
    {
        if (data == null || Schedules.ContainsKey(data.ScheduleID))
            return;
        ScheduleRule? rule = ScheduleRule.CreateByType(data);
        if (rule == null)
            return;
        rule.Data = data.Clone();
        rule.Period.ScheduleID = data.ScheduleID;
        Schedules.Add(data.ScheduleID, rule);
        if (rule.IsAfterEnd(now))
            return;
        Active.TryAdd(data.ScheduleID, rule);
    }

    /// <summary>RemoveSchedule (0x6c7910).</summary>
    public void RemoveSchedule(uint dwScheduleID)
    {
        Active.Remove(dwScheduleID);
        Schedules.Remove(dwScheduleID);
    }

    /// <summary>FindActiveSchedule (0x6c79b0).</summary>
    public ScheduleRule? FindActiveSchedule(uint dwScheduleID) =>
        Active.TryGetValue(dwScheduleID, out ScheduleRule? rule) ? rule : null;

    /// <summary>
    /// CollectActivePeriods (0x6c7a10): ended rules leave the active map; the period running at
    /// now of every started rule goes to the list; a rule that has not started gets its first
    /// period into its own period.
    /// </summary>
    public void CollectActivePeriods(List<ScheduleEntry> periods, DateTime32 now)
    {
        foreach (ScheduleRule rule in Schedules.Values)
        {
            ScheduleEntry period = new() { ScheduleID = rule.Data.ScheduleID };
            if (rule.IsAfterEnd(now))
            {
                Active.Remove(rule.Data.ScheduleID);
            }
            else if (!rule.IsAfterStart(now))
            {
                DateTime32 start = rule.GetStartTime();
                if (rule.GetCurrentPeriod(start, period, rule.Period) && period.Begin == start.Time)
                    rule.Period.CopyFrom(period);
            }
            else if (rule.IsAfterStart(now) && !rule.IsAfterEnd(now))
            {
                if (rule.GetCurrentPeriod(now, period, rule.Period))
                    periods.Add(period);
            }
        }
    }

    /// <summary>
    /// GetPrevPeriods (0x6c7c30): up to <paramref name="nCount"/> periods of every rule before t
    /// (GetPrevPeriod backwards), latest first; the list keeps the first nCount.
    /// </summary>
    public void GetPrevPeriods(List<ScheduleEntry> periods, int nCount, DateTime32 t)
    {
        foreach (ScheduleRule rule in Schedules.Values)
        {
            int nBegin = t.Time;
            for (int i = 0; i < nCount; ++i)
            {
                DateTime32 cur = new(nBegin);
                ScheduleEntry period = new();
                if (!rule.GetPrevPeriod(cur, period) || period.Begin >= cur.Time ||
                    period.Begin < rule.GetStartTime().Time)
                    break;
                periods.Add(period);
                nBegin = period.Begin;
            }
        }
        StableSort(periods, static (a, b) => a.Begin > b.Begin);
        Trim(periods, nCount);
    }

    /// <summary>
    /// GetNextPeriods (0x6c7e80): up to <paramref name="nCount"/> periods of every rule after t
    /// (GetCurrentPeriod forwards), earliest first; the list keeps the first nCount.
    /// </summary>
    public void GetNextPeriods(List<ScheduleEntry> periods, int nCount, DateTime32 t)
    {
        foreach (ScheduleRule rule in Schedules.Values)
        {
            int nBegin = t.Time;
            for (int i = 0; i < nCount; ++i)
            {
                DateTime32 cur = new(nBegin);
                ScheduleEntry period = new();
                ScheduleEntry running = new();
                DateTime32 start = rule.GetStartTime();
                DateTime32 query = cur < start ? start : cur;
                if (rule.GetCurrentPeriod(query, running, period) && cur < start && running.Begin == start.Time)
                    period.CopyFrom(running);
                DateTime32 end = new(period.End);
                if (period.Begin <= cur.Time || period.Begin < start.Time || rule.IsAfterEnd(end))
                    break;
                period.ScheduleID = rule.Data.ScheduleID;
                periods.Add(period);
                nBegin = period.Begin;
            }
        }
        StableSort(periods, static (a, b) => a.Begin < b.Begin);
        Trim(periods, nCount);
    }

    /// <summary>
    /// GetNearestPeriod (0x6c8210): the earliest period of the active rules
    /// (<paramref name="bAdvance"/>: a period that began by now moves on first); expired rules
    /// leave the active map. False without one.
    /// </summary>
    public bool GetNearestPeriod(DateTime32 now, ScheduleEntry period, bool bAdvance)
    {
        List<ScheduleEntry> next = [];
        List<uint>? expired = null;
        foreach ((uint dwID, ScheduleRule rule) in Active)
        {
            if (rule.IsPeriodExpired())
            {
                (expired ??= []).Add(dwID);
                continue;
            }
            if (bAdvance && now.Time >= rule.Period.Begin)
            {
                rule.AdvanceToNextPeriod(now);
                if (rule.IsPeriodExpired())
                {
                    (expired ??= []).Add(dwID);
                    continue;
                }
            }
            next.Add(rule.Period.Clone());
        }
        if (expired != null)
        {
            foreach (uint dwID in expired)
                Active.Remove(dwID);
        }
        if (next.Count == 0)
            return false;
        StableSort(next, static (a, b) => a.Begin < b.Begin);
        period.CopyFrom(next[0]);
        return true;
    }

    /// <summary>
    /// GetSchedulePeriod (0x6c8430): GetCurrentPeriod of an active rule into
    /// <paramref name="cur"/> and its own period (a rule that starts later takes its first period).
    /// </summary>
    public bool GetSchedulePeriod(uint dwScheduleID, DateTime32 now, ScheduleEntry cur)
    {
        ScheduleRule? rule = FindActiveSchedule(dwScheduleID);
        if (rule == null)
            return false;
        DateTime32 start = rule.GetStartTime();
        DateTime32 query = now < start ? start : now;
        if (rule.GetCurrentPeriod(query, cur, rule.Period) && now <= start && cur.Begin == start.Time)
        {
            rule.Period.CopyFrom(cur);
            rule.Period.ScheduleID = dwScheduleID;
        }
        return true;
    }

    /// <summary>TrimPeriodList: keeps the first nCount entries.</summary>
    private static void Trim(List<ScheduleEntry> periods, int nCount)
    {
        if (nCount < 0)
            nCount = 0;
        if (periods.Count > nCount)
            periods.RemoveRange(nCount, periods.Count - nCount);
    }

    /// <summary>std::list::sort: a stable sort by the strict order <paramref name="less"/>.</summary>
    internal static void StableSort<T>(List<T> items, Func<T, T, bool> less)
    {
        for (int i = 1; i < items.Count; ++i)
        {
            T item = items[i];
            int j = i - 1;
            while (j >= 0 && less(item, items[j]))
            {
                items[j + 1] = items[j];
                --j;
            }
            items[j + 1] = item;
        }
    }
}

/// <summary>
/// The schedule groups and the begin / end event queue (CScheduleManager, vftable 0x79a050;
/// BSLib NewSchedule\ScheduleManager.cpp 0x6bf480..0x6c09a0). The application derives its
/// manager and implements <see cref="OnServiceStartSchedule"/> and <see cref="OnScheduleEvent"/>.
/// </summary>
public abstract class ScheduleManager
{
    /// <summary>+04 m_vecGroup.</summary>
    public List<ScheduleGroup?> Groups { get; } = [];

    /// <summary>+14 m_listEvent: sorted by the due time (stable).</summary>
    public List<ScheduleEvent> Events { get; } = [];

    /// <summary>+20 m_bRunning: RebuildEventList ran.</summary>
    public bool Running { get; set; }

    /// <summary>_time32(NULL). Not in the original: a test hook.</summary>
    public Func<DateTime32> Clock { get; set; } = static () => DateTime32.Now;

    /// <summary>
    /// Slot 0 RebuildEventList (0x6bf740): the queue from the groups: for every running period
    /// <see cref="OnServiceStartSchedule"/> and an end event, the group's nearest period as a
    /// begin and an end event; sorted, the queue runs.
    /// </summary>
    public virtual void RebuildEventList()
    {
        Events.Clear();
        DateTime32 now = Clock();
        foreach (ScheduleGroup? group in Groups)
        {
            if (group == null)
                continue;
            ScheduleEntry nearest = new();
            List<ScheduleEntry> active = [];
            group.CollectActivePeriods(active, now);
            foreach (ScheduleEntry period in active)
            {
                ScheduleEvent ev = new()
                {
                    ScheduleID = period.ScheduleID,
                    Begin = (uint)period.Begin,
                    End = (uint)period.End,
                    Group = group,
                    IsBegin = 1,
                    // The active rule supplies its own times. The previous period can belong to
                    // another rule of this group.
                    Name = period.Name,
                };
                OnServiceStartSchedule(ev);
                ScheduleRule? rule = group.FindActiveSchedule(period.ScheduleID);
                PushEvent(group, (uint)period.Begin, (uint)period.End, 0, rule);
            }
            if (group.GetNearestPeriod(now, nearest, false))
            {
                group.Period.CopyFrom(nearest);
                ScheduleRule? rule = group.FindActiveSchedule(nearest.ScheduleID);
                PushEvent(group, (uint)nearest.Begin, (uint)nearest.End, 1, rule);
                PushEvent(group, (uint)nearest.Begin, (uint)nearest.End, 0, rule);
            }
        }
        SortEvents();
        Running = true;
    }

    /// <summary>
    /// Slot 1 ProcessDueEvents (0x6bfca0): every due event goes to <see cref="OnScheduleEvent"/>
    /// and leaves the queue; after a begin event the group's next period is queued.
    /// </summary>
    public virtual void ProcessDueEvents()
    {
        DateTime32 now = Clock();
        bool bQueued = false;
        int i = 0;
        while (i < Events.Count)
        {
            ScheduleEvent ev = Events[i].Clone();
            if ((uint)now.Time < ev.DueTime)
                break;
            OnScheduleEvent(ev);
            if (ev.IsBegin == 1)
            {
                ScheduleGroup? group = ev.Group;
                if (group == null)
                {
                    // A begin event without a group stays queued.
                    ++i;
                    continue;
                }
                ScheduleEntry period = new();
                if (group.GetNearestPeriod(now, period, true))
                {
                    group.Period.CopyFrom(period);
                    ScheduleRule? rule = group.FindActiveSchedule(period.ScheduleID);
                    PushEvent(group, (uint)period.Begin, (uint)period.End, 1, rule);
                    PushEvent(group, (uint)period.Begin, (uint)period.End, 0, rule);
                    bQueued = true;
                }
            }
            Events.RemoveAt(i);
        }
        if (bQueued)
            SortEvents();
    }

    /// <summary>Slot 2: a period that runs when the queue is built (service start).</summary>
    public abstract void OnServiceStartSchedule(ScheduleEvent ev);

    /// <summary>Slot 3: a due event.</summary>
    public abstract void OnScheduleEvent(ScheduleEvent ev);

    /// <summary>DeleteAllGroups (0x6bf5c0).</summary>
    public void DeleteAllGroups()
    {
        Events.Clear();
        Groups.Clear();
    }

    /// <summary>AddGroup (0x6bffb0).</summary>
    public void AddGroup(ScheduleDefineData define) =>
        Groups.Add(new ScheduleGroup { DefineID = define.DefineID, Name = define.CodeName });

    /// <summary>FindGroup (0x6c0050): the first group with the ID; the search stops at a null entry.</summary>
    public ScheduleGroup? FindGroup(uint dwDefineID)
    {
        foreach (ScheduleGroup? group in Groups)
        {
            if (group == null)
                return null;
            if (group.DefineID == dwDefineID)
                return group;
        }
        return null;
    }

    /// <summary>
    /// AddSchedule (0x6c0090): the rule into its group; while the queue runs, the group's queued
    /// events are replaced by its new nearest period.
    /// </summary>
    public void AddSchedule(ScheduleData data)
    {
        ScheduleGroup? group = FindGroup(data.DefineID);
        if (group == null)
            return;
        if (group.Schedules.ContainsKey(data.ScheduleID))
            return;
        DateTime32 now = Clock();
        group.AddSchedule(data, now);
        if (group.FindActiveSchedule(data.ScheduleID) == null)
            return;
        if (!Running)
            return;
        ScheduleEntry period = new();
        group.GetSchedulePeriod(data.ScheduleID, now, period);
        while (FindBeginEventOfGroup(group.DefineID) is { } queued)
        {
            ScheduleRule? queuedRule = group.FindActiveSchedule(queued.ScheduleID);
            if (queuedRule == null)
                break;
            RemoveBeginEvents(queuedRule.Data.ScheduleID);
            RemoveEndEvent(queuedRule.Data.ScheduleID);
        }
        if (group.GetNearestPeriod(now, period, false))
        {
            group.Period.CopyFrom(period);
            ScheduleRule? rule = group.FindActiveSchedule(period.ScheduleID);
            PushEvent(group, (uint)period.Begin, (uint)period.End, 1, rule);
            PushEvent(group, (uint)period.Begin, (uint)period.End, 0, rule);
        }
        SortEvents();
    }

    /// <summary>
    /// RemoveSchedule (0x6c0290): the rule leaves its group; when the queued begin of the group is
    /// the rule's, the queued pair is replaced by the group's new nearest period (an already
    /// running job keeps its end event).
    /// </summary>
    public void RemoveSchedule(ScheduleData data)
    {
        ScheduleGroup? group = FindGroup(data.DefineID);
        if (group == null)
            return;
        bool bReplace = Running && FindBeginEventOfGroup(group.DefineID) is { } queued &&
                        queued.ScheduleID == data.ScheduleID;
        if (bReplace)
        {
            RemoveBeginEvents(data.ScheduleID);
            RemoveEndEvent(data.ScheduleID);
        }
        group.RemoveSchedule(data.ScheduleID);
        if (!bReplace)
            return;

        DateTime32 now = Clock();
        group.Period.Clear();
        if (group.GetNearestPeriod(now, group.Period, false))
        {
            ScheduleEntry next = group.Period;
            ScheduleRule? rule = group.FindActiveSchedule(next.ScheduleID);
            PushEvent(group, (uint)next.Begin, (uint)next.End, 1, rule);
            PushEvent(group, (uint)next.Begin, (uint)next.End, 0, rule);
            SortEvents();
        }
    }

    /// <summary>GetPrevPeriods (0x6c0400): ScheduleGroup.GetPrevPeriods of the first group with the code name.</summary>
    public void GetPrevPeriods(List<ScheduleEntry> periods, string define, int nCount, DateTime32 t)
    {
        foreach (ScheduleGroup? group in Groups)
        {
            if (group == null)
                continue;
            if (group.GetDefineName() == define)
            {
                group.GetPrevPeriods(periods, nCount, t);
                return;
            }
        }
    }

    /// <summary>GetNextPeriods (0x6c05e0): ScheduleGroup.GetNextPeriods of the first group with the code name.</summary>
    public void GetNextPeriods(List<ScheduleEntry> periods, string define, int nCount, DateTime32 t)
    {
        foreach (ScheduleGroup? group in Groups)
        {
            if (group == null)
                continue;
            if (group.GetDefineName() == define)
            {
                group.GetNextPeriods(periods, nCount, t);
                return;
            }
        }
    }

    /// <summary>PushEvent (0x6c07c0): appends an event of the rule (nothing without one).</summary>
    public void PushEvent(ScheduleGroup group, uint dwBegin, uint dwEnd, byte bBegin, ScheduleRule? rule)
    {
        if (rule == null)
            return;
        Events.Add(new ScheduleEvent
        {
            ScheduleID = rule.Data.ScheduleID,
            End = dwEnd,
            Begin = dwBegin,
            Group = group,
            IsBegin = bBegin,
            Name = rule.Data.Name,
        });
    }

    /// <summary>RemoveBeginEvents (0x6c08d0).</summary>
    public void RemoveBeginEvents(uint dwScheduleID) =>
        Events.RemoveAll(ev => ev.ScheduleID == dwScheduleID && ev.IsBegin == 1);

    /// <summary>RemoveEndEvent (0x6c0930): the last queued end event of the schedule.</summary>
    public void RemoveEndEvent(uint dwScheduleID)
    {
        for (int i = Events.Count - 1; i >= 0; --i)
        {
            if (Events[i].ScheduleID == dwScheduleID && Events[i].IsBegin == 0)
            {
                Events.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>FindBeginEventOfGroup (0x6c09a0): a copy of the first queued begin event of the group; null without one.</summary>
    public ScheduleEvent? FindBeginEventOfGroup(uint dwDefineID)
    {
        foreach (ScheduleEvent ev in Events)
        {
            if (ev.Group!.DefineID == dwDefineID && ev.IsBegin == 1)
                return ev.Clone();
        }
        return null;
    }

    /// <summary>m_listEvent.sort(ScheduleEventLessByTime): stable, by the due time (unsigned).</summary>
    public void SortEvents() => ScheduleGroup.StableSort(Events, static (a, b) => a.DueTime < b.DueTime);
}
