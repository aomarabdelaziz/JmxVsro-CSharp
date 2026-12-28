using JmxVsro.BSNet;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Guilds;

// The siege parts of the guild manager (Guild.cpp chunk 86).
public sealed partial class GuildManager
{
    /// <summary>The guild job kind of a change of the gathered SP (0x78F7 kind 53).</summary>
    public const byte JobGatheredSPChange = 53;

    /// <summary>
    /// CGuildManager::SendGatheredSPChange (sub_5C7AA0): an unknown guild 0x4C0D, gathered SP below
    /// the points 0x4C11, a reason of 9 or more 0x4C0B (each asserted); else 0x78F7 {53, guild ID,
    /// value, int points, BYTE reason, BYTE 0} to the shard manager and 1.
    /// </summary>
    /// <remarks>The points are compared as the original does (a negative change of points passes any guild).</remarks>
    public ushort SendGatheredSPChange(int nReason, uint dwGuildID, uint dwValue, int nPoints)
    {
        if (FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::SendGatheredSPChange: guild " + dwGuildID);
            return 0x4C0D;
        }
        if ((guild.Record?.GatheredSP ?? 0) < nPoints)
        {
            Diagnostics.AssertFail("CGuildManager::SendGatheredSPChange: points");
            return 0x4C11;
        }
        if (nReason >= 9)
        {
            Diagnostics.AssertFail("CGuildManager::SendGatheredSPChange: reason " + nReason);
            return 0x4C0B;
        }
        Msg msg = new(GuildOpcodes.JobRequest);
        msg.WriteByte(JobGatheredSPChange);
        msg.WriteUInt32(dwGuildID);
        msg.WriteUInt32(dwValue);
        msg.WriteInt32(nPoints);
        msg.WriteByte(unchecked((byte)nReason));
        msg.WriteByte(0);
        _game.ShardManagerSender(msg);
        return 1;
    }
}
