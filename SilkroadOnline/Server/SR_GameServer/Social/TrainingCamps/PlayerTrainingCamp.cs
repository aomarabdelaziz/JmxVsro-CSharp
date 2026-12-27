using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.TrainingCamps;

/// <summary>The helpers of the camp code: the time spans of the records, the world key and the notes of the parts not ported.</summary>
public static class PlayerTrainingCamp
{
    /// <summary>TRAINING_CAMP_BUFF_MINUTES: an exp buff lasts a day.</summary>
    public const int BuffMinutes = 1440;

    /// <summary>The world key of the player (WorldLayerOf: the world in the low WORD, the layer in the high WORD).</summary>
    public static uint WorldKey(PlayerCharacter pc) => PlayerParty.WorldKey(pc);

    /// <summary>The length of the text as the original's strlen (the bytes of the ANSI code page).</summary>
    public static int AnsiLength(string? text) => string.IsNullOrEmpty(text) ? 0 : Ansi.Encoding.GetByteCount(text);

    // CDateTime of the record (to the second, as CDateTime(year, month, day, hour, minute, second)).
    private static DateTime ToSeconds(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Kind);

    /// <summary>
    /// (CDateTime(<paramref name="ts"/>) + <paramref name="nAddSeconds"/>) - CDateTime(now) in
    /// whole seconds (sub_5DD350 / sub_5DD3F0).
    /// </summary>
    public static long SecondsBetween(DateTime now, DBTimestamp ts, long nAddSeconds)
    {
        DateTime start = ToSeconds(ts.ToDateTime());
        return (long)(start - ToSeconds(now)).TotalSeconds + nAddSeconds;
    }

    /// <summary>Timestamp_GetSpanToNow (2, ts): the whole minutes from the timestamp to now (CTimeSpan::GetTotalMinutes).</summary>
    public static int MinutesSince(DBTimestamp ts, DateTime now) =>
        (int)(long)(ToSeconds(now) - ToSeconds(ts.ToDateTime())).TotalMinutes;

    /// <summary>MinutesLeft / TrainingCamp_RemainMinutes: 1440 minus the minutes since the start, 0 when the day is over.</summary>
    public static int MinutesLeft(DBTimestamp ts, DateTime now)
    {
        int nMinutes = MinutesSince(ts, now);
        return nMinutes < BuffMinutes ? BuffMinutes - nMinutes : 0;
    }

    /// <summary>TrainingCamp_IsNotifyTime: with the force flag, on a full ten minutes and in the last ten.</summary>
    public static bool IsNotifyTime(bool bForce, int nRemain) => bForce || nRemain % 10 == 0 || nRemain <= 10;

    /// <summary>The start time of a buff that ended (2000-01-01 00:00:00; the fraction the original leaves unset is 0).</summary>
    public static DBTimestamp EndedStart => new(2000, 1, 1, 0, 0, 0, 0);

    /// <summary>Logs "Not ported yet: " and the text once per flag.</summary>
    public static void NoteOnce(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
