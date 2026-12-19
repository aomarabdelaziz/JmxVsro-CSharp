using System.Text;
using OpenVSRO.BSNet;

namespace OpenVSRO.ShardManager.Util;

/// <summary>
/// The name filter of the August 2011 library (CStringCheck, BSLib\Util\StringCheck.cpp;
/// SR_ShardManager 0x6df010..0x6e1df0; CMainProcess + 0x400D0, the abuse filter). A table of the
/// characters allowed in names (the "#allow_id_table" lines of the UTF-16 filter file) and per
/// column of the file a list of forbidden parts and a set of forbidden words. The text is the
/// ANSI (code page of the server) byte string, as in the original.
/// </summary>
public sealed class StringCheck
{
    private readonly byte[] _charTable = new byte[0x2000];          // set = not allowed
    private readonly List<byte[]>[] _forbiddenParts = [[], [], [], []];
    private readonly HashSet<string>[] _forbiddenWords = [[], [], [], []];
    private readonly List<byte[]> _words = [];

    /// <summary>m_nLanguage: the language column set (6 columns per language are skipped).</summary>
    public int Language { get; set; }

    /// <summary>CStringCheck::Reset (0x6df400): the word list, the first two part lists and word sets.</summary>
    public void Reset()
    {
        _words.Clear();
        _forbiddenParts[0].Clear();
        _forbiddenParts[1].Clear();
        _forbiddenWords[0].Clear();
        _forbiddenWords[1].Clear();
    }

