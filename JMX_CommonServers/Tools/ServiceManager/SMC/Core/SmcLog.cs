namespace OpenVSRO.SMC.Core;

// Log of the console. The frame window shows the lines in its log list; a line may carry colour
// codes "^<digit>". The severity is the high byte of the flags.
public static class SmcLog
{
    public const uint Notify = 0x0000000;
    public const uint Warning = 0x1000000;
    public const uint Fatal = 0x2000000;

    // The receiver (the frame window's PostLog); may be called from any thread.
    public static Action<uint, string>? Receiver { get; set; }

    public static void Write(uint dwFlags, string text)
    {
        if (text.Length > 1023)
            text = text[..1023];
        Receiver?.Invoke(dwFlags, text);
    }
}
