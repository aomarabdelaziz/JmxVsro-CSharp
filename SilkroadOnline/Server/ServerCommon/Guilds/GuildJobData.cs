using OpenVSRO.BSNet;

namespace OpenVSRO.ServerCommon.Guilds;

/// <summary>The data of a guild war request (sGuildJobData, 0x0C bytes): trs_guild_job of the shard manager.</summary>
public struct GuildJobData
{
    /// <summary>+0 m_b00.</summary>
    public byte B00;
    /// <summary>+1 m_b01.</summary>
    public byte B01;
    /// <summary>+4 m_dw04.</summary>
    public uint Dw04;
    /// <summary>+8 m_dw08.</summary>
    public uint Dw08;

    /// <summary>sGuildJobData_Write (SR_ShardManager 0x427e60): BYTE +0, DWORD +4, BYTE +1, DWORD +8.</summary>
    public readonly void Write(Msg msg)
    {
        msg.WriteByte(B00);
        msg.WriteUInt32(Dw04);
        msg.WriteByte(B01);
        msg.WriteUInt32(Dw08);
    }
}

/// <summary>The guild war request of a player (GUILD_WAR_REQUEST, 12 bytes).</summary>
public struct GuildWarRequest
{
    /// <summary>+0 b00.</summary>
    public byte B00;
    /// <summary>+1 bVictoryPointIndex (<see cref="GuildConstants.GuildWarVictoryPoint"/>).</summary>
    public byte VictoryPointIndex;
    /// <summary>+4 dwDuration: packed (hours 10-14, days 15-19, minutes 20-25, seconds 26-31); 0x7FFFFFFF and above: no end.</summary>
    public uint Duration;
    /// <summary>+8 dwLodgedGold: half of the stake.</summary>
    public uint LodgedGold;

    /// <summary>GuildWarRequest_ReadFromMsg (SR_ShardManager 0x43f5a0): BYTE, DWORD duration, BYTE victory point index, DWORD gold.</summary>
    public static GuildWarRequest ReadFromMsg(Msg msg)
    {
        GuildWarRequest request;
        request.B00 = msg.ReadByte();
        request.Duration = msg.ReadUInt32();
        request.VictoryPointIndex = msg.ReadByte();
        request.LodgedGold = msg.ReadUInt32();
        return request;
    }
}
