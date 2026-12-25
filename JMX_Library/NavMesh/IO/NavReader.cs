using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace JmxVsro.NavMesh.IO;

/// <summary>
/// A little-endian reader over a whole navigation file in memory (the C++ <c>CJArchiveFm</c> with
/// its 4 KB refill buffer). Every read checks the bytes that are left and reports a short file as
/// <c>false</c>, like the <c>TryReadValue</c> calls of the C++ loaders.
/// </summary>
internal ref struct NavReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    public NavReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
    }

    /// <summary>The read position from the start of the file.</summary>
    public readonly int Position => _position;

    /// <summary>The size of the file.</summary>
    public readonly int Length => _data.Length;

    /// <summary>The bytes left after the read position.</summary>
    public readonly int Remaining => _data.Length - _position;

    /// <summary>Moves the read position to <paramref name="offset"/>; false past the end.</summary>
    public bool Seek(uint offset)
    {
        if (offset > (uint)_data.Length)
            return false;
        _position = (int)offset;
        return true;
    }

    /// <summary>Steps over <paramref name="count"/> bytes; false when fewer are left.</summary>
    public bool Skip(int count)
    {
        if (count < 0 || count > Remaining)
            return false;
        _position += count;
        return true;
    }

    /// <summary>Reads an unmanaged value (little-endian layout of the file).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryRead<T>(out T value) where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();
        if (size > Remaining)
        {
            value = default;
            return false;
        }
        value = MemoryMarshal.Read<T>(_data.Slice(_position, size));
        _position += size;
        return true;
    }

    public bool TryReadByte(out byte value) => TryRead(out value);

    public bool TryReadUInt16(out ushort value)
    {
        if (Remaining < 2) { value = 0; return false; }
        value = BinaryPrimitives.ReadUInt16LittleEndian(_data.Slice(_position));
        _position += 2;
        return true;
    }

    public bool TryReadInt32(out int value)
    {
        if (Remaining < 4) { value = 0; return false; }
        value = BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(_position));
        _position += 4;
        return true;
    }

    public bool TryReadUInt32(out uint value)
    {
        if (Remaining < 4) { value = 0; return false; }
        value = BinaryPrimitives.ReadUInt32LittleEndian(_data.Slice(_position));
        _position += 4;
        return true;
    }

    public bool TryReadSingle(out float value)
    {
        if (Remaining < 4) { value = 0; return false; }
        value = BinaryPrimitives.ReadSingleLittleEndian(_data.Slice(_position));
        _position += 4;
        return true;
    }

    public bool TryReadVector3(out Vector3 value) => TryRead(out value);

    /// <summary>A string with a 32-bit length prefix (<c>CJArchiveFm::TryReadString</c>).</summary>
    public bool TryReadString(out string value)
    {
        if (!TryReadUInt32(out uint length) || length > (uint)Remaining)
        {
            value = string.Empty;
            return false;
        }
        value = Encoding.Latin1.GetString(_data.Slice(_position, (int)length));
        _position += (int)length;
        return true;
    }

    /// <summary>Copies the next bytes into <paramref name="destination"/> (a fixed-size table).</summary>
    public bool TryReadBytes(scoped Span<byte> destination)
    {
        if (destination.Length > Remaining)
            return false;
        _data.Slice(_position, destination.Length).CopyTo(destination);
        _position += destination.Length;
        return true;
    }

    /// <summary>Reads an array of unmanaged values in one copy (tile, height and block tables).</summary>
    public bool TryReadArray<T>(scoped Span<T> destination) where T : unmanaged
        => TryReadBytes(MemoryMarshal.AsBytes(destination));
}
