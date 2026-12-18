using System.Buffers.Binary;
using System.Text;
using OpenVSRO.BSNet;

namespace OpenVSRO.Certification.Net;

public static class Opcode
{
    public const ushort Handshake = 0x5000;
    public const ushort HandshakeAccept = 0x9000;
    public const ushort ModuleIdentification = 0x2001;
    public const ushort KeepAlive = 0x2002;
    public const ushort ServerStatus = 0x2005;
    public const ushort CertificationReq = 0x6003;
    public const ushort CertificationAck = 0xA003;
    public const ushort ServerStatusReq = 0x6005;
    public const ushort RelayReq = 0x6008;
    public const ushort RelayAck = 0xA008;
    public const ushort Massive = 0x600D;
    public const ushort ShardUpdateReq = 0x6310;
    public const ushort ShardUpdateAck = 0xA310;
    public const ushort RelayNoReply = 0x631C;
}

// One message of the BSNet layer (JMX_Library/BSNet/Msg.h): opcode and payload. Encrypted asks for
// Blowfish (the 0x8000 size flag); Massive marks a message reassembled from / to be sent as 0x600D
// parts.
public sealed class Packet(ushort opcode)
{
    // Size of the header: WORD size | 0x8000 encrypted, WORD opcode, BYTE count, BYTE crc.
    public const int HeaderSize = 6;
    // CMsg buffer size; the header is part of it.
    public const int Capacity = 4096;
    public const int MaxPayload = Capacity - HeaderSize;
    public const ushort SizeMask = 0x7FFF;
    public const ushort EncryptedFlag = 0x8000;

    public ushort Opcode { get; set; } = opcode;
    public byte[] Payload { get; set; } = [];
    public bool Encrypted { get; set; }
    public bool Massive { get; set; }

    public static Packet CreateMassive(ushort opcode) => new(opcode) { Massive = true };

    public PacketReader Reader() => new(Payload);

    public override string ToString() =>
        $"Packet[0x{Opcode:X4}, {Payload.Length} bytes{(Encrypted ? ", encrypted" : "")}{(Massive ? ", massive" : "")}]";

    // Hex dump in 16-byte rows (offset, hex, ASCII), used for unknown packets.
    public static string HexDump(ReadOnlySpan<byte> data)
    {
        StringBuilder sb = new();
        for (int row = 0; row * 16 < data.Length; ++row)
        {
            if (row > 0)
                sb.Append('\n');
            ReadOnlySpan<byte> chunk = data.Slice(row * 16, Math.Min(16, data.Length - row * 16));
            sb.Append($"{row * 16:X8}  ");
            for (int i = 0; i < 16; ++i)
                sb.Append(i < chunk.Length ? $"{chunk[i]:X2} " : "   ");
            sb.Append(' ');
            foreach (byte b in chunk)
                sb.Append(b is >= 0x20 and < 0x7F ? (char)b : '.');
        }
        return sb.ToString();
    }
}

public sealed class PacketReadException(int wanted, int pos, int len)
    : Exception($"short read: {wanted} bytes at {pos} of {len}");

// Reads a payload the way CMsg does: little-endian values, strings as WORD length + ANSI bytes.
public sealed class PacketReader(byte[] data, int offset = 0)
{
    private int _pos = offset;

    public int Position => _pos;
    public int Remaining => data.Length - _pos;

    public ReadOnlySpan<byte> Bytes(int n)
    {
        if (Remaining < n)
            throw new PacketReadException(n, _pos, data.Length);
        ReadOnlySpan<byte> s = data.AsSpan(_pos, n);
        _pos += n;
        return s;
    }

    public byte U8() => Bytes(1)[0];
    public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Bytes(2));
    public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Bytes(4));
    public ulong U64() => BinaryPrimitives.ReadUInt64LittleEndian(Bytes(8));

    // CMsg::operator>>(std::string&): WORD length, then the characters (no terminator).
    public string String()
    {
        int n = U16();
        return Ansi.Encoding.GetString(Bytes(n));
    }

    public byte[] Rest()
    {
        byte[] rest = data.AsSpan(_pos).ToArray();
        _pos = data.Length;
        return rest;
    }
}

// Builds a payload (CMsg operator<<).
public sealed class PacketWriter
{
    private readonly List<byte> _buf = [];

    public int Length => _buf.Count;

    public PacketWriter U8(byte v)
    {
        _buf.Add(v);
        return this;
    }

    public PacketWriter U16(ushort v)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(b, v);
        return Bytes(b);
    }

    public PacketWriter U32(uint v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        return Bytes(b);
    }

    public PacketWriter Bytes(ReadOnlySpan<byte> b)
    {
        foreach (byte x in b)
            _buf.Add(x);
        return this;
    }

    // CMsg::operator<<(const std::string&): WORD length, then the ANSI characters.
    public PacketWriter String(string s)
    {
        byte[] bytes = Ansi.Encoding.GetBytes(s);
        U16((ushort)bytes.Length);
        return Bytes(bytes);
    }

    // Fixed-size text field of a packed record (ByValTStr): at most size-1 bytes, then zeros.
    public PacketWriter FixedString(string s, int size)
    {
        Span<byte> field = size <= 512 ? stackalloc byte[size] : new byte[size];
        Ansi.SetFixedString(field, s);
        return Bytes(field);
    }

    public PacketWriter Zeros(int n)
    {
        for (int i = 0; i < n; ++i)
            _buf.Add(0);
        return this;
    }

    public byte[] ToArray() => [.. _buf];
}
