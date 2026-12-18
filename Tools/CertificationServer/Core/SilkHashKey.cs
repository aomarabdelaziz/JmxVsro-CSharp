using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace OpenVSRO.Certification;

// The fixed key of the billing silk data hash is hard-coded in SR_GameServer.exe: the string pushed
// by CCgiCallForMuiltiFarmMgr::GetSilkData (push imm32 at 0x6A19CE). It is read at runtime from the
// user's own binary, never stored in this source. The binary is identified by its SHA-256 so the
// address is only read from the build it was taken from.
public static class SilkHashKey
{
    public const string GameServerSha256 = "0efe7eafe6e0b8ae3284c377b59211f3a8864713d8674d274105739baac35e35";
    public const uint GameServerSilkKeyPushVA = 0x6A19CE;

    public static string Load(string path)
    {
        byte[] data;
        try
        {
            data = File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"cannot read {path}: {e.Message}");
        }
        string digest = Convert.ToHexStringLower(SHA256.HashData(data));
        if (digest != GameServerSha256)
            throw new InvalidDataException($"{path} is not the expected SR_GameServer.exe (sha256 {digest})");
        return FromImage(data, GameServerSilkKeyPushVA);
    }

    // The NUL-terminated string a "push imm32" at the address points to.
    public static string FromImage(byte[] data, uint pushVA)
    {
        int off = VAToOffset(data, pushVA);
        if (off >= data.Length || data[off] != 0x68)
            throw new InvalidDataException("no push imm32 at the silk key reference");
        if (off + 5 > data.Length)
            throw new InvalidDataException("truncated");
        uint strVA = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(off + 1));
        int s = VAToOffset(data, strVA);
        int end = Array.IndexOf(data, (byte)0, s);
        if (end < 0)
            throw new InvalidDataException("unterminated key");
        ReadOnlySpan<byte> key = data.AsSpan(s, end - s);
        if (key.IsEmpty || key.ContainsAnyExceptInRange((byte)0x21, (byte)0x7E))
            throw new InvalidDataException("unexpected characters in the silk key");
        return Encoding.ASCII.GetString(key);
    }

    // File offset of a virtual address of a PE32 image.
    public static int VAToOffset(byte[] data, uint va)
    {
        try
        {
            int pe = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x3C));
            if (!data.AsSpan(pe, 4).SequenceEqual("PE\0\0"u8))
                throw new InvalidDataException("not a PE file");
            int sections = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pe + 6));
            int optSize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pe + 20));
            uint imageBase = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pe + 52));
            if (va < imageBase)
                throw new InvalidDataException("address below the image base");
            uint rva = va - imageBase;
            for (int i = 0; i < sections; ++i)
            {
                int s = pe + 24 + optSize + 40 * i;
                uint vsize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(s + 8));
                uint vaddr = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(s + 12));
                uint rsize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(s + 16));
                uint raddr = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(s + 20));
                if (rva >= vaddr && rva < vaddr + Math.Max(vsize, rsize))
                    return (int)(raddr + rva - vaddr);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new InvalidDataException("truncated PE header");
        }
        throw new InvalidDataException($"address 0x{va:X} not in any section");
    }
}
