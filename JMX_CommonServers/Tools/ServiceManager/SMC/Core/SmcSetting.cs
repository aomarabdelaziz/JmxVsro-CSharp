using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.SMC.Core;

// Settings of the console (sSMCSetting): the paths and the login of the console and the
// key/value blocks of ServiceManager.cfg. The plugins read CurrentDir, ApplyAutoStartService,
// UserId and the other blocks.
public sealed class SmcSetting
{
    public static SmcSetting Instance { get; } = new();

    public string CurrentDir = string.Empty;            // folder of SMC.exe, without the last '\'
    public string DivisionManagerIP = string.Empty;     // "DivisionManager" of the "SMC" block
    public ushort DivisionManagerPort;
    public bool ApplyAutoStartService;                  // "ApplyAutoStartService" 1
    public string UserId = string.Empty;                // login
    public string PasswordMD5 = string.Empty;           // MD5 (hex) of the password
    public string SSNumber2MD5 = string.Empty;          // MD5 (hex) of "SSNumber2"
    public byte SecurityGroup;                          // of the login answer (0xB001)
    public volatile bool LoggedIn;                      // the login answer arrived

    // The other blocks: block -> (key -> value), keys compared as written.
    private readonly Dictionary<string, Dictionary<string, string>> _sections = new(StringComparer.Ordinal);

    // Stores the value under the block and key (an existing key keeps its value).
    public void SetValue(string section, string key, string value)
    {
        if (!_sections.TryGetValue(section, out Dictionary<string, string>? values))
            _sections.Add(section, values = new Dictionary<string, string>(StringComparer.Ordinal));
        values.TryAdd(key, value);
    }

    public string? GetValue(string section, string key) =>
        _sections.TryGetValue(section, out Dictionary<string, string>? values) ? values.GetValueOrDefault(key) : null;

    public IReadOnlyDictionary<string, string>? GetSection(string section) => _sections.GetValueOrDefault(section);

    // ServiceManager.cfg of the current directory. The block "SMC" gives DivisionManager
    // "<address>", <port> and ApplyAutoStartService <0|1>; every other block
    // "<name> { <key> <value> ... }" goes to SetValue. False without the file.
    public bool Load(string path)
    {
        byte[] text;
        try
        {
            text = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        return Parse(text);
    }

    public bool Parse(byte[] text)
    {
        ServerConfig.Tokenizer t = new(text);
        int p = 0;
        bool Next(out string token)
        {
            p = t.Next(p, out token);
            return p >= 0;
        }

        while (Next(out string token))
        {
            if (Ansi.EqualsNoCase(token, "SMC"))
            {
                if (!Next(out token) || !Ansi.EqualsNoCase(token, "{"))
                    return true;
                while (Next(out token))
                {
                    if (Ansi.EqualsNoCase(token, "}"))
                        break;
                    if (Ansi.EqualsNoCase(token, "DivisionManager"))
                    {
                        if (!Next(out token))
                            break;
                        DivisionManagerIP = token;
                        if (!Next(out _) || !Next(out token))
                            break;
                        DivisionManagerPort = (ushort)ServerConfig.Atol(token);
                    }
                    if (Ansi.EqualsNoCase(token, "ApplyAutoStartService"))
                    {
                        if (!Next(out token))
                            break;
                        if (Ansi.EqualsNoCase(token, "1"))
                        {
                            ApplyAutoStartService = true;
                            SetValue("SMC", "ApplyAutoStartService", token);
                        }
                        else
                        {
                            ApplyAutoStartService = false;
                        }
                    }
                }
            }
            else
            {
                string section = token;
                if (!Next(out token) || !Ansi.EqualsNoCase(token, "{"))
                    return true;
                while (Next(out token))
                {
                    if (Ansi.EqualsNoCase(token, "}"))
                        break;
                    string key = token;
                    if (!Next(out token))
                        break;
                    SetValue(section, key, token);
                }
            }
        }
        return true;
    }
}
