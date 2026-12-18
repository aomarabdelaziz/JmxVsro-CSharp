using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>Builders of the framework messages that are sent from more than one place.</summary>
public static class FrameworkMessages
{
    /// <summary>A message with one byte of payload.</summary>
    public static Msg Byte(ushort wOpcode, byte b) => new Msg(wOpcode).WriteByte(b);

    /// <summary>0x2001 {module, not certified}: the introduction of this server.</summary>
    public static Msg Introduction(bool bNotCertified) =>
        new Msg(FrameworkOpcodes.ServerIntroduction).WriteString(ServerGlobals.ServiceName).WriteByte(bNotCertified ? (byte)1 : (byte)0);

    /// <summary>0x6003 {module, public IP}: the certification request of this server.</summary>
    public static Msg CertificationRequest() =>
        new Msg(FrameworkOpcodes.CertificationReq).WriteString(ServerGlobals.ServiceName).WriteString(ServerGlobals.PublicIPText);

    /// <summary>0xA008 {2, relay ID, opcode}: the relay failed.</summary>
    public static Msg RelayFailure(uint dwRelayId, ushort wOpcode) =>
        new Msg(FrameworkOpcodes.RelayAck).WriteByte(RelayResult.Failed).WriteUInt32(dwRelayId).WriteUInt16(wOpcode);

    /// <summary>0xA008 {1, relay ID, opcode}: the header of a relay answer; the data follows.</summary>
    public static Msg RelayAnswerHeader(byte bResult, uint dwRelayId, ushort wOpcode) =>
        new Msg(FrameworkOpcodes.RelayAck).WriteByte(bResult).WriteUInt32(dwRelayId).WriteUInt16(wOpcode);

    /// <summary>0xA008 {result, relay ID, opcode} (massive); the data follows.</summary>
    public static MassiveMsg MassiveRelayAnswerHeader(byte bResult, uint dwRelayId, ushort wOpcode)
    {
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.RelayAck };
        msg.WriteByte(bResult).WriteUInt32(dwRelayId).WriteUInt16(wOpcode);
        return msg;
    }

    /// <summary>0x6008 {relay ID, target body, opcode}: the header of a relayed message; the data follows.</summary>
    public static Msg RelayHeader(uint dwRelayId, ushort wTargetBody, ushort wOpcode) =>
        new Msg(FrameworkOpcodes.RelayReq).WriteUInt32(dwRelayId).WriteUInt16(wTargetBody).WriteUInt16(wOpcode);

    /// <summary>0x6008 (massive) {relay ID, target body, opcode}; the data follows.</summary>
    public static MassiveMsg MassiveRelayHeader(uint dwRelayId, ushort wTargetBody, ushort wOpcode)
    {
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.RelayReq };
        msg.WriteUInt32(dwRelayId).WriteUInt16(wTargetBody).WriteUInt16(wOpcode);
        return msg;
    }

    /// <summary>0x2005 {1, 0, 1, WORD body, int state, 2}: the state of one body.</summary>
    public static MassiveMsg BodyState(ushort wBodyId, int nState)
    {
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.ServerStatus };
        msg.WriteByte(1).WriteByte(0).WriteByte(1);
        msg.WriteUInt16(wBodyId).WriteInt32(nState);
        msg.WriteByte(2);
        return msg;
    }

    /// <summary>0x2005 {2, 0, 1, DWORD cord, DWORD status, 2}: the status of one cord.</summary>
    public static MassiveMsg CordStatus(uint dwCordId, uint dwStatus)
    {
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.ServerStatus };
        msg.WriteByte(2).WriteByte(0).WriteByte(1);
        msg.WriteUInt32(dwCordId).WriteUInt32(dwStatus);
        msg.WriteByte(2);
        return msg;
    }
}
