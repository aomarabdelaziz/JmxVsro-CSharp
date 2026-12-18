using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace OpenVSRO.BSNet;

// UDP round-trip measurement, server side (CUdpPingServer). Clients send 16-byte "REQ"
// datagrams carrying a timestamp in bytes 8..15; the server echoes them as "ACK" with the same
// timestamp.
public sealed class UdpPingServer : IDisposable
{
    public const ushort Port = 15851;       // 2008 framework
    public const ushort Port2007 = 15850;   // 2007 framework (FarmManager 0x459820)
    public const int PacketSize = 16;

    private Socket? _socket;
    private Thread? _thread;
    private volatile bool _started;

    public bool IsOpen => _socket != null;
    // Not in the original: counters for the module window.
    public bool IsRunning => _started && _socket != null;
    public ushort BoundPort { get; private set; }
    public long Answered => Interlocked.Read(ref _answered);
    public EndPoint? LastClient { get; private set; }
    public DateTime? LastPing { get; private set; }
    private long _answered;

    // Open: a UDP socket bound to host:port (empty host: any address) and a receive thread that
    // waits for Resume. False when the socket cannot be bound.
    public bool Open(string host, ushort wPort)
    {
        if (_socket != null)
            return true;
        IPAddress address = IPAddress.Any;
        if (host.Length != 0)
        {
            // inet_addr, then the host name; an unknown name binds to any address.
            if (!IPAddress.TryParse(host, out IPAddress? parsed))
            {
                try
                {
                    parsed = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                }
                catch (SocketException)
                {
                    parsed = null;
                }
            }
            address = parsed ?? IPAddress.Any;
        }

        Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Bind(new IPEndPoint(address, wPort));
            BoundPort = wPort;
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

    // Resume: starts the receive thread. False without an open socket.
    public bool Resume()
    {
        Thread? thread = _thread;
        if (thread == null)
            return false;
        if (!_started)
        {
            _started = true;
            thread.Start();
        }
        return true;
    }

    // Closes the socket and waits for the receive thread.
    public void Stop()
    {
        Socket? socket = _socket;
        if (socket == null)
            return;
        _socket = null;
        socket.Dispose();
        if (_started)
            _thread?.Join();
        _thread = null;
        _started = false;
    }

    public void Dispose() => Stop();

    private void ReceiveLoop()
    {
        Socket? socket = _socket;
        if (socket == null)
            return;
        byte[] buf = new byte[0x1000];
        byte[] ack = new byte[PacketSize];
        for (;;)
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            int nReceived;
            try
            {
                Array.Clear(buf);
                nReceived = socket.ReceiveFrom(buf, ref from);
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset)
            {
                // ICMP port unreachable of an earlier ACK.
                Debug.WriteLine("unreachable host!");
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

            if (nReceived >= 3 && buf[0] == 'R' && buf[1] == 'E' && buf[2] == 'Q')
            {
                Array.Clear(ack);
                ack[0] = (byte)'A';
                ack[1] = (byte)'C';
                ack[2] = (byte)'K';
                buf.AsSpan(8, 8).CopyTo(ack.AsSpan(8));
                try
                {
                    socket.SendTo(ack, from);
                    Interlocked.Increment(ref _answered);
                    LastClient = from;
                    LastPing = DateTime.Now;
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException)
                {
                    Debug.WriteLine("failed to send ack!");
                }
            }
        }
    }
}
