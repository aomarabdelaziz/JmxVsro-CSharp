using System.Collections.Concurrent;
using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>Receiver of the log lines: the console or the module window.</summary>
public delegate void ServerLogHandler(uint dwFlags, string text);

/// <summary>A log line on its way to the receiver.</summary>
public readonly record struct LogLine(uint Flags, string Text);

/// <summary>
/// The application's control queue (g_hServerIOCP): log lines for the control loop of
/// <see cref="ServerApp.RunMode"/>; an empty post (null) ends the loop.
/// </summary>
public static class ControlPort
{
    private static BlockingCollection<LogLine?>? s_queue;

    public static bool IsOpen => s_queue != null;

    internal static void Open() => s_queue = [];

    internal static void Close() => s_queue = null;

    public static bool Post(LogLine? line)
    {
        BlockingCollection<LogLine?>? queue = s_queue;
        if (queue == null)
            return false;
        try
        {
            queue.Add(line);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Waits for the next post; false for the empty post (quit).</summary>
    internal static bool Take(out LogLine line)
    {
        LogLine? post = s_queue?.Take();
        line = post ?? default;
        return post != null;
    }

    /// <summary>Takes a waiting post without blocking; false when the queue is empty.</summary>
    internal static bool TryTake(out LogLine? line)
    {
        line = null;
        return s_queue != null && s_queue.TryTake(out line);
    }
}

/// <summary>
/// Log lines of the server application (LogQueue.cpp). <see cref="Printf"/> posts a line to the
/// control queue; the control loop hands it to the receiver and copies fatal lines to the fatal
/// log file. The high byte of the flags is the level (see <see cref="LogFlags"/>).
/// </summary>
public static class Log
{
    /// <summary>Flags of a normal line: shown as "[notify]".</summary>
    public const uint NotifyFlags = LogFlags.Notify;
    /// <summary>Flags of a warning: shown as "[warnning]" (the original's spelling).</summary>
    public const uint WarningFlags = LogFlags.Warning;
    /// <summary>Flags of a fatal line: shown as "[fatal]".</summary>
    public const uint FatalFlags = LogFlags.Fatal;
    /// <summary>Flags of a fatal line that is also appended to the day's FatalLog file.</summary>
    public const uint FatalToFileFlags = LogFlags.FatalToFile;

    private static readonly string[] s_levels = ["notify", "warnning", "fatal", "unknown"];
    private static readonly ConsoleColor[] s_colors =
        [ConsoleColor.Gray, ConsoleColor.Yellow, ConsoleColor.Red, ConsoleColor.White, ConsoleColor.Black];
    private static readonly Lock s_consoleSync = new();
    private static readonly Lock s_fileSync = new();

    /// <summary>The LogPrintf buffer: 0x2800 bytes in the 2007 framework (FarmManager 0x40a630).</summary>
    private static int BufferSize => ServerGlobals.Framework2007 ? 0x2800 : 0x2000;

    /// <summary>LogLevel_ToString: "" for levels above 3 ("unknown" in the 2007 framework, FarmManager 0x409220).</summary>
    public static string LevelName(uint dwFlags)
    {
        uint byLevel = dwFlags >> 24;
        if (ServerGlobals.Framework2007)
            return s_levels[Math.Min(byLevel, 3u)];
        return byLevel <= 3 ? s_levels[byLevel] : string.Empty;
    }

    public static void Notify(string text) => Printf(NotifyFlags, text);
    public static void Warning(string text) => Printf(WarningFlags, text);
    public static void Fatal(string text) => Printf(FatalFlags, text);

    /// <summary>LogPrintf: dropped (debug output only) while there is no engine or control queue.</summary>
    public static bool Printf(uint dwFlags, string text)
    {
        if (text.Length > BufferSize - 1)
            text = text[..(BufferSize - 1)];

        if (NetEngine.Current != null && ControlPort.IsOpen)
            ControlPort.Post(new LogLine(dwFlags, text));
        else
            System.Diagnostics.Debug.WriteLine($"{LevelName(dwFlags)}: {text}");
        return true;
    }

    /// <summary>Console_WriteLogLine: "[level] text" in the level's colour.</summary>
    public static void WriteConsoleLine(uint dwFlags, string text)
    {
        // Clamped to 3 in the 2007 framework (FarmManager 0x43f360: four colours).
        uint byLevel = Math.Min(dwFlags >> 24, ServerGlobals.Framework2007 ? 3u : 4u);
        lock (s_consoleSync)
        {
            ConsoleColor previous = Console.ForegroundColor;
            Console.ForegroundColor = s_colors[byLevel];
            Console.Write($"[{LevelName(dwFlags)}] {text}\n");
            Console.ForegroundColor = previous;
        }
    }

    /// <summary>FatalLog_AppendLine: "date\ttime\ttext" to &lt;module dir&gt;\YYYY-MM-DD_FatalLog.txt.</summary>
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

    /// <summary>
    /// LogFile_AppendTimestampedLine (2011 framework, AgentServer 0x42b800): "date\ttime\ttext"
    /// appended to the file. False when the text is longer than 0xFFF characters.
    /// </summary>
    public static bool AppendTimestampedLine(string path, string text)
    {
        if (text.Length > 0xFFF)
            return false;
        DateTime now = DateTime.Now;
        AppendLine(path, $"{now:yyyy-MM-dd}\t{now:HH:mm:ss}\t{text}");
        return true;
    }

    /// <summary>WriteStartupErrorFile: the text as a line of &lt;module dir&gt;\StartupError_&lt;module&gt;.txt.</summary>
    public static void WriteStartupErrorFile(string module, string text) =>
        AppendLine(Path.Combine(ServerGlobals.ModuleDir, $"StartupError_{module}.txt"), text);

    private static void AppendLine(string file, string line)
    {
        try
        {
            lock (s_fileSync)
            {
                using FileStream stream = new(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                stream.Write(Ansi.Encoding.GetBytes(line + "\r\n"));
            }
        }
        catch (Exception)
        {
        }
    }
}