    /// <summary>
    /// CStringCheck::LoadFromFile (0x6dfa00): reads the filter file (UTF-16 with a byte order
    /// mark, converted to the ANSI code page). False when the file cannot be opened.
    /// </summary>
    public bool LoadFromFile(string path)
    {
        byte[] raw;
        try
        {
            raw = File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        LoadFromUtf16(raw);
        return true;
    }

    /// <summary>The body of <see cref="LoadFromFile"/> on the file bytes.</summary>
    public void LoadFromUtf16(byte[] raw)
    {
        Array.Clear(_charTable);
        // The first UTF-16 unit (the byte order mark) is skipped.
        int nChars = (raw.Length >> 1) - 1;
        string text = nChars > 0 ? Encoding.Unicode.GetString(raw, 2, nChars * 2) : string.Empty;
        byte[] ansi = Ansi.Encoding.GetBytes(text);
        LoadFromAnsi(ansi);
    }

    /// <summary>The filter lines of ANSI text (the converted file).</summary>
    public void LoadFromAnsi(byte[] ansi)
    {
        Array.Clear(_charTable);
        StringLineReader reader = new(ansi);
        byte[] separators = [0, (byte)'\t', (byte)'\r'];
        int nSkip = Language switch
        {
            1 => 6,
            2 => 12,
            3 => 18,
            4 => 24,
            5 => 30,
            _ => 0,
        };

        for (StringLine? line = reader.NextNonEmptyLine(); line != null; line = reader.NextNonEmptyLine())
        {
            line.SkipColumns(nSkip);
            if (line.Pos >= line.Len)
                continue;
            byte[] word = ToLowerMbcs(line.ReadToken(separators));
            if (Encoding.ASCII.GetString(word) == "#allow_id_table" && IsAscii(word))
            {
                int nFirst = (ushort)line.ReadInt();
                int nLast = (ushort)line.ReadInt();
                for (int nCode = nFirst; nCode <= nLast; ++nCode)
                    _charTable[nCode / 8] |= (byte)(1 << (nCode % 8));
                continue;
            }
            if (word.Length == 0)
                continue;
            Span<int> columns = [line.ReadInt(), line.ReadInt(), line.ReadInt(), line.ReadInt()];
            for (int i = 0; i < 4; ++i)
            {
                if (columns[i] == 1)
                    _forbiddenWords[i].Add(Key(word));
                else if (columns[i] == 2)
                    _forbiddenParts[i].Add(word);
            }
            // The rest of the line is read and not used.
            line.ReadToken(separators);
        }

        for (int i = 0; i < _charTable.Length; ++i)
            _charTable[i] = (byte)~_charTable[i];
    }

    private static bool IsAscii(byte[] bytes)
    {
        foreach (byte b in bytes)
        {
            if (b >= 0x80)
                return false;
        }
        return true;
    }

    private static string Key(byte[] bytes) => Convert.ToHexString(bytes);

    /// <summary>
    /// CStringCheck::IsAllowedName (0x6df4c0): allowed characters only, no forbidden part, no
    /// forbidden word (first column), on the lower-cased name.
    /// </summary>
    public bool IsAllowedName(string name)
    {
        byte[] lower = ToLowerMbcs(Ansi.Encoding.GetBytes(name));
        if (!AreCharsAllowed(lower))
            return false;
        if (ContainsForbiddenPart(_forbiddenParts[0], lower))
            return false;
        return !ContainsForbiddenWord(lower, _forbiddenWords[0]);
    }

    /// <summary>
    /// String_ToLowerMbcs (0x6df010): A..Z lower-cased, double-byte characters as they are (a
    /// lead byte before the end ends the string).
    /// </summary>
    public static byte[] ToLowerMbcs(ReadOnlySpan<byte> text)
    {
        List<byte> result = new(text.Length);
        int i = 0;
        while (i < text.Length && text[i] != 0)
        {
            byte ch = text[i++];
            if (ch >= 0x80)
            {
                result.Add(ch);
                if (i >= text.Length || text[i] == 0)
                    break;
                result.Add(text[i++]);
            }
            else
            {
                result.Add(ch is >= (byte)'A' and <= (byte)'Z' ? (byte)(ch + 0x20) : ch);
            }
        }
        return [.. result];
    }

    /// <summary>CStringCheck::AreCharsAllowed (0x6df7f0): no character code of the text is marked in the table.</summary>
    private bool AreCharsAllowed(byte[] text)
    {
        int p = 0;
        while (p < text.Length && text[p] != 0)
        {
            byte ch = text[p++];
            int nCode;
            if ((ch & 0x80) != 0)
            {
                byte trail = p < text.Length ? text[p] : (byte)0;
                nCode = (ch << 8) | trail;
                if (trail != 0)
                    ++p;
            }
            else
            {
                nCode = ch;
            }
            if ((_charTable[nCode >> 3] & (1 << (nCode % 8))) != 0)
                return false;
        }
        return true;
    }

    /// <summary>CStringCheck::ContainsForbiddenPart (0x6df850): a part occurs at a character start (ignoring the case).</summary>
    private static bool ContainsForbiddenPart(List<byte[]> parts, byte[] name)
    {
        if (name.Length == 0)
            return false;
        foreach (byte[] part in parts)
        {
            int nLeft = name.Length;
            if (nLeft < part.Length)
                continue;
            int p = 0;
            do
            {
                if (nLeft < part.Length || nLeft == 0)
                    break;
                if (EqualsIgnoreCase(name.AsSpan(p, part.Length), part))
                    return true;
                if ((name[p] & 0x80) != 0)
                {
                    p += 2;
                    nLeft -= 2;
                }
                else
                {
                    p += 1;
                    nLeft -= 1;
                }
            }
            while (nLeft > 0 && p < name.Length && name[p] != 0);
        }
        return false;
    }

    // _stricmp of the C runtime ("C" locale): A..Z fold.
    private static bool EqualsIgnoreCase(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        // A part with a 0 byte ends there (strcpy into szPart).
        int nEndB = b.IndexOf((byte)0);
        if (nEndB >= 0)
            b = b[..nEndB];
        int nEndA = a.IndexOf((byte)0);
        if (nEndA >= 0)
            a = a[..nEndA];
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; ++i)
        {
            if (Fold(a[i]) != Fold(b[i]))
                return false;
        }
        return true;
    }

    private static byte Fold(byte b) => b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 0x20) : b;

    /// <summary>CStringCheck::ContainsForbiddenWord (0x6df970): a word of the name (split at spaces) is in the set.</summary>
    private bool ContainsForbiddenWord(byte[] name, HashSet<string> words)
    {
        if (name.Length == 0)
            return false;
        SetWords(name);
        foreach (byte[] word in _words)
        {
            if (words.Contains(Key(word)))
                return true;
        }
        return false;
    }

    /// <summary>CStringCheck::SetWords / ParseWords (0x6df620 / 0x6df660): the words split at spaces (at most 0x3FF bytes each).</summary>
    private void SetWords(byte[] text)
    {
        _words.Clear();
        int p = 0;
        for (;;)
        {
            List<byte> word = [];
            while (p < text.Length && text[p] != (byte)' ' && text[p] != 0)
            {
                if (word.Count < 0x3FF)
                    word.Add(text[p]);
                ++p;
            }
            _words.Add([.. word]);
            while (p < text.Length && text[p] == (byte)' ')
                ++p;
            if (p >= text.Length || text[p] == 0)
                return;
        }
    }
}

