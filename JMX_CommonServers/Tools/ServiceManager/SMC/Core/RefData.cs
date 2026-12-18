using System.Text;
using OpenVSRO.BSNet;

namespace OpenVSRO.SMC.Core;

// Token reader of the UTF-16 reference files of SR_GameRefData (CRefDataParser): the text after
// the first character (the byte order mark) converted to the system code page; tabs and CRLF
// separate tokens, CRLF separates lines.
public sealed class RefDataParser
{
    private string _data = string.Empty;
    private int _position;

    public bool Open(string path)
    {
        _data = string.Empty;
        _position = 0;
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        if (bytes.Length < 4)
            return false;
        string text = Encoding.Unicode.GetString(bytes, 2, (bytes.Length - 2) & ~1);
        // The original converts to the system code page; characters it cannot show become '?'.
        _data = Ansi.Encoding.GetString(Ansi.Encoding.GetBytes(text));
        return _data.Length != 0;
    }

    public bool Next(out string token) => NextField(false, out token);

    public bool NextLine(out string line) => NextField(true, out line);

    private bool NextField(bool bLine, out string value)
    {
        value = string.Empty;
        if (_position >= _data.Length)
            return false;
        int nCRLF = _data.IndexOf("\r\n", _position, StringComparison.Ordinal);
        int nTab = bLine ? -1 : _data.IndexOf('\t', _position);
        int nEnd;
        bool bTab;
        if (nTab >= 0 && (nCRLF < 0 || nTab < nCRLF))
        {
            nEnd = nTab;
            bTab = true;
        }
        else
        {
            nEnd = nCRLF;
            bTab = false;
        }
        if (nEnd < 0)
        {
            value = _data[_position..];
            _position = _data.Length;
            return true;
        }
        value = _data[_position..nEnd];
        _position = nEnd + (bTab ? 1 : 2);
        return true;
    }
}

// The fields of a tab-separated line (CLineParser); a missing field is "".
public sealed class LineFields
{
    private string[] _fields = [];

    public void Parse(string line) => _fields = line.Split('\t');

    public string this[int nColumn] => nColumn < _fields.Length ? _fields[nColumn] : string.Empty;

    public int Count => _fields.Length;
}

// The lines of a reference file (CRefDataParser2).
public sealed class RefDataLineParser
{
    private readonly RefDataParser _parser = new();

    public bool Open(string path) => _parser.Open(path);

    public bool Next(LineFields line)
    {
        if (!_parser.NextLine(out string text))
            return false;
        line.Parse(text);
        return true;
    }
}

// The localized texts of SR_GameRefData (key column 1, the selected language column 8).
public static class ReferenceText
{
    public static bool Load(string path, Dictionary<string, string> text)
    {
        RefDataLineParser parser = new();
        if (!parser.Open(path))
            return false;
        LineFields line = new();
        while (parser.Next(line))
            text.TryAdd(line[1], line[8]);
        return true;
    }

    public static string Find(Dictionary<string, string> text, string key) => text.GetValueOrDefault(key) ?? string.Empty;

    // atol of a field.
    public static int Atol(string text) => OpenVSRO.ServerFramework.ServerConfig.Atol(text);
}
