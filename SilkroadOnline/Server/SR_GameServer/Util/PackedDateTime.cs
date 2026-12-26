namespace JmxVsro.GameServer.Util;

/// <summary>
/// The packed date and time of the game server (PackedDateTime_GetLocal, sub_4F9320; the same
/// arithmetic as the shard manager's 0x43F8C0): from bit 0, year - 2016 (6 bits), month (4),
/// day (5), hour (5), minute (6), second (6).
/// </summary>
public static class PackedDateTime
{
    /// <summary>The packed value of <paramref name="time"/> (a local time).</summary>
    public static uint Pack(DateTime time)
    {
        uint dwYear = unchecked((uint)(byte)time.Year - 16) & 0x3F;
        uint dwMonth = (uint)time.Month & 0xF;
        uint dwDay = (uint)time.Day & 0x1F;
        uint dwHour = (uint)time.Hour & 0x1F;
        uint dwMinute = (uint)time.Minute & 0x3F;
        uint dwSecond = (uint)time.Second;
        return dwYear
             | ((dwMonth
                 | (16 * (dwDay
                          | (32 * (dwHour
                                   | (32 * ((dwSecond << 6) | dwMinute))))))) << 6);
    }
}
