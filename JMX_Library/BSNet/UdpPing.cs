using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace OpenVSRO.BSNet;

/// <summary>
/// UDP round-trip measurement, server side (CUdpPingServer): clients send 16-byte "REQ"
/// datagrams with a timestamp in bytes 8..15, and the server echoes them as "ACK" with the same
/// timestamp. FarmManager (port 15850) and GatewayServer (15851) run it.
/// </summary>
/// <remarks>
/// One thread receives and answers with blocking socket calls. A ping allocates nothing: the
/// buffers and the client address are reused. The counters for the module window are written
/// without locks; <see cref="LastClient"/> and <see cref="LastPing"/> are built only when read.
/// </remarks>
public sealed class UdpPingServer : IDisposable
{
    public const ushort Port = 15851;       // 2008 framework
    public const ushort Port2007 = 15850;   // 2007 framework (FarmManager 0x459820)
    public const int PacketSize = 16;

    private const int ReceiveBufferSize = 0x1000;
    private const int TimestampOffset = 8;

    private Socket? _socket;
    private Thread? _thread;
    private volatile bool _started;
    private long _answered;
    private long _lastPingTicks;            // UTC ticks of the last answer, 0 before the first
    private SocketAddress? _lastClient;     // a copy, replaced when another client pings

    public bool IsOpen => _socket is not null;

    // Not in the original: state and counters for the module window.
    public bool IsRunning => _started && _socket is not null;
    public ushort BoundPort { get; private set; }
    public long Answered => Interlocked.Read(ref _answered);

    public EndPoint? LastClient =>
        Volatile.Read(ref _lastClient) is { } address ? new IPEndPoint(IPAddress.Any, 0).Create(address) : null;

    public DateTime? LastPing =>
        Interlocked.Read(ref _lastPingTicks) is var ticks && ticks != 0
            ? new DateTime(ticks, DateTimeKind.Utc).ToLocalTime()
            : null;

    /// <summary>
    /// A UDP socket bound to host:port (empty host: any address) and a receive thread that waits
    /// for <see cref="Resume"/>. False when the socket cannot be bound.
    /// </summary>
    public bool Open(string host, ushort port)
    {
        if (_socket is not null)
            return true;

        Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Bind(new IPEndPoint(ResolveBindAddress(host), port));
            BoundPort = port;
        }
        catch (SocketException)
        {
            socket.Dispose();
            return false;
        }
        _socket = socket;
        _started = false;
        _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "UdpPingServer" };
        return true;
    }

    /// <summary>Starts the receive thread. False without an open socket.</summary>
    public bool Resume()
    {
        if (_thread is not { } thread)
            return false;
        if (!_started)
        {
            _started = true;
            thread.Start();
        }
        return true;
    }

    /// <summary>Closes the socket and waits for the receive thread.</summary>
    public void Stop()
    {
        if (_socket is not { } socket)
            return;
        _socket = null;
        socket.Dispose();
        if (_started)
            _thread?.Join();
        _thread = null;
        _started = false;
    }

    public void Dispose() => Stop();

    // inet_addr, then the host name; an unknown name binds to any address.
    private static IPAddress ResolveBindAddress(string host)
    {
        if (host.Length == 0)
            return IPAddress.Any;
        if (IPAddress.TryParse(host, out IPAddress? parsed))
            return parsed;
        try
        {
            return Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? IPAddress.Any;
        }
        catch (SocketException)
        {
            return IPAddress.Any;
        }
    }

    private void ReceiveLoop()
    {
        if (_socket is not { } socket)
            return;
        byte[] request = new byte[ReceiveBufferSize];
        byte[] ack = new byte[PacketSize];
        ack[0] = (byte)'A';
        ack[1] = (byte)'C';
        ack[2] = (byte)'K';
        SocketAddress client = new(AddressFamily.InterNetwork);

        for (;;)
        {
            int received;
            try
            {
                received = socket.ReceiveFrom(request, SocketFlags.None, client);
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.ConnectionReset or SocketError.MessageSize)
            {
                // ICMP port unreachable of an earlier ACK, or a datagram above 4 KB (not a ping).
                // The original's thread ended on the second one; here the service goes on.
                continue;
            }
            catch (SocketException e)
            {
                Debug.WriteLine($"recvfrom failed! [err: {(int)e.SocketErrorCode}]");
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (received < 3 || request[0] != 'R' || request[1] != 'E' || request[2] != 'Q')
                continue;

            // The timestamp is echoed; bytes the request did not have are zero (as the original,
            // which cleared its whole buffer before every receive).
            Span<byte> timestamp = ack.AsSpan(TimestampOffset);
            int present = Math.Clamp(received - TimestampOffset, 0, timestamp.Length);
            request.AsSpan(TimestampOffset, present).CopyTo(timestamp);
            timestamp[present..].Clear();
            try
            {
                socket.SendTo(ack, SocketFlags.None, client);
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                Debug.WriteLine("failed to send ack!");
                continue;
            }
            RecordAnswer(client);
        }
    }

    // The window's counters: the count, the time, and a copy of the client address (made only
    // when another client pings).
    private void RecordAnswer(SocketAddress client)
    {
        Interlocked.Increment(ref _answered);
        Interlocked.Exchange(ref _lastPingTicks, DateTime.UtcNow.Ticks);
        SocketAddress? last = Volatile.Read(ref _lastClient);
        if (last is null || !last.Equals(client))
        {
            SocketAddress copy = new(client.Family, client.Size);
            client.Buffer.Span[..client.Size].CopyTo(copy.Buffer.Span);
            Volatile.Write(ref _lastClient, copy);
        }
    }
}