/// <summary>
/// A line of text with a read position (CStringProcess, BSLib\Util\StringCheck.cpp; the server
/// forms). The line is a slice of the reader's buffer up to its terminator.
/// </summary>
public sealed class StringLine
{
    internal byte[] Buffer = [];
    internal int Start;

    /// <summary>m_nPos: the read position within the line.</summary>
    public int Pos { get; set; }
    /// <summary>m_nLen: the length of the line (up to the terminator).</summary>
    public int Len { get; internal set; }
    /// <summary>m_bPositive: the sign of the last <see cref="ReadInt"/>.</summary>
    public bool Positive { get; private set; }

    internal void Set(byte[] buffer, int nStart)
    {
        Buffer = buffer;
        Start = nStart;
        int n = 0;
        while (nStart + n < buffer.Length && buffer[nStart + n] != 0)
            ++n;
        Len = n;
        Pos = 0;
    }

    internal byte At(int i) => Start + i < Buffer.Length ? Buffer[Start + i] : (byte)0;

    /// <summary>CStringProcess::IsBlank (0x6e1860): space and 1..0x10.</summary>
    public static bool IsBlank(byte ch) => ch == (byte)' ' || (ch > 0 && ch <= 0x10);

    private static bool IsDigit(byte ch, bool bHex) =>
        ch is >= (byte)'0' and <= (byte)'9' || (bHex && (ch is >= (byte)'a' and <= (byte)'f' || ch is >= (byte)'A' and <= (byte)'F'));

    /// <summary>CStringProcess::SkipBlanks (0x6e1880): true when it moved.</summary>
    public bool SkipBlanks()
    {
        bool bMoved = false;
        while (Pos < Len)
        {
            byte ch = At(Pos);
            if (ch == 0 || !IsBlank(ch))
                break;
            ++Pos;
            bMoved = true;
        }
        return bMoved;
    }

    /// <summary>CStringProcess::IsNumberAhead (0x6e18b0): a number follows the blanks; the position is kept.</summary>
    public bool IsNumberAhead()
    {
        int nSaved = Pos;
        SkipBlanks();
        bool bDigit = false;
        if (Pos < Len)
        {
            byte ch = At(Pos++);
            if (ch == (byte)'-' || ch == (byte)'+')
            {
                byte next = Pos < Len ? At(Pos++) : (byte)0;
                bDigit = IsDigit(next, false);
            }
            else
            {
                bDigit = IsDigit(ch, false);
            }
        }
        Pos = nSaved > Len ? 0 : nSaved;
        return bDigit;
    }

    /// <summary>CStringProcess::ReadInt (0x6e1970): a decimal or 0x hexadecimal number with an optional sign; 0 when none follows.</summary>
    public int ReadInt()
    {
        Positive = true;
        if (!IsNumberAhead())
            return 0;
        int nFirst = 0;
        bool bHex = false;
        int nChars = 0;
        SkipBlanks();
        int nNumber = Pos;
        while (Pos < Len)
        {
            byte ch = At(Pos);
            if (ch == 0)
                break;
            if ((ch == (byte)'x' || ch == (byte)'X') && nChars == 1)
            {
                nFirst = nChars + 1;
                bHex = true;
            }
            else if (!IsDigit(ch, bHex))
            {
                if (nChars != 0)
                    break;
                if (ch == (byte)'-')
                    Positive = false;
                else if (ch != (byte)'+')
                    break;
                nFirst = 1;
            }
            if (Pos < Len)
                ++Pos;
            ++nChars;
        }
        int nValue = 0;
        int nFactor = 1;
        for (int i = nChars - 1; i >= nFirst; --i)
        {
            byte ch = At(nNumber + i);
            int nDigit = bHex
                ? ch is >= (byte)'a' and <= (byte)'f' ? ch - 'a' + 10 : ch is >= (byte)'A' and <= (byte)'F' ? ch - 'A' + 10 : ch - '0'
                : ch - '0';
            nValue = unchecked(nValue + nDigit * nFactor);
            nFactor = unchecked(nFactor * (bHex ? 16 : 10));
        }
        return Positive ? nValue : -nValue;
    }

    /// <summary>CStringProcess::ReadToken (0x6e1ac0): the characters up to a separator (or the end).</summary>
    public byte[] ReadToken(ReadOnlySpan<byte> separators)
    {
        List<byte> token = [];
        for (;;)
        {
            byte ch = Pos < Len ? At(Pos) : (byte)0;
            if (separators.Contains(ch))
                return [.. token];
            if (ch == 0)
                return [.. token];
            token.Add(ch);
            if (Pos < Len)
                ++Pos;
        }
    }

