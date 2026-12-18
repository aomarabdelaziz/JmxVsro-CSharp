using System.Buffers.Binary;

namespace OpenVSRO.BSNet;

// Thrown by the readers on a short read (CMsg::ReadBytes threw (int)0). The server process
// message loop closes the session of a message whose handler fails like this.
public sealed class MsgReadException : Exception
{
    public MsgReadException() : base("message read past its end") { }
}

// Thrown by the writers when the message has no room left (CMsg::WriteBytes threw (int)0).
public sealed class MsgWriteException : Exception
{
    public MsgWriteException() : base("message write past its capacity") { }
}

// Network message (CMsg). The data buffer holds the 6-byte packet header and the payload:
//   +0 WORD  payload size (bits 0-14) | 0x8000 encrypted
//   +2 WORD  opcode (0x4000 request, 0x8000 ack, high nibble = sub type)
//   +4 BYTE  security count
//   +5 BYTE  security crc
//
// The original pooled and reference counted these objects (one object was also the overlapped
// I/O request); here they are ordinary objects. A message handed to SendMsg is encoded into its
// own wire buffer at once, so the same message can be sent to several sessions.
public sealed class Msg
{
    public const int HeaderSize = 6;
    public const int InlineCapacity = 4096;
    public const ushort SizeMask = 0x7FFF;
    public const ushort EncryptedFlag = 0x8000;
    public const ushort OpRequest = 0x4000;
    public const ushort OpAck = 0x8000;

    private byte[] _data;

    // AllocMsg (CNetEngine::AllocMsg): an empty message, read and write cursors after the header.
    public Msg(bool bEncrypted = false)
    {
        _data = new byte[InlineCapacity];
        ReadPos = HeaderSize;
        WritePos = HeaderSize;
        if (bEncrypted)
            SetEncryptFlag();
    }

    public Msg(ushort wOpcode, bool bEncrypted = false) : this(bEncrypted)
    {
        Opcode = wOpcode;
    }

    // Header + payload; only [0, WritePos) is meaningful.
    public byte[] Data => _data;
    public int Capacity => _data.Length;
    public int ReadPos { get; set; }
    public int WritePos { get; set; }

    // Session the message came from (CMsg::m_dwSessionID); 0 for internal messages.
    public uint SessionId { get; set; }

    // Object carried by an internal message (the original wrote pointers into the payload, e.g.
    // the overlap job of 0x6009).
    public object? Attachment { get; set; }

    // Set when a massive message keeps this part (the original took a reference): the message
    // loop does not report its unread data then.
    public bool Retained { get; set; }

