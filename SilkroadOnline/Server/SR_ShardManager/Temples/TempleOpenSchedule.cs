using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ShardManager.Temples;

/// <summary>An entry of the open list (sTempleOpenTime, 8 bytes): a notice (not open) or the opening at <see cref="Time"/>.</summary>
/// <param name="Time">dwTime: time32.</param>
/// <param name="Open">bOpen: the opening of the temple (else a notice).</param>
public readonly record struct TempleOpenTime(uint Time, bool Open);

/// <summary>
/// The open list of a temple gate job and the opening time (sTempleOpenSchedule, job +78 / +84;
/// ShardScheduleJob.h). The list is kept sorted by time (the list sort 0x666bc0, stable).
/// </summary>
public sealed class TempleOpenSchedule
{
    /// <summary>+00 m_list: the notices and the opening, by time.</summary>
    public List<TempleOpenTime> Entries { get; } = [];

    /// <summary>+0C m_dwOpenTime: the time32 of the opening.</summary>
    public uint OpenTime { get; set; }

    /// <summary>std::list::sort by time: stable (equal times keep their order).</summary>
    public void Sort()
    {
        // Insertion sort: stable, and the lists hold a handful of entries.
        for (int i = 1; i < Entries.Count; ++i)
        {
            TempleOpenTime entry = Entries[i];
            int j = i - 1;
            while (j >= 0 && Entries[j].Time > entry.Time)
            {
                Entries[j + 1] = Entries[j];
                --j;
            }
            Entries[j + 1] = entry;
        }
    }

    /// <summary>
    /// The default list of CShardSJ_TempleGateT::BuildOpenSchedule without WORLD_OPEN_TIME:
    /// notices at the begin and 20 and 25 minutes after it, the opening 30 minutes after it.
    /// </summary>
    public void SetDefault(uint dwBegin)
    {
        Entries.Clear();
        OpenTime = 0;
        Entries.Add(new TempleOpenTime(dwBegin, false));
        Entries.Add(new TempleOpenTime(unchecked(dwBegin + 1200), false));
        Entries.Add(new TempleOpenTime(unchecked(dwBegin + 1500), false));
        Entries.Add(new TempleOpenTime(unchecked(dwBegin + 1800), true));
        OpenTime = unchecked(dwBegin + 1800);
        Sort();
    }
}

/// <summary>
/// The schedule parameter text "KEY=VALUE/KEY=VALUE" (ShardScheduleParam.cpp and the parser of
/// ShardSchedule.cpp). The temple gates are the only users in the original.
/// </summary>
public static class ScheduleParams
{
    /// <summary>The key of the opening (minutes after the begin of the period).</summary>
    public const string WorldOpenTime = "WORLD_OPEN_TIME";
    /// <summary>The key of a notice (minutes before the opening).</summary>
    public const string NotifyBeforeOpen = "NOTIFY_BEFORE_OPEN";

    /// <summary>
    /// ScheduleParamParser_Parse (0x666260): the tokens between '/' (ScheduleParam_SplitBySlash
    /// 0x6661e0) split at '='; a token without a value logs the whole text and fails (the pairs
    /// before it stay in <paramref name="pairs"/>).
    /// </summary>
    public static bool Parse(string param, List<KeyValuePair<string, string>> pairs)
    {
        List<string> tokens = [];
        StringUtil.Split(param, "/", tokens);
        foreach (string token in tokens)
        {
            List<string> parts = [];
            StringUtil.Split(token, "=", parts);
            if (parts.Count < 2)
            {
                Log.Printf(LogFlags.FatalToFile, $"ScheduleParmParser : Param rule is failed !! - {param}");
                return false;
            }
            pairs.Add(new KeyValuePair<string, string>(parts[0], parts[1]));
        }
        return true;
    }

    /// <summary>ScheduleParam_GetInt (0x6669c0): atol of the first value of <paramref name="key"/>; false without one.</summary>
    public static bool GetInt(string param, string key, out int nValue)
    {
        nValue = 0;
        List<KeyValuePair<string, string>> pairs = [];
        if (!Parse(param, pairs))
            return false;
        foreach (KeyValuePair<string, string> pair in pairs)
        {
            if (pair.Key == key)
            {
                nValue = ServerConfig.Atol(pair.Value);
                return true;
            }
        }
        return false;
    }

    /// <summary>GetWorldOpenMinutes (ShardTempleGate.cpp): WORLD_OPEN_TIME of the parameter, 30 without it.</summary>
    public static int GetWorldOpenMinutes(string param) => GetInt(param, WorldOpenTime, out int nMinutes) ? nMinutes : 30;

    /// <summary>
    /// ScheduleParam_BuildOpenTimeList (0x666680): <paramref name="dwBegin"/> + WORLD_OPEN_TIME
    /// minutes for each WORLD_OPEN_TIME entry (the last one is the opening time), then the opening
    /// time - NOTIFY_BEFORE_OPEN minutes for each NOTIFY_BEFORE_OPEN entry, sorted. False when the
    /// text does not parse or has no WORLD_OPEN_TIME entry.
    /// </summary>
    public static bool BuildOpenTimeList(string param, TempleOpenSchedule open, uint dwBegin)
    {
        List<KeyValuePair<string, string>> pairs = [];
        if (!Parse(param, pairs))
            return false;

        bool bFound = false;
        foreach (KeyValuePair<string, string> pair in pairs)
        {
            if (pair.Key == WorldOpenTime)
            {
                uint dwTime = unchecked(dwBegin + (uint)(60 * ServerConfig.Atol(pair.Value)));
                open.Entries.Add(new TempleOpenTime(dwTime, true));
                open.OpenTime = dwTime;
                bFound = true;
            }
        }
        if (!bFound)
            return false;

        foreach (KeyValuePair<string, string> pair in pairs)
        {
            if (pair.Key == NotifyBeforeOpen)
                open.Entries.Add(new TempleOpenTime(unchecked(open.OpenTime - (uint)(60 * ServerConfig.Atol(pair.Value))), false));
        }
        open.Sort();
        return true;
    }
}
