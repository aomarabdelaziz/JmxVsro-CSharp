using OpenVSRO.BSNet;

namespace OpenVSRO.ServerCommon.Shard;

/// <summary>
/// The parameters of a game world layer (instance) the shard manager opens (sGameWorldCreateParam,
/// ServerCommon\GameWorldCommon.h; 44 bytes, ctor 0x41ada0): read from the request of a game
/// server (0x7C14) or of a schedule job and kept by the layer.
/// </summary>
public sealed class GameWorldCreateParam
{
    /// <summary>+0 m_dw0.</summary>
    public uint Dw0 { get; set; }
    /// <summary>+4 m_b4 (1).</summary>
    public byte B4 { get; set; } = 1;
    /// <summary>+8 m_dw8.</summary>
    public uint Dw8 { get; set; }
    /// <summary>+C m_b12.</summary>
    public byte B12 { get; set; }
    /// <summary>+D m_b13.</summary>
    public byte B13 { get; set; }
    /// <summary>+10 m_dwDuration: ms until the layer closes.</summary>
    public uint Duration { get; set; }
    /// <summary>+14 m_dwEmptyRemainTime: ms an empty layer stays open.</summary>
    public uint EmptyRemainTime { get; set; }
    /// <summary>+18 m_b24: not sent.</summary>
    public byte B24 { get; set; }
    /// <summary>+1C m_vecParam.</summary>
    public List<uint> Params { get; } = [];

    /// <summary>0x65ba00: replaces every field of <paramref name="dest"/>, the parameter list included (an empty one on layer reuse).</summary>
    public void CopyTo(GameWorldCreateParam dest)
    {
        dest.Dw0 = Dw0;
        dest.B4 = B4;
        dest.Dw8 = Dw8;
        dest.B12 = B12;
        dest.B13 = B13;
        dest.Duration = Duration;
        dest.EmptyRemainTime = EmptyRemainTime;
        dest.B24 = B24;
        if (!ReferenceEquals(dest, this))
        {
            dest.Params.Clear();
            dest.Params.AddRange(Params);
        }
    }

    /// <summary>
    /// sGameWorldCreateParam::ReadFromMsg (0x65d620): DWORD, BYTE, DWORD, BYTE, BYTE, duration,
    /// empty remain time, the WORD count of the parameters and the DWORD parameters.
    /// </summary>
    public void ReadFromMsg(Msg msg)
    {
        Dw0 = msg.ReadUInt32();
        B4 = msg.ReadByte();
        Dw8 = msg.ReadUInt32();
        B12 = msg.ReadByte();
        B13 = msg.ReadByte();
        Duration = msg.ReadUInt32();
        EmptyRemainTime = msg.ReadUInt32();
        ushort wCount = msg.ReadUInt16();
        Params.Clear();
        for (int i = 0; i < wCount; ++i)
            Params.Add(msg.ReadUInt32());
    }

    /// <summary>sGameWorldCreateParam::WriteToMsg (0x65b120): the mirror of <see cref="ReadFromMsg"/> (the count is the low WORD of the list size).</summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt32(Dw0);
        msg.WriteByte(B4);
        msg.WriteUInt32(Dw8);
        msg.WriteByte(B12);
        msg.WriteByte(B13);
        msg.WriteUInt32(Duration);
        msg.WriteUInt32(EmptyRemainTime);
        ushort wCount = (ushort)Params.Count;
        msg.WriteUInt16(wCount);
        for (int i = 0; i < wCount; ++i)
            msg.WriteUInt32(Params[i]);
    }
}
