using System.Globalization;

namespace JmxVsro.Lua;

/// <summary>The number ↔ string conversions of Lua 5.1 (<c>luaO_str2d</c>, <c>LUA_NUMBER_FMT</c> "%.14g").</summary>
public static class LuaNumber
{
    /// <summary>
    /// The number of a string, as <c>luaO_str2d</c> reads it: a decimal number (strtod), or a
    /// hexadecimal integer "0x..", with white space around it allowed. "inf" and "nan" are no
    /// numbers (the C runtime of the original does not read them either).
    /// </summary>
    public static bool TryParse(string text, out double value)
    {
        ReadOnlySpan<char> span = text.AsSpan().Trim(" \t\n\v\f\r");
        value = 0;
        if (span.IsEmpty)
            return false;

        ReadOnlySpan<char> digits = span[0] is '+' or '-' ? span[1..] : span;
        if (digits.Length > 2 && digits[0] == '0' && (digits[1] | 0x20) == 'x')
        {
            // strtod stops at the 'x', then strtoul reads the whole text in base 16.
            if (!ulong.TryParse(digits[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong hex))
                return false;
            uint low = unchecked((uint)hex); // unsigned long is 32 bits in the original
            value = span[0] == '-' ? unchecked((uint)-(int)low) : low;
            return true;
        }
        if (digits.IsEmpty || !(char.IsAsciiDigit(digits[0]) || digits[0] == '.'))
            return false;
        return double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// The text of a number as "%.14g" writes it ("1e+15", "0.1", "-0"). Infinities and NaN get
    /// the spelling of the original's C runtime (VC++ 2005: "1.#INF", "-1.#IND").
    /// </summary>
    public static string ToText(double value)
    {
        if (double.IsNaN(value))
            return double.IsNegative(value) ? "-1.#IND" : "1.#QNAN";
        if (double.IsInfinity(value))
            return value > 0 ? "1.#INF" : "-1.#INF";
        if (value == Math.Floor(value) && Math.Abs(value) < 1e14)
            return value == 0 && double.IsNegative(value) ? "-0" : ((long)value).ToString(CultureInfo.InvariantCulture);
        return value.ToString("G14", CultureInfo.InvariantCulture).Replace('E', 'e');
    }
}
