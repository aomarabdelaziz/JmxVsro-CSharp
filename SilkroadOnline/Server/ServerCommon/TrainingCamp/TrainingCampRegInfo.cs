using OpenVSRO.BSNet;

namespace OpenVSRO.ServerCommon.TrainingCamp;

/// <summary>
/// The registration data of a recruit board entry (TrainingCampRegInfo, 0x28 bytes): the base of
/// the shard manager's TrainingCampRegData (ctor 0x45d630).
/// </summary>
public class TrainingCampRegInfo
{
    /// <summary>+00 m_dwID.</summary>
    public uint ID { get; set; }
    /// <summary>+04 m_dw04.</summary>
    public uint Dw04 { get; set; }
    /// <summary>+08 m_byFlags: 1 trainees wanted, 2 mentors wanted.</summary>
    public byte Flags { get; set; }
    /// <summary>+0C m_strText.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>0x45d4c0: ID, DWORD, flags, text.</summary>
    public void ReadFromMsg(Msg msg)
    {
        ID = msg.ReadUInt32();
        Dw04 = msg.ReadUInt32();
        Flags = msg.ReadByte();
        Text = msg.ReadString();
    }

    /// <summary>0x45d5d0: the mirror of <see cref="ReadFromMsg"/>.</summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt32(ID);
        msg.WriteUInt32(Dw04);
        msg.WriteByte(Flags);
        msg.WriteString(Text);
    }
}
