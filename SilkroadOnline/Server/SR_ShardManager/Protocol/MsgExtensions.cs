using System.Buffers.Binary;
using OpenVSRO.BSNet;

namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The CMsg operations of the shard manager that the C# <see cref="Msg"/> lacks.</summary>
public static class MsgExtensions
{
    /// <summary>A float written as its 4 bytes.</summary>
    public static Msg WriteSingle(this Msg msg, float f) => msg.WriteUInt32(BitConverter.SingleToUInt32Bits(f));

    /// <summary>A float read as its 4 bytes.</summary>
    public static float ReadSingle(this Msg msg) => BitConverter.UInt32BitsToSingle(msg.ReadUInt32());

    /// <summary>
    /// CMsg::PopBack of a DWORD (m_bReadForward = 0, Read): the last 4 bytes of the message (the
    /// JID the agent appends to the packets of a client); the message ends before them.
    /// </summary>
    public static uint PopTrailingUInt32(this Msg msg)
    {
        if (msg.UnreadSize < 4)
            throw new MsgReadException();
        msg.WritePos -= 4;
        return BinaryPrimitives.ReadUInt32LittleEndian(msg.Data.AsSpan(msg.WritePos));
    }

    /// <summary>CMsg::CopyPayloadFrom(pSrc, 1): appends the unread part of the source and marks it read.</summary>
    public static Msg AppendUnread(this Msg msg, Msg src)
    {
        ReadOnlySpan<byte> unread = src.UnreadSpan;
        if (unread.Length != 0)
            msg.WriteBytes(unread);
        src.SkipRemaining();
        return msg;
    }

    /// <summary>CMsg::CopyPayloadFrom(pSrc, 0): appends the whole payload of the source and marks it read.</summary>
    public static Msg AppendPayload(this Msg msg, Msg src)
    {
        ReadOnlySpan<byte> payload = src.Data.AsSpan(Msg.HeaderSize, src.WritePos - Msg.HeaderSize);
        msg.WriteBytes(payload);
        src.SkipRemaining();
        return msg;
    }

    /// <summary>
    /// Msg_Build2209 (SR_ShardManager 0x687f10): a new 0x2209 {DWORD client session, WORD opcode},
    /// the header of a packet the agent relays to the client (the caller appends the data).
    /// </summary>
    public static Msg Build2209(ushort wOpcode, uint dwClientSession) =>
        new Msg(ShardOpcodes.RelayToClient).WriteUInt32(dwClientSession).WriteUInt16(wOpcode);
}
