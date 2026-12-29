using System.Text;

namespace JmxVsro.NavMesh.IO;

/// <summary>
/// The lines of a navigation text table (BSLib <c>CStringLineReader</c> with single line breaks
/// and leading blanks skipped, as the C++ loaders set it up): every non-empty line in order.
/// </summary>
internal ref struct NavTextLines
{
    private ReadOnlySpan<byte> _rest;

    public NavTextLines(ReadOnlySpan<byte> text) => _rest = text;

    /// <summary>The next line that is not empty after its leading blanks.</summary>
    public bool TryNext(out NavTextLine line)
    {
        while (!_rest.IsEmpty)
        {
            int end = _rest.IndexOfAny((byte)'\n', (byte)'\r');
            ReadOnlySpan<byte> raw = end < 0 ? _rest : _rest[..end];
            _rest = end < 0 ? default : _rest[(end + 1)..];
            int start = 0;
            while (start < raw.Length && NavTextLine.IsBlank(raw[start]))
                start++;
            raw = raw[start..];
            int nul = raw.IndexOf((byte)0);
            if (nul >= 0)
                raw = raw[..nul];
            if (!raw.IsEmpty)
            {
                line = new NavTextLine(raw);
                return true;
            }
        }
        line = default;
        return false;
    }
}

/// <summary>
/// One line of a navigation text table and its read position (BSLib <c>CStringProcess</c>, the
/// server forms used by the map loaders, plus the <c>sscanf</c> patterns they use).
/// </summary>
internal ref struct NavTextLine
{
    private readonly ReadOnlySpan<byte> _line;
    private int _pos;

    public NavTextLine(ReadOnlySpan<byte> line)
    {
        _line = line;
        _pos = 0;
    }

    /// <summary>A blank of BSLib: the space and the control characters 1 .. 16.</summary>
    public static bool IsBlank(byte ch) => ch == (byte)' ' || (ch > 0 && ch <= 0x10);

    private readonly byte Peek => _pos < _line.Length ? _line[_pos] : (byte)0;

    public void SkipBlanks()
    {
        while (_pos < _line.Length && IsBlank(_line[_pos]))
            _pos++;
    }

    /// <summary>Steps past the next <paramref name="ch"/> (<c>CStringProcess::SkipPast</c>).</summary>
    public void SkipPast(byte ch)
    {
        while (_pos < _line.Length)
        {
            if (_line[_pos++] == ch)
                return;
        }
    }

    /// <summary>
    /// The characters up to <paramref name="separator"/> or the end, after the blanks; the
    /// separator is not consumed (<c>NavLine_ReadToken</c>, the server's <c>ReadToken</c>).
    /// </summary>
    public string ReadToken(byte separator)
    {
        SkipBlanks();
        int start = _pos;
        while (_pos < _line.Length && _line[_pos] != separator)
            _pos++;
        return Encoding.Latin1.GetString(_line[start.._pos]);
    }

    /// <summary>
    /// A quoted field: past the next quote, the token up to the closing quote, which must follow
    /// (<c>NavLine_ReadQuoted</c>). An empty field is valid.
    /// </summary>
    public bool TryReadQuoted(out string token)
    {
        SkipPast((byte)'"');
        token = ReadToken((byte)'"');
        if (Peek != (byte)'"')
            return false;
        _pos++;
        return true;
    }

    /// <summary>
    /// A decimal or 0x-hexadecimal number after the blanks, 0 when none follows
    /// (<c>CStringProcess::ReadInt</c>).
    /// </summary>
    public int ReadInt()
    {
        SkipBlanks();
        int pos = _pos;
        bool negative = false;
        if (pos < _line.Length && (_line[pos] == (byte)'-' || _line[pos] == (byte)'+'))
        {
            negative = _line[pos] == (byte)'-';
            pos++;
        }
        if (pos >= _line.Length || !char.IsAsciiDigit((char)_line[pos]))
            return 0;
        int value = 0;
        if (_line[pos] == (byte)'0' && pos + 1 < _line.Length && (_line[pos + 1] | 0x20) == (byte)'x')
        {
            pos += 2;
            while (pos < _line.Length && char.IsAsciiHexDigit((char)_line[pos]))
                value = value * 16 + HexValue(_line[pos++]);
        }
        else
        {
            while (pos < _line.Length && char.IsAsciiDigit((char)_line[pos]))
                value = value * 10 + (_line[pos++] - '0');
        }
        _pos = pos;
        return negative ? -value : value;
    }

    /// <summary>
    /// The count line of an .ifo table: only digits and blanks; -1 otherwise or on overflow
    /// (<c>NavLine_ReadCount</c>).
    /// </summary>
    public int ReadCount()
    {
        SkipBlanks();
        int start = _pos;
        int count = 0;
        while (_pos < _line.Length && char.IsAsciiDigit((char)_line[_pos]))
        {
            int digit = _line[_pos] - '0';
            if (count > (int.MaxValue - digit) / 10)
                return -1;
            count = count * 10 + digit;
            _pos++;
        }
        if (_pos == start)
            return -1;
        SkipBlanks();
        return _pos >= _line.Length ? count : -1;
    }

    /// <summary>
    /// The <c>sscanf</c> of the line from the read position (which it does not move): the
    /// conversions of <paramref name="format"/> ('u' unsigned decimal, 'd' signed decimal, 'x'
    /// hexadecimal) into <paramref name="values"/>. The number of conversions made.
    /// </summary>
    public readonly int Scan(ReadOnlySpan<char> format, Span<uint> values)
    {
        int pos = _pos;
        int done = 0;
        foreach (char conversion in format)
        {
            while (pos < _line.Length && char.IsWhiteSpace((char)_line[pos]))
                pos++;
            bool negative = false;
            if (conversion != 'u' && pos < _line.Length && (_line[pos] == (byte)'-' || _line[pos] == (byte)'+'))
            {
                negative = _line[pos] == (byte)'-';
                pos++;
            }
            uint value = 0;
            int digits = 0;
            if (conversion == 'x')
            {
                if (pos + 1 < _line.Length && _line[pos] == (byte)'0' && (_line[pos + 1] | 0x20) == (byte)'x')
                    pos += 2;
                while (pos < _line.Length && char.IsAsciiHexDigit((char)_line[pos]))
                {
                    value = unchecked(value * 16 + (uint)HexValue(_line[pos++]));
                    digits++;
                }
            }
            else
            {
                while (pos < _line.Length && char.IsAsciiDigit((char)_line[pos]))
                {
                    value = unchecked(value * 10 + (uint)(_line[pos++] - '0'));
                    digits++;
                }
            }
            if (digits == 0)
                return done;
            values[done++] = negative ? unchecked((uint)-(int)value) : value;
        }
        return done;
    }

    private static int HexValue(byte ch) => ch <= '9' ? ch - '0' : (ch | 0x20) - 'a' + 10;
}

/// <summary>ASCII helpers of the loaders (<c>_strlwr_s</c> in the C locale).</summary>
internal static class NavText
{
    public static string AsciiLower(string value)
    {
        foreach (char ch in value)
        {
            if (ch is >= 'A' and <= 'Z')
                return string.Create(value.Length, value, static (span, source) =>
                {
                    for (int i = 0; i < source.Length; i++)
                    {
                        char c = source[i];
                        span[i] = c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c;
                    }
                });
        }
        return value;
    }
}
