using System.Buffers.Binary;
using OpenVSRO.BSNet;

namespace OpenVSRO.GlobalManager.Billing;

// A packet of the billing protocol (4096 bytes): WORD size of the data, WORD opcode, data. The
// size word is not sent; the network library frames the opcode and the data. Reading past the
// end throws (a deliberate crash in the original), as does writing past 4096 bytes.
public sealed class BillingPacket
{
    public const int Capacity = 4096;

    public readonly byte[] Data = new byte[Capacity];
    public int ReadPos = 4;
    public int WritePos = 4;

    public ushort Size
    {
        get => BinaryPrimitives.ReadUInt16LittleEndian(Data);
        set => BinaryPrimitives.WriteUInt16LittleEndian(Data, value);
    }

    public ushort Opcode
    {
        get => BinaryPrimitives.ReadUInt16LittleEndian(Data.AsSpan(2));
        set => BinaryPrimitives.WriteUInt16LittleEndian(Data.AsSpan(2), value);
    }

    public void Reset()
    {
        WritePos = 4;
        ReadPos = 4;
        Data.AsSpan(0, 4).Clear();
    }

    // After a receive the size counted the opcode.
    public void AdjustReceived()
    {
        Size = (ushort)(Size - 2);
        WritePos = (ushort)(WritePos + Size);
    }

    public void Write(ReadOnlySpan<byte> src)
    {
        if (src.Length + WritePos > Capacity)
            throw new InvalidOperationException("billing packet overflow");
        src.CopyTo(Data.AsSpan(WritePos));
        WritePos += src.Length;
        Size = (ushort)(WritePos - 4);
    }

    public void WriteByte(byte b)
    {
        Span<byte> t = [b];
        Write(t);
    }

    public void WriteUInt16(ushort w)
    {
        Span<byte> t = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(t, w);
        Write(t);
    }

    public void WriteUInt32(uint dw)
    {
        Span<byte> t = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(t, dw);
        Write(t);
    }

    // WORD length and text (cut so that the packet stays below 4096 bytes).
    public void WriteString(string? text)
    {
        byte[] bytes = string.IsNullOrEmpty(text) ? [] : Ansi.Encoding.GetBytes(text);
        int nLen = (ushort)bytes.Length;
        if (nLen + 2 + WritePos >= Capacity)
            nLen = WritePos < 4093 ? 4093 - WritePos : 0;
        WriteUInt16((ushort)nLen);
        if (nLen != 0)
            Write(bytes.AsSpan(0, nLen));
    }

    private ReadOnlySpan<byte> Take(int n)
    {
        if (ReadPos + n > WritePos)
            throw new InvalidOperationException("billing packet read past its end");
        ReadOnlySpan<byte> s = Data.AsSpan(ReadPos, n);
        ReadPos += n;
        return s;
    }

    public byte ReadByte() => Take(1)[0];
    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    public void Skip(int n) => Take(n);
}