    /// <summary>The inline column skip of CStringCheck::LoadFromFile: steps over n tab-separated columns.</summary>
    public void SkipColumns(int nCount)
    {
        if (nCount <= 0)
            return;
        int nSkipped = 0;
        for (;;)
        {
            while (Pos < Len)
            {
                byte ch = At(Pos);
                if (ch == 0)
                    break;
                ++Pos;
                if (ch == (byte)'\t')
                    break;
            }
            if (Pos >= Len)
                return;
            if (++nSkipped >= nCount)
                return;
        }
    }
}

/// <summary>
/// Splits a text buffer into lines in place, with "//" comments and "/* */" blocks removed
/// (CStringLineReader of the server, 0x6e17a0..0x6e1df0: no single breaks, no blank skip).
/// </summary>
public sealed class StringLineReader
{
    private readonly byte[] _text;     // the text plus two terminators
    private int _cursor;
    private int _remain;
    private bool _end;
    private bool _inComment;
    private readonly StringLine _line = new();

    /// <summary>CStringLineReader::Attach: the buffer is changed while reading.</summary>
    public StringLineReader(byte[] text)
    {
        _text = new byte[text.Length + 2];
        text.CopyTo(_text, 0);
        _remain = text.Length;
        _end = false;
    }

    /// <summary>The number of lines read.</summary>
    public int LineCount { get; private set; }

    private int NextLineEnd(int p)
    {
        if (_remain <= 0)
        {
            _end = true;
            return p;
        }
        for (;;)
        {
            --_remain;
            byte ch = _text[p];
            if (ch == 0)
                return p + 1;
            if (ch == (byte)'\r' && _text[p + 1] == (byte)'\n')
            {
                _text[p] = 0;
                _text[p + 1] = 0;
                --_remain;
                return p + 2;
            }
            ++p;
            if (_remain <= 0)
            {
                _text[p] = 0;
                return p;
            }
        }
    }

    /// <summary>CStringLineReader::ReadLine (0x6e1be0): the next line without comments; null at the end.</summary>
    public StringLine? ReadLine()
    {
        bool bDone = !_inComment;
        int nLine = _cursor;
        _cursor = NextLineEnd(nLine);
        if (!_end)
        {
            for (;;)
            {
                ++LineCount;
                _line.Set(_text, nLine);
                if (!_inComment)
                {
                    while (_line.Pos < _line.Len && _line.At(_line.Pos) != 0)
                    {
                        if (_line.At(_line.Pos) != (byte)'/')
                        {
                            ++_line.Pos;
                            continue;
                        }
                        int nSlash = _line.Pos;
                        if (_line.Pos < _line.Len)
                            ++_line.Pos;
                        if (_line.Pos < _line.Len)
                        {
                            byte ch = _line.At(_line.Pos++);
                            if (ch == (byte)'*')
                            {
                                _line.Pos = nSlash > _line.Len ? 0 : nSlash;
                                if (_line.Pos < _line.Len)
                                    _text[nLine + _line.Pos] = 0;
                                _inComment = true;
                            }
                            else if (ch == (byte)'/')
                            {
                                _line.Pos = nSlash > _line.Len ? 0 : nSlash;
                                if (_line.Pos < _line.Len)
                                    _text[nLine + _line.Pos] = 0;
                            }
                        }
                        break;
                    }
                }
                else
                {
                    while (_line.Pos < _line.Len && _line.At(_line.Pos) != 0)
                    {
                        if (_line.At(_line.Pos) != (byte)'*')
                        {
                            ++_line.Pos;
                            continue;
                        }
                        if (_line.Pos < _line.Len)
                            ++_line.Pos;
                        if (_line.Pos < _line.Len)
                        {
                            byte ch = _line.At(_line.Pos++);
                            if (ch == (byte)'/')
                            {
                                _inComment = false;
                                bDone = true;
                                nLine += _line.Pos;
                            }
                        }
                        break;
                    }
                }
                _line.Set(_text, nLine);
                if (bDone)
                    break;
                nLine = _cursor;
                _cursor = NextLineEnd(nLine);
                if (_end)
                    break;
            }
        }
        return _end ? null : _line;
    }

    /// <summary>CStringLineReader::NextNonEmptyLine (0x6e1df0): the next line with something on it.</summary>
    public StringLine? NextNonEmptyLine()
    {
        StringLine? line = ReadLine();
        while (line != null)
        {
            if (line.Pos < line.Len && line.At(line.Pos) != 0)
                return line;
            line = ReadLine();
        }
        return null;
    }
}
