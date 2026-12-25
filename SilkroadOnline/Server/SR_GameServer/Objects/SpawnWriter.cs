using System.Buffers.Binary;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The buffer the spawn data of objects is written to (the data buffer 0xC66A00 and the stream
/// 0xCD7DFC the message blocks attach to it, CGObj slot 294 with mode 2). It grows as needed and
/// is reused: one writer serves the game loop, so writing spawn data allocates nothing once the
/// buffer has grown to its working size.
/// </summary>
public sealed class SpawnWriter
{
    /// <summary>The room of the scratch stream (<see cref="BeginStream"/>).</summary>
    public const int StreamCapacity = 16 * 1024;

    private byte[] _buffer;
    private ByteStream? _stream;

    /// <summary>An empty writer with room for <paramref name="nCapacity"/> bytes.</summary>
    public SpawnWriter(int nCapacity = 4096) => _buffer = new byte[Math.Max(16, nCapacity)];

    /// <summary>
    /// The reused scratch stream, emptied, for the objects that write their spawn data with the
    /// record writers (<c>Write(ByteStream, mode)</c>); <see cref="EndStream"/> appends it.
    /// </summary>
    public ByteStream BeginStream()
    {
        _stream ??= new ByteStream(StreamCapacity);
        _stream.ReadPos = 0;
        _stream.WritePos = 0;
        return _stream;
    }

    /// <summary>Appends what was written to the scratch stream since <see cref="BeginStream"/>.</summary>
    public void EndStream()
    {
        if (_stream != null)
            WriteBytes(_stream.Data);
    }

    /// <summary>The bytes written.</summary>
    public int Length { get; private set; }

    /// <summary>The data written so far.</summary>
    public ReadOnlySpan<byte> Data => _buffer.AsSpan(0, Length);

    /// <summary>Empties the writer (the buffer is kept).</summary>
    public void Clear() => Length = 0;

    private Span<byte> Append(int nCount)
    {
        if (Length + nCount > _buffer.Length)
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, Length + nCount));
        Span<byte> span = _buffer.AsSpan(Length, nCount);
        Length += nCount;
        return span;
    }

    public SpawnWriter WriteByte(byte b)
    {
        Append(1)[0] = b;
        return this;
    }

    public SpawnWriter WriteUInt16(ushort w)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(Append(2), w);
        return this;
    }

    public SpawnWriter WriteUInt32(uint dw)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(Append(4), dw);
        return this;
    }

    public SpawnWriter WriteUInt64(ulong qw)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(Append(8), qw);
        return this;
    }

    public SpawnWriter WriteSingle(float f)
    {
        BinaryPrimitives.WriteSingleLittleEndian(Append(4), f);
        return this;
    }

    public SpawnWriter WriteBytes(ReadOnlySpan<byte> data)
    {
        data.CopyTo(Append(data.Length));
        return this;
    }

    /// <summary>A WORD length and the ANSI characters (the code page of the messages, <see cref="Ansi"/>).</summary>
    public SpawnWriter WriteString(string? text)
    {
        text ??= string.Empty;
        int nBytes = Ansi.Encoding.GetByteCount(text);
        WriteUInt16(unchecked((ushort)nBytes));
        Ansi.Encoding.GetBytes(text, Append(nBytes));
        return this;
    }
}
