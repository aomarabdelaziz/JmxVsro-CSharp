using System.Buffers;
using System.Net.Sockets;
using JmxVsro.BSNet.Security;

namespace JmxVsro.BSNet;

// Sending: a message is encoded into its wire bytes at once (so one Msg can go to several
// sessions), queued, copied into the 8 KB send buffer and sent by the send pump.
public sealed partial class SockStream
{
    /// <summary>The largest packet that is encrypted (padded size + size word).</summary>
    private const int EncryptLimit = 0x1000;

    /// <summary>
    /// A packet waiting in the send queue: its complete wire bytes, in an array rented from the
    /// shared pool (returned once the packet is in the send buffer).
    /// </summary>
    private readonly record struct SendItem(byte[] Data, int Length, bool FileBlock = false);

    // m_ovSend, m_pSendQueue, m_pSendMsg, m_nSendMsgOffset
    private readonly byte[] _sendBuf = new byte[IoBufferSize];
    private int _sendUsed;
    private readonly Queue<SendItem> _sendQueue = new();
    private SendItem? _sendCurrent;         // the packet being copied into the send buffer
    private int _sendCurrentOffset;
    private bool _sendPending;              // the send pump runs
    private bool _pumpStartQueued;          // its start waits on the thread pool
    private bool _closeAfterSend;           // a disconnect waits for the running send

    private void ResetSendState()
    {
        _sendUsed = 0;
        DropSendQueue();
        if (_sendCurrent is SendItem current)
            ArrayPool<byte>.Shared.Return(current.Data);
        _sendCurrent = null;
        _sendCurrentOffset = 0;
        _sendPending = false;
        _pumpStartQueued = false;
        _closeAfterSend = false;
    }

    private void DropSendQueue()
    {
        while (_sendQueue.TryDequeue(out SendItem item))
            ArrayPool<byte>.Shared.Return(item.Data);
    }

    /// <summary>SendMsg: only after the handshake.</summary>
    internal int SendMsg(Msg msg)
    {
        lock (Sync)
        {
            if (_security.Options != SecurityOptions.None && _handshaked)
                return SendQueuedWithLimit(msg);
            return SockError.Handshake;
        }
    }

    /// <summary>Wire size of a packet: encrypted packets are padded to 8 bytes after the size word.</summary>
    private static int WireSize(ushort wSizeField)
    {
        int nSize = wSizeField & Msg.SizeMask;
        if ((wSizeField & Msg.EncryptedFlag) != 0)
            return BlowFish.AlignUp8(nSize + 4) + 2;
        return nSize + Msg.HeaderSize;
    }

    /// <summary>
    /// PrepareOutgoingMsg + EncodeOutgoingPacket: the wire bytes of the message, with count/CRC
    /// and encryption applied once the session is handshaked (and not trusted).
    /// </summary>
    private int EncodeOutgoing(Msg msg, out SendItem item)
    {
        item = default;
        if (CloseState == CloseReason.DisconnectDone || _socket == null)
            return SockError.Failed;

        int nPlain = msg.PayloadSize + Msg.HeaderSize;
        int nSize = Math.Max(nPlain, WireSize(msg.SizeField));
        byte[] data = ArrayPool<byte>.Shared.Rent(nSize);
        int nCopied = Math.Min(msg.Data.Length, nSize);
        msg.Data.AsSpan(0, nCopied).CopyTo(data);
        data.AsSpan(nCopied, nSize - nCopied).Clear();

        if (_handshaked && !IsTrusted)
        {
            if ((_security.Options & SecurityOptions.CountCrc) != 0)
                StampCountAndCrc(msg, data, nPlain);

            bool bBlowFish = (_security.Options & SecurityOptions.BlowFish) != 0;
            if (msg.IsEncrypted)
            {
                int nPadded = BlowFish.AlignUp8(msg.PayloadSize + 4);
                if (bBlowFish && nPadded + 2 <= EncryptLimit)
                {
                    item = new SendItem(Encrypt(msg, data, nPadded), nPadded + 2);
                    ArrayPool<byte>.Shared.Return(data);
                    return 0;
                }
                NetEngineLog.Warning(bBlowFish
                    ? $"message too big to be encrypted, sending it plain [msgid: 0x{msg.Opcode:x}]"
                    : $"encryption requested on a session that does not support it [msgid: 0x{msg.Opcode:x}]");
                msg.ClearEncryptFlag();
                data[1] &= 0x7F;
            }
        }

        // Without encoding an encrypted flag stays (trusted sessions): the packet goes out
        // padded, as the original's send buffer copied it.
        item = new SendItem(data, WireSize((ushort)(data[0] | (data[1] << 8))));
        return 0;
    }