    public ushort Opcode
    {
        get => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(2));
        set => BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(2), value);
    }

    public ushort SizeField
    {
        get => BinaryPrimitives.ReadUInt16LittleEndian(_data);
        set => BinaryPrimitives.WriteUInt16LittleEndian(_data, value);
    }

    public byte CountByte
    {
        get => _data[4];
        set => _data[4] = value;
    }

    public byte CrcByte
    {
        get => _data[5];
        set => _data[5] = value;
    }

    public bool IsEncrypted => (SizeField & EncryptedFlag) != 0;
    public void SetEncryptFlag() => SizeField |= EncryptedFlag;
    public void ClearEncryptFlag() => SizeField &= unchecked((ushort)~EncryptedFlag);

    public int PayloadSize => SizeField & SizeMask;

    public void SetPayloadSize(int nSize)
    {
        if (nSize > SizeMask)
            throw new InvalidOperationException("payload size over 0x7FFF");
        SizeField = (ushort)(nSize | (SizeField & EncryptedFlag));
    }

    public int UnreadSize => WritePos - ReadPos;
    public void SkipRemaining() => ReadPos = WritePos;
    public ReadOnlySpan<byte> UnreadSpan => _data.AsSpan(ReadPos, WritePos - ReadPos);
    public ReadOnlySpan<byte> PayloadSpan => _data.AsSpan(HeaderSize, PayloadSize);

    // AllocLargeBuffer: a buffer of nSize bytes for an oversized packet; the header is kept.
    public void AllocLargeBuffer(int nSize)
    {
        if (nSize < HeaderSize)
            throw new MsgWriteException();
        if (nSize == _data.Length)
            return;
        byte[] newData = new byte[nSize];
        _data.AsSpan(0, Math.Min(_data.Length, nSize)).CopyTo(newData);
        _data = newData;
    }

    // ---------------------------------------------------------------------------------------
    // Writers (advance the write cursor and the size field)

    public void WriteBytes(ReadOnlySpan<byte> src)
    {
        if (src.Length + WritePos > Capacity)
            throw new MsgWriteException();
        src.CopyTo(_data.AsSpan(WritePos));
        WritePos += src.Length;
        SetPayloadSize(WritePos - HeaderSize);
    }

    public Msg WriteByte(byte b)
    {
        Span<byte> tmp = [b];
        WriteBytes(tmp);
        return this;
    }

    public Msg WriteUInt16(ushort w)
    {
        Span<byte> tmp = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(tmp, w);
        WriteBytes(tmp);
        return this;
    }

    public Msg WriteUInt32(uint dw)
    {
        Span<byte> tmp = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(tmp, dw);
        WriteBytes(tmp);
        return this;
    }

    public Msg WriteInt32(int n) => WriteUInt32(unchecked((uint)n));

    public Msg WriteUInt64(ulong qw)
    {
        Span<byte> tmp = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(tmp, qw);
        WriteBytes(tmp);
        return this;
    }

    // WORD length + characters, no terminator. The length is cut to what still fits
    // (CMsg::StringLength).
    public Msg WriteString(string? text)
    {
        byte[] bytes = string.IsNullOrEmpty(text) ? [] : Ansi.Encoding.GetBytes(text);
        int nAvailable = Capacity - WritePos - 2;
        if (nAvailable < 0)
            throw new MsgWriteException();
        ushort wLen = (ushort)Math.Min(bytes.Length, Math.Min(nAvailable, ushort.MaxValue));
        WriteUInt16(wLen);
        if (wLen != 0)
            WriteBytes(bytes.AsSpan(0, wLen));
        return this;
    }

    // ---------------------------------------------------------------------------------------
    // Readers (advance the read cursor)

    public void ReadBytes(Span<byte> dst)
    {
        if (dst.Length + ReadPos > WritePos)
            throw new MsgReadException();
        _data.AsSpan(ReadPos, dst.Length).CopyTo(dst);
        ReadPos += dst.Length;
    }

    public byte ReadByte()
    {
        if (ReadPos + 1 > WritePos)
            throw new MsgReadException();
        return _data[ReadPos++];
    }

    public ushort ReadUInt16()
    {
        if (ReadPos + 2 > WritePos)
            throw new MsgReadException();
        ushort w = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(ReadPos));
        ReadPos += 2;
        return w;
    }

    public uint ReadUInt32()
    {
        if (ReadPos + 4 > WritePos)
            throw new MsgReadException();
        uint dw = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(ReadPos));
        ReadPos += 4;
        return dw;
    }

    public int ReadInt32() => unchecked((int)ReadUInt32());

    public ulong ReadUInt64()
    {
        if (ReadPos + 8 > WritePos)
            throw new MsgReadException();
        ulong qw = BinaryPrimitives.ReadUInt64LittleEndian(_data.AsSpan(ReadPos));
        ReadPos += 8;
        return qw;
    }

    // WORD length + characters; a length past the data is cut to the unread size.
    public string ReadString()
    {
        int nLen = ReadUInt16();
        if (nLen == 0)
            return string.Empty;
        if (nLen >= UnreadSize)
            nLen = UnreadSize;
        string text = Ansi.Encoding.GetString(_data, ReadPos, nLen);
        ReadPos += nLen;
        return text;
    }

    // "Req:0x%x (%d), %d - %d", the description used in the logs.
    public string FormatDebugString()
    {
        ushort wOpcode = Opcode;
        string dir = (wOpcode & OpRequest) != 0 ? "Req" : (wOpcode & OpAck) != 0 ? "Ack" : "NoDir";
        return $"{dir}:0x{wOpcode & 0xFFF:x} ({wOpcode >> 12}), {PayloadSize} - {(short)(WritePos - ReadPos)}";
    }

    public override string ToString() => FormatDebugString();
}
