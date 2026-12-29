using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Util;

/// <summary>
/// BSAssertFail, BSMessageBoxPrintf and LogPrintf of the game server: the receivers of ServerCommon
/// (<see cref="ServerCommonDiagnostics"/>), so the tests catch them the same way.
/// </summary>
internal static class Diagnostics
{
    /// <summary>BSAssertFail.</summary>
    public static void AssertFail(string where) => ServerCommonDiagnostics.AssertFail(where);

    /// <summary>BSMessageBoxPrintf.</summary>
    public static void MessageBox(string text) => ServerCommonDiagnostics.MessageBox(text);

    /// <summary>LogPrintf.</summary>
    public static void Log(uint dwFlags, string text) => ServerCommonDiagnostics.LogPrintf(dwFlags, text);
}
