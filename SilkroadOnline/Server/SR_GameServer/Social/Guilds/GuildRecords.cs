using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// The game server's readers and writers of the guild records the shard manager's messages
/// carry (Guild.cpp "The readers", GuildMgrCommon.cpp's CInstanceGPHistory::WriteToMsgShort) and
/// the packed local time of the guild wars (PackedDateTime.h).
/// </summary>
public static class GuildRecords
{
    /// <summary>
    /// CInstanceGuild::ReadFromMsg (sub_5CFC20): by <paramref name="byMask"/>: 1 ID, 2 name, 4
    /// level, 8 gathered SP, 0x10 the master's comment title and text, 0x20 CurCrestRev, 0x40 the
    /// mercenary attributes.
    /// </summary>
    public static void ReadGuild(InstanceGuild record, byte byMask, Msg msg)
    {
        if ((byMask & 0x01) != 0)
            record.ID = msg.ReadInt32();
        if ((byMask & 0x02) != 0)
            record.Name = msg.ReadString();
        if ((byMask & 0x04) != 0)
            record.Lvl = msg.ReadByte();
        if ((byMask & 0x08) != 0)
            record.GatheredSP = msg.ReadInt32();
        if ((byMask & 0x10) != 0)
        {
            record.MasterCommentTitle = msg.ReadString();
            record.MasterComment = msg.ReadString();
        }
        if ((byMask & 0x20) != 0)
            record.CurCrestRev = msg.ReadInt32();
        if ((byMask & 0x40) != 0)
            record.MercenaryAttr = msg.ReadByte();
    }

    /// <summary>
    /// CInstanceGuildMember::ReadFromMsg (sub_5CF940): CharID, name, class, level, GP donation,
    /// permission, contribution, war kills, war deaths, nickname, RefObjID, siege authority.
    /// </summary>
    public static void ReadMember(InstanceGuildMember record, Msg msg)
    {
        record.CharID = msg.ReadInt32();
        record.CharName = msg.ReadString();
        record.MemberClass = msg.ReadByte();
        record.CharLevel = msg.ReadByte();
        record.GP_Donation = msg.ReadInt32();
        record.Permission = msg.ReadInt32();
        record.Contribution = msg.ReadInt32();
        record.GuildWarKill = msg.ReadInt32();
        record.GuildWarKilled = msg.ReadInt32();
        record.Nickname = msg.ReadString();
        record.RefObjID = msg.ReadInt32();
        record.SiegeAuthority = msg.ReadByte();
    }

    /// <summary>
    /// CInstanceGPHistory::ReadFromMsg (sub_5CF600): ID, guild ID, the 32-bit time (its local time
    /// parts, fraction 0), name, GP, reason.
    /// </summary>
    public static void ReadGPHistory(InstanceGPHistory record, Msg msg)
    {
        record.ID = msg.ReadInt32();
        record.GuildID = msg.ReadInt32();
        int nTime = msg.ReadInt32();
        record.CharName = msg.ReadString();
        record.UsedGP = msg.ReadInt32();
        record.Reason = msg.ReadByte();
        record.UsedTime = InstanceRecordUtil.LocalTimestamp(nTime);
    }

    /// <summary>
    /// CInstanceGuildWar::ReadFromMsg (sub_5CF7D0): ID, the packed end time, victory point index,
    /// lodged gold, both guilds, both point gains. A packed end of 0 is the zero timestamp.
    /// </summary>
    public static void ReadWar(InstanceGuildWar war, Msg msg)
    {
        war.ID = msg.ReadInt32();
        uint dwPackedEnd = msg.ReadUInt32();
        war.VictoryPointIndex = msg.ReadByte();
        war.LodgedGold = msg.ReadInt32();
        war.SetGuild(0, msg.ReadInt32());
        war.SetGuild(1, msg.ReadInt32());
        war.SetPointGain(0, msg.ReadInt32());
        war.SetPointGain(1, msg.ReadInt32());
        war.WarEndTime = dwPackedEnd != 0 ? PackedToTimestamp(dwPackedEnd) : default;
    }

    /// <summary>
    /// CInstanceGuildWar::WriteToMsg (sub_5CFD30): ID, the seconds left, the victory point index
    /// (BYTE), the lodged gold, both guilds, both point gains.
    /// </summary>
    public static void WriteWar(InstanceGuildWar war, Msg msg, int nSecondsLeft)
    {
        msg.WriteInt32(war.ID).WriteInt32(nSecondsLeft).WriteByte(war.VictoryPointIndex).WriteInt32(war.LodgedGold);
        msg.WriteInt32(war.GetGuild(0)).WriteInt32(war.GetGuild(1)).WriteInt32(war.GetPointGain(0)).WriteInt32(war.GetPointGain(1));
    }

    /// <summary>
    /// CInstanceGPHistory::WriteToMsgShort (sub_5D6090): the 32-bit local time, name, GP, reason
    /// (CGuildCommon::WriteGPHistoryList's entries).
    /// </summary>
    public static void WriteGPHistoryShort(InstanceGPHistory record, Msg msg)
    {
        msg.WriteInt32(InstanceRecordUtil.MkTime32(record.UsedTime));
        msg.WriteString(record.CharName);
        msg.WriteInt32(record.UsedGP);
        msg.WriteByte(record.Reason);
    }

    /// <summary>PackedDateTime_ToTimestamp (sub_5CF8E0): year (&amp;0x3F) + 2000, month, day, hour, minute, second; fraction 0.</summary>
    public static DBTimestamp PackedToTimestamp(uint dwPacked) => new(
        (short)((dwPacked & 0x3F) + 2000), (ushort)((dwPacked >> 6) & 0xF), (ushort)((dwPacked >> 10) & 0x1F),
        (ushort)((dwPacked >> 15) & 0x1F), (ushort)((dwPacked >> 20) & 0x3F), (ushort)(dwPacked >> 26), 0);

    /// <summary>
    /// The seconds from the packed local time <paramref name="dwPackedNow"/> to the timestamp
    /// (CDateTime(end) - PackedDateTime_ToDateTime(now)). A date the calendar does not have counts
    /// as 0 seconds (the original's CDateTime normalises it; not reached with real times).
    /// </summary>
    public static int SecondsUntil(in DBTimestamp end, uint dwPackedNow) =>
        SecondsUntil(end, ToDateTime(PackedToTimestamp(dwPackedNow)));

    /// <summary>The seconds from <paramref name="now"/> to the timestamp (a date the calendar does not have: 0).</summary>
    public static int SecondsUntil(in DBTimestamp end, DateTime? now)
    {
        DateTime? dtEnd = ToDateTime(end);
        if (dtEnd == null || now == null)
            return 0;
        double fSeconds = (dtEnd.Value - now.Value).TotalSeconds;
        return fSeconds > int.MaxValue ? int.MaxValue : fSeconds < int.MinValue ? int.MinValue : (int)fSeconds;
    }

    private static DateTime? ToDateTime(in DBTimestamp t)
    {
        try
        {
            return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, t.Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>The timestamp is all zero to the second (the "no end" of a guild war).</summary>
    public static bool IsZero(in DBTimestamp t) =>
        t.Year == 0 && t.Month == 0 && t.Day == 0 && t.Hour == 0 && t.Minute == 0 && t.Second == 0;
}
