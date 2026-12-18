using System.Collections.Concurrent;
using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Receiver of the log lines: the console (the original also had the server window and the event
// log).
public delegate void ServerLogHandler(uint dwFlags, string text);

// The application's control queue (g_hServerIOCP): log lines and control messages for
// ServerApp.OnControlMsg; an empty post (null) ends the run loop.
public static class ControlPort
{
    private static BlockingCollection<Msg?>? s_queue;

    public static bool IsOpen => s_queue != null;

    internal static void Open() => s_queue = new BlockingCollection<Msg?>();

    internal static void Close() => s_queue = null;

    public static bool Post(Msg? msg)
    {
        BlockingCollection<Msg?>? queue = s_queue;
        if (queue == null)
            return false;
        try
        {
            queue.Add(msg);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // Waits for the next post; false for the empty post (quit).
    internal static bool Take(out Msg? msg)
    {
        msg = s_queue?.Take();
        return msg != null;
    }

    // Takes a waiting post without blocking; false when the queue is empty.
    internal static bool TryTake(out Msg? msg)
    {
        msg = null;
        return s_queue != null && s_queue.TryTake(out msg);
    }
}

// Log lines of the server application (LogQueue.cpp). Printf packs a line into a
// SERVER_CONTROL_LOG message and posts it to the control queue; the run loop passes it to
// ServerApp.OnControlMsg, which hands it to the log receiver and copies fatal lines to the fatal
// log file. The high byte of the flags is the level (0 notify, 1 warning, 2 fatal).
public static class Log
{
    // LogPrintf buffer: 0x2800 bytes in the 2007 framework (FarmManager 0x40a630).
    private static int BufferSize => ServerGlobals.Framework2007 ? 0x2800 : 0x2000;
    private static readonly string[] s_levels = ["notify", "warnning", "fatal", "unknown"];
    private static readonly ConsoleColor[] s_colors =
        [ConsoleColor.Gray, ConsoleColor.Yellow, ConsoleColor.Red, ConsoleColor.White, ConsoleColor.Black];
    private static readonly object s_consoleSync = new();
    private static readonly object s_fileSync = new();

    // LogLevel_ToString: "" for levels above 3 ("unknown" in the 2007 framework, FarmManager
    // 0x409220).
    public static string LevelName(uint dwFlags)
    {
        uint byLevel = dwFlags >> 24;
        if (ServerGlobals.Framework2007)
            return s_levels[Math.Min(byLevel, 3u)];
        return byLevel <= 3 ? s_levels[byLevel] : string.Empty;
    }

    /// <summary>Flags of a normal line: shown as "[notify]".</summary>
    public const uint NotifyFlags = 0x0000000;
    /// <summary>Flags of a warning: shown as "[warnning]" (the original's spelling).</summary>
    public const uint WarningFlags = 0x1000000;
    /// <summary>Flags of a fatal line: shown as "[fatal]".</summary>
    public const uint FatalFlags = 0x2000000;
    /// <summary>Flags of a fatal line that is also appended to the day's FatalLog file.</summary>
    public const uint FatalToFileFlags = 0x2000001;

    public static void Notify(string text) => Printf(NotifyFlags, text);
    public static void Warning(string text) => Printf(WarningFlags, text);
    public static void Fatal(string text) => Printf(FatalFlags, text);

    // LogPrintf: dropped (debug output only) while there is no engine or control queue.
    public static bool Printf(uint dwFlags, string text)
    {
        if (text.Length > BufferSize - 1)
            text = text[..(BufferSize - 1)];

        if (NetEngine.Current != null && ControlPort.IsOpen)
        {
            Msg msg = new(ServerApp.ControlLog);
            int nSize = Msg.HeaderSize + 4 + 2 + Ansi.Encoding.GetByteCount(text);
            if (nSize > msg.Capacity)
                msg.AllocLargeBuffer(Math.Min(nSize, Msg.SizeMask));
            msg.WriteUInt32(dwFlags);
            msg.WriteString(text);
            ControlPort.Post(msg);
        }
        else
        {
            System.Diagnostics.Debug.WriteLine($"{LevelName(dwFlags)}: {text}");
        }
        return true;
    }

    // Console_WriteLogLine: "[level] text" in the level's colour.
    public static void WriteConsoleLine(uint dwFlags, string text)
    {
        // Clamped to 3 in the 2007 framework (FarmManager 0x43f360: four colours).
        uint byLevel = Math.Min(dwFlags >> 24, ServerGlobals.Framework2007 ? 3u : 4u);
        lock (s_consoleSync)
        {
            ConsoleColor previous = Console.ForegroundColor;
            Console.ForegroundColor = s_colors[byLevel];
            Console.Write('[');
            Console.Write(LevelName(dwFlags));
            Console.Write("] ");
            Console.Write(text);
            Console.Write('\n');
            Console.ForegroundColor = previous;
        }
    }

    // FatalLog_AppendLine: "date\ttime\ttext" to <module dir>\YYYY-MM-DD_FatalLog.txt.
    public static void AppendFatalLine(string text)
    {
        DateTime now = DateTime.Now;
        string file = Path.Combine(ServerGlobals.ModuleDir, $"{now:yyyy-MM-dd}_FatalLog.txt");
        // The 2011 framework puts the module name in brackets before the text (AgentServer 0x430570).
        string line = ServerGlobals.Framework2011
            ? $"{now:yyyy-MM-dd}\t{now:HH:mm:ss}\t[{ServerGlobals.ServiceName}]\t{text}"
            : $"{now:yyyy-MM-dd}\t{now:HH:mm:ss}\t{text}";
        AppendLine(file, line);
    }

    // LogFile_AppendTimestampedLine (2011 framework, AgentServer 0x42b800): "date\ttime\ttext"
    // appended to the file. False when the text is longer than 0xFFF characters.
    public static bool AppendTimestampedLine(string path, string text)
    {
        if (text.Length > 0xFFF)
            return false;
        DateTime now = DateTime.Now;
        AppendLine(path, $"{now:yyyy-MM-dd}\t{now:HH:mm:ss}\t{text}");
        return true;
    }

    // WriteStartupErrorFile: the text as a line of <module dir>\StartupError_<module>.txt.
    public static void WriteStartupErrorFile(string module, string text)
    {
        AppendLine(Path.Combine(ServerGlobals.ModuleDir, $"StartupError_{module}.txt"), text);
    }

    private static void AppendLine(string file, string line)
    {
        try
        {
            lock (s_fileSync)
            {
                using FileStream stream = new(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                byte[] bytes = Ansi.Encoding.GetBytes(line + "\r\n");
                stream.Write(bytes);
            }
        }
        catch (Exception)
        {
        }
    }
}
