namespace OpenVSRO.BSNet;

// Receiver of the engine's log lines (BSNET_INIT_PARAM::pfnLog): the high byte of the flags is
// the level (0 notify, 1 warning, 2 fatal; 0x2000001 also goes to the fatal log file).
public delegate void NetEngineLogHandler(uint dwFlags, string text);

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
}
