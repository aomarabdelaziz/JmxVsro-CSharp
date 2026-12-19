namespace OpenVSRO.ServerCommon.Guilds;

/// <summary>Constant tables of the guild code (ServerCommon\GuildCommon.cpp).</summary>
public static class GuildConstants
{
    /// <summary>g_adwGuildMemberLimit (dword_781A88): the member limit per guild level 1..5.</summary>
    public static ReadOnlySpan<uint> MemberLimit => [15, 20, 25, 35, 50];

    /// <summary>
    /// g_adwGuildWarVictoryPoint (dword_781AB0): the points that win a guild war, by victory point
    /// index (0: none).
    /// </summary>
    public static ReadOnlySpan<uint> GuildWarVictoryPoint => [0, 5000, 10000, 50000, 100000, 150000, 250000, 300000];
}
