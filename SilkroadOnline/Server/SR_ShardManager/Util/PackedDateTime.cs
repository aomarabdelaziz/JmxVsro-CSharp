namespace OpenVSRO.ShardManager.Util;

/// <summary>
/// The local time packed into a DWORD (PackedDateTime.cpp: guild wars, memos, game world
/// layers): the low byte of the year - 16 (6 bits), month &lt;&lt; 6, day &lt;&lt; 10, hour &lt;&lt; 15,
/// minute &lt;&lt; 20, second &lt;&lt; 26.
/// </summary>
public static class PackedDateTime
{
    private static readonly int[] s_shift = [0, 6, 10, 15, 20];
    private static readonly uint[] s_mask = [0x3F, 0xF, 0x1F, 0x1F, 0x3F];

    /// <summary>PackedDateTime_GetLocal (0x43f8c0): the local time now.</summary>
    public static uint GetLocal() => Pack(DateTime.Now);

    /// <summary>The packing of PackedDateTime_GetLocal for a given time.</summary>
    public static uint Pack(DateTime t)
    {
        uint year = (uint)(byte)((byte)t.Year - 16) & 0x3F;
        uint rest = ((uint)t.Month & 0xF)
                    | (16 * (((uint)t.Day & 0x1F)
                             | (32 * (((uint)t.Hour & 0x1F)
                                      | (32 * (((uint)t.Second << 6) | ((uint)t.Minute & 0x3F)))))));
        return year | (rest << 6);
    }

    /// <summary>
    /// PackedDateTime_Compare (0x43f830): field by field from the year on; -1 when the left time
    /// is later, 1 when it is earlier, 0 when equal.
    /// </summary>
    public static int Compare(uint dwLeft, uint dwRight)
    {
        if (dwLeft == dwRight)
            return 0;
        for (int i = 0; i < 5; ++i)
        {
            uint l = (dwLeft >> s_shift[i]) & s_mask[i];
            uint r = (dwRight >> s_shift[i]) & s_mask[i];
            if (l > r)
                return -1;
            if (l < r)
                return 1;
        }
        if ((dwLeft >> 26) > (dwRight >> 26))
            return -1;
        return (dwLeft >> 26) < (dwRight >> 26) ? 1 : 0;
    }
}
