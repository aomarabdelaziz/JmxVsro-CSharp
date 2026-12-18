namespace OpenVSRO.BSNet;

/// <summary>
/// Receiver of the engine's log lines (BSNET_INIT_PARAM::pfnLog). The high byte of the flags is
/// the level (see <see cref="LogFlags"/>).
/// </summary>
public delegate void NetEngineLogHandler(uint dwFlags, string text);

/// <summary>
/// The flag words of a log line, shared by the engine and the server framework. The high byte is
/// the level: 0 notify, 1 warning, 2 fatal; bit 0 of a fatal line also writes it to the day's
/// fatal log file.
/// </summary>
public static class LogFlags
{
    public const uint Notify = 0x0000000;
    public const uint Warning = 0x1000000;
    public const uint Fatal = 0x2000000;
    public const uint FatalToFile = 0x2000001;
}

/// <summary>The engine's log output: the configured receiver, or the debugger without one.</summary>
public static class NetEngineLog
{
    public static NetEngineLogHandler? Receiver { get; set; }

    public static void Write(uint dwFlags, string text)
    {
        NetEngineLogHandler? receiver = Receiver;
        if (receiver != null)
            receiver(dwFlags, text);
        else
            System.Diagnostics.Debug.WriteLine(text);
    }

    public static void Warning(string text) => Write(LogFlags.Warning, text);
    public static void Fatal(string text) => Write(LogFlags.Fatal, text);
}
