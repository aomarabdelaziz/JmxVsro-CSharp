using System.Net;
using System.Net.Sockets;
using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

// A TCP stream of the engine (CSockStream): packet framing, packet security, the handshake of
// both roles, the send queue and file streaming.
//
// The original drove the socket from IOCP completions under the socket's critical section. Here
// one receive loop per socket (async ReceiveAsync) and one send pump (async SendAsync) do the
// same work under the socket lock. Errors are reported to the engine exactly like the proactor
// did: a result with bit 0x8000 closes the session with (result << 16), an I/O failure with
// reason 3, a completed disconnect with reason 6.
public sealed class SockStream
{
    public const ushort OpFileData = 0x1001;
    public const ushort OpHandshake = 0x5000;
    public const ushort OpHandshakeAccept = 0x9000;
    public const int IoBufferSize = 0x2000;
    private const int EncryptLimit = 0x1000;

    // A packet waiting in the send queue: its complete wire bytes.
    private sealed class SendItem
    {
        public required byte[] Data;
        public required int Length;
        public bool FileBlock;
    }

    private readonly NetEngine _engine;
    internal readonly object Sync = new();
    private Socket? _socket;

    // receive state (m_ovRecv, m_pRecvMsg, m_nRecvMsgOffset)
    private readonly byte[] _recvBuf = new byte[IoBufferSize];
    private int _recvUsed;
    private int _recvRead;
    private Msg? _recvMsg;
    private int _recvMsgOffset;

    // send state (m_ovSend, m_pSendQueue, m_pSendMsg, m_nSendMsgOffset)
    private readonly byte[] _sendBuf = new byte[IoBufferSize];
    private int _sendUsed;
    private readonly Queue<SendItem> _sendQueue = new();
    private SendItem? _sendMsg;
    private int _sendMsgOffset;
    private bool _sendPending;
    private bool _closeAfterSend;

    private bool _handshaked;
    private HandshakeState _handshakeState;
    private readonly SecurityState _security = new();
    private readonly KeySender _keySender = new();
    private readonly KeyRecipient _keyRecipient = new();
    private long _lastRecvTick;

    internal SockStream(NetEngine engine)
    {
        _engine = engine;
    }

    public SockRole Role { get; private set; } = SockRole.None;

    // Reason of a disconnect in progress (m_dwCloseState): 0 none, 6 closing (no more sends).
    public uint CloseState { get; private set; }

    public IPEndPoint PeerAddress { get; private set; } = new(IPAddress.Any, 0);
    public IPEndPoint? LocalAddress => _socket?.LocalEndPoint as IPEndPoint;
    internal Session? Session { get; private set; }
    internal ProcessTask? Task { get; private set; }
    public bool IsOpen => _socket != null;

    internal uint GetOwnerSessionId()
    {
        lock (Sync)
            return Session?.Id ?? 0;
    }

    internal void SetSession(Session? session)
    {
        lock (Sync)
            Session = session;
    }

    internal void SetTask(ProcessTask? task)
    {
        lock (Sync)
            Task = task;
    }

    // Milliseconds since the socket last received data.
    internal uint GetIdleTicks() => (uint)(Environment.TickCount64 - Interlocked.Read(ref _lastRecvTick));

    // ---------------------------------------------------------------------------------------
    // Setup

