namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The gate byte of a temple notice (TICK_GATE of the temple gate jobs).</summary>
public static class TempleGates
{
    /// <summary>The temple of Anubis and Isis.</summary>
    public const byte AnubisAndIsis = 0;
    /// <summary>The temple of Haroeris (and Seth).</summary>
    public const byte Haroeris = 1;
    /// <summary>The temple of Selkis and Neith.</summary>
    public const byte SelkisAndNeith = 2;
}

/// <summary>The first byte after the 0x34FE head of a temple gate job.</summary>
public static class TempleNoticeTypes
{
    /// <summary>{1, BYTE gate, BYTE minutes}: the temple opens in some minutes.</summary>
    public const byte Notice = 1;
    /// <summary>{2, per world DWORD ref ID + WORD layer, ...}: the temple is open.</summary>
    public const byte Open = 2;
    /// <summary>{3, per world WORD world + WORD layer, two BYTEs}: the temple is closed.</summary>
    public const byte Close = 3;
}

/// <summary>
/// The fields the temple gate jobs write after the 0x34FE head (ShardTempleGate.h): notices, the
/// opening (the worlds, the winner, this and the next opening) and the closing.
/// </summary>
public static class TempleMessages
{
    /// <summary>The notice of CShardSJ_TempleGateT::OnTick: {1, BYTE gate, BYTE minutes}.</summary>
    public static Msg WriteNotice(Msg msg, byte byGate, byte byMinutes) =>
        msg.WriteByte(TempleNoticeTypes.Notice).WriteByte(byGate).WriteByte(byMinutes);

    /// <summary>WriteOpenedLayer: DWORD reference ID, WORD layer ID.</summary>
    public static Msg WriteOpenedLayer(Msg msg, uint dwRefID, ushort wLayerID) => msg.WriteUInt32(dwRefID).WriteUInt16(wLayerID);

    /// <summary>WriteClosedLayer: WORD world ID, WORD layer ID.</summary>
    public static Msg WriteClosedLayer(Msg msg, ushort wWorldID, ushort wLayerID) => msg.WriteUInt16(wWorldID).WriteUInt16(wLayerID);

    /// <summary>WriteMonthToMinute: month, day, hour and minute of the local time as BYTEs.</summary>
    public static Msg WriteMonthToMinute(Msg msg, DateTime time) =>
        msg.WriteByte((byte)time.Month).WriteByte((byte)time.Day).WriteByte((byte)time.Hour).WriteByte((byte)time.Minute);
}
