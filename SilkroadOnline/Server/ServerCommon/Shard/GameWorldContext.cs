using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ServerCommon.Shard;

/// <summary>
/// The game world position of a user (GameWorldContext, ServerCommon\GameWorldCommon.h; 0x24
/// bytes): world, layer, the navigation place (region and position) and the packed create time of
/// the layer. The shard manager's user context (GameWorldContextEX) derives from it.
/// </summary>
/// <remarks>
/// The navigation place (+08 .. +1F, a NavPlace union in the original) is kept as its named
/// fields: <see cref="Dw08"/>, <see cref="Dw0C"/>, <see cref="RegionID"/>, <see cref="W12"/> and the
/// position.
/// </remarks>
public class GameWorldContext
{
    /// <summary>Inlined in the GameWorldContextEX constructors: world and layer 1, the rest 0.</summary>
    public GameWorldContext()
    {
    }

    /// <summary>+04 m_wWorldID.</summary>
    public ushort WorldID { get; set; } = 1;
    /// <summary>+06 m_wLayerID.</summary>
    public ushort LayerID { get; set; } = 1;
    /// <summary>+08 m_dw08 (navigation place).</summary>
    public uint Dw08 { get; set; }
    /// <summary>+0C m_dw0C (navigation place).</summary>
    public uint Dw0C { get; set; }
    /// <summary>+10 m_wRegionID.</summary>
    public ushort RegionID { get; set; }
    /// <summary>+12 m_w12 (navigation place).</summary>
    public ushort W12 { get; set; }
    /// <summary>+14 m_fX.</summary>
    public float X { get; set; }
    /// <summary>+18 m_fY.</summary>
    public float Y { get; set; }
    /// <summary>+1C m_fZ.</summary>
    public float Z { get; set; }
    /// <summary>+20 m_dwCreateTime: the packed create time of the layer.</summary>
    public uint CreateTime { get; set; }

    /// <summary>
    /// GameWorldContext::vf01 (0x42daa0): world and layer as one DWORD (world in the low WORD),
    /// region (2), X, Y, Z (floats).
    /// </summary>
    public virtual void Write(Msg msg)
    {
        msg.WriteUInt32((uint)(WorldID | (LayerID << 16)));
        msg.WriteUInt16(RegionID);
        msg.WriteUInt32(BitConverter.SingleToUInt32Bits(X));
        msg.WriteUInt32(BitConverter.SingleToUInt32Bits(Y));
        msg.WriteUInt32(BitConverter.SingleToUInt32Bits(Z));
    }

    /// <summary>GameWorldContext::vf02 (0x42da00): the mirror of <see cref="Write"/>.</summary>
    public virtual void Read(Msg msg)
    {
        uint dwWorldLayer = msg.ReadUInt32();
        WorldID = (ushort)dwWorldLayer;
        LayerID = (ushort)(dwWorldLayer >> 16);
        RegionID = msg.ReadUInt16();
        X = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        Y = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        Z = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
    }

    /// <summary>
    /// GameWorldContext_SetFromCharPos (0x4292e0, SR_ShardManager ClientManagerWorld1.cpp): world,
    /// layer, region and position of the character's _CharInstanceWorldData record (the integer
    /// position converted to float) and the layer's opened time packed into
    /// <see cref="CreateTime"/>.
    /// </summary>
    public void SetFromCharPos(CharInstanceGameWorldData pos)
    {
        WorldID = (ushort)pos.WorldID;
        LayerID = (ushort)pos.LayerID;
        RegionID = (ushort)pos.RegionID;
        X = pos.PosX;
        Y = pos.PosY;
        Z = pos.PosZ;
        CreateTime = PackTime(CreateTime, pos.OpenedTime);
    }

    /// <summary>
    /// RefObj_PackTypeID (ServerCommon\ReferenceData.cpp) applied to a TIMESTAMP_STRUCT: year - 16
    /// in bits 0-5, month 6-9, day 10-14, hour 15-19, minute 20-25, second 26-31; the other bits of
    /// <paramref name="dwPacked"/> are kept (there are none).
    /// </summary>
    public static uint PackTime(uint dwPacked, in DBTimestamp time)
    {
        dwPacked = SetBits(dwPacked, (uint)(ushort)time.Year - 16, 0, 0x3F);
        dwPacked = SetBits(dwPacked, time.Month, 6, 0x3C0);
        dwPacked = SetBits(dwPacked, time.Day, 10, 0x7C00);
        dwPacked = SetBits(dwPacked, time.Hour, 15, 0xF8000);
        dwPacked = SetBits(dwPacked, time.Minute, 20, 0x3F00000);
        dwPacked = SetBits(dwPacked, time.Second, 26, 0xFC000000);
        return dwPacked;
    }

    private static uint SetBits(uint dw, uint value, int nShift, uint mask) => (dw & ~mask) | ((value << nShift) & mask);
}
