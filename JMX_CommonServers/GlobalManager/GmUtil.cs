using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The three database connections of GlobalManager (opened by GlobalManagerApp.OnLocalDataInitialized).
public static class GmDB
{
    // The division's DB (connection string of the certification data).
    public static DBSessionMgr? Default;
    // Server.cfg "AccountDBConfig", else the default DB.
    public static DBSessionMgr? Account;
    // Server.cfg "SilkDBConfig", else the account DB.
    public static DBSessionMgr? Silk;
}

// Time and message helpers shared by the GlobalManager sources.
public static class GmUtil
{
    // CDateTime::GetCurrent().GetTime(): the current __time32_t.
    public static int Now32() => unchecked((int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    // The local time of a __time32_t.
    public static DateTime LocalOf(int t) => DateTimeOffset.FromUnixTimeSeconds((uint)t).LocalDateTime;

    // The __time32_t of a local time.
    public static int TimeOf(DateTime local) =>
        unchecked((int)new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Local)).ToUnixTimeSeconds());

    // ContentUser_IsNotToday: false when the time is on today's (local) date.
    public static bool IsNotToday(int t) => LocalOf(t).Date != DateTime.Now.Date;

    // GM_FormatTimestamp: "%d-%d-%d %d:%d:%d".
    public static string FormatTimestamp(DBTimestamp ts) =>
        $"{ts.Year}-{ts.Month}-{ts.Day} {ts.Hour}:{ts.Minute}:{ts.Second}";

    public static string FormatTimestamp(DateTime t) => FormatTimestamp(DBTimestamp.FromDateTime(t) with { Fraction = 0 });

    // GM_GetLocalTimestamp: the local time with fraction 0.
    public static DBTimestamp LocalTimestamp() => DBTimestamp.FromDateTime(DateTime.Now) with { Fraction = 0 };

    // The 16 bytes of a SYSTEMTIME.
    public static byte[] SystemTimeBytes(DateTime t)
    {
        byte[] b = new byte[16];
        WriteSystemTime(b, t);
        return b;
    }

    public static void WriteSystemTime(Span<byte> b, DateTime t)
    {
        BitConverter.TryWriteBytes(b, (ushort)t.Year);
        BitConverter.TryWriteBytes(b[2..], (ushort)t.Month);
        BitConverter.TryWriteBytes(b[4..], (ushort)t.DayOfWeek);
        BitConverter.TryWriteBytes(b[6..], (ushort)t.Day);
        BitConverter.TryWriteBytes(b[8..], (ushort)t.Hour);
        BitConverter.TryWriteBytes(b[10..], (ushort)t.Minute);
        BitConverter.TryWriteBytes(b[12..], (ushort)t.Second);
        BitConverter.TryWriteBytes(b[14..], (ushort)t.Millisecond);
    }

    // A SYSTEMTIME from 16 bytes (DateTime.MinValue when it is no valid date).
    public static DateTime ReadSystemTime(ReadOnlySpan<byte> b)
    {
        try
        {
            return new DateTime(BitConverter.ToUInt16(b), BitConverter.ToUInt16(b[2..]), BitConverter.ToUInt16(b[6..]),
                                BitConverter.ToUInt16(b[8..]), BitConverter.ToUInt16(b[10..]), BitConverter.ToUInt16(b[12..]),
                                BitConverter.ToUInt16(b[14..]));
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }

    public static DateTime ReadSystemTime(Msg msg)
    {
        Span<byte> b = stackalloc byte[16];
        msg.ReadBytes(b);
        return ReadSystemTime(b);
    }

    public static DateTime ReadSystemTime(MassiveMsg msg)
    {
        Span<byte> b = stackalloc byte[16];
        msg.Read(b);
        return ReadSystemTime(b);
    }

    // A timestamp from a SYSTEMTIME of a message.
    public static DBTimestamp ToTimestamp(DateTime t) => DBTimestamp.FromDateTime(t) with { Fraction = 0 };

    // "%d.%d.%d.%d" of an address in network order.
    public static string FormatIP(uint dwIP) =>
        $"{(byte)dwIP}.{(byte)(dwIP >> 8)}.{(byte)(dwIP >> 16)}.{dwIP >> 24}";

    // The WORD length + characters of a massive message (sub_411AF0).
    public static string ReadMassiveString(MassiveMsg msg)
    {
        ushort wLen = msg.ReadUInt16();
        if (wLen == 0)
            return string.Empty;
        return Ansi.Encoding.GetString(msg.ReadBytes(wLen));
    }

    // WORD length + characters into a massive message (the length cut to a WORD).
    public static void WriteMassiveString(MassiveMsg msg, string? text)
    {
        byte[] bytes = string.IsNullOrEmpty(text) ? [] : Ansi.Encoding.GetBytes(text);
        ushort wLen = (ushort)bytes.Length;
        msg.WriteUInt16(wLen);
        if (wLen != 0)
            msg.Write(bytes.AsSpan(0, wLen));
    }

    public static Msg NewMsg(ushort wOpcode) => new(wOpcode);

    // atol of a Server.cfg value (0 for text that is no number).
    public static int Atol(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;
        int i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
            ++i;
        int nStart = i;
        if (i < text.Length && (text[i] == '-' || text[i] == '+'))
            ++i;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
            ++i;
        return long.TryParse(text.AsSpan(nStart, i - nStart), out long n) ? unchecked((int)n) : 0;
    }

    // _atoi64 of a text (0 for text that is no number).
    public static long Atol64(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;
        string t = text.TrimStart();
        int i = 0;
        if (i < t.Length && (t[i] == '-' || t[i] == '+'))
            ++i;
        while (i < t.Length && char.IsAsciiDigit(t[i]))
            ++i;
        return long.TryParse(t.AsSpan(0, i), out long n) ? n : 0;
    }

    // A text into a fixed ANSI field (cut, zero padded).
    public static byte[] FixedAnsi(string? text, int nSize)
    {
        byte[] field = new byte[nSize];
        Ansi.SetFixedString(field, text ?? string.Empty);
        return field;
    }

    // The query text of a string value. The original inserts the text as it is; quotes are
    // doubled here so a name cannot end the literal.
    public static string Sql(string? text) => (text ?? string.Empty).Replace("'", "''");
}
