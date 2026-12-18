using System.Globalization;

namespace OpenVSRO.Certification;

public enum LogLevel
{
    Trace,
    Debug,
    Info,
    Warn,
    Error,
    Fatal,
}

public sealed record LogEntry(long Seq, DateTime Time, string Logger, LogLevel Level, string Message);

// Logging in the layout of the NLog.config shipped with Replace.Certification:
//  * console, every level: "HH:mm:ss   <logger, 16 chars>  <level, 5 chars>   <message>", coloured like
//    NLog's default ColoredConsole row rules;
//  * file, Warn and above: <base dir>\logs\<logger>_<yyyy-MM-dd>.log, tab separated time, level, message
//    (NLog CsvLayout with automatic quoting).
// The portal reads the same lines through Written and Snapshot.
public static class Log
{
    public const int KeptEntries = 5000;

    private static readonly object s_sync = new();
    private static readonly LogEntry?[] s_ring = new LogEntry?[KeptEntries];
    private static long s_seq;

    // Folder the "logs" folder is created in (NLog ${basedir}); null writes no files.
    public static string? BaseDirectory { get; set; }
    public static LogLevel FileLevel { get; set; } = LogLevel.Warn;
    public static bool ConsoleEnabled { get; set; }
    public static LogLevel ConsoleLevel { get; set; } = LogLevel.Trace;

    // Raised for every entry, in order, on the thread that logs. Handlers must be quick.
    public static event Action<LogEntry>? Written;

    public static void Trace(string logger, string message) => Write(logger, LogLevel.Trace, message);
    public static void Debug(string logger, string message) => Write(logger, LogLevel.Debug, message);
    public static void Info(string logger, string message) => Write(logger, LogLevel.Info, message);
    public static void Warn(string logger, string message) => Write(logger, LogLevel.Warn, message);
    public static void Error(string logger, string message) => Write(logger, LogLevel.Error, message);
    public static void Fatal(string logger, string message) => Write(logger, LogLevel.Fatal, message);

    public static void Write(string logger, LogLevel level, string message)
    {
        DateTime now = DateTime.Now;
        lock (s_sync)
        {
            LogEntry entry = new(++s_seq, now, logger, level, message);
            s_ring[entry.Seq % KeptEntries] = entry;
            if (ConsoleEnabled && level >= ConsoleLevel)
                WriteConsole(entry);
            if (BaseDirectory != null && level >= FileLevel)
                WriteFile(entry);
            Written?.Invoke(entry);
        }
    }

    // The kept entries, oldest first.
    public static List<LogEntry> Snapshot()
    {
        lock (s_sync)
        {
            List<LogEntry> list = new(KeptEntries);
            long first = Math.Max(1, s_seq - KeptEntries + 1);
            for (long n = first; n <= s_seq; ++n)
            {
                if (s_ring[n % KeptEntries] is { } e)
                    list.Add(e);
            }
            return list;
        }
    }

    public static string LevelName(LogLevel level) => level.ToString();

    // Console line without colours.
    public static string FormatConsoleLine(string time, string name, LogLevel level, string message)
    {
        string padded = name.Length > 16 ? name[..16] : name.PadRight(16);
        return $"{time}   {padded}  {LevelName(level),-5}   {message}";
    }

    // Quotes a CSV column the way NLog's CsvLayout (quoting Auto) does: only when it holds the
    // delimiter, a quote or a line break.
    public static string CsvColumn(string text)
    {
        if (text.Contains('\t') || text.Contains('"') || text.Contains('\n') || text.Contains('\r'))
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        return text;
    }

    private static void WriteConsole(LogEntry e)
    {
        string line = FormatConsoleLine(e.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture), e.Logger, e.Level, e.Message);
        try
        {
            // NLog default row highlighting.
            (ConsoleColor fg, ConsoleColor? bg) = e.Level switch
            {
                LogLevel.Trace => (ConsoleColor.DarkGray, (ConsoleColor?)null),
                LogLevel.Debug => (ConsoleColor.Gray, null),
                LogLevel.Info => (ConsoleColor.White, null),
                LogLevel.Warn => (ConsoleColor.Magenta, null),
                LogLevel.Error => (ConsoleColor.Yellow, null),
                _ => (ConsoleColor.Red, ConsoleColor.White),
            };
            Console.ForegroundColor = fg;
            if (bg is { } b)
                Console.BackgroundColor = b;
            Console.Out.WriteLine(line);
            Console.ResetColor();
        }
        catch (IOException)
        {
        }
    }

    private static void WriteFile(LogEntry e)
    {
        try
        {
            string dir = System.IO.Path.Combine(BaseDirectory!, "logs");
            Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, $"{e.Logger}_{e.Time:yyyy-MM-dd}.log");
            File.AppendAllText(path,
                $"{e.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}\t{LevelName(e.Level)}\t{CsvColumn(e.Message)}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
