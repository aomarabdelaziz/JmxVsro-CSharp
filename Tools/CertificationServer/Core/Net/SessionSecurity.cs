using System.Buffers.Binary;
using System.Security.Cryptography;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.Certification.Net;

public sealed class SecurityException(string message) : Exception(message);

// Packet security of the accepted (server) side of a BSNet session (Security.cpp, SockStream.cpp):
// the 0x5000 handshake options, Blowfish over the packet after the size word, and the check of
// the count and CRC bytes the module signs its packets with. Packets sent to the module carry
// zeros there. The cipher, the count generator and the CRC table are BSNet's.
public sealed class SessionSecurity
{
    private readonly SecurityState _state = new();

    public HandshakeParam Params { get; }

    private SessionSecurity(HandshakeParam param)
    {
        Params = param;
        _state.ApplyHandshakeFlags(param);
    }

    // None: option 0x01, plain packets (Replace.Certification). Basic: options 0x06 with a random
    // Blowfish key and count/CRC seeds, as CServerProcessMain::OnSessionCreated makes them
    // (rand() % 255 + 1 per byte).
    public static SessionSecurity Create(CertSecurityMode mode)
    {
        HandshakeParam p = new();
        if (mode == CertSecurityMode.None)
        {
            p.Options = SecurityOptions.NoSecurity;
        }
        else
        {
            p.Options = SecurityOptions.BlowFish | SecurityOptions.CountCrc;
            for (int i = 0; i < 8; ++i)
                p.BlowFishKey[i] = SeedByte();
            p.CountSeed = SeedByte();
            p.CrcSeed = SeedByte();
        }
        return new SessionSecurity(p);
    }

    // For tests: the given handshake values.
    internal static SessionSecurity Create(HandshakeParam param) => new(param);

    private static byte SeedByte() => (byte)(RandomNumberGenerator.GetInt32(256) % 255 + 1);

    private bool UsesBlowFish => (Params.Options & SecurityOptions.NoSecurity) == 0
                                 && (Params.Options & SecurityOptions.BlowFish) != 0;

    private bool UsesCountCrc => (Params.Options & SecurityOptions.NoSecurity) == 0
                                 && (Params.Options & SecurityOptions.CountCrc) != 0;

    // Payload of the 0x5000 message (CSockStream::SendHandshakeRequest without key exchange):
    // options, [Blowfish key 8], [count seed 4, CRC seed 4].
    public byte[] HandshakePayload()
    {
        PacketWriter w = new();
        w.U8((byte)Params.Options);
        if ((Params.Options & SecurityOptions.BlowFish) != 0)
            w.Bytes(Params.BlowFishKey);
        if ((Params.Options & SecurityOptions.CountCrc) != 0)
            w.U32(Params.CountSeed).U32(Params.CrcSeed);
        return w.ToArray();
    }

    // Bytes still needed after the 2-byte size word of a packet.
    public int RemainingWireLength(ushort sizeField)
    {
        int size = sizeField & Packet.SizeMask;
        return (sizeField & Packet.EncryptedFlag) != 0 && UsesBlowFish ? BlowFish.AlignUp8(size + 4) : size + 4;
    }

    // The wire bytes of a packet. With secure false (before the handshake completes) nothing is
    // applied; otherwise the packet is encrypted when it asks for it and Blowfish is on.
    public byte[] Encode(Packet pkt, bool secure)
    {
        int size = pkt.Payload.Length & Packet.SizeMask;
        bool encrypt = secure && pkt.Encrypted && UsesBlowFish;
        int plain = Packet.HeaderSize + pkt.Payload.Length;
        byte[] buf = new byte[encrypt ? 2 + BlowFish.AlignUp8(plain - 2) : plain];
        BinaryPrimitives.WriteUInt16LittleEndian(buf, (ushort)(encrypt ? size | Packet.EncryptedFlag : size));
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(2), pkt.Opcode);
        pkt.Payload.CopyTo(buf, Packet.HeaderSize);
        if (encrypt)
            _state.BlowFish.Encrypt(buf.AsSpan(2, plain - 2), buf.AsSpan(2));
        return buf;
    }

    // Decodes a complete packet from the wire (size word plus RemainingWireLength bytes):
    // Blowfish, then the count and CRC check (CSockStream::DecodeRecvPacket).
    public Packet Decode(byte[] wire)
    {
        if (wire.Length < Packet.HeaderSize)
            throw new SecurityException("INVALID_MSGSIZE");
        ushort sizeField = BinaryPrimitives.ReadUInt16LittleEndian(wire);
        int size = sizeField & Packet.SizeMask;
        bool encrypted = (sizeField & Packet.EncryptedFlag) != 0;
        if (encrypted)
        {
            if (!UsesBlowFish)
                throw new SecurityException("encrypted packet without Blowfish");
            int padded = BlowFish.AlignUp8(size + 4);
            if (padded + 2 > Packet.Capacity || wire.Length < padded + 2)
                throw new SecurityException("INVALID_MSGSIZE");
            _state.BlowFish.Decrypt(wire.AsSpan(2, padded));
        }
        if (wire.Length < Packet.HeaderSize + size)
            throw new SecurityException("INVALID_MSGSIZE");
        Span<byte> pkt = wire.AsSpan(0, Packet.HeaderSize + size);
        if (UsesCountCrc)
        {
            if (pkt[4] != _state.NextCountByte())
                throw new SecurityException("INVALID_SEQUENCE (count byte)");
            byte crc = pkt[5];
            pkt[5] = 0;
            if (crc != _state.ComputeCrcByte(pkt))
                throw new SecurityException("INVALID_CHECKSUM (crc byte)");
        }
        return new Packet(BinaryPrimitives.ReadUInt16LittleEndian(pkt[2..]))
        {
            Payload = pkt[Packet.HeaderSize..].ToArray(),
            Encrypted = encrypted,
        };
    }

    // The module side of the same rules (count and CRC signed, zeros expected back), for tests.
    internal static byte[] SignAsModule(SecurityState module, Packet pkt, bool encrypt)
    {
        int plain = Packet.HeaderSize + pkt.Payload.Length;
        byte[] buf = new byte[encrypt ? 2 + BlowFish.AlignUp8(plain - 2) : plain];
        int size = pkt.Payload.Length;
        BinaryPrimitives.WriteUInt16LittleEndian(buf, (ushort)(encrypt ? size | Packet.EncryptedFlag : size));
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(2), pkt.Opcode);
        pkt.Payload.CopyTo(buf, Packet.HeaderSize);
        if ((module.Options & SecurityOptions.CountCrc) != 0)
        {
            buf[4] = module.NextCountByte();
            buf[5] = 0;
            buf[5] = module.ComputeCrcByte(buf.AsSpan(0, plain));
        }
        if (encrypt)
            module.BlowFish.Encrypt(buf.AsSpan(2, plain - 2), buf.AsSpan(2));
        return buf;
    }
}
