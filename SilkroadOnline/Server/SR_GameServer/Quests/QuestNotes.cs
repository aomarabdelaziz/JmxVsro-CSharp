using System.Collections.Concurrent;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests;

/// <summary>The "Not ported yet" notes of the quest system: each text is logged once per process.</summary>
internal static class QuestNotes
{
    private static readonly ConcurrentDictionary<string, byte> s_noted = new(StringComparer.Ordinal);

    /// <summary>Logs "Not ported yet: <paramref name="what"/>" the first time it is noted.</summary>
    public static void NotPorted(string what)
    {
        if (s_noted.TryAdd(what, 0))
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + what);
    }
}
