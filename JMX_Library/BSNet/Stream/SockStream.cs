using System.Net;
using System.Net.Sockets;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

/// <summary>
/// A TCP stream of the engine (CSockStream): packet framing, packet security, the handshake of
/// both roles, the send queue and file streaming. The parts live in the partial files
/// <c>.Handshake</c>, <c>.Send</c>, <c>.Receive</c> and <c>.Files</c>.
/// </summary>
/// <remarks>
/// The original drove the socket from IOCP completions under the socket's critical section. Here
/// one receive loop per socket (<see cref="Socket.ReceiveAsync(Memory{byte}, SocketFlags, CancellationToken)"/>)
/// and one send pump do the same work under <see cref="Sync"/>. Errors reach the engine like the
/// proactor reported them: a result with bit 0x8000 closes the session with (result &lt;&lt; 16), an
/// I/O failure with reason 3, a completed disconnect with reason 6.
/// </remarks>
public sealed partial class SockStream
{
    public const ushort OpFileData = 0x1001;
    public const ushort OpHandshake = 0x5000;
    public const ushort OpHandshakeAccept = 0x9000;
    public const int IoBufferSize = 0x2000;

    private readonly NetEngine _engine;

    /// <summary>The socket's lock: every state change of the stream happens under it.</summary>
    internal readonly object Sync = new();

    private Socket? _socket;
    private long _lastRecvTick;

    // Packet security of the session (set up by the handshake).
    private bool _handshaked;
    private HandshakeState _handshakeState;
    private readonly SecurityState _security = new();
    private readonly KeySender _keySender = new();
    private readonly KeyRecipient _keyRecipient = new();

    internal SockStream(NetEngine engine)
    {
        _engine = engine;
    }

    public SockRole Role { get; private set; } = SockRole.None;

    /// <summary>Reason of a disconnect in progress (m_dwCloseState): 0 none, 6 closing (no more sends).</summary>
    public uint CloseState { get; private set; }

    public IPEndPoint PeerAddress { get; private set; } = new(IPAddress.Any, 0);
    public IPEndPoint? LocalAddress => _socket?.LocalEndPoint as IPEndPoint;
    internal Session? Session { get; private set; }
    internal ProcessTask? Task { get; private set; }
    public bool IsOpen => _socket != null;

    private bool IsTrusted => Session?.Trusted == true;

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

    /// <summary>Milliseconds since the socket last received data.</summary>
    internal uint GetIdleTicks() => (uint)(Environment.TickCount64 - Interlocked.Read(ref _lastRecvTick));

    private void TouchReceiveClock() => Interlocked.Exchange(ref _lastRecvTick, Environment.TickCount64);

    // ---------------------------------------------------------------------------------------
    // Setup

    /// <summary>Blocking connect (CSockStream::Connect), optionally from a bound local address.</summary>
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
        Attach(socket, SockRole.Connected, to);
        return true;
    }

    /// <summary>An accepted connection (PrepareAccept + AcceptPeer).</summary>
    internal void Accept(Socket socket)
    {
        socket.NoDelay = true;
        Attach(socket, SockRole.Accepted, socket.RemoteEndPoint as IPEndPoint ?? new IPEndPoint(IPAddress.Any, 0));
    }

    private void Attach(Socket socket, SockRole role, IPEndPoint peer)
    {
        ResetState();
        lock (Sync)
        {
            _socket = socket;
            Role = role;
            PeerAddress = peer;
        }
        TouchReceiveClock();
    }

    /// <summary>Starts the receive loop (AttachToProactor + PostRecv).</summary>
    internal void StartReceiving()
    {
        _ = ReceiveLoopAsync();
    }

    private void ResetState()
    {
        lock (Sync)
        {
            ResetReceiveState();
            ResetSendState();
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

    /// <summary>
    /// DisconnectReuse: starts the disconnect of an accepted socket; the session is closed with
    /// reason 6 once it completed. 1: started, 2: already in progress, 3: no session (the socket
    /// is closed at once for reason 2), 0: could not be started.
    /// </summary>
    internal byte DisconnectReuse(uint dwReason)
    {
        lock (Sync)
        {
            byte bResult = 0;
            if (Session == null)
                bResult = 3;
            if (CloseState != 0)
                bResult = 2;
            if (bResult != 0 && dwReason == CloseReason.StaleSession)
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

    /// <summary>CSockStream::Close: drops the queue, closes the socket, clears the state.</summary>
    internal void Close()
    {
        lock (Sync)
        {
            DropSendQueue();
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
}
