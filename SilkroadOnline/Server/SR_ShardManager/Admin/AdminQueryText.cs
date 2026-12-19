using System.Text;
using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The text and time helpers of the admin query responses (AQLogSelector.cpp: AQ_WriteText,
/// AQ_WriteTimeText; AQDBLoaders.cpp: AQ_EscapeSqlQuotes). Added with the siege jobs (wave 3a);
/// the other AQ jobs share them.
/// </summary>
public static class AdminQueryText
{
    /// <summary>AQ_WriteText: {WORD length, characters} (no terminator).</summary>
    public static void WriteText(MassiveMsg msg, string text) => msg.WriteString(text);

    /// <summary>AQ_WriteTimeText: the time as "y-m-d h:m:s.ms" (the fraction in milliseconds), written as text.</summary>
    public static void WriteTimeText(MassiveMsg msg, in DBTimestamp time) => WriteText(msg, FormatTime(time));

    /// <summary>The text of <see cref="WriteTimeText"/>: "%d-%d-%d %d:%d:%d.%d" with the fraction / 1000000.</summary>
    public static string FormatTime(in DBTimestamp time) =>
        $"{time.Year}-{time.Month}-{time.Day} {time.Hour}:{time.Minute}:{time.Second}.{time.Fraction / 1000000}";

    /// <summary>A TIMESTAMP_STRUCT as its 16 bytes: year (short), month .. second (WORD), fraction (DWORD).</summary>
    public static void WriteTimestamp(MassiveMsg msg, in DBTimestamp time)
    {
        msg.WriteUInt16((ushort)time.Year).WriteUInt16(time.Month).WriteUInt16(time.Day).WriteUInt16(time.Hour)
            .WriteUInt16(time.Minute).WriteUInt16(time.Second).WriteUInt32(time.Fraction);
    }

    /// <summary>AQ_EscapeSqlQuotes: every quote doubled.</summary>
    public static string EscapeSqlQuotes(string text)
    {
        if (!text.Contains('\''))
            return text;
        StringBuilder sb = new(text.Length + 4);
        foreach (char c in text)
        {
            if (c == '\'')
                sb.Append('\'');
            sb.Append(c);
        }
        return sb.ToString();
    }
}
