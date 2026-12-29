using System.Text;
using JmxVsro.BSNet;

namespace JmxVsro.ServerFramework;

// Server.cfg (ServerConfig_Load): only the "common" and the module's own block are evaluated,
// other blocks are skipped:
//
//   common { certification "1.2.3.4", 15880   certification_ip_bind "1.2.3.4" }
//   DownloadServer {
//       debug_option_debugger_present { DEBUG_OPTION_ASSERT_... ... }
//       debug_option_stand_alone { ... }                  (same for netengine_debug_option_*)
//       DumpMsgPool 1   ReportConnectionLog 1   MaxSendQueDepth 300
//       ServerUI "window"                        (or "console"; not in the original)
//       PromptAtClose 1   WritePerfLogToText 1   <any key> <value>
//   }
public static class ServerConfig
{
    public const int TokenSize = 1024;

    // The debug option names accepted in the debug_option_* blocks and their BSDBG_* bits.
    public static readonly (string Name, uint Flag)[] DebugOptions =
    [
        ("DEBUG_OPTION_ASSERT_DONOT_SHOW_MESSAGEBOX", 0x001),
        ("DEBUG_OPTION_ASSERT_SHOW_MESSAGEBOX_OKCANCEL", 0x002),
        ("DEBUG_OPTION_ASSERT_SHOW_MESSAGEBOX_OK", 0x004),
        ("DEBUG_OPTION_ASSERT_SHOW_CALLSTACK", 0x008),
        ("DEBUG_OPTION_ASSERT_WRITE_MINIDUMP", 0x200),
        ("DEBUG_OPTION_ASSERT_ADVANCE_BREAK", 0x010),
        ("DEBUG_OPTION_ASSERT_ADVANCE_NORMAL", 0x020),
        ("DEBUG_OPTION_ASSERT_CANCEL_EXIT", 0x100),
        ("DEBUG_OPTION_ASSERT_CALL_CALLBACK", 0x400),
    ];

    private enum Result
    {
        Next,           // read the next token of the block
        LeaveBlock,     // continue after the block with the next token
        Fail,           // Load returns false
    }

    // Reads <module dir>\Server.cfg for the module block strModule. False when the file cannot
    // be read or a value does not fit its field; true otherwise (also when parsing stops early).
    public static bool Load(string strModule)
    {
        byte[] data;
        try
        {
            data = File.ReadAllBytes(Path.Combine(ServerGlobals.ModuleDir, "Server.cfg"));
        }
        catch (Exception)
        {
            return false;
        }
        return Parse(data, SelectBlock(data, strModule, ServerGlobals.InstanceName));
    }

    /// <summary>
    /// The block an instance reads: its own (named after the instance, e.g. AgentServer_2) when
    /// the text has one, otherwise the module's.
    /// </summary>
    public static string SelectBlock(byte[] text, string strModule, string? instance)
    {
        if (string.IsNullOrEmpty(instance) || Is(instance, strModule))
            return strModule;
        return HasBlock(text, instance) ? instance : strModule;
    }

    /// <summary>True when the text has a top-level block "<paramref name="name"/> { ... }".</summary>
    public static bool HasBlock(byte[] text, string name)
    {
        Tokenizer t = new(text);
        int nDepth = 0;
        string previous = string.Empty;
        int p = t.Next(0, out string token);
        while (p >= 0)
        {
            if (Is(token, "{"))
            {
                if (nDepth == 0 && Is(previous, name))
                    return true;
                ++nDepth;
            }
            else if (Is(token, "}") && nDepth > 0)
            {
                --nDepth;
            }
            previous = token;
            p = t.Next(p, out token);
        }
        return false;
    }

    /// <summary>
    /// Not in the original: ServerUI "window" / "console" of the "common" block or the module's (the
    /// last one counts), read before the module starts. Null without the key.
    /// </summary>
    public static bool? ReadServerUIWindow(byte[] text, string strModule)
    {
        Tokenizer t = new(text);
        bool? window = null;
        string block = string.Empty;
        string previous = string.Empty;
        bool bInBlock = false;
        for (int p = t.Next(0, out string token); p >= 0; p = t.Next(p, out token))
        {
            if (Is(token, "{"))
            {
                if (!bInBlock)
                    block = previous;
                bInBlock = true;
            }
            else if (Is(token, "}"))
            {
                bInBlock = false;
            }
            else if (bInBlock && Is(previous, ServerUIKey) && (Is(block, "common") || Is(block, strModule)) && IsServerUI(token))
            {
                window = Is(token, "window");
            }
            previous = token;
        }
        return window;
    }

