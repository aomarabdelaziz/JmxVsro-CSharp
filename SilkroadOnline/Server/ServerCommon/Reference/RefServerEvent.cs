using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// A _RefServerEvent row (RefServerEvent, 92 bytes, InitMembers 0x4a6a80; slot 0x60). Column
/// names are not known.
/// </summary>
public sealed class RefServerEvent
{
    /// <summary>Service (+0).</summary>
    public byte Service { get; internal set; }
    /// <summary>ID (+4): the key.</summary>
    public uint ID { get; internal set; }
    /// <summary>b08 (+8).</summary>
    public byte B08 { get; internal set; }
    /// <summary>dw0C (+C).</summary>
    public uint Dw0C { get; internal set; }
    /// <summary>str10 (+10).</summary>
    public string Str10 { get; internal set; } = string.Empty;
    /// <summary>tsBegin (+2C).</summary>
    public DBTimestamp Begin { get; internal set; }
    /// <summary>tsEnd (+3C): the row is kept when this local time is not past.</summary>
    public DBTimestamp End { get; internal set; }
    /// <summary>b4C (+4C).</summary>
    public byte B4C { get; internal set; }
    /// <summary>b4D (+4D).</summary>
    public byte B4D { get; internal set; }
    /// <summary>w4E (+4E).</summary>
    public ushort W4E { get; internal set; }
    /// <summary>b50 (+50), after a column that is read and dropped.</summary>
    public byte B50 { get; internal set; }
    /// <summary>dw54 (+54).</summary>
    public uint Dw54 { get; internal set; }
    /// <summary>b58 (+58).</summary>
    public byte B58 { get; internal set; }

    /// <summary>
    /// RefServerEvent::Read (0x498c70): false out of service or when the end time is past
    /// (Util_SystemTimeDiffSeconds(tsEnd, now) &gt; 0, local times).
    /// </summary>
    internal bool Read(ref RefRowReader row, DateTime now)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return false;
        ID = row.ReadUInt32();
        B08 = row.ReadByte();
        Dw0C = row.ReadUInt32();
        Str10 = row.ReadString();
        Begin = row.ReadTimestamp();
        End = row.ReadTimestamp();
        B4C = row.ReadByte();
        B4D = row.ReadByte();
        W4E = row.ReadUInt16();
        row.Skip();
        B50 = row.ReadByte();
        Dw54 = row.ReadUInt32();
        B58 = row.ReadByte();
        return RefTime.DiffSeconds(End, now) <= 0;
    }
}

/// <summary>
/// A _RefServerEventReward row (RefServerEventReward, 24 bytes, vftable 0x78d284; slot 0x61). The
/// type decides the class: <see cref="RefServerEventRewardExpUpForPlayers"/> (1), this class (2),
/// <see cref="RefServerEventRewardSpawnMonster"/> (3); slots 0x62 / 0x63 read the derived columns.
/// </summary>
public class RefServerEventReward
{
    /// <summary>TYPE_EXP_UP_FOR_PLAYERS.</summary>
    public const byte TypeExpUpForPlayers = 1;
    /// <summary>TYPE_PLAIN.</summary>
    public const byte TypePlain = 2;
    /// <summary>TYPE_SPAWN_MONSTER.</summary>
    public const byte TypeSpawnMonster = 3;

    /// <summary>Service (+4).</summary>
    public byte Service { get; internal set; }
    /// <summary>ID (+8): the key of the reward map.</summary>
    public uint ID { get; internal set; }
    /// <summary>ServerEventID (+C).</summary>
    public uint ServerEventID { get; internal set; }
    /// <summary>dw10 (+10).</summary>
    public uint Dw10 { get; internal set; }
    /// <summary>b14 (+14).</summary>
    public byte B14 { get; internal set; }
    /// <summary>Type (+15): TYPE_*.</summary>
    public byte Type { get; internal set; }
    /// <summary>b16 (+16).</summary>
    public byte B16 { get; internal set; }

    internal RefServerEventReward()
    {
    }

    /// <summary>The copy of the base columns (CopyBase 0x498fe0).</summary>
    private protected RefServerEventReward(RefServerEventReward src)
    {
        Service = src.Service;
        ID = src.ID;
        ServerEventID = src.ServerEventID;
        Dw10 = src.Dw10;
        B14 = src.B14;
        Type = src.Type;
        B16 = src.B16;
    }