    /// <summary>
    /// The header's count and CRC bytes: computed by the client, zero from the server. The
    /// message gets them too (the original encoded it in place).
    /// </summary>
    private void StampCountAndCrc(Msg msg, byte[] data, int nPlain)
    {
        if (Role == SockRole.Connected)
        {
            data[4] = _security.NextCountByte();
            data[5] = 0;
            data[5] = _security.ComputeCrcByte(data.AsSpan(0, nPlain));
        }
        else
        {
            data[4] = 0;
            data[5] = 0;
        }
        msg.CountByte = data[4];
        msg.CrcByte = data[5];
    }

    /// <summary>The size word, then the header rest and payload encrypted (in a rented array).</summary>
    private byte[] Encrypt(Msg msg, byte[] data, int nPadded)
    {
        byte[] encrypted = ArrayPool<byte>.Shared.Rent(nPadded + 2);
        encrypted[0] = data[0];
        encrypted[1] = data[1];
        _security.BlowFish.Encrypt(data.AsSpan(2, msg.PayloadSize + 4), encrypted.AsSpan(2, nPadded));
        return encrypted;
    }

    /// <summary>SendQueuedWithLimit (send mode 1, the mode every server uses).</summary>
    private int SendQueuedWithLimit(Msg msg)
    {
        int nResult = EncodeOutgoing(msg, out SendItem item);
        if (nResult != 0)
            return nResult;

        int nLimit = _engine.Config.Sockets[Role == SockRole.Connected ? 1 : 0].SendQueueLimit;
        if (nLimit != -1 && (uint)_sendQueue.Count > (uint)nLimit)
        {
            NetEngineLog.Write(_engine.Config.PeerNotRespondingLogFlags, $"NERR_PEER_DOESNT_RESPONSE - {(int)Role}:{nLimit}");
            ArrayPool<byte>.Shared.Return(item.Data);
            return SockError.PeerNotResponding;
        }

        _sendQueue.Enqueue(item);
        if (!_sendPending)
            return FillSendBuffer(0);
        return 0;
    }

    /// <summary>
    /// FillSendBuffer: drops the sent bytes, copies queued packets into the send buffer (a
    /// completed file block produces the next one) and starts the send pump.
    /// </summary>
    private int FillSendBuffer(int nSent)
    {
        if (nSent != 0)
        {
            _sendUsed -= nSent;
            if (_sendUsed > 0)
                Buffer.BlockCopy(_sendBuf, nSent, _sendBuf, 0, _sendUsed);
        }

        for (;;)
        {
            if (_sendCurrent is not SendItem item)
            {
                if (!_sendQueue.TryDequeue(out item))
                    break;
                _sendCurrent = item;
            }

            int nNeed = item.Length - _sendCurrentOffset;
            int nCopy = Math.Max(0, Math.Min(nNeed, IoBufferSize - _sendUsed));
            item.Data.AsSpan(_sendCurrentOffset, nCopy).CopyTo(_sendBuf.AsSpan(_sendUsed));
            _sendUsed += nCopy;
            _sendCurrentOffset += nCopy;
            if (nCopy != nNeed)
                break;      // the send buffer is full

            // The packet is in the send buffer now: its array goes back to the pool.
            _sendCurrent = null;
            _sendCurrentOffset = 0;
            ArrayPool<byte>.Shared.Return(item.Data);
            if (item.FileBlock)
            {
                int nResult = SendNextFileBlock(item.Length);
                if (nResult != 0)
                    return nResult;
            }
        }

        // While the send pump runs it sends what was added here itself (see SendPumpAsync).
        if (_sendUsed == 0 || _sendPending)
            return 0;
        return StartSendPump();
    }

    /// <summary>
    /// Closes the session after a failed send, from the thread pool. Until its first real wait
    /// the send pump runs on the thread that started it, inside SendMsg's lock on this socket
    /// (and, for the handshake request, the session's lock). Closing takes the session table's
    /// lock, which every other path takes before the socket's (SessionTable.Close, the reaper,
    /// CreateNewSession): a send that failed at once, a client that reset the connection, closed
    /// from there deadlocked against a concurrent close of the same session, and the table lock
    /// then stopped every accept and close of the engine (sockets left in CLOSE_WAIT, the thread
    /// pool growing behind the lock).
    /// </summary>
    private void PostClose(uint dwReason)
    {
        ThreadPool.UnsafeQueueUserWorkItem(static state =>
        {
            (SockStream sock, uint dwCloseReason) = state;
            sock._engine.CloseHandler(sock, dwCloseReason);
        }, (this, dwReason), preferLocal: false);
    }