    private const string ServerUIKey = "ServerUI";

    private static bool IsServerUI(string value) => Is(value, "window") || Is(value, "console");

    // The blocks of the text: "common" and the own module are read, the others skipped.
    public static bool Parse(byte[] text, string strModule)
    {
        Tokenizer t = new(text);
        string token;
        int p = t.Next(0, out token);
        while (p >= 0)
        {
            if (Is(token, "common") || Is(token, strModule))
            {
                p = t.Next(p, out token);
                if (p < 0 || !Is(token, "{"))
                    return true;
                p = t.Next(p, out token);
                while (p >= 0 && !Is(token, "}"))
                {
                    Result result = ReadOption(t, ref p, ref token);
                    if (result == Result.Fail)
                        return false;
                    if (result == Result.LeaveBlock)
                        break;
                    p = t.Next(p, out token);
                }
            }
            else
            {
                // a block of another module: skipped up to its "}"
                p = t.Next(p, out token);
                if (p < 0 || !Is(token, "{"))
                    return true;
                p = t.Next(p, out token);
                while (p >= 0 && !Is(token, "}"))
                    p = t.Next(p, out token);
            }
            p = t.Next(p, out token);
        }
        return true;
    }

    private static bool Is(string token, string word) => Ansi.EqualsNoCase(token, word);

    // One entry of the "common" or the module's block; token holds its first token.
    private static Result ReadOption(Tokenizer t, ref int p, ref string token)
    {
        if (Is(token, "certification"))
        {
            p = t.Next(p, out token);
            if (p < 0)
                return Result.LeaveBlock;
            if (token.Length >= 16)
                return Result.Fail;
            ServerGlobals.CertificationIP = token;
            // separator, then the port
            p = t.Next(p, out token);
            if (p < 0)
                return Result.LeaveBlock;
            p = t.Next(p, out token);
            if (p < 0)
                return Result.LeaveBlock;
            ServerGlobals.CertificationPort = Atol(token);
            return Result.Next;
        }
        if (Is(token, "certification_ip_bind"))
        {
            p = t.Next(p, out token);
            if (p < 0)
                return Result.LeaveBlock;
            if (token.Length >= 16)
                return Result.Fail;
            ServerGlobals.CertificationBindIP = token;
            return Result.Next;
        }
        if (Is(token, "debug_option_debugger_present"))
            return ReadDebugOptionBlock(t, ref p, ref token, out ServerGlobals.DebugOptionDebuggerPresent);
        if (Is(token, "debug_option_stand_alone"))
            return ReadDebugOptionBlock(t, ref p, ref token, out ServerGlobals.DebugOptionStandAlone);
        if (Is(token, "netengine_debug_option_debugger_present"))
            return ReadDebugOptionBlock(t, ref p, ref token, out ServerGlobals.NetEngineDebugOptionDebuggerPresent);
        if (Is(token, "netengine_debug_option_stand_alone"))
            return ReadDebugOptionBlock(t, ref p, ref token, out ServerGlobals.NetEngineDebugOptionStandAlone);
        if (Is(token, "DumpMsgPool"))
            return ReadBoolOption(t, ref p, ref token, out ServerGlobals.DumpMsgPool);
        if (Is(token, "ReportConnectionLog"))
            return ReadBoolOption(t, ref p, ref token, out ServerGlobals.ReportConnectionLog);
        if (Is(token, "MaxSendQueDepth"))
        {
            p = t.Next(p, out token);
            if (p < 0)
                return Result.LeaveBlock;
            ServerGlobals.MaxSendQueDepth = Atol(token);
            return Result.Next;
        }
        if (Is(token, ServerUIKey))
        {
            // Used before the start already (ReadServerUIWindow); here only its value is checked.
            p = t.Next(p, out token);
            if (p < 0)
                return Result.LeaveBlock;
            return IsServerUI(token) ? Result.Next : Result.Fail;
        }
        if (Is(token, "PromptAtClose"))
            return ReadBoolOption(t, ref p, ref token, out ServerGlobals.PromptAtClose);
        if (Is(token, "WritePerfLogToText"))
            return ReadBoolOption(t, ref p, ref token, out ServerGlobals.WritePerfLogToText);

        string key = token;
        p = t.Next(p, out token);
        if (p < 0)
            return Result.LeaveBlock;
        ServerGlobals.Extra.TryAdd(key, token);
        return Result.Next;
    }

