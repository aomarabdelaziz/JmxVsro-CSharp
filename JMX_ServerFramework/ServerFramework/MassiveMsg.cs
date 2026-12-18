using System.Buffers.Binary;
using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

public enum MassiveMode
{
    Read = 0,
    Write = 1,
    Idle = 2,
}

// Message larger than one Msg (CMassiveMsg), sent as a header packet plus parts, all with opcode
// 0x600D. Header packet: BYTE 1, WORD part count, WORD inner opcode. Each part: BYTE 0, then
// data. Reads and writes cross part boundaries; a read past the last part throws
// MsgReadException like Msg.ReadBytes.
public sealed class MassiveMsg
{
    public const ushort Opcode600D = 0x600D;

    private readonly List<Msg> _msgs = [];
    private int _currentReadMsg;
    private Msg? _curMsg;
    private ushort _pendingParts;

    public MassiveMsg(MassiveMode mode)
    {
        Mode = mode;
    }

    public MassiveMode Mode { get; private set; }
    public ushort Opcode { get; set; }
    public bool Encrypted { get; set; }

    // Session the message came from (m_dw36).
    public uint SessionId { get; set; }

    internal IReadOnlyList<Msg> Parts => _msgs;

    public void ReleaseMsgs()
    {
        foreach (Msg msg in _msgs)
            msg.SkipRemaining();
        _msgs.Clear();
        _curMsg = null;
    }

    private void BeginNewPacket()
    {
        Msg msg = new(Opcode600D, Encrypted);
        msg.WriteByte(0);
        _msgs.Add(msg);
        _curMsg = msg;
    }

    public void Write(ReadOnlySpan<byte> src)
    {
        if (Mode != MassiveMode.Write)
            throw new InvalidOperationException("massive message is not in write mode");
        if (_curMsg == null)
            BeginNewPacket();
        for (;;)
        {
            Msg cur = _curMsg!;
            if (cur.Capacity == cur.WritePos)
            {
                BeginNewPacket();
                cur = _curMsg!;
            }
            int nPart = Math.Min(src.Length, cur.Capacity - cur.WritePos);
            cur.WriteBytes(src[..nPart]);
            src = src[nPart..];
            if (src.Length <= 0)
                return;
        }
    }

    public MassiveMsg WriteByte(byte b) { Span<byte> t = [b]; Write(t); return this; }

    public MassiveMsg WriteUInt16(ushort w)
    {
        Span<byte> t = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(t, w);
        Write(t);
        return this;
    }

    public MassiveMsg WriteUInt32(uint dw)
    {
        Span<byte> t = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(t, dw);
        Write(t);
        return this;
    }

    public MassiveMsg WriteInt32(int n) => WriteUInt32(unchecked((uint)n));

    // WORD length + characters (low WORD of the length).
    public MassiveMsg WriteString(string? text)
    {
        byte[] bytes = string.IsNullOrEmpty(text) ? [] : Ansi.Encoding.GetBytes(text);
        ushort wLen = (ushort)bytes.Length;
        WriteUInt16(wLen);
        if (wLen != 0)
            Write(bytes.AsSpan(0, wLen));
        return this;
    }

    public void Read(Span<byte> dst)
    {
        if (Mode != MassiveMode.Read)
            throw new InvalidOperationException("massive message is not in read mode");
        for (;;)
        {
            Msg cur = _curMsg ?? throw new MsgReadException();
            int nUnread = cur.UnreadSize;
            if (dst.Length <= nUnread)
            {
                cur.ReadBytes(dst);
                return;
            }
            if (nUnread != 0)
            {
                cur.ReadBytes(dst[..nUnread]);
                dst = dst[nUnread..];
            }
            ++_currentReadMsg;
            if (_currentReadMsg >= _msgs.Count)
                throw new MsgReadException();
            _curMsg = _msgs[_currentReadMsg];
        }
    }

    public byte ReadByte() { Span<byte> t = stackalloc byte[1]; Read(t); return t[0]; }

    public ushort ReadUInt16()
    {
        Span<byte> t = stackalloc byte[2];
        Read(t);
        return BinaryPrimitives.ReadUInt16LittleEndian(t);
    }

    public uint ReadUInt32()
    {
        Span<byte> t = stackalloc byte[4];
        Read(t);
        return BinaryPrimitives.ReadUInt32LittleEndian(t);
    }

    public int ReadInt32() => unchecked((int)ReadUInt32());

    public byte[] ReadBytes(int nLen)
    {
        byte[] data = new byte[nLen];
        Read(data);
        return data;
    }

    // Sends the header and every part to the session; unless bKeep, releases the parts.
    public void SendTo(uint dwSessionId, bool bKeep)
    {
        NetEngine? engine = NetEngine.Current;
        if (_msgs.Count != 0 && engine != null)
        {
            Msg header = new(Opcode600D, Encrypted);
            header.WriteByte(1);
            header.WriteUInt16((ushort)_msgs.Count);
            header.WriteUInt16(Opcode);
            engine.SendMsg(dwSessionId, header);
            foreach (Msg msg in _msgs)
                engine.SendMsg(dwSessionId, msg);
        }
        if (!bKeep)
            ReleaseMsgs();
    }

    // receive side
    public void SetRecvHeader(ushort wOpcode, ushort wPartCount)
    {
        _pendingParts = wPartCount;
        Opcode = wOpcode;
    }

    // Returns true once the last part arrived. The part is kept (its unread data is not
    // reported by the message loop).
    public bool AddRecvPart(Msg msg)
    {
        msg.Retained = true;
        _msgs.Add(msg);
        _currentReadMsg = 0;
        _curMsg = _msgs[0];
        return --_pendingParts == 0;
    }

    // Switches a filled message to reading and skips the part byte of every packet.
    public void BeginRead()
    {
        if (Mode != MassiveMode.Write)
            throw new InvalidOperationException("massive message is not in write mode");
        _currentReadMsg = 0;
        _curMsg = _msgs.Count != 0 ? _msgs[0] : null;
        foreach (Msg msg in _msgs)
            msg.ReadByte();
        Mode = MassiveMode.Read;
    }

    public int UnreadSize
    {
        get
        {
            int n = 0;
            foreach (Msg msg in _msgs)
                n += msg.UnreadSize;
            return n;
        }
    }

    // Appends the parts of another massive message: their unread bytes, or whole payloads
    // without the part byte.
    public bool AppendFrom(MassiveMsg src, bool bUnreadOnly)
    {
        if (src._msgs.Count == 0)
            return false;
        foreach (Msg msg in src._msgs)
        {
            if (msg.PayloadSize == 0)
                return false;
            if (bUnreadOnly)
                Write(msg.UnreadSpan);
            else
                Write(msg.Data.AsSpan(Msg.HeaderSize + 1, msg.PayloadSize - 1));
        }
        return true;
    }

    public string FormatDesc()
    {
        string dir = (Opcode & Msg.OpRequest) != 0 ? "Req" : (Opcode & Msg.OpAck) != 0 ? "Ack" : "NoDir";
        return $"(Massive){dir}:0x{Opcode & 0xFFF:x} ({Opcode >> 12}), {UnreadSize}";
    }
}
