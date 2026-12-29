using System.Buffers.Binary;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Events;

/// <summary>
/// CGameEventArg (GameEventArg.h; 0x94 bytes on the stack of the callers, the vftable is
/// CEventArg's): the argument the game objects, the layers and the triggers fire their events
/// with. The values are packed into a 0x80-byte buffer; the first read rewinds the written
/// argument and locks it, so a reader sees the values in the order they were written.
/// </summary>
/// <remarks>
/// <para>
/// The original writes object pointers as DWORDs (CGObj*). Here an object takes its four bytes of
/// the buffer as well (so the positions of the values after it are those of the original) and is
/// kept beside the buffer: <see cref="WriteObject"/> / <see cref="ReadObject"/>.
/// </para>
/// <para>
/// Deviations: a write past the capacity asserts and is dropped (the original asserts and writes
/// past the buffer); a read past the capacity asserts and reads zeros (the original crashes).
/// </para>
/// </remarks>
public sealed class GameEventArg
{
    /// <summary>+8C m_dwCapacity: 0x80.</summary>
    public const int Capacity = 0x80;

    private readonly byte[] _data = new byte[Capacity];
    private List<(int Pos, object? Value)>? _objects;

    /// <summary>+04 m_bWritten: a value was written.</summary>
    public bool Written { get; private set; }
    /// <summary>+05 m_bLocked: the first read locked the argument (a write then asserts).</summary>
    public bool Locked { get; private set; }
    /// <summary>+88 m_dwPos: the read / write position.</summary>
    public int Position { get; set; }
    /// <summary>+90 m_dwSize: the bytes written.</summary>
    public int Size { get; private set; }

    /// <summary>The read position back to the start (the callers' m_dwPos = 0 before each handler, condition, action).</summary>
    public void Rewind() => Position = 0;

    /// <summary>CGameEventArg::WriteDWORD.</summary>
    public GameEventArg WriteUInt32(uint dwValue)
    {
        if (BeginWrite(4))
            BinaryPrimitives.WriteUInt32LittleEndian(_data.AsSpan(Position), dwValue);
        EndWrite(4);
        return this;
    }

    /// <summary>CGameEventArg::WriteBYTE.</summary>
    public GameEventArg WriteByte(byte byValue)
    {
        if (BeginWrite(1))
            _data[Position] = byValue;
        EndWrite(1);
        return this;
    }

    /// <summary>
    /// A pointer DWORD of the original (CGObj*, a target block): four bytes of the buffer (0) and the
    /// object beside them.
    /// </summary>
    public GameEventArg WriteObject(object? value)
    {
        if (BeginWrite(4))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_data.AsSpan(Position), 0);
            (_objects ??= []).Add((Position, value));
        }
        EndWrite(4);
        return this;
    }

    /// <summary>sub_4C0D10 for a DWORD.</summary>
    public uint ReadUInt32()
    {
        Span<byte> buf = stackalloc byte[4];
        Read(buf);
        return BinaryPrimitives.ReadUInt32LittleEndian(buf);
    }

    /// <summary>
    /// sub_4C0D10 for a DWORD into a local that holds <paramref name="dwDefault"/>: a failed read
    /// leaves the local as it was (the readers' 0x00010001 / MAKELONG(1, 1) before the read).
    /// </summary>
    public uint ReadUInt32(uint dwDefault)
    {
        Span<byte> buf = stackalloc byte[4];
        return Read(buf) ? BinaryPrimitives.ReadUInt32LittleEndian(buf) : dwDefault;
    }

    /// <summary>sub_4C0D10 for a BYTE.</summary>
    public byte ReadByte()
    {
        Span<byte> buf = stackalloc byte[1];
        Read(buf);
        return buf[0];
    }

    /// <summary>sub_4C0D10 for a pointer DWORD written by <see cref="WriteObject"/>: the object (null when none was written there).</summary>
    public object? ReadObject()
    {
        int nPos = Position;
        Span<byte> buf = stackalloc byte[4];
        if (!Read(buf) || _objects == null)
            return null;
        foreach ((int Pos, object? Value) entry in _objects)
        {
            if (entry.Pos == nPos)
                return entry.Value;
        }
        return null;
    }

    /// <summary>
    /// sub_4C0D10 (size in edi, argument in esi): the next bytes. The first read rewinds the written
    /// argument and locks it; an unwritten argument asserts and reads nothing (false), a read past
    /// the written size asserts (and is done), a read past the capacity asserts (false, zeros).
    /// </summary>
    public bool Read(Span<byte> dst)
    {
        if (!Written)
        {
            Diagnostics.AssertFail("CGameEventArg::Read: not written");
            return false;
        }
        if (!Locked)
        {
            Position = 0;
            Locked = true;
        }
        if (Position + dst.Length > Size)
            Diagnostics.AssertFail("CGameEventArg::Read: past the size");
        if (Position + dst.Length > Capacity)
        {
            Diagnostics.AssertFail("CGameEventArg::Read: past the capacity");
            dst.Clear();
            return false;
        }
        _data.AsSpan(Position, dst.Length).CopyTo(dst);
        Position += dst.Length;
        return true;
    }

    // The asserts of a write: past the capacity (dropped here) or into a locked argument (done).
    private bool BeginWrite(int nSize)
    {
        bool bFits = Position + nSize <= Capacity;
        if (!bFits)
            Diagnostics.AssertFail("CGameEventArg::Write: past the capacity");
        if (Locked)
            Diagnostics.AssertFail("CGameEventArg::Write: locked");
        Written = true;
        return bFits;
    }

    private void EndWrite(int nSize)
    {
        Position += nSize;
        Size += nSize;
    }
}
