using System.Buffers.Binary;
using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Massive messages: 0x600D {1, WORD part count, WORD opcode} starts one per session, parts
// {0, data} fill it; the complete message is dispatched by its own opcode.
public partial class ServerProcessMain
{
    private readonly Dictionary<uint, MassiveMsg> _massive = [];   // unfinished, by session

    /// <summary>0x600D {BYTE header, ...}: a header starts the session's massive message, a part fills it.</summary>
    private void OnMassivePart(Msg msg)
    {
        byte bHeader = msg.ReadByte();
        uint dwSessionId = msg.SessionId;
        if (bHeader != 0)
        {
            ushort wPartCount = msg.ReadUInt16();
            ushort wOpcode = msg.ReadUInt16();
            DropPendingMassive(dwSessionId, null);
            MassiveMsg created = new(MassiveMode.Read);
            created.SetRecvHeader(wOpcode, wPartCount);
            _massive[dwSessionId] = created;
            return;
        }

        if (!_massive.TryGetValue(dwSessionId, out MassiveMsg? received) || !received.AddRecvPart(msg))
            return;
        received.SessionId = dwSessionId;
        _massive.Remove(dwSessionId);
        try
        {
            Dispatch(null, 0, 0, received);
        }
        finally
        {
            received.ReleaseMsgs();
        }
    }

    /// <summary>
    /// GetMassiveOpcode: the opcode a 0x600D part belongs to, without moving the read position. A
    /// header part {1, WORD count, WORD opcode} gives its opcode (0 while the session has an
    /// unfinished massive message, or when it is short); a data part the opcode of the session's
    /// unfinished message (0 without one).
    /// </summary>
    protected ushort PeekMassiveOpcode(Msg msg)
    {
        ReadOnlySpan<byte> data = msg.UnreadSpan;
        if (data.Length == 0)
            return 0;
        _massive.TryGetValue(msg.SessionId, out MassiveMsg? pending);
        if (data[0] == 1)
            return pending != null || data.Length < 5 ? (ushort)0 : BinaryPrimitives.ReadUInt16LittleEndian(data[3..]);
        return pending?.Opcode ?? 0;
    }

    /// <summary>Drops the unfinished massive message of a session (unless it is <paramref name="keep"/>).</summary>
    protected void DropPendingMassive(uint dwSessionId, MassiveMsg? keep)
    {
        if (_massive.TryGetValue(dwSessionId, out MassiveMsg? pending) && pending != keep)
        {
            _massive.Remove(dwSessionId);
            pending.ReleaseMsgs();
        }
    }
}
