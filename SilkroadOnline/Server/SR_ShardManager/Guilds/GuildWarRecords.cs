using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Shard;

namespace OpenVSRO.ShardManager.Guilds;

/// <summary>
/// The shard manager's part of the guild war record (CInstanceGuildWar::Update 0x435a10 and the
/// time helpers of Guild.cpp). The wire form is <see cref="Protocol.GuildMessages.WriteGuildWar"/>.
/// </summary>
public static class GuildWarRecords
{
    /// <summary>A duration from this value on has no end time.</summary>
    public const uint NoEndDuration = 0x7FFFFFFF;

    /// <summary>The end time is set (one of its fields is not 0).</summary>
    public static bool HasEndTime(in DBTimestamp end) =>
        end.Year != 0 || end.Month != 0 || end.Day != 0 || end.Hour != 0 || end.Minute != 0 || end.Second != 0;

    /// <summary>The WarEndTime packed with RefObj_PackTypeID, 0 for an all-zero time (CInstanceGuildWar::WriteToMsg).</summary>
    public static uint PackEndTime(InstanceGuildWar war)
    {
        DBTimestamp end = war.WarEndTime;
        return HasEndTime(end) ? GameWorldContext.PackTime(0, end) : 0;
    }

    /// <summary>
    /// The span of a packed war duration (the CTimeSpan of CInstanceGuildWar::Update): days bits
    /// 15-19, hours 10-14, minutes 20-25, seconds 26-31.
    /// </summary>
    public static TimeSpan DurationToSpan(uint dwDuration) =>
        new((int)((dwDuration >> 15) & 0x1F), (int)((dwDuration >> 10) & 0x1F), (int)((dwDuration >> 20) & 0x3F),
            (int)(dwDuration >> 26));

    /// <summary>
    /// CInstanceGuildWar::Update (0x435a10): the victory point index and twice the lodged gold
    /// (group 2), the end time now + the duration (all 0 for a duration from 0x7FFFFFFF on; a plain
    /// member write), both guilds and no points (group 3), Data1 / Data2 0 (group 4).
    /// </summary>
    public static void Update(InstanceGuildWar war, uint dwGuild1, in GuildWarRequest request, uint dwGuild2, DateTime now)
    {
        war.VictoryPointIndex = request.VictoryPointIndex;
        war.LodgedGold = (int)(2 * request.LodgedGold);
        if (request.Duration >= NoEndDuration)
        {
            war.StoreWarEndTime(default);
        }
        else
        {
            DateTime end = now + DurationToSpan(request.Duration);
            war.StoreWarEndTime(new DBTimestamp((short)end.Year, (ushort)end.Month, (ushort)end.Day, (ushort)end.Hour,
                                                (ushort)end.Minute, (ushort)end.Second, war.WarEndTime.Fraction));
        }
        war.SetGuild(0, (int)dwGuild1);
        war.SetGuild(1, (int)dwGuild2);
        war.SetPointGain(0, 0);
        war.SetPointGain(1, 0);
        war.Data1 = 0;
        war.Data2 = 0;
    }
}
