using OpenVSRO.ServerFramework;

namespace OpenVSRO.ServerCommon.Util;

/// <summary>
/// The message boxes, asserts and log lines of ServerCommon. The original shows
/// BSMessageBoxPrintf dialogs and BSAssertFail dialogs; the port sends a message box to the
/// console and <see cref="ServerApp.ErrorHandler"/> (like the framework's failure reports) and an
/// assert to <see cref="AssertHandler"/> (ignored when none is set, as in a release build).
/// </summary>
public static class ServerCommonDiagnostics
{
    /// <summary>Receives the text of a message box instead of the console / error handler (tests).</summary>
    public static Action<string>? MessageBoxHandler { get; set; }

    /// <summary>Receives the location / text of a failed assert.</summary>
    public static Action<string>? AssertHandler { get; set; }

    /// <summary>Receives the log lines instead of <see cref="Log.Printf"/> (tests).</summary>
    public static Action<uint, string>? LogHandler { get; set; }

    /// <summary>BSMessageBoxPrintf.</summary>
    public static void MessageBox(string text)
    {
        Action<string>? handler = MessageBoxHandler;
        if (handler != null)
        {
            handler(text);
            return;
        }
        Console.Error.WriteLine(text);
        ServerApp.ErrorHandler?.Invoke(text);
    }

    /// <summary>BSAssertFail.</summary>
    public static void AssertFail(string where) => AssertHandler?.Invoke(where);

    /// <summary>LogPrintf of the server (<see cref="LogFlags"/>: 0 notify, 0x1000000 warning, 0x2000000 fatal).</summary>
    public static void LogPrintf(uint dwFlags, string text)
    {
        Action<uint, string>? handler = LogHandler;
        if (handler != null)
            handler(dwFlags, text);
        else
            Log.Printf(dwFlags, text);
    }
}
