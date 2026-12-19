using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Parties;

/// <summary>A party with its leader (sPartyInfo, ServerCommon\PartyInfo.h; 0x74 bytes, ctor 0x428510).</summary>
public sealed class PartyInfo
{
    /// <summary>sPartyInfo_ctor (0x428510): <see cref="Reset"/>.</summary>
    public PartyInfo()
    {
        Reset();
    }

    /// <summary>+00 m_dwPartyID (the match entry ID of a party matching join).</summary>
    public uint PartyID { get; set; }
    /// <summary>+04 m_dw04.</summary>
    public uint Dw04 { get; set; }
    /// <summary>+08 m_dw08.</summary>
    public uint Dw08 { get; set; }
    /// <summary>+0C m_bSetting (4 after a reset).</summary>
    public byte Setting { get; set; }
    /// <summary>+10 m_Member: the leader.</summary>
    public PartyMemberInfo Member { get; } = new();

    /// <summary>sPartyInfo_Reset (0x428820): setting 4, every value 0, the member cleared (its guild name stays).</summary>
    public void Reset()
    {
        PartyID = 0;
        Dw04 = 0;
        Dw08 = 0;
        Setting = 4;
        Member.Clear();
    }

    /// <summary>sPartyInfo_Write (0x427e00): the three DWORDs, the setting byte and the whole member (mask 0xFF).</summary>
    public void Write(Msg msg)
    {
        msg.WriteUInt32(PartyID);
        msg.WriteUInt32(Dw04);
        msg.WriteUInt32(Dw08);
        msg.WriteByte(Setting);
        Member.Write(msg, PartyMemberFields.All);
    }
}

/// <summary>The party match settings (sPartySetting, 8 bytes).</summary>
public struct PartySetting
{
    /// <summary>+0 m_dw00.</summary>
    public uint Dw00;
    /// <summary>+4 m_b04.</summary>
    public byte B04;
    /// <summary>+5 m_b05.</summary>
    public byte B05;
    /// <summary>+6 m_w06.</summary>
    public ushort W06;

    /// <summary>sPartySetting_Read (0x427d90): DWORD, BYTE, BYTE, WORD.</summary>
    public void Read(Msg msg)
    {
        Dw00 = msg.ReadUInt32();
        B04 = msg.ReadByte();
        B05 = msg.ReadByte();
        W06 = msg.ReadUInt16();
    }
}

/// <summary>
/// The settings of a party matching entry (sPartyMatchEntryData, 0x28 bytes): the base of the
/// shard manager's PartyRegData.
/// </summary>
public class PartyMatchEntryData
{
    /// <summary>+0x00 m_dwID.</summary>
    public uint ID { get; set; }
    /// <summary>+0x04 m_dwPartyID.</summary>
    public uint PartyID { get; set; }
    /// <summary>+0x08 m_byPartyType.</summary>
    public byte PartyType { get; set; }
    /// <summary>+0x09 m_byPurpose.</summary>
    public byte Purpose { get; set; }
    /// <summary>+0x0A m_byMinLevel.</summary>
    public byte MinLevel { get; set; }
    /// <summary>+0x0B m_byMaxLevel.</summary>
    public byte MaxLevel { get; set; }
    /// <summary>+0x0C m_strTitle.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>sub_470E70 (SR_GameServer): ID, party ID, type, purpose, minimum and maximum level, title.</summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt32(ID);
        msg.WriteUInt32(PartyID);
        msg.WriteByte(PartyType);
        msg.WriteByte(Purpose);
        msg.WriteByte(MinLevel);
        msg.WriteByte(MaxLevel);
        msg.WriteString(Title);
    }

    /// <summary>PartyMatchEntry_ReadFromMsg (SR_ShardManager 0x455970): the mirror of <see cref="WriteToMsg"/>.</summary>
    public void ReadFromMsg(Msg msg)
    {
        ID = msg.ReadUInt32();
        PartyID = msg.ReadUInt32();
        PartyType = msg.ReadByte();
        Purpose = msg.ReadByte();
        MinLevel = msg.ReadByte();
        MaxLevel = msg.ReadByte();
        Title = msg.ReadString();
    }
}

/// <summary>Party matching rules shared by the shard manager and the game server.</summary>
public static class PartyMatch
{
    /// <summary>
    /// PartyMatch_IsJoinAllowed (SR_ShardManager 0x44f7f0): whether a request of type
    /// <paramref name="byType"/> may join an entry of purpose <paramref name="byPurpose"/>: types 1
    /// and 3 only purpose 2, type 2 only purpose 3, type 4 any purpose but 2 and 3; another type
    /// asserts and is refused.
    /// </summary>
    public static bool IsJoinAllowed(byte byType, byte byPurpose)
    {
        switch (byType)
        {
            case 1:
            case 3:
                return byPurpose == 2;
            case 2:
                return byPurpose == 3;
            case 4:
                return byPurpose != 2 && byPurpose != 3;
            default:
                ServerCommonDiagnostics.AssertFail("PartyMatch_IsJoinAllowed: type " + byType);
                return false;
        }
    }
}