    /// <summary>
    /// Starts the send pump on the thread pool, not on the caller's thread. The AgentServer relays
    /// every game broadcast (0x220A) from its single main thread to each listed session: a socket
    /// send per packet and session there (one system call each, about 10 µs) held that thread to
    /// some 100 000 packets a second, under what 1000 players in one town need. The backlog grew
    /// in the main queue until the 32-bit process ran out of memory, and every client's own
    /// packets waited behind it. Now the caller only queues the packet; packets queued while the
    /// pump is starting or sending go out together in the next 8 KB send.
    /// </summary>
    private int StartSendPump()
    {
        if (_socket == null)
            return SockError.Failed;
        _sendPending = true;
        _pumpStartQueued = true;
        ThreadPool.UnsafeQueueUserWorkItem(static sock => sock.RunSendPump(), this, preferLocal: false);
        return 0;
    }

    /// <summary>The pump's start on the thread pool: what was queued meanwhile joins the first send.</summary>
    private void RunSendPump()
    {
        Socket? socket;
        int nLength;
        int nResult = 0;
        lock (Sync)
        {
            // A reset (close, socket reuse) since the start cleared the flag: nothing to send. A
            // start queued before a reset and one after it both run; only one starts the pump.
            if (!_pumpStartQueued || !_sendPending)
                return;
            _pumpStartQueued = false;
            socket = _socket;
            if (socket == null)
            {
                _sendPending = false;
                return;
            }
            // _sendPending is set: this only copies queued packets into the send buffer.
            if (CloseState == 0)
                nResult = FillSendBuffer(0);
            nLength = _sendUsed;
            if (nResult != 0 || nLength == 0)
            {
                _sendPending = false;
                if (_closeAfterSend)
                {
                    _closeAfterSend = false;
                    ShutdownSocket();
                }
            }
        }
        if (nResult != 0)
            PostClose((uint)(ushort)nResult << 16);
        else if (nLength != 0)
            _ = SendPumpAsync(socket, nLength);
    }

    /// <summary>
    /// Sends the send buffer until it is empty. The original got one IOCP completion per send;
    /// here one loop does the sends one after the other. (Starting the next send from the
    /// completion of the previous one recursed when sends completed at once, as with a fast
    /// client, and overflowed the stack on large files.) After a number of sends that completed at
    /// once the loop moves to the thread pool, so the thread that started it (the main task when a
    /// file is requested) is not held for a whole file.
    /// </summary>
    private async Task SendPumpAsync(Socket socket, int nLength)
    {
        const int MaxInlineSends = 16;
        int nInline = 0;
        for (;;)
        {
            int nSent;
            try
            {
                ValueTask<int> send = socket.SendAsync(_sendBuf.AsMemory(0, nLength), SocketFlags.None);
                if (send.IsCompleted && ++nInline >= MaxInlineSends)
                {
                    nInline = 0;
                    nSent = send.Result;
                    await ThreadPoolHop.Instance;
                }
                else
                {
                    nSent = await send.ConfigureAwait(false);
                }
            }
            catch (Exception)
            {
                nSent = -1;
            }

            int nResult;
            lock (Sync)
            {
                if (_socket != socket)
                {
                    _sendPending = false;
                    return;
                }
                if (CloseState != 0)
                {
                    _sendPending = false;
                    // A disconnect waited for this send.
                    if (_closeAfterSend)
                    {
                        _closeAfterSend = false;
                        ShutdownSocket();
                    }
                    return;
                }
                nResult = nSent switch
                {
                    < 0 => -1,
                    0 => SockError.NoData,
                    _ => FillSendBuffer(nSent),
                };
                if (nResult == 0 && _sendUsed != 0)
                {
                    nLength = _sendUsed;
                    continue;
                }
                _sendPending = false;
            }

            if (nResult == -1)
                PostClose(CloseReason.ClosedByPeer);
            else if (SockError.IsError(nResult))
                PostClose((uint)(ushort)nResult << 16);
            return;
        }
    }
}
