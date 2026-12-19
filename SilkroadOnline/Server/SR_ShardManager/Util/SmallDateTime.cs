namespace OpenVSRO.ShardManager.Util;

/// <summary>GetLocalTimeAsSmallDateTime (BSLib\Util\DateTimeUtil.cpp): the local time as days since 1900 (high WORD) and minute of the day (low WORD).</summary>
public static class SmallDateTime
{
    /// <summary>The local time now.</summary>
    public static uint Now() => From(DateTime.Now);

    /// <summary>The packing of a local time.</summary>
    public static uint From(DateTime local)
    {
        long nMinutes = (long)(local - new DateTime(1900, 1, 1)).TotalMinutes;
        uint dwMinutes = (uint)nMinutes;
        uint dwDays = dwMinutes / 1440;
        uint dwMinuteOfDay = dwMinutes - dwDays * 1440;
        return ((uint)(ushort)dwDays << 16) | (ushort)dwMinuteOfDay;
    }
}
