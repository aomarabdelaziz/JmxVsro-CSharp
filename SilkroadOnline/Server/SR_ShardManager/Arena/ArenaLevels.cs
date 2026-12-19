namespace OpenVSRO.ShardManager.Arena;

/// <summary>
/// An entry of the team building (sArenaLevelEntry, BattleArena.h; FlagWorldEntry, FlagWorld.cpp):
/// the JID (or party / guild ID) and the level; only the low byte of the level counts.
/// </summary>
public readonly record struct ArenaLevelEntry(uint ID, uint Level);

/// <summary>The level helpers of the battle arena and the flag world.</summary>
public static class ArenaLevels
{
    /// <summary>
    /// Arena_GetLevelBracket (0x66aa40): 0 below level 20, then 1 (20-35), 2 (36-50), 3 (51-65),
    /// 4 (66-80), 5 (81-90) and 6 (91 and above).
    /// </summary>
    public static byte GetLevelBracket(byte byLevel)
    {
        if (byLevel <= 19)
            return 0;
        if ((byte)(byLevel - 20) <= 15)
            return 1;
        if ((byte)(byLevel - 36) <= 14)
            return 2;
        if ((byte)(byLevel - 51) <= 14)
            return 3;
        if ((byte)(byLevel - 66) <= 14)
            return 4;
        if ((byte)(byLevel - 81) <= 9)
            return 5;
        if (byLevel >= 91)
            return 6;
        Diagnostics.AssertFail("Arena_GetLevelBracket: level");
        return 0;
    }

    /// <summary>
    /// std::list::sort with SortPred_ByteAt4Less (0x669bf0): the higher level (low byte) first;
    /// stable, like the list sort.
    /// </summary>
    public static void SortByLevelDescending(List<ArenaLevelEntry> entries)
    {
        // Insertion sort: stable and the lists are small.
        for (int i = 1; i < entries.Count; ++i)
        {
            ArenaLevelEntry entry = entries[i];
            int j = i - 1;
            while (j >= 0 && (byte)entries[j].Level < (byte)entry.Level)
            {
                entries[j + 1] = entries[j];
                --j;
            }
            entries[j + 1] = entry;
        }
    }
}
