using System.Buffers.Binary;
using System.Net.Sockets;
using JmxVsro.BSNet.Security;

namespace JmxVsro.BSNet;

// Receiving: one loop per socket reads into the 8 KB receive buffer, cuts the bytes into packets,
// decodes them and hands them to the session's task.
public sealed partial class SockStream
{
    /// <summary>
    /// Spare bytes of a received message's buffer: the AgentServer appends the JID to every packet
    /// it passes on, so that needs no second buffer.
    /// </summary>
    private const int ReceiveSlack = 8;

    // m_ovRecv, m_pRecvMsg, m_nRecvMsgOffset
    private readonly byte[] _recvBuf = new byte[IoBufferSize];
    private int _recvUsed;
    private int _recvRead;
    private Msg? _recvMsg;          // the packet being received
    private int _recvMsgOffset;     // its bytes received so far (header included)

    private void ResetReceiveState()
    {
        _recvUsed = 0;
        _recvRead = 0;
        _recvMsg = null;
        _recvMsgOffset = 0;
    }

    private async Task ReceiveLoopAsync()
    {
        Socket? socket;
        lock (Sync)
            socket = _socket;
        if (socket == null)
            return;

        uint dwCloseReason;
        for (;;)
        {
            int nReceived;
            try
            {
                Memory<byte> free;
                lock (Sync)
                    free = _recvBuf.AsMemory(_recvUsed);
                nReceived = await socket.ReceiveAsync(free, SocketFlags.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                nReceived = -1;
            }

            int nResult;
            lock (Sync)
            {
                if (_socket != socket)
                {
                    // Closed by the engine; a started disconnect still has to complete.
                    dwCloseReason = CloseState != 0 ? CloseReason.DisconnectDone : uint.MaxValue;
                    break;
                }
                if (CloseState != 0)
                {
                    if (nReceived > 0)
                        continue;   // data after the disconnect started is ignored
                    dwCloseReason = CloseReason.DisconnectDone;
                    break;
                }
                if (nReceived < 0)
                {
                    dwCloseReason = CloseReason.ClosedByPeer;
                    break;
                }
                nResult = nReceived == 0 ? SockError.NoData : ProcessRecvData(nReceived);
            }

            if (nResult != 0)
            {
                dwCloseReason = (uint)(ushort)nResult << 16;
                break;
            }
        }

        if (dwCloseReason == uint.MaxValue)
            return;
        _engine.CloseHandler(this, dwCloseReason);
        if (dwCloseReason == CloseReason.DisconnectDone)
            return;

        // An accepted socket is not closed by the error: the engine starts DisconnectReuse, and
        // this loop stands in for the disconnect completion of the original (reason 6 once the
        // socket is shut down; a pending send is finished first).
        bool bDisconnecting;
        lock (Sync)
            bDisconnecting = _socket == socket && CloseState != 0;
        if (bDisconnecting)
            await ReceiveLoopAsync().ConfigureAwait(false);
    }

    /// <summary>ProcessRecvData: cuts the received bytes into packets, decodes and dispatches them.</summary>
    private int ProcessRecvData(int nBytes)
    {
        TouchReceiveClock();
        if (Task == null)
            return SockError.NoTask;
        _recvUsed += nBytes;

        for (;;)
        {
            if (_recvMsg != null)
            {
                int nResult = ContinueRecvMsg(out bool bComplete);
                if (nResult != 0)
                    return FailRecv(nResult);
                if (!bComplete)
                    return CompactRecvBuffer();
            }

            if (_recvUsed - _recvRead < Msg.HeaderSize)
                return CompactRecvBuffer();
            int nBegin = BeginRecvMsg();
            if (nBegin != 0)
                return FailRecv(nBegin);
        }
    }

    /// <summary>
    /// Copies what arrived of the current packet; once it is complete, decodes and dispatches it.
    /// </summary>
    private int ContinueRecvMsg(out bool bComplete)
    {
        bComplete = false;
        Msg msg = _recvMsg!;
        int nNeed = ReceiveWireSize(msg) - _recvMsgOffset;
        if (nNeed > (ushort)(msg.Capacity - msg.WritePos))
            return SockError.BadSize;

        int nCopy = Math.Max(0, Math.Min(nNeed, _recvUsed - _recvRead));
        _recvBuf.AsSpan(_recvRead, nCopy).CopyTo(msg.Data.AsSpan(_recvMsgOffset));
        _recvRead += nCopy;
        _recvMsgOffset += nCopy;
        if (nCopy != nNeed)
            return 0;   // the rest comes with the next receive

        int nResult = DecodeRecvPacket(msg, out int nSize);
        if (nResult != 0)
            return nResult;
        msg.ReadPos = Msg.HeaderSize;
        if (nSize + Msg.HeaderSize > msg.Capacity)
            return SockError.BadSize;
        msg.WritePos = nSize + Msg.HeaderSize;
        msg.SessionId = Session?.Id ?? 0;
        nResult = OnMsgReceived(msg);
        if (nResult != 0)
            return nResult;

        _recvMsg = null;
        _recvMsgOffset = 0;
        bComplete = true;
        return 0;
    }

    /// <summary>
    /// The next packet: a message with a buffer for the packet as it comes (padded when
    /// encrypted), filled with its header. A size above the capacity is refused by
    /// <see cref="ContinueRecvMsg"/>.
    /// </summary>
    private int BeginRecvMsg()
    {
        ReadOnlySpan<byte> header = _recvBuf.AsSpan(_recvRead, Msg.HeaderSize);
        ushort wSizeField = BinaryPrimitives.ReadUInt16LittleEndian(header);
        int nTotal = (wSizeField & Msg.SizeMask) + Msg.HeaderSize;
        if (nTotal > Msg.SizeMask)
            return SockError.BadSize;
        int nCapacity = Math.Max(nTotal, Msg.InlineCapacity);
        Msg msg = new(Math.Min(ReceiveWireSize(wSizeField) + ReceiveSlack, nCapacity), nCapacity);
        _recvMsg = msg;
        header.CopyTo(msg.Data);
        _recvRead += Msg.HeaderSize;
        _recvMsgOffset = Msg.HeaderSize;
        return 0;
    }

    /// <summary>Bytes of the packet on the wire: padded when it is encrypted with Blowfish.</summary>
    private int ReceiveWireSize(ushort wSizeField) =>
        (_security.Options & SecurityOptions.BlowFish) != 0 && (wSizeField & Msg.EncryptedFlag) != 0
            ? WireSize(wSizeField)
            : (wSizeField & Msg.SizeMask) + Msg.HeaderSize;

    private int ReceiveWireSize(Msg msg) => ReceiveWireSize(msg.SizeField);

    private int FailRecv(int nResult)
    {
        _recvMsg = null;
        _recvMsgOffset = 0;
        return nResult;
    }

    /// <summary>PostRecv: moves the unread bytes to the front of the receive buffer.</summary>
    private int CompactRecvBuffer()
    {
        int nRest = _recvUsed - _recvRead;
        if (nRest > 0 && _recvRead > 0)
            Buffer.BlockCopy(_recvBuf, _recvRead, _recvBuf, 0, nRest);
        _recvUsed = Math.Max(nRest, 0);
        _recvRead = 0;
        return 0;
    }

    /// <summary>DecodeRecvPacket: decrypts the packet and checks its count and CRC bytes.</summary>
    private int DecodeRecvPacket(Msg msg, out int nSize)
    {
        ushort wSizeField = msg.SizeField;
        nSize = wSizeField & Msg.SizeMask;
        if (IsTrusted)
            return 0;

        bool bEncrypted = (wSizeField & Msg.EncryptedFlag) != 0;
        if (!bEncrypted && msg.Opcode == OpFileData)
            return 0;

        if (bEncrypted)
        {
            if ((_security.Options & SecurityOptions.BlowFish) == 0)
                return SockError.NotSupported;
            int nPadded = BlowFish.AlignUp8(nSize + 4);
            if (nPadded + 2 > EncryptLimit)
                return SockError.BadSize;
            _security.BlowFish.Decrypt(msg.Data.AsSpan(2, nPadded));
        }

        if ((_security.Options & SecurityOptions.CountCrc) == 0)
            return 0;

        if (Role == SockRole.Accepted)
        {
            if (msg.CountByte != _security.NextCountByte())
                return SockError.BadCount;
            byte bCrc = msg.CrcByte;
            msg.CrcByte = 0;
            if (bCrc != _security.ComputeCrcByte(msg.Data.AsSpan(0, (msg.SizeField & Msg.SizeMask) + Msg.HeaderSize)))
                return SockError.BadCrc;
            return 0;
        }

        // Packets to the client carry no count/CRC.
        if (msg.CountByte != 0)
            return SockError.BadCount;
        if (msg.CrcByte != 0)
            return SockError.BadCrc;
        return 0;
    }

    /// <summary>A packet after the handshake: file data into the session's file, the rest to its task.</summary>
    /// <remarks>
    /// Not in the original (fix of the C++ OpenVSRO): 0x1002 .. 0x1006 are the local session events
    /// (<see cref="SessionEvent"/>), posted in-process and never a wire opcode. From the network they
    /// would reach the event handlers, so they close the session. Posted events do not come here.
    /// </remarks>
    private int OnMsgReceivedAfterHandshake(Msg msg)
    {
        if (msg.Opcode == OpFileData)
            return HandleFileTransferData(msg);
        if (msg.Opcode is >= SessionEvent.Closed and <= SessionEvent.FileFailed)
        {
            NetEngineLog.Write(LogFlags.Warning, $"session {GetOwnerSessionId()} sent local-event opcode 0x{msg.Opcode:X} from the network; closing");
            return SockError.NoHandler;
        }
        ProcessTask? task = Task;
        if (task == null || !task.Queue.Push(msg))
            return SockError.NoHandler;
        return 0;
    }
}
