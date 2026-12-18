namespace OpenVSRO.BSNet.Security;

// Handshake option bits (first byte of the 0x5000 handshake message).
[Flags]
public enum SecurityOptions : byte
{
    None = 0,
    NoSecurity = 0x01,      // no security, nothing else is applied
    BlowFish = 0x02,        // 8-byte Blowfish key follows
    CountCrc = 0x04,        // count seed and CRC seed follow
    KeyExchange = 0x08,     // KEYEXCHANGE_SERVER_PARAM follows
    Challenge = 0x10,       // server proof of the key exchange
}

// Security mode of the network engine (BSNET_INIT_PARAM::bSecurityMode).
[Flags]
public enum SecurityMode : byte
{
    Basic = 0x01,           // Blowfish and count/CRC without key exchange
    KeyExchange = 0x02,     // full key exchange
}

// Handshake progress bits of a server-role session.
[Flags]
public enum HandshakeState : byte
{
    None = 0,
    BlowFish = 0x02,
    CountCrc = 0x04,
    KeyExchange = 0x08,
    Challenge = 0x10,
}

// Options as passed to NetEngine.StartHandshake and read from the first handshake message
// (SECURITY_HANDSHAKE_PARAM).
public sealed class HandshakeParam
{
    public SecurityOptions Options;
    public uint CountSeed;
    public uint CrcSeed;            // only the low byte is used
    public byte[] BlowFishKey = new byte[8];
}

// Security members of a stream socket (SECURITY_STATE): Blowfish payload encryption, a
// pseudo-random count byte and a table-driven CRC byte in the packet header.
public sealed class SecurityState
{
    public readonly BlowFish BlowFish = new();
    public uint CrcSeed;            // CRC table row, 1..255
    public uint CrcValue = 0xFFFFFFFF;
    public byte Count;              // last count byte
    public byte CountMul;
    public byte CountAdd;
    public SecurityOptions Options; // options of the handshake

    public void Reset()
    {
        Options = SecurityOptions.None;
        CountAdd = 0;
        CountMul = 0;
        CrcSeed = 0;
        CrcValue = 0xFFFFFFFF;
    }

    // Next header count byte (inlined at every send and receive in the original).
    public byte NextCountByte()
    {
        byte b = (byte)((byte)(~Count + CountMul) * CountAdd);
        b ^= (byte)(b >> 4);
        Count = b;
        return b;
    }

    // Security_ApplyHandshakeFlags: stores the options and sets up Blowfish and the count/CRC
    // seeds they ask for.
    public void ApplyHandshakeFlags(HandshakeParam param)
    {
        Options = param.Options;
        if ((param.Options & SecurityOptions.NoSecurity) != 0)
            return;

        if ((param.Options & SecurityOptions.BlowFish) != 0)
            BlowFish.Initialize(param.BlowFishKey);

        if ((param.Options & SecurityOptions.CountCrc) != 0)
        {
            uint dwSeed = param.CountSeed;
            if (dwSeed == 0)
                dwSeed = SecurityConstants.DefaultCountSeed;

            dwSeed = PacketSecurity.Lfsr32(dwSeed);
            uint dw1 = dwSeed;
            dwSeed = PacketSecurity.Lfsr32(dwSeed);
            uint dw2 = dwSeed;
            dwSeed = PacketSecurity.Lfsr32(dwSeed);
            uint dw3 = dwSeed;
            dwSeed = PacketSecurity.Lfsr32(dwSeed);
            uint dw4 = dwSeed;

            byte bMul = (byte)(dw1 ^ dw2);
            if (bMul == 0)
                bMul = 1;
            byte bAdd = (byte)(dw4 ^ dw3);
            if (bAdd == 0)
                bAdd = 1;

            Count = (byte)(bMul ^ bAdd);
            CountMul = bMul;
            CountAdd = bAdd;
            InitCrcSeed(param.CrcSeed);
        }
    }

    // Security_InitCrcSeed: seed byte (0 becomes 1); resets the running value.
    public void InitCrcSeed(uint dwSeed)
    {
        CrcValue = 0xFFFFFFFF;
        CrcSeed = (byte)dwSeed;
        if ((byte)dwSeed == 0)
            CrcSeed = 1;
    }

    // Security_ComputeCrcByte: CRC over the bytes starting from 0xFFFFFFFF; returns the sum of
    // the four result bytes.
    public byte ComputeCrcByte(ReadOnlySpan<byte> data)
    {
        uint[] table = PacketSecurity.CrcTable;
        int nRow = (int)(CrcSeed << 8);
        uint v = 0xFFFFFFFF;
        foreach (byte b in data)
            v = table[nRow + (byte)(v ^ b)] ^ (v >> 8);
        CrcValue = v;
        return (byte)((byte)v + (byte)(v >> 8) + (byte)(v >> 16) + (byte)(v >> 24));
    }
}

public static class PacketSecurity
{
    // 256 x 256 CRC table, one row per seed polynomial (built once, as the CNetEngine
    // constructor did).
    internal static readonly uint[] CrcTable = BuildCrcTable(SecurityConstants.CrcSeeds);

    private static uint[] BuildCrcTable(uint[] seeds)
    {
        uint[] table = new uint[256 * 256];
        int n = 0;
        for (int nRow = 0; nRow < 256; ++nRow)
        {
            uint dwPoly = seeds[nRow];
            for (uint i = 0; i < 256; ++i)
            {
                uint v = i;
                for (int nBit = 0; nBit < 8; ++nBit)
                    v = (v & 1) != 0 ? (v >> 1) ^ dwPoly : v >> 1;
                table[n++] = v;
            }
        }
        return table;
    }

    // Security_LFSR32: 32 steps of the count seed generator.
    public static uint Lfsr32(uint v)
    {
        for (int i = 0; i < 32; ++i)
        {
            uint dwBit = (v ^ (v >> 1) ^ (v >> 2) ^ (v >> 3) ^ (v >> 5) ^ (v >> 7)) & 1;
            v = (uint.RotateRight(v, 1) & 0xFFFFFFFE) | dwBit;
        }
        return v;
    }

    // Security_ModeCheck: whether a session's handshake state satisfies the engine's mode.
    public static bool ModeCheck(SecurityMode mode, HandshakeState state)
    {
        if ((mode & SecurityMode.Basic) != 0 && (state & HandshakeState.Challenge) == 0
            && (state & HandshakeState.BlowFish) != 0 && (state & HandshakeState.CountCrc) != 0)
        {
            return true;
        }
        return (mode & SecurityMode.KeyExchange) != 0 && (state & HandshakeState.BlowFish) != 0
               && (state & HandshakeState.CountCrc) != 0
               && (state & HandshakeState.KeyExchange) != 0
               && (state & HandshakeState.Challenge) != 0;
    }
}