    internal RefServerEventReward Copy() => new(this);

    /// <summary>
    /// RefServerEventReward::vf00 (0x498ea0): the base row; false out of service or for an unknown
    /// server event. Called for a detail row (slots 0x62 / 0x63) of a plain reward too, which then
    /// reads the detail columns as a base row (as the original).
    /// </summary>
    internal virtual bool Read(ref RefRowReader row, ReferenceData data)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return false;
        ID = row.ReadUInt32();
        ServerEventID = row.ReadUInt32();
        Dw10 = row.ReadUInt32();
        B14 = row.ReadByte();
        Type = row.ReadByte();
        B16 = row.ReadByte();
        return data.FindServerEvent(ServerEventID) != null;
    }
}

/// <summary>_RefServerEventReward_ExpUPForPlayers (36 bytes, vftable 0x78d28c).</summary>
public sealed class RefServerEventRewardExpUpForPlayers : RefServerEventReward
{
    internal RefServerEventRewardExpUpForPlayers(RefServerEventReward src)
        : base(src)
    {
    }

    /// <summary>dw18 (+18).</summary>
    public uint Dw18 { get; private set; }
    /// <summary>fRate1 (+1C): the first percent / 100, within [0, 1].</summary>
    public float Rate1 { get; private set; }
    /// <summary>fRate2 (+20): the second percent / 100, within [0, 1].</summary>
    public float Rate2 { get; private set; }

    private static float ClampUnit(float f) => f > 1.0f ? 1.0f : f < 0.0f ? 0.0f : f;

    /// <summary>0x499010: false without the first column; the two percentages clamped to [0, 1].</summary>
    internal override bool Read(ref RefRowReader row, ReferenceData data)
    {
        Dw18 = row.ReadUInt32();
        byte bPercent1 = row.ReadByte();
        byte bPercent2 = row.ReadByte();
        if (Dw18 == 0)
            return false;
        Rate1 = ClampUnit((float)(bPercent1 / 100.0));
        Rate2 = ClampUnit((float)(bPercent2 / 100.0));
        return true;
    }
}

/// <summary>_RefServerEventReward_SpawnMonster (40 bytes, vftable 0x78d294).</summary>
public sealed class RefServerEventRewardSpawnMonster : RefServerEventReward
{
    internal RefServerEventRewardSpawnMonster(RefServerEventReward src)
        : base(src)
    {
    }

    /// <summary>w18 (+18): a DWORD column kept as WORD.</summary>
    public ushort W18 { get; private set; }
    /// <summary>vPos.x (+1C): the spawn position.</summary>
    public float PosX { get; private set; }
    /// <summary>vPos.y (+20).</summary>
    public float PosY { get; private set; }
    /// <summary>vPos.z (+24).</summary>
    public float PosZ { get; private set; }

    /// <summary>0x499190: always true.</summary>
    internal override bool Read(ref RefRowReader row, ReferenceData data)
    {
        uint dwValue = row.ReadUInt32();
        PosX = row.ReadSingle();
        PosY = row.ReadSingle();
        PosZ = row.ReadSingle();
        W18 = (ushort)dwValue;
        return true;
    }
}

/// <summary>The local time helpers of the readers.</summary>
internal static class RefTime
{
    /// <summary>
    /// Util_SystemTimeDiffSeconds (0x461240): the seconds from <paramref name="from"/> to
    /// <paramref name="to"/>, both local times (mktime; the fraction is ignored, an invalid date
    /// counts as the earliest time).
    /// </summary>
    public static long DiffSeconds(in DBTimestamp from, DateTime to)
    {
        DateTime tFrom = ToLocal(from);
        DateTime tTo = new(to.Year, to.Month, to.Day, to.Hour, to.Minute, to.Second, DateTimeKind.Local);
        return (long)(tTo - tFrom).TotalSeconds;
    }

    private static DateTime ToLocal(in DBTimestamp ts)
    {
        try
        {
            // mktime normalises the fields; out-of-range fields are added the same way.
            return new DateTime(ts.Year, 1, 1, 0, 0, 0, DateTimeKind.Local)
                .AddMonths(ts.Month - 1).AddDays(ts.Day - 1).AddHours(ts.Hour)
                .AddMinutes(ts.Minute).AddSeconds(ts.Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }
}
