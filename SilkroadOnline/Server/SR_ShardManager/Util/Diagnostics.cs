using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ShardManager;

/// <summary>
/// BSAssertFail and BSMessageBoxPrintf of the shard manager: the same receivers as ServerCommon
/// (<see cref="ServerCommonDiagnostics"/>; an assert is ignored without a handler, as in a release
/// build).
/// </summary>
internal static class Diagnostics
{
    /// <summary>BSAssertFail.</summary>
    public static void AssertFail(string where) => ServerCommonDiagnostics.AssertFail(where);

    /// <summary>BSMessageBoxPrintf.</summary>
    public static void MessageBox(string text) => ServerCommonDiagnostics.MessageBox(text);
}
