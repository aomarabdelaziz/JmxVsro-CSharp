using System.Buffers.Binary;

namespace OpenVSRO.BSNet.Security;

// Blowfish with an 8-byte key (CBlowFish). Blocks are two native (little-endian) DWORDs, so a
// buffer encrypts differently from the big-endian reference byte order; the cipher and the key
// schedule are standard.
public sealed class BlowFish
{
    public const int KeySize = 8;
    public const int BlockSize = 8;
    private const int PCount = 18;
    private const int SCount = 4 * 256;

    private readonly uint[] _p = new uint[PCount];
    private readonly uint[] _s = new uint[SCount];

    // Length rounded up to the block size.
    public static int AlignUp8(int nLen) => (nLen & 7) != 0 ? nLen - (nLen & 7) + 8 : nLen;

    // Key schedule over the first nKeyLen bytes of the key (the servers always use 8).
    public void Initialize(ReadOnlySpan<byte> key, int nKeyLen = KeySize)
    {
        BlowFishTables.InitP.CopyTo(_p, 0);
        BlowFishTables.InitS.CopyTo(_s, 0);

        int k = 0;
        for (int i = 0; i < PCount; ++i)
        {
            uint dw = ((uint)key[k] << 24) | ((uint)key[(k + 1) % nKeyLen] << 16)
                      | ((uint)key[(k + 2) % nKeyLen] << 8) | key[(k + 3) % nKeyLen];
            _p[i] ^= dw;
            k = (k + 4) % nKeyLen;
        }

        uint l = 0;
        uint r = 0;
        for (int i = 0; i < PCount; i += 2)
        {
            EncryptBlock(ref l, ref r);
            _p[i] = l;
            _p[i + 1] = r;
        }
        for (int i = 0; i < SCount; i += 2)
        {
            EncryptBlock(ref l, ref r);
            _s[i] = l;
            _s[i + 1] = r;
        }
    }

    private uint F(uint x)
    {
        return ((_s[x >> 24] + _s[256 + ((x >> 16) & 0xFF)]) ^ _s[512 + ((x >> 8) & 0xFF)])
               + _s[768 + (x & 0xFF)];
    }

    public void EncryptBlock(ref uint pL, ref uint pR)
    {
        uint l = pL;
        uint r = pR;
        for (int i = 0; i < 16; i += 2)
        {
            l ^= _p[i];
            r ^= F(l) ^ _p[i + 1];
            l ^= F(r);
        }
        l ^= _p[16];
        r ^= _p[17];
        pR = l;
        pL = r;
    }

    public void DecryptBlock(ref uint pL, ref uint pR)
    {
        uint l = pL;
        uint r = pR;
        for (int i = 17; i > 1; i -= 2)
        {
            l ^= _p[i];
            r ^= F(l) ^ _p[i - 1];
            l ^= F(r);
        }
        l ^= _p[1];
        r ^= _p[0];
        pR = l;
        pL = r;
    }

    private void EncryptBlockAt(Span<byte> block)
    {
        uint l = BinaryPrimitives.ReadUInt32LittleEndian(block);
        uint r = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
        EncryptBlock(ref l, ref r);
        BinaryPrimitives.WriteUInt32LittleEndian(block, l);
        BinaryPrimitives.WriteUInt32LittleEndian(block[4..], r);
    }

    private void DecryptBlockAt(Span<byte> block)
    {
        uint l = BinaryPrimitives.ReadUInt32LittleEndian(block);
        uint r = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
        DecryptBlock(ref l, ref r);
        BinaryPrimitives.WriteUInt32LittleEndian(block, l);
        BinaryPrimitives.WriteUInt32LittleEndian(block[4..], r);
    }

    // Encrypts src into dst in 8-byte blocks, zero-padding the last one, and returns the padded
    // length. dst needs room for the padded length; src and dst may be the same memory.
    // (BUG(SEC-001) of the original, which read past a source shorter than 7 bytes instead of
    // padding, is not reproduced: the padding bytes are ignored by the receiver.)
    public int Encrypt(ReadOnlySpan<byte> src, Span<byte> dst)
    {
        int nAligned = AlignUp8(src.Length);
        if (!SameStart(src, dst))
            src.CopyTo(dst);
        dst[src.Length..nAligned].Clear();
        for (int nPos = 0; nPos < nAligned; nPos += 8)
            EncryptBlockAt(dst.Slice(nPos, 8));
        return nAligned;
    }

    // Decrypts (len - 1) / 8 + 1 whole blocks in place.
    public void Decrypt(Span<byte> data)
    {
        if (data.Length == 0)
            return;
        int nBlocks = ((data.Length - 1) >> 3) + 1;
        for (int i = 0; i < nBlocks; ++i)
            DecryptBlockAt(data.Slice(i * 8, 8));
    }

    private static bool SameStart(ReadOnlySpan<byte> a, Span<byte> b)
    {
        return a.Overlaps(b, out int nOffset) && nOffset == 0;
    }
}
