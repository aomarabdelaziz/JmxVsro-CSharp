namespace JmxVsro.GameServer.Social.Guilds;

public sealed partial class Guild
{
    /// <summary>g_anGuildChestSize (Guild.cpp:353): the guild chest slots by guild level.</summary>
    private static readonly int[] s_anChestSize = [0, 0, 30, 60, 90, 120];

    /// <summary>
    /// CGuild::GetChestSize (sub_5C4BA0): the guild chest slots of the guild's level
    /// (g_anGuildChestSize; 0 for a level past the table, which the original reads past its end).
    /// </summary>
    public int GetChestSize()
    {
        int nLevel = LevelChecked;
        return nLevel < s_anChestSize.Length ? s_anChestSize[nLevel] : 0;
    }
}