    // "<name> { DEBUG_OPTION_... }": the flags of the names in the block.
    private static Result ReadDebugOptionBlock(Tokenizer t, ref int p, ref string token, out uint dwFlags)
    {
        dwFlags = 0;
        p = t.Next(p, out token);
        if (p < 0 || !Is(token, "{"))
            return Result.LeaveBlock;
        p = t.Next(p, out token);
        while (p >= 0)
        {
            if (Is(token, "}"))
                return Result.Next;
            foreach ((string name, uint dwFlag) in DebugOptions)
            {
                if (Is(token, name))
                    dwFlags |= dwFlag;
            }
            p = t.Next(p, out token);
        }
        return Result.Next;
    }

    // "<name> <value>" options whose value counts only when it is 1.
    private static Result ReadBoolOption(Tokenizer t, ref int p, ref string token, out bool bValue)
    {
        bValue = false;
        p = t.Next(p, out token);
        if (p < 0)
            return Result.LeaveBlock;
        bValue = Atol(token) == 1;
        return Result.Next;
    }

    // atol: optional white space and sign, then digits; 0 without any.
    public static int Atol(string text)
    {
        int i = 0;
        while (i < text.Length && (text[i] == ' ' || (text[i] >= '\t' && text[i] <= '\r')))
            ++i;
        bool bNegative = false;
        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            bNegative = text[i++] == '-';
        long value = 0;
        while (i < text.Length && text[i] >= '0' && text[i] <= '9')
        {
            value = value * 10 + (text[i++] - '0');
            if (value > int.MaxValue)
                value = int.MaxValue + 1L;
        }
        return (int)(bNegative ? -value : Math.Min(value, int.MaxValue));
    }

    // Cfg_ReadNextToken over the bytes of the file.
    public sealed class Tokenizer
    {
        private readonly byte[] _text;

        public Tokenizer(byte[] text)
        {
            _text = text;
        }

        private int At(int i) => i < _text.Length ? (sbyte)_text[i] : 0;

        private static bool IsSingleChar(int c) =>
            c == '{' || c == '}' || c == ')' || c == '(' || c == '\'' || c == ':' || c == ',' || c == '-';

        // The position after the next token, -1 at the end of the text. Skips white space (and
        // bytes >= 0x80) and // and /* */ comments. A token is a "quoted string" (without the
        // quotes), one of { } ( ) ' : , - or a run of other characters, cut to TokenSize - 1.
        public int Next(int p, out string token)
        {
            token = string.Empty;
            if (p < 0)
                return -1;
            List<byte> buf = [];

            int c;
            for (;;)
            {
                c = At(p);
                if (c <= ' ')
                {
                    do
                    {
                        if (c == 0)
                            return -1;
                        c = At(++p);
                    } while (c <= ' ');
                }
                if (c != '/')
                    break;
                if (At(p + 1) == '/')
                {
                    // line comment, stops at the newline
                    for (c = At(p); c != 0; c = At(++p))
                    {
                        if (c == '\n')
                            break;
                    }
                    if (c == 0)
                        return -1;
                    continue;
                }
                if (At(p + 1) != '*')
                {
                    token = "/";
                    return p + 1;
                }
                c = At(p + 2);
                p += 2;
                while (c != 0)
                {
                    if (c == '*' && At(p + 1) == '/')
                    {
                        p += 2;
                        break;
                    }
                    c = At(++p);
                }
            }

            if (c == '"')
            {
                c = At(p + 1);
                p += 2;
                while (c != 0)
                {
                    if (c == '"')
                    {
                        token = Decode(buf);
                        return p;
                    }
                    if (buf.Count < TokenSize - 1)
                        buf.Add((byte)c);
                    c = At(p);
                    ++p;
                }
                // unterminated string
                token = Decode(buf);
                return -1;
            }

            if (IsSingleChar(c))
            {
                token = ((char)c).ToString();
                return p + 1;
            }

            do
            {
                ++p;
                if (buf.Count < TokenSize - 1)
                    buf.Add((byte)c);
                c = At(p);
            } while (!IsSingleChar(c) && c != '/' && c > ' ');
            token = Decode(buf);
            return p;
        }

        private static string Decode(List<byte> buf) => Ansi.Encoding.GetString(buf.ToArray());
    }

}
