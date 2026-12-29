using System.Globalization;

namespace JmxVsro.ServerCommon.Reference;

/// <summary>
/// The C runtime / Win32 string helpers the reference data readers use: atoi / atol / _atoi64,
/// sscanf("%x"), _stricmp and the CompareStringA tests (CSTR_EQUAL with and without
/// NORM_IGNORECASE). The strings are the decoded ANSI texts of the columns; the comparisons are
/// ordinal (case-insensitive ones ignore the case of ASCII and Unicode letters alike).
/// </summary>
internal static class RefText
{
    /// <summary>"xxx": the placeholder of the unused name columns (0x783f08).</summary>
    public const string Unused = "xxx";

    /// <summary>_stricmp(a, b) == 0 / CompareStringA(NORM_IGNORECASE | NORM_IGNOREKANATYPE) == CSTR_EQUAL.</summary>
    public static bool EqualsNoCase(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// String_ToLowerMbcs (_mbslwr): the ASCII letters lowered; the other characters (the
    /// multi-byte ones of the code page) are kept.
    /// </summary>
    public static string ToLowerAscii(string text)
    {
        int i = 0;
        while (i < text.Length && !char.IsAsciiLetterUpper(text[i]))
            ++i;
        if (i == text.Length)
            return text;
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (int n = 0; n < source.Length; ++n)
            {
                char ch = source[n];
                span[n] = char.IsAsciiLetterUpper(ch) ? (char)(ch | 0x20) : ch;
            }
        });
    }

    /// <summary>CompareStringA(0x400, 0, ...) == CSTR_EQUAL (strcmp for the ASCII names).</summary>
    public static bool EqualsCase(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);

    /// <summary>
    /// _strnicmp(text, prefix, strlen(prefix)) == 0 / CompareStringA(NORM_IGNORECASE) over the first
    /// characters: the text starts with the prefix, case ignored.
    /// </summary>
    public static bool StartsWithNoCase(string text, string prefix) => text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>CompareStringA(0x400, 0) over the length of the prefix: the text starts with the prefix.</summary>
    public static bool StartsWithCase(string text, string prefix) => text.StartsWith(prefix, StringComparison.Ordinal);

    /// <summary>
    /// atoi / atol of the MS runtime: leading blanks, a sign, the decimal digits up to the first
    /// other character; 0 without digits; INT_MAX / INT_MIN on overflow.
    /// </summary>
    public static int Atoi(string? text)
    {
        long n = ParseLong(text, out bool bOverflow, int.MinValue, int.MaxValue);
        return bOverflow ? (n < 0 ? int.MinValue : int.MaxValue) : (int)n;
    }

    /// <summary>atoi with the overflow flag the runtime reports through errno (ERANGE).</summary>
    public static int Atoi(string? text, out bool bOverflow)
    {
        long n = ParseLong(text, out bOverflow, int.MinValue, int.MaxValue);
        return bOverflow ? (n < 0 ? int.MinValue : int.MaxValue) : (int)n;
    }

    /// <summary>_atoi64.</summary>
    public static long Atoi64(string? text)
    {
        long n = ParseLong(text, out bool bOverflow, long.MinValue, long.MaxValue);
        return bOverflow ? (n < 0 ? long.MinValue : long.MaxValue) : n;
    }

    private static long ParseLong(string? text, out bool bOverflow, long nMin, long nMax)
    {
        bOverflow = false;
        if (string.IsNullOrEmpty(text))
            return 0;
        int i = 0;
        while (i < text.Length && (text[i] == ' ' || (text[i] >= '\t' && text[i] <= '\r')))
            ++i;
        bool bNegative = false;
        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
        {
            bNegative = text[i] == '-';
            ++i;
        }
        decimal value = 0;
        while (i < text.Length && text[i] >= '0' && text[i] <= '9')
        {
            if (!bOverflow)
            {
                value = value * 10 + (text[i] - '0');
                if (value > (decimal)nMax + 1)
                    bOverflow = true;
            }
            ++i;
        }
        if (bNegative)
            value = -value;
        if (value > nMax || value < nMin)
            bOverflow = true;
        if (bOverflow)
            return bNegative ? -1 : 1;
        return (long)value;
    }

    /// <summary>
    /// sscanf(text, "%x", &amp;n) &gt; 0: leading blanks, a sign, an optional "0x", the hex digits
    /// (the value wraps like the runtime's unsigned accumulation). False without a hex digit.
    /// </summary>
    public static bool TryScanHex(string text, out int nValue)
    {
        nValue = 0;
        int i = 0;
        while (i < text.Length && (text[i] == ' ' || (text[i] >= '\t' && text[i] <= '\r')))
            ++i;
        bool bNegative = false;
        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
        {
            bNegative = text[i] == '-';
            ++i;
        }
        if (i + 1 < text.Length && text[i] == '0' && (text[i + 1] == 'x' || text[i + 1] == 'X'))
            i += 2;
        uint n = 0;
        bool bAny = false;
        for (; i < text.Length; ++i)
        {
            int nDigit = HexDigit(text[i]);
            if (nDigit < 0)
                break;
            n = unchecked(n * 16 + (uint)nDigit);
            bAny = true;
        }
        if (!bAny)
            return false;
        nValue = unchecked(bNegative ? -(int)n : (int)n);
        return true;
    }

    private static int HexDigit(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1,
    };

    /// <summary>sprintf "%d" of a value (invariant).</summary>
    public static string D(long n) => n.ToString(CultureInfo.InvariantCulture);
}
