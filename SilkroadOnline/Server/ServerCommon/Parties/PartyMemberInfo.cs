using OpenVSRO.BSNet;

namespace OpenVSRO.ServerCommon.Parties;

/// <summary>The parts of a <see cref="PartyMemberInfo"/> that are read and written (its field mask, PARTY_MEMBER_*).</summary>
[Flags]
public enum PartyMemberFields : byte
{
    /// <summary>Nothing.</summary>
    None = 0,
    /// <summary>0x01: name and RefObjID.</summary>
    Name = 0x01,
    /// <summary>0x02: level.</summary>
    Level = 0x02,
    /// <summary>0x04: HP / MP.</summary>
    HPMP = 0x04,
    /// <summary>0x08: the two masteries.</summary>
    Mastery = 0x08,
    /// <summary>0x10: ID.</summary>
    ID = 0x10,
    /// <summary>0x20: position and angle.</summary>
    Position = 0x20,
    /// <summary>0x40: guild name.</summary>
    Guild = 0x40,
    /// <summary>0x80: the party type at +41.</summary>
    PartyType = 0x80,
    /// <summary>0xFF: everything.</summary>
    All = 0xFF,
}

/// <summary>
/// One party member (sPartyMemberInfo, ServerCommon\PartyInfo.h; 0x64 bytes, ctor 0x428470)
/// exchanged between the shard manager and the game servers.
/// </summary>
public sealed class PartyMemberInfo
{
    /// <summary>+00 m_dwID (mask 0x10).</summary>
    public uint ID { get; set; }
    /// <summary>+04 m_strName (mask 0x01).</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>+20 m_strGuildName (mask 0x40).</summary>
    public string GuildName { get; set; } = string.Empty;
    /// <summary>+3C m_dwRefObjID (mask 0x01).</summary>
    public uint RefObjID { get; set; }
    /// <summary>+40 m_bLevel (mask 0x02).</summary>
    public byte Level { get; set; }
    /// <summary>+41 m_bPartyType (mask 0x80; CParty::IsCompatibleType).</summary>
    public byte PartyType { get; set; }
    /// <summary>+42 m_bHPMP (mask 0x04).</summary>
    public byte HPMP { get; set; }
    /// <summary>+44 m_wRegion (mask 0x20): 0 or more for a world region (WORD coordinates), negative for a dungeon (DWORD coordinates).</summary>
    public short Region { get; set; }
    /// <summary>+48 m_dwX (mask 0x20).</summary>
    public uint X { get; set; }
    /// <summary>+4C m_dwY.</summary>
    public uint Y { get; set; }
    /// <summary>+50 m_dwZ.</summary>
    public uint Z { get; set; }
    /// <summary>+54 m_dwAngle (mask 0x20).</summary>
    public uint Angle { get; set; }
    /// <summary>+58 m_dwMastery1 (mask 0x08).</summary>
    public uint Mastery1 { get; set; }
    /// <summary>+5C m_dwMastery2.</summary>
    public uint Mastery2 { get; set; }
    /// <summary>+60 m_dwPartyID: the user's party, not serialised.</summary>
    public uint PartyID { get; set; }

    /// <summary>
    /// Inlined in sPartyInfo_ctor / sPartyInfo_Reset, CCParty::Clear and
    /// CParty::RemoveMemberAndNotify: clears the name and every value; the guild name stays.
    /// </summary>
    public void Clear()
    {
        Name = string.Empty;
        ID = 0;
        RefObjID = 0;
        Level = 0;
        HPMP = 0;
        Region = 0;
        X = 0;
        Y = 0;
        Z = 0;
        PartyID = 0;
        PartyType = 0;
        Angle = 0;
        Mastery1 = 0;
        Mastery2 = 0;
    }

