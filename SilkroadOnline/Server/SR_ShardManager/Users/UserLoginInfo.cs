using OpenVSRO.BSNet;

namespace OpenVSRO.ShardManager.Users;

/// <summary>
/// The login data of a user (sUserLoginInfo, User.h; 376 bytes at CUser + 0x78): filled by the
/// agent's 0x6204 request, sent to the game server in 0x7802 (<see cref="Write"/>).
/// </summary>
public sealed class UserLoginInfo
{
    /// <summary>The size of the punishment block (+0x1C): two 17-byte slots and the rest.</summary>
    public const int PunishmentBlockSize = 0x110;
    /// <summary>The size of a punishment slot (sPunishmentSlot: set flag and 16-byte period).</summary>
    public const int PunishmentSlotSize = 17;
    /// <summary>The size of the address block (+0x170 .. +0x175).</summary>
    public const int AddressBlockSize = 6;

    /// <summary>+000 dwJID.</summary>
    public uint JID { get; set; }
    /// <summary>+004 dwCharID: the selected character.</summary>
    public uint CharID { get; set; }
    /// <summary>+008 the agent server body.</summary>
    public ushort AgentBodyID { get; set; }
    /// <summary>+00C the session of the agent server.</summary>
    public uint AgentSessionID { get; set; }
    /// <summary>+010 the client's session at the agent.</summary>
    public uint ClientSessionID { get; set; }
    /// <summary>+014 b014.</summary>
    public byte B014 { get; set; }
    /// <summary>+015 b015: the GM level of the account (checked against the GM IP groups).</summary>
    public byte GMLevel { get; set; }
    /// <summary>+016 b016.</summary>
    public byte B016 { get; set; }
    /// <summary>+018 dw018 (logged with the character events).</summary>
    public uint Dw018 { get; set; }
    /// <summary>+01C the punishment block (not touched by Init / Reset).</summary>
    public byte[] Punishments { get; } = new byte[PunishmentBlockSize];
    /// <summary>+12C the name of the selected character.</summary>
    public string CharName { get; set; } = string.Empty;
    /// <summary>+148 the game server of the character.</summary>
    public ushort GameServerBodyID { get; set; }
    /// <summary>+14C the session of the game server (route cord).</summary>
    public uint GameServerSession { get; set; }
    /// <summary>+150 dw150: the session of the previous game server.</summary>
    public uint PrevGameServerSession { get; set; }
    /// <summary>+154 the account ID.</summary>
    public string AccountID { get; set; } = string.Empty;
    /// <summary>+170 .. +175: the 6-byte block of the 0x6204 request (sent in the user list of 0x620C).</summary>
    public byte[] AddressBlock { get; } = new byte[AddressBlockSize];
    /// <summary>+176 the play time in seconds.</summary>
    public ushort PlayTime { get; set; }

    /// <summary>
    /// sUserLoginInfo_Reset (0x404310): every field except the account ID, the punishment and
    /// the address block; the character name is cleared.
    /// </summary>
    public void Reset()
    {
        CharID = 0;
        JID = 0;
        AgentBodyID = 0;
        ClientSessionID = 0;
        AgentSessionID = 0;
        GMLevel = 0;
        B014 = 0;
        B016 = 0;
        Dw018 = 0;
        CharName = string.Empty;
        GameServerBodyID = 0;
        GameServerSession = 0;
        PrevGameServerSession = 0;
        PlayTime = 0;
    }

    /// <summary>sUserLoginInfo_Assign (0x429a70): the implicit copy.</summary>
    public void CopyFrom(UserLoginInfo src)
    {
        JID = src.JID;
        CharID = src.CharID;
        AgentBodyID = src.AgentBodyID;
        AgentSessionID = src.AgentSessionID;
        ClientSessionID = src.ClientSessionID;
        B014 = src.B014;
        GMLevel = src.GMLevel;
        B016 = src.B016;
        Dw018 = src.Dw018;
        src.Punishments.CopyTo(Punishments, 0);
        CharName = src.CharName;
        GameServerBodyID = src.GameServerBodyID;
        GameServerSession = src.GameServerSession;
        PrevGameServerSession = src.PrevGameServerSession;
        AccountID = src.AccountID;
        src.AddressBlock.CopyTo(AddressBlock, 0);
        PlayTime = src.PlayTime;
    }

    /// <summary>
    /// sUserLoginInfo::BindServerBody (0x429490): the game server of the character; the old
    /// session moves to <see cref="PrevGameServerSession"/>. False for body 0 or a body without
    /// session (<paramref name="bodySession"/>: CMainProcess::GetBodySession).
    /// </summary>
    public bool BindServerBody(ushort wBodyID, Func<ushort, uint> bodySession)
    {
        if (wBodyID == 0)
            return false;
        uint dwOldSession = GameServerSession;
        GameServerBodyID = wBodyID;
        PrevGameServerSession = dwOldSession;
        GameServerSession = bodySession(wBodyID);
        return GameServerSession != 0;
    }

    /// <summary>
    /// sUserLoginInfo_Write (0x41c520): JID, CharID, agent body, client session, the three bytes,
    /// the punishment block, dw018.
    /// </summary>
    public void Write(Msg msg)
    {
        msg.WriteUInt32(JID);
        msg.WriteUInt32(CharID);
        msg.WriteUInt16(AgentBodyID);
        msg.WriteUInt32(ClientSessionID);
        msg.WriteByte(B014);
        msg.WriteByte(GMLevel);
        msg.WriteByte(B016);
        msg.WriteBytes(Punishments);
        msg.WriteUInt32(Dw018);
    }

    /// <summary>
    /// sPunishmentPeriod::SetSlot (0x41b380): slot <paramref name="bySlot"/> - 3 of the block gets
    /// the 16-byte period and its set flag. The caller checks 3..4.
    /// </summary>
    public void SetPunishmentSlot(byte bySlot, ReadOnlySpan<byte> period)
    {
        int nOffset = (bySlot - 3) * PunishmentSlotSize;
        Punishments[nOffset] = 1;
        period[..16].CopyTo(Punishments.AsSpan(nOffset + 1));
    }

    /// <summary>The set flag of slot <paramref name="bySlot"/> - 3 cleared.</summary>
    public void ClearPunishmentSlot(byte bySlot) => Punishments[(bySlot - 3) * PunishmentSlotSize] = 0;
}
