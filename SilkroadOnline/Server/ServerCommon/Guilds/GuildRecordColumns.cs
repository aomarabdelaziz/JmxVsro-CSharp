using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ServerCommon.Guilds;

/// <summary>The array columns of the guild records (Ally[8] of _ALLIEDCLANS, Guild[2] of _GUILDWAR) by index.</summary>
internal static class GuildRecordColumns
{
    /// <summary>Ally[nIndex] (Ally1..Ally8).</summary>
    public static int GetAlly(InstanceAlliedClan record, int nIndex) => record.GetAlly(nIndex);

    /// <summary>Guild[nIndex] (Guild1 / Guild2).</summary>
    public static int GetWarGuild(InstanceGuildWar war, int nIndex) => war.GetGuild(nIndex);
}
