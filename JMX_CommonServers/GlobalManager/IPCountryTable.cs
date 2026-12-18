using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The IP country table of the GlobalManager slave (GlobalManagerSlave.LoadRIRFiles): a country
// code file (Server.cfg "CountryCodeFile": first line the number of lines that follow, then
// "<code>\t<name>" lines) and the delegation files of the regional internet registries
// (Server.cfg "RIRFileNum", "RIRFile1".."RIRFile<n>"):
//
//     # comment lines
//     2|apnic|20110101|...                         version line
//     apnic|*|asn|*|<count>|summary                three summary lines (asn, ipv4, ipv6)
//     apnic|*|ipv4|*|<count>|summary
//     apnic|*|ipv6|*|<count>|summary
//     apnic|JP|ipv4|1.0.16.0|4096|20110412|allocated
//
// The records of the IPv4 blocks are kept per /8, /16 or /24 block, keyed by the first address
// in network byte order.
public sealed class IPCountryTable
{
    private const int MaxLine = 0x1000;

    // One IPv4 block.
    public sealed record Block(string Code, uint IP, uint Count);

    private static IPCountryTable? s_instance;

    private string? _buffer;
    private int _cursor;

    public int ASNCount;
    public int IPv4Count;
    public int IPv6Count;
    public readonly SortedDictionary<uint, Block> Blocks = [];
    public readonly SortedDictionary<string, string> CountryNames = new(StringComparer.Ordinal);
    public readonly List<string> SummaryTypes = [];

    // The table, created on the first call.
    public static IPCountryTable GetInstance() => s_instance ??= new IPCountryTable();

    // Forgets the buffers and counts and empties the maps.
    public void Reset()
    {
        _buffer = null;
        _cursor = 0;
        ASNCount = 0;
        IPv4Count = 0;
        IPv6Count = 0;
        Blocks.Clear();
        CountryNames.Clear();
        SummaryTypes.Clear();
    }

    public void Clear()
    {
        Blocks.Clear();
        CountryNames.Clear();
        SummaryTypes.Clear();
    }

    // The text before the next delimiter into token and the position after it. Without one
    // bEnd is set and the text is returned (token keeps its value).
    public static int NextToken(char delimiter, string text, int nPos, ref string token, ref bool bEnd)
    {
        int i = text.IndexOf(delimiter, nPos);
        if (i < 0)
        {
            bEnd = true;
            return nPos;
        }
        token = text[nPos..i];
        return i + 1;
    }

    private static bool ReadWholeFile(string path, out string? text)
    {
        try
        {
            text = Ansi.Encoding.GetString(File.ReadAllBytes(path));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            text = null;
            return false;
        }
    }

    // One complete line (null at the end, or when a line that is not skipped is too long).
    private string? NextLine(bool bSkip)
    {
        string? buffer = _buffer;
        if (buffer == null || _cursor >= buffer.Length)
            return null;
        int nStart = _cursor;
        int nEnd = buffer.IndexOfAny(['\r', '\n'], nStart);
        if (nEnd < 0)
            nEnd = buffer.Length;
        _cursor = nEnd;
        if (_cursor < buffer.Length && buffer[_cursor] == '\r')
            ++_cursor;
        if (_cursor < buffer.Length && buffer[_cursor] == '\n')
            ++_cursor;
        if (bSkip)
            return string.Empty;
        if (nEnd - nStart >= MaxLine)
            return null;
        return buffer[nStart..nEnd];
    }

    // Reads the country code file; false when it cannot be read. A count below 240 logs
    // "Probably You have Invalid CountryCodeFile.." (a message box in the original).
    public bool LoadCountryCodeFile(string path)
    {
        if (!ReadWholeFile(path, out _buffer))
            return false;
        _cursor = 0;
        string? first = NextLine(false);
        if (first == null)
            return false;
        uint dwCount = (uint)GmUtil.Atol(first);
        if (dwCount < 0xF0)
            Log.Printf(0x1000000, "Probably You have Invalid CountryCodeFile..");
        for (; dwCount != 0; --dwCount)
        {
            string? line = NextLine(false);
            if (line == null)
                return false;
            ParseCountryLine(line);
        }
        return true;
    }

    // LoadRIRFile and "File Loading Time : (%s) %d tick".
    public bool LoadRIRFileTimed(string path)
    {
        long qwStart = Environment.TickCount64;
        bool bResult = LoadRIRFile(path);
        Log.Printf(0, $"File Loading Time : ({path}) {Environment.TickCount64 - qwStart} tick\r\n");
        return bResult;
    }

    // Reads a delegation file; false when it cannot be read.
    public bool LoadRIRFile(string path)
    {
        if (!ReadWholeFile(path, out _buffer))
            return false;
        _cursor = 0;
        ParseRIRHeader();
        for (int i = 0; i < 3; ++i)
        {
            if (SummaryTypes.Count == 0)
                return false;
            string type = SummaryTypes[0];
            if (type.Equals("asn", StringComparison.OrdinalIgnoreCase))
            {
                for (int n = 0; n < ASNCount; ++n)
                {
                    if (NextLine(true) == null)
                        return false;
                }
            }
            else if (type.Equals("ipv4", StringComparison.OrdinalIgnoreCase))
            {
                for (int n = 0; n < IPv4Count; ++n)
                {
                    string? line = NextLine(false);
                    if (line == null)
                        return false;
                    ParseRIRRecord(line);
                }
            }
            else if (type.Equals("ipv6", StringComparison.OrdinalIgnoreCase))
            {
                for (int n = 0; n < IPv6Count; ++n)
                {
                    if (NextLine(true) == null)
                        return false;
                }
            }
            SummaryTypes.RemoveAt(0);
        }
        return true;
    }

