using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpenVSRO.BSNet;

namespace OpenVSRO.ServerCommon.Util;

/// <summary>
/// A field of a <see cref="ByteStream"/> did not fit (BSAssertFailAndThrow of the original): the
/// assert has been reported, the stream is unchanged.
/// </summary>
public sealed class ByteStreamException(string message) : Exception(message)
{
}

/// <summary>
/// CByteStream (ServerCommon\ByteStream.h, the ByteStream_* functions of the analysis): the
/// bounded byte stream the instance records are written to and read from. Values are written in
/// the byte order of the original (little endian), strings as a WORD length and the ANSI
/// characters. A field that does not fit asserts and throws <see cref="ByteStreamException"/>
/// before the buffer is touched.
/// </summary>
/// <remarks>The original's +8 member (m_dw08) has no known use and is not kept.</remarks>
public sealed class ByteStream
{
    /// <summary>An empty stream over a new buffer of <paramref name="nCapacity"/> bytes.</summary>
    public ByteStream(int nCapacity)
    {
        Buffer = new byte[nCapacity];
        Capacity = nCapacity;
    }

    /// <summary>A stream over <paramref name="buffer"/> holding <paramref name="nLength"/> bytes of data (read position 0).</summary>
    public ByteStream(byte[] buffer, int nLength)
    {
        Buffer = buffer;
        Capacity = buffer.Length;
        WritePos = nLength;
    }

    /// <summary>m_nReadPos (+0).</summary>
    public int ReadPos { get; set; }

    /// <summary>m_nWritePos (+4): the end of the data.</summary>
    public int WritePos { get; set; }

    /// <summary>m_nCapacity (+C).</summary>
    public int Capacity { get; }

    /// <summary>m_pBuffer (+10).</summary>
    public byte[] Buffer { get; }

    /// <summary>The data written so far (0 .. <see cref="WritePos"/>).</summary>
    public ReadOnlySpan<byte> Data => Buffer.AsSpan(0, WritePos);

    /// <summary>The bytes not read yet.</summary>
    public int Remaining => WritePos - ReadPos;

    private static void Fail(string what)
    {
        ServerCommonDiagnostics.AssertFail("CByteStream: " + what);
        throw new ByteStreamException("CByteStream: " + what);
    }

    private void RequireRead(int nSize)
    {
        if (ReadPos < 0 || ReadPos > WritePos || WritePos > Capacity || nSize < 0 || nSize > WritePos - ReadPos)
            Fail("read of " + nSize + " bytes at " + ReadPos + " past " + WritePos);
    }

    private void RequireWrite(int nSize)
    {
        if (WritePos < 0 || WritePos > Capacity || nSize < 0 || nSize > Capacity - WritePos)
            Fail("write of " + nSize + " bytes at " + WritePos + " past " + Capacity);
    }

    /// <summary>Write&lt;T&gt; (0x445af0 BYTE, 0x653d30 WORD, 0x445b40 DWORD, 0x532c10 __int64): the raw value.</summary>
    public ByteStream Write<T>(T value) where T : unmanaged
    {
        int nSize = Unsafe.SizeOf<T>();
        RequireWrite(nSize);
        MemoryMarshal.Write(Buffer.AsSpan(WritePos, nSize), in value);
        WritePos += nSize;
        return this;
    }

    /// <summary>Write&lt;BYTE&gt;.</summary>
    public ByteStream WriteByte(byte value) => Write(value);

    /// <summary>Write&lt;WORD&gt; (a short column is written as its 16 bits).</summary>
    public ByteStream WriteWord(ushort value) => Write(value);

    /// <summary>Write&lt;DWORD&gt; (an int column is written as its 32 bits).</summary>
    public ByteStream WriteDword(uint value) => Write(value);

    /// <summary>Write&lt;__int64&gt;.</summary>
    public ByteStream WriteInt64(long value) => Write(value);

    /// <summary>0x445ed0: raw bytes.</summary>
    public ByteStream WriteBytes(ReadOnlySpan<byte> data)
    {
        RequireWrite(data.Length);
        data.CopyTo(Buffer.AsSpan(WritePos));
        WritePos += data.Length;
        return this;
    }

    /// <summary>
    /// 0x445ea0: WORD length (lstrlenA: the ANSI bytes up to the first NUL), then the characters.
    /// A text over 0xFFFF bytes asserts and throws.
    /// </summary>
    public ByteStream WriteString(string? text)
    {
        byte[] bytes = string.IsNullOrEmpty(text) ? [] : Ansi.Encoding.GetBytes(text);
        int nLength = Array.IndexOf(bytes, (byte)0);
        if (nLength < 0)
            nLength = bytes.Length;
        if (nLength > 0xFFFF)
            Fail("string of " + nLength + " bytes");
        RequireWrite(2 + nLength);
        Write((ushort)nLength);
        if (nLength >= 1)
            WriteBytes(bytes.AsSpan(0, nLength));
        return this;
    }

    /// <summary>sub_436EE0 (WriteStdString, CGObjStruct::vf294): the same as <see cref="WriteString"/>.</summary>
    public ByteStream WriteStdString(string? text) => WriteString(text);

    /// <summary>Read&lt;T&gt;: the raw value.</summary>
    public ByteStream Read<T>(out T value) where T : unmanaged
    {
        int nSize = Unsafe.SizeOf<T>();
        RequireRead(nSize);
        value = MemoryMarshal.Read<T>(Buffer.AsSpan(ReadPos, nSize));
        ReadPos += nSize;
        return this;
    }

    /// <summary>Read&lt;T&gt; as a return value.</summary>
    public T Read<T>() where T : unmanaged
    {
        Read(out T value);
        return value;
    }

    /// <summary>A read whose value is not used.</summary>
    public ByteStream Skip(int nSize)
    {
        RequireRead(nSize);
        ReadPos += nSize;
        return this;
    }

    /// <summary>0x61b6e0: WORD length, then the characters.</summary>
    public ByteStream ReadString16(out string text)
    {
        RequireRead(2);
        ushort wLength = MemoryMarshal.Read<ushort>(Buffer.AsSpan(ReadPos, 2));
        RequireRead(2 + wLength);
        text = Ansi.Encoding.GetString(Buffer, ReadPos + 2, wLength);
        ReadPos += 2 + wLength;
        return this;
    }
}