    // Blocking connect (CSockStream::Connect), optionally from a bound local address.
    internal bool Connect(IPEndPoint? bind, IPEndPoint to)
    {
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            if (bind != null)
                socket.Bind(bind);
            socket.Connect(to);
        }
        catch (Exception)
        {
            socket.Dispose();
            return false;
        }
        ResetState();
        lock (Sync)
        {
            _socket = socket;
            Role = SockRole.Connected;
            PeerAddress = to;
        }
        Interlocked.Exchange(ref _lastRecvTick, Environment.TickCount64);
        return true;
    }

    // An accepted connection (PrepareAccept + AcceptPeer).
    internal void Accept(Socket socket)
    {
        ResetState();
        socket.NoDelay = true;
        lock (Sync)
        {
            _socket = socket;
            Role = SockRole.Accepted;
            PeerAddress = socket.RemoteEndPoint as IPEndPoint ?? new IPEndPoint(IPAddress.Any, 0);
        }
        Interlocked.Exchange(ref _lastRecvTick, Environment.TickCount64);
    }

    // Starts the receive loop (AttachToProactor + PostRecv).
    internal void StartReceiving()
    {
        _ = ReceiveLoopAsync();
    }

    private void ResetState()
    {
        lock (Sync)
        {
            _recvUsed = 0;
            _recvRead = 0;
            _recvMsg = null;
            _recvMsgOffset = 0;
            _sendUsed = 0;
            _sendQueue.Clear();
            _sendMsg = null;
            _sendMsgOffset = 0;
            _sendPending = false;
            _closeAfterSend = false;
            Task = null;
            Session = null;
            CloseState = 0;
            _handshaked = false;
            _handshakeState = HandshakeState.None;
            _security.Reset();
            PeerAddress = new IPEndPoint(IPAddress.Any, 0);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Close

    // DisconnectReuse: starts the disconnect of an accepted socket; the session is closed with
    // reason 6 once it completed. 1: started, 2: already in progress, 3: no session (the
    // socket is closed at once for reason 2), 0: could not be started.
    internal byte DisconnectReuse(uint dwReason)
    {
        lock (Sync)
        {
            byte bResult = 0;
            if (Session == null)
                bResult = 3;
            if (CloseState != 0)
                bResult = 2;
            if (bResult != 0 && dwReason == 2)
            {
                CloseSocket();
                return bResult;
            }
            if (bResult == 2)
                return bResult;
            if (_socket == null)
                return 0;

            CloseState = dwReason;
            // A send already handed to the socket still goes out (TransmitFile queued behind
            // it); the receive loop sees the closed socket and completes the disconnect.
            if (_sendPending)
                _closeAfterSend = true;
            else
                ShutdownSocket();
            return 1;
        }
    }

    // CSockStream::Close: drops the queue, closes the socket, clears the state.
    internal void Close()
    {
        lock (Sync)
        {
            _sendQueue.Clear();
            CloseSocket();
            Role = SockRole.None;
        }
        if (!NetEngine.IsShuttingDown)
            ResetState();
    }

    private void ShutdownSocket()
    {
        Socket? socket = _socket;
        if (socket == null)
            return;
        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch (Exception)
        {
        }
        socket.Dispose();
    }

    private void CloseSocket()
    {
        Socket? socket = _socket;
        _socket = null;
        if (socket == null)
            return;
        try
        {
            if (Role == SockRole.Connected)
                socket.Shutdown(SocketShutdown.Send);
        }
        catch (Exception)
        {
        }
        socket.Dispose();
    }

    // ---------------------------------------------------------------------------------------
    // Handshake

    // SendHandshakeRequest (server role): applies the options and sends the first 0x5000.
    // A connected socket waits for the server's request instead.
    internal bool SendHandshakeRequest(HandshakeParam param)
    {
        lock (Sync)
        {
            if (Role == SockRole.Connected)
                return true;

            _security.ApplyHandshakeFlags(param);
            bool bKeyExchange = (_engine.Config.SecurityMode & SecurityMode.KeyExchange) != 0;
            SecurityOptions options = param.Options;
            if (bKeyExchange)
                options |= SecurityOptions.KeyExchange;

            Msg msg = new(OpHandshake);
            msg.WriteByte((byte)options);
            if ((options & SecurityOptions.BlowFish) != 0)
                msg.WriteBytes(param.BlowFishKey.AsSpan(0, 8));
            if ((options & SecurityOptions.CountCrc) != 0)
            {
                msg.WriteUInt32(param.CountSeed);
                msg.WriteUInt32(param.CrcSeed);
            }

            _handshakeState = HandshakeState.BlowFish | HandshakeState.CountCrc;
            if (bKeyExchange)
            {
                Span<byte> serverParam = stackalloc byte[KeySender.ServerParamSize];
                _keySender.GenerateServerParams(serverParam);
                msg.WriteBytes(serverParam);
                _handshakeState |= HandshakeState.KeyExchange;
            }
            return SendQueuedWithLimit(msg) == 0;
        }
    }

    // Count and CRC bytes of a handshake packet the client sends.
    private void SignPacket(Msg msg)
    {
        msg.CountByte = _security.NextCountByte();
        msg.CrcByte = _security.ComputeCrcByte(msg.Data.AsSpan(0, msg.PayloadSize + Msg.HeaderSize));
    }

    private int OnMsgReceived(Msg msg) =>
        _handshaked ? OnMsgReceivedAfterHandshake(msg) : OnMsgReceivedBeforeHandshake(msg);

    private int OnMsgReceivedBeforeHandshake(Msg msg)
    {
        int nResult = 0;
        bool bDone = false;
        try
        {
            if (Role == SockRole.Connected)
            {
                // client: the server's options (first 0x5000) or its proof (second 0x5000)
                ushort wOpcode = msg.Opcode;
                if (wOpcode != OpHandshake)
                {
                    NetEngineLog.Write(0x1000000,
                        $"_OnMsgReceivedBeforeHandshake() - message before the handshake[MsgID: 0x{wOpcode:x}]");
                    return FailHandshake();
                }

                HandshakeParam param = new() { Options = (SecurityOptions)msg.ReadByte() };
                if ((param.Options & SecurityOptions.BlowFish) != 0)
                    msg.ReadBytes(param.BlowFishKey);
                if ((param.Options & SecurityOptions.CountCrc) != 0)
                {
                    param.CountSeed = msg.ReadUInt32();
                    param.CrcSeed = msg.ReadUInt32();
                }

                if ((param.Options & SecurityOptions.Challenge) != 0)
                {
                    Span<byte> proof = stackalloc byte[8];
                    msg.ReadBytes(proof);
                    if (!_keyRecipient.CheckPeerValue(proof))
                    {
                        NetEngineLog.Write(0x1000000,
                            $"ACTIVE_SESSION::_OnMsgReceivedBeforeHandshake() - Handshake ServerSignature Error[MsgID: 0x{msg.Opcode:x}]");
                        return FailHandshake();
                    }

                    Span<byte> key = stackalloc byte[8];
                    _keyRecipient.GetFinalKey(key);
                    _security.BlowFish.Initialize(key);

                    Msg accept = new(OpHandshakeAccept);
                    SignPacket(accept);
                    nResult = SendQueuedWithLimit(accept);
                    bDone = true;
                }
                else
                {
                    _security.ApplyHandshakeFlags(param);
                    if ((param.Options & SecurityOptions.KeyExchange) != 0)
                    {
                        Span<byte> server = stackalloc byte[KeySender.ServerParamSize];
                        msg.ReadBytes(server);
                        _keyRecipient.AcceptServerParams(server);
                        Span<byte> challenge = stackalloc byte[KeyRecipient.ChallengeSize];
                        _keyRecipient.MakeResponse(challenge);

                        Msg reply = new(OpHandshake);
                        reply.WriteBytes(challenge);
                        SignPacket(reply);
                        nResult = SendQueuedWithLimit(reply);
                    }
                    else
                    {
                        Msg accept = new(OpHandshakeAccept);
                        if ((param.Options & SecurityOptions.CountCrc) != 0)
                            SignPacket(accept);
                        nResult = SendQueuedWithLimit(accept);
                        bDone = true;
                    }
                }
            }
            else
            {
                // server: the client's key exchange answer or its final 0x9000
                HandshakeState state = _handshakeState;
                if (state == HandshakeState.None)
                {
                    NetEngineLog.Write(0x1000000,
                        $"_OnMsgReceivedBeforeHandshake() - Initialize [MsgID: 0x{msg.Opcode:x}]");
                    return FailHandshake();
                }

                ushort wOpcode = msg.Opcode;
                if (wOpcode == OpHandshake)
                {
                    if ((state & HandshakeState.BlowFish) == 0 || (state & HandshakeState.CountCrc) == 0
                        || (state & HandshakeState.KeyExchange) == 0)
                    {
                        NetEngineLog.Write(0x1000000,
                            $"_OnMsgReceivedBeforeHandshake() - Handshake Failed:{(int)state} [MsgID: 0x{OpHandshake:x}]");
                        return FailHandshake();
                    }
                    int nSize = msg.PayloadSize;
                    if (nSize != KeyRecipient.ChallengeSize)
                    {
                        NetEngineLog.Write(0x1000000,
                            $"_OnMsgReceivedBeforeHandshake() - Handshake Recipient Size:{nSize} [MsgID: 0x{OpHandshake:x}]");
                        return FailHandshake();
                    }

                    Span<byte> challenge = stackalloc byte[KeyRecipient.ChallengeSize];
                    msg.ReadBytes(challenge);
                    if (!_keySender.VerifyChallenge(challenge))
                    {
                        NetEngineLog.Write(0x1000000,
                            $"_OnMsgReceivedBeforeHandshake() - Handshake RecipientInfo Error [MsgID: 0x{msg.Opcode:x}]");
                        return FailHandshake();
                    }

                    Msg reply = new(OpHandshake);
                    reply.WriteByte((byte)SecurityOptions.Challenge);
                    Span<byte> proof = stackalloc byte[8];
                    _keySender.MakeChallenge(proof);
                    reply.WriteBytes(proof);
                    nResult = SendQueuedWithLimit(reply);

                    Span<byte> key = stackalloc byte[8];
                    _keySender.GetFinalKey(key);
                    _security.BlowFish.Initialize(key);
                    _handshakeState |= HandshakeState.Challenge;
                }
                else if (wOpcode == OpHandshakeAccept)
                {
                    if (!PacketSecurity.ModeCheck(_engine.Config.SecurityMode, _handshakeState))
                    {
                        NetEngineLog.Write(0x1000000,
                            $"SecurityModeCheck - Mode:{(int)_engine.Config.SecurityMode}, Handshake:{(int)_handshakeState}");
                        return FailHandshake();
                    }
                    bDone = true;
                }
                else
                {
                    NetEngineLog.Write(0x1000000,
                        $"_OnMsgReceivedBeforeHandshake() - message before the handshake[MsgID: 0x{wOpcode:x}]");
                    return FailHandshake();
                }
            }
        }
        catch (MsgReadException)
        {
            // The original's readers threw out of the completion handler; the socket was
            // closed the same way as for a failed handshake.
            return FailHandshake();
        }

        if (nResult != 0)
            return nResult;
        if (bDone)
            SetHandshaked();
        return 0;
    }

    private int FailHandshake()
    {
        _handshakeState = HandshakeState.None;
        return SockError.Handshake;
    }

    private void SetHandshaked()
    {
        _handshaked = true;
        Session?.PostHandshakeEvent();
    }

    private int OnMsgReceivedAfterHandshake(Msg msg)
    {
        if (msg.Opcode == OpFileData)
            return HandleFileTransferData(msg);
        ProcessTask? task = Task;
        if (task == null || !task.Queue.Push(msg))
            return SockError.NoHandler;
        return 0;
    }

    // ---------------------------------------------------------------------------------------
    // Sending

    // SendMsg: only after the handshake.
    internal int SendMsg(Msg msg)
    {
        lock (Sync)
        {
            if (_security.Options != SecurityOptions.None && _handshaked)
                return SendQueuedWithLimit(msg);
            return SockError.Handshake;
        }
    }

    // Wire size of a queued packet: encrypted packets are padded to 8 bytes after the size word.
    private static int WireSize(ushort wSizeField)
    {
        int nSize = wSizeField & Msg.SizeMask;
        if ((wSizeField & Msg.EncryptedFlag) != 0)
            return BlowFish.AlignUp8(nSize + 4) + 2;
        return nSize + Msg.HeaderSize;
    }

    // PrepareOutgoingMsg + EncodeOutgoingPacket: the wire bytes of the message, with count/CRC
    // and encryption applied once the session is handshaked (and not trusted).
    private int PrepareOutgoing(Msg msg, out SendItem? item)
    {
        item = null;
        if (CloseState == CloseReason.DisconnectDone || _socket == null)
            return SockError.Failed;

        int nPlain = msg.PayloadSize + Msg.HeaderSize;
        byte[] data = new byte[Math.Max(nPlain, WireSize(msg.SizeField))];
        msg.Data.AsSpan(0, Math.Min(msg.Data.Length, data.Length)).CopyTo(data);

        bool bTrusted = Session?.Trusted == true;
        if (_handshaked && !bTrusted)
        {
            if ((_security.Options & SecurityOptions.CountCrc) != 0)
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

            bool bBlowFish = (_security.Options & SecurityOptions.BlowFish) != 0;
            if (bBlowFish && msg.IsEncrypted)
            {
                int nPadded = BlowFish.AlignUp8(msg.PayloadSize + 4);
                if (nPadded + 2 > EncryptLimit)
                {
                    NetEngineLog.Write(0x1000000,
                        $"message too big to be encrypted, sending it plain [msgid: 0x{msg.Opcode:x}]");
                    msg.ClearEncryptFlag();
                    data[1] &= 0x7F;
                }
                else
                {
                    byte[] encrypted = new byte[nPadded + 2];
                    encrypted[0] = data[0];
                    encrypted[1] = data[1];
                    _security.BlowFish.Encrypt(data.AsSpan(2, msg.PayloadSize + 4), encrypted.AsSpan(2));
                    item = new SendItem { Data = encrypted, Length = encrypted.Length };
                    return 0;
                }
            }
            else if (!bBlowFish && msg.IsEncrypted)
            {
                NetEngineLog.Write(0x1000000,
                    $"encryption requested on a session that does not support it [msgid: 0x{msg.Opcode:x}]");
                msg.ClearEncryptFlag();
                data[1] &= 0x7F;
            }
        }

        // Without encoding an encrypted flag stays (trusted sessions): the packet goes out
        // padded, as the original's send buffer copied it.
        int nWire = WireSize((ushort)(data[0] | (data[1] << 8)));
        item = new SendItem { Data = data, Length = nWire };
        return 0;
    }

    // SendQueuedWithLimit (send mode 1, the mode every server uses).
    private int SendQueuedWithLimit(Msg msg)
    {
        int nResult = PrepareOutgoing(msg, out SendItem? item);
        if (nResult != 0)
            return nResult;

        int nLimit = _engine.Config.Sockets[Role == SockRole.Connected ? 1 : 0].SendQueueLimit;
        if (nLimit != -1 && (uint)_sendQueue.Count > (uint)nLimit)
        {
            NetEngineLog.Write(_engine.Config.PeerNotRespondingLogFlags, $"NERR_PEER_DOESNT_RESPONSE - {(int)Role}:{nLimit}");
            return SockError.PeerNotResponding;
        }

        _sendQueue.Enqueue(item!);
        if (!_sendPending)
            return FillSendBuffer(0);
        return 0;
    }

    // FillSendBuffer: drops the sent bytes, copies queued packets into the send buffer (a
    // completed file block produces the next one) and sends the buffer.
    private int FillSendBuffer(int nSent)
    {
        if (nSent != 0)
        {
            _sendUsed -= nSent;
            if (_sendUsed > 0)
                Buffer.BlockCopy(_sendBuf, nSent, _sendBuf, 0, _sendUsed);
        }

        while (_sendMsg != null || _sendQueue.TryDequeue(out _sendMsg))
        {
            SendItem item = _sendMsg!;
            int nNeed = item.Length - _sendMsgOffset;
            int nCopy = Math.Min(nNeed, IoBufferSize - _sendUsed);
            if (nCopy > 0)
            {
                item.Data.AsSpan(_sendMsgOffset, nCopy).CopyTo(_sendBuf.AsSpan(_sendUsed));
                _sendUsed += nCopy;
                _sendMsgOffset += nCopy;
            }
            else
            {
                nCopy = 0;
            }
            if (nCopy != nNeed)
                break;

            _sendMsg = null;
            _sendMsgOffset = 0;
            if (item.FileBlock)
            {
                // The block is in the send buffer now: its array goes back to the pool.
                System.Buffers.ArrayPool<byte>.Shared.Return(item.Data);
                int nResult = SendNextFileBlock(item.Length);
                if (nResult != 0)
                    return nResult;
            }
        }

        // While the send pump runs it sends what was added here itself (see SendPumpAsync).
        if (_sendUsed == 0 || _sendPending)
            return 0;
        return PostSend();
    }

    // Starts the send pump for the filled send buffer.
    private int PostSend()
    {
        Socket? socket = _socket;
        if (socket == null)
            return SockError.Failed;
        _sendPending = true;
        _ = SendPumpAsync(socket, _sendUsed);
        return 0;
    }

    // Sends the send buffer until it is empty. The original got one IOCP completion per send;
    // here one loop does the sends one after the other. (A version that started the next send
    // from the completion of the previous one recursed when sends completed at once, as with a
    // fast client, and overflowed the stack on large files.) After a number of sends that
    // completed at once the loop moves to the thread pool, so the thread that started it (the
    // main task when a file is requested) is not held for a whole file.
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
                if (nSent < 0)
                    nResult = -1;
                else if (nSent == 0)
                    nResult = SockError.NoData;
                else
                    nResult = FillSendBuffer(nSent);

                if (nResult == 0 && _sendUsed != 0)
                {
                    nLength = _sendUsed;
                    continue;
                }
                _sendPending = false;
            }

            if (nResult == -1)
                _engine.CloseHandler(this, CloseReason.ClosedByPeer);
            else if (SockError.IsError(nResult))
                _engine.CloseHandler(this, (uint)(ushort)nResult << 16);
            return;
        }
    }

    // "await ThreadPoolHop.Instance" continues on a thread-pool thread.
    private sealed class ThreadPoolHop : System.Runtime.CompilerServices.ICriticalNotifyCompletion
    {
        public static readonly ThreadPoolHop Instance = new();
        public ThreadPoolHop GetAwaiter() => this;
        public bool IsCompleted => false;
        public void GetResult() { }
        public void OnCompleted(Action continuation) =>
            ThreadPool.QueueUserWorkItem(static c => ((Action)c!)(), continuation);
        public void UnsafeOnCompleted(Action continuation) =>
            ThreadPool.UnsafeQueueUserWorkItem(static c => ((Action)c!)(), continuation);
    }

    // ---------------------------------------------------------------------------------------
    // File streaming

    // SendFile: starts streaming the session's open file.
    internal int SendFile(TransferFile? file, bool bSeek)
    {
        lock (Sync)
        {
            if (file != null && file.IsOpen)
            {
                if (bSeek)
                    file.Seek(Session?.Id ?? 0);
                return SendNextFileBlock(0);
            }
            NetEngineLog.Write(0x2000000, "CSockStream::SendFile() - not a valid file!");
            return SockError.InvalidFile;
        }
    }

    // Counts the block that was sent (dwBytes on the wire), finishes the transfer at the end of
    // the file or queues the next block.
    private int SendNextFileBlock(int nWireBytes)
    {
        Session? session = Session;
        if (session == null)
        {
            NetEngineLog.Write(0x2000000, "CSockStream::_OnFileSent() - the bound session is NULL!");
            return SockError.Null;
        }
        TransferFile? file = session.File;
        if (file == null)
        {
            NetEngineLog.Write(0x2000000, "CSockStream::_OnFileSent() - the session's WorkingFile is NULL");
            return SockError.NoFile;
        }

        uint dwData = nWireBytes != 0 ? (uint)(nWireBytes - Msg.HeaderSize) : 0;
        if (session.AddSent(dwData))
        {
            session.FinishTransfer(true);
            return 0;
        }

        // Pooled: a file streams thousands of blocks, and each is copied into the send buffer at once.
        byte[] data = System.Buffers.ArrayPool<byte>.Shared.Rent(Msg.HeaderSize + TransferFile.ReadBlockSize);
        int nRead = file.Read(session.Id, data.AsSpan(Msg.HeaderSize));
        if (nRead <= 0 || nRead > Msg.SizeMask)
            return SockError.InvalidFile;
        data[0] = (byte)nRead;
        data[1] = (byte)(nRead >> 8);
        data[2] = OpFileData & 0xFF;
        data[3] = OpFileData >> 8;
        _sendQueue.Enqueue(new SendItem { Data = data, Length = nRead + Msg.HeaderSize, FileBlock = true });
        if (_sendPending || _sendUsed != 0)
            return 0;
        return FillSendBuffer(0);
    }

    // HandleFileTransferData: a received block goes into the session's file.
    private int HandleFileTransferData(Msg msg)
    {
        Session? session = Session;
        if (session == null)
            return SockError.Null;
        TransferFile? file = session.File;
        if (file == null || !file.IsOpen)
            return SockError.NoFile;

        int nWritten = file.Write(session.Id, msg.Data.AsSpan(msg.ReadPos, msg.PayloadSize));
        if (nWritten != msg.PayloadSize)
            session.FinishTransfer(false);
        else if (session.AddReceived((uint)nWritten))
            session.FinishTransfer(true);
        msg.SkipRemaining();
        return 0;
    }

    // ---------------------------------------------------------------------------------------
    // Receiving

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

    // ProcessRecvData: cuts the received bytes into packets, decodes them and dispatches them.
    private int ProcessRecvData(int nBytes)
    {
        Interlocked.Exchange(ref _lastRecvTick, Environment.TickCount64);
        if (Task == null)
            return SockError.NoTask;
        _recvUsed += nBytes;

        int nResult;
        for (;;)
        {
            Msg? msg = _recvMsg;
            if (msg != null)
            {
                int nNeed;
                if ((_security.Options & SecurityOptions.BlowFish) != 0 && msg.IsEncrypted)
                    nNeed = WireSize(msg.SizeField) - _recvMsgOffset;
                else
                    nNeed = (msg.PayloadSize + Msg.HeaderSize) - _recvMsgOffset;

                if (nNeed > (ushort)(msg.Capacity - msg.WritePos))
                {
                    nResult = SockError.BadSize;
                    goto failed;
                }

                int nCopy = Math.Min(nNeed, _recvUsed - _recvRead);
                if (nCopy > 0)
                {
                    _recvBuf.AsSpan(_recvRead, nCopy).CopyTo(msg.Data.AsSpan(_recvMsgOffset));
                    _recvRead += nCopy;
                }
                else
                {
                    nCopy = 0;
                }
                _recvMsgOffset += nCopy;
                if (nCopy != nNeed)
                    return CompactRecvBuffer();

                nResult = DecodeRecvPacket(out int nSize);
                if (nResult != 0)
                    goto failed;

                msg.ReadPos = Msg.HeaderSize;
                if (nSize + Msg.HeaderSize > msg.Capacity)
                {
                    nResult = SockError.BadSize;
                    goto failed;
                }
                msg.WritePos = nSize + Msg.HeaderSize;
                msg.SessionId = Session?.Id ?? 0;
                nResult = OnMsgReceived(msg);
                if (nResult != 0)
                    goto failed;
                _recvMsg = null;
                _recvMsgOffset = 0;
            }

            if (_recvUsed - _recvRead < Msg.HeaderSize)
                return CompactRecvBuffer();

            // Next packet: its header first.
            msg = new Msg();
            _recvMsg = msg;
            _recvBuf.AsSpan(_recvRead, Msg.HeaderSize).CopyTo(msg.Data);
            _recvRead += Msg.HeaderSize;
            _recvMsgOffset = Msg.HeaderSize;

            int nTotal = msg.PayloadSize + Msg.HeaderSize;
            if (nTotal > Msg.InlineCapacity)
            {
                if (nTotal > Msg.SizeMask)
                {
                    nResult = SockError.BadSize;
                    goto failed;
                }
                msg.AllocLargeBuffer(nTotal);
            }
        }

    failed:
        _recvMsg = null;
        _recvMsgOffset = 0;
        return nResult;
    }

    // PostRecv: moves the unread bytes to the front of the receive buffer.
    private int CompactRecvBuffer()
    {
        int nRest = _recvUsed - _recvRead;
        if (nRest > 0 && _recvRead > 0)
            Buffer.BlockCopy(_recvBuf, _recvRead, _recvBuf, 0, nRest);
        _recvUsed = Math.Max(nRest, 0);
        _recvRead = 0;
        return 0;
    }

    // DecodeRecvPacket: decrypts the packet and checks its count and CRC bytes.
    private int DecodeRecvPacket(out int nSize)
    {
        Msg msg = _recvMsg!;
        ushort wSizeField = msg.SizeField;
        nSize = wSizeField & Msg.SizeMask;
        if (Session?.Trusted == true)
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
}