    // Frees the file buffers and empties the summary types.
    public void CloseFile()
    {
        _cursor = 0;
        _buffer = null;
        SummaryTypes.Clear();
    }

    // Skips the comment lines and the version line and parses the three summary lines.
    private void ParseRIRHeader()
    {
        SummaryTypes.Clear();
        while (_buffer != null && _cursor < _buffer.Length && _buffer[_cursor] == '#')
        {
            if (NextLine(false) == null)
                break;
        }
        NextLine(false);
        for (int i = 3; i != 0; --i)
        {
            string? line = NextLine(false);
            if (line == null)
                return;
            ParseRIRRecord(line);
        }
    }

    private void ParseRIRSummary(string type, uint dwCount)
    {
        if (type.Equals("ipv4", StringComparison.OrdinalIgnoreCase))
        {
            IPv4Count = (int)dwCount;
            SummaryTypes.Add("ipv4");
        }
        else if (type.Equals("asn", StringComparison.OrdinalIgnoreCase))
        {
            ASNCount = (int)dwCount;
            SummaryTypes.Add("asn");
        }
        else if (type.Equals("ipv6", StringComparison.OrdinalIgnoreCase))
        {
            IPv6Count = (int)dwCount;
            SummaryTypes.Add("ipv6");
        }
    }

    // A "<code>\t<name>" line.
    private void ParseCountryLine(string line)
    {
        string token = string.Empty;
        bool bEnd = false;
        int p = NextToken('\t', line, 0, ref token, ref bEnd);
        string code = token;
        string name = string.Empty;
        p = NextToken('\t', line, p, ref token, ref bEnd);
        if (bEnd)
            name = line[p..];
        CountryNames.TryAdd(code, name);
    }

    // A "|"-separated line: a summary record, or the blocks of its addresses into Blocks.
    private void ParseRIRRecord(string line)
    {
        string token = string.Empty;
        bool bEnd = false;
        int p = NextToken('|', line, 0, ref token, ref bEnd);      // registry
        p = NextToken('|', line, p, ref token, ref bEnd);           // country code
        bool bSummary = token == "*";
        string code = string.Empty;
        if (!bSummary)
        {
            if (token.Length >= 4)
                return;
            code = token;
        }
        p = NextToken('|', line, p, ref token, ref bEnd);           // type
        if (bSummary)
        {
            string type = token;
            p = NextToken('|', line, p, ref token, ref bEnd);
            NextToken('|', line, p, ref token, ref bEnd);
            ParseRIRSummary(type, (uint)GmUtil.Atol(token));
            return;
        }
        p = NextToken('|', line, p, ref token, ref bEnd);           // first address
        if (bEnd || token.Length > 15)
            return;
        uint dwIP = ParseDottedIP(token);
        NextToken('|', line, p, ref token, ref bEnd);               // count
        uint dwCount = (uint)GmUtil.Atol(token);
        if (IsClassfulBlock(dwCount))
        {
            Blocks.TryAdd(dwIP, new Block(code, dwIP, dwCount));
            return;
        }
        for (int nShift = 8; nShift < 32; nShift += 8)
        {
            uint dwBlock = 1u << nShift;
            if (dwCount <= dwBlock || dwCount >= (ulong)dwBlock << 8 || dwCount == 0)
                continue;
            uint dwOffset = 0;
            do
            {
                uint dwBlockIP = SwapBytes(SwapBytes(dwIP) + dwOffset);
                Blocks.TryAdd(dwBlockIP, new Block(code, dwBlockIP, dwBlock));
                dwOffset += dwBlock;
            } while (dwOffset < dwCount);
        }
    }

    // 256, 65536 or 16777216 addresses.
    public static bool IsClassfulBlock(uint dwCount) => dwCount == 0x100 || dwCount == 0x10000 || dwCount == 0x1000000;

    private static uint SwapBytes(uint dw) => System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(dw);

    // "a.b.c.d" in network byte order.
    public static uint ParseDottedIP(string text)
    {
        string token = string.Empty;
        bool bEnd = false;
        int p = NextToken('.', text, 0, ref token, ref bEnd);
        byte by0 = (byte)GmUtil.Atol(token);
        p = NextToken('.', text, p, ref token, ref bEnd);
        byte by1 = (byte)GmUtil.Atol(token);
        p = NextToken('.', text, p, ref token, ref bEnd);
        byte by2 = (byte)GmUtil.Atol(token);
        p = NextToken('.', text, p, ref token, ref bEnd);
        if (bEnd)
            token = text[p..];
        byte by3 = (byte)GmUtil.Atol(token);
        return by0 | ((uint)by1 << 8) | ((uint)by2 << 16) | ((uint)by3 << 24);
    }

    // The block of the key when it holds the address: its code, else "**" (null result).
    private string? FindInBlock(uint dwKey, uint dwIP)
    {
        if (Blocks.TryGetValue(dwKey, out Block? block))
        {
            uint dwHost = SwapBytes(dwIP);
            uint dwFirst = SwapBytes(block.IP);
            if (dwFirst <= dwHost && dwHost - dwFirst < block.Count)
                return block.Code;
        }
        return null;
    }

    // The code of the block of the address (network byte order), "**" when there is none; the
    // /24, /16 and /8 block are tried.
    public string FindCountryCode(uint dwIP)
    {
        for (int nShift = 8; nShift < 32; nShift += 8)
        {
            string? code = FindInBlock((dwIP << nShift) >> nShift, dwIP);
            if (code != null)
                return code;
        }
        return "**";
    }

    // The name of the country code ("**" when unknown).
    public string GetCountryName(string code) => CountryNames.GetValueOrDefault(code) ?? "**";
}