    /// <summary>
    /// sPartyMemberInfo_Read (0x427b50): the mask byte, then the masked parts in the order of
    /// <see cref="Write"/>. With a region of 0 or more the coordinates are WORDs (stored in the low
    /// halves of the cleared values), otherwise DWORDs. Returns the mask.
    /// </summary>
    public PartyMemberFields Read(Msg msg)
    {
        PartyMemberFields mask = (PartyMemberFields)msg.ReadByte();
        if ((mask & PartyMemberFields.ID) != 0)
            ID = msg.ReadUInt32();
        if ((mask & PartyMemberFields.Name) != 0)
        {
            Name = msg.ReadString();
            RefObjID = msg.ReadUInt32();
        }
        if ((mask & PartyMemberFields.Level) != 0)
            Level = msg.ReadByte();
        if ((mask & PartyMemberFields.HPMP) != 0)
            HPMP = msg.ReadByte();
        if ((mask & PartyMemberFields.Position) != 0)
        {
            Region = (short)msg.ReadUInt16();
            if (Region >= 0)
            {
                X = msg.ReadUInt16();
                Y = msg.ReadUInt16();
                Z = msg.ReadUInt16();
            }
            else
            {
                X = msg.ReadUInt32();
                Y = msg.ReadUInt32();
                Z = msg.ReadUInt32();
            }
            Angle = msg.ReadUInt32();
        }
        if ((mask & PartyMemberFields.Guild) != 0)
            GuildName = msg.ReadString();
        if ((mask & PartyMemberFields.PartyType) != 0)
            PartyType = msg.ReadByte();
        if ((mask & PartyMemberFields.Mastery) != 0)
        {
            Mastery1 = msg.ReadUInt32();
            Mastery2 = msg.ReadUInt32();
        }
        return mask;
    }

    /// <summary>
    /// sPartyMemberInfo_Write (0x427f10): the mask byte, then by mask: 0x10 ID; 0x01 name and
    /// RefObjID; 0x02 level; 0x04 HP/MP; 0x20 region (2) and X, Y, Z (WORDs for a region of 0 or
    /// more, else DWORDs) and the angle; 0x40 guild name; 0x80 party type; 0x08 the masteries.
    /// </summary>
    public void Write(Msg msg, PartyMemberFields mask)
    {
        msg.WriteByte((byte)mask);
        if ((mask & PartyMemberFields.ID) != 0)
            msg.WriteUInt32(ID);
        if ((mask & PartyMemberFields.Name) != 0)
        {
            msg.WriteString(Name);
            msg.WriteUInt32(RefObjID);
        }
        if ((mask & PartyMemberFields.Level) != 0)
            msg.WriteByte(Level);
        if ((mask & PartyMemberFields.HPMP) != 0)
            msg.WriteByte(HPMP);
        if ((mask & PartyMemberFields.Position) != 0)
        {
            msg.WriteUInt16((ushort)Region);
            if (Region >= 0)
            {
                msg.WriteUInt16((ushort)X);
                msg.WriteUInt16((ushort)Y);
                msg.WriteUInt16((ushort)Z);
            }
            else
            {
                msg.WriteUInt32(X);
                msg.WriteUInt32(Y);
                msg.WriteUInt32(Z);
            }
            msg.WriteUInt32(Angle);
        }
        if ((mask & PartyMemberFields.Guild) != 0)
            msg.WriteString(GuildName);
        if ((mask & PartyMemberFields.PartyType) != 0)
            msg.WriteByte(PartyType);
        if ((mask & PartyMemberFields.Mastery) != 0)
        {
            msg.WriteUInt32(Mastery1);
            msg.WriteUInt32(Mastery2);
        }
    }

    /// <summary>PartyMemberInfo::Copy (SR_ShardManager 0x44df70): every value and both names of <paramref name="src"/>.</summary>
    public void CopyFrom(PartyMemberInfo src)
    {
        ID = src.ID;
        Name = src.Name;
        GuildName = src.GuildName;
        RefObjID = src.RefObjID;
        Level = src.Level;
        PartyType = src.PartyType;
        HPMP = src.HPMP;
        Region = src.Region;
        X = src.X;
        Y = src.Y;
        Z = src.Z;
        Angle = src.Angle;
        Mastery1 = src.Mastery1;
        Mastery2 = src.Mastery2;
        PartyID = src.PartyID;
    }
}
