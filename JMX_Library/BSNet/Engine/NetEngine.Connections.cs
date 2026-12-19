using System.Net;
using System.Net.Sockets;

namespace OpenVSRO.BSNet;

// Connections: outgoing connects, the listener and the keep-alive targets the maintainer
// reconnects.
public sealed partial class NetEngine
{
    private readonly KeepAliveList _keepAlive = new();
    private Socket? _listener;
    private CancellationTokenSource? _listenCancel;

    public IPEndPoint? ListenEndPoint => _listener?.LocalEndPoint as IPEndPoint;

    /// <summary>
    /// Connects to the host (blocking) and creates a session for the task (0: the configured task
    /// of connected sockets). <paramref name="nKeepAlive"/> 1 also adds a keep-alive entry,
    /// connected or not. Returns the session ID, 0 on failure.
    /// </summary>
    public uint Connect(string host, ushort wPort, string? bindIP, uint dwTaskId, int nKeepAlive)
    {
        IPAddress? bind = ResolveHostIPv4(OrDefaultBind(bindIP));
        IPAddress? to = ResolveHostIPv4(host);
        if (to == null || bind == null)
            return 0;
        return ConnectEndPoint(new IPEndPoint(to, wPort), BindEndPoint(bind), dwTaskId, nKeepAlive == 1);
    }

    private static IPEndPoint? BindEndPoint(IPAddress bind) => bind.Equals(IPAddress.Any) ? null : new IPEndPoint(bind, 0);

    /// <summary>The address given, or <see cref="NetEngineConfig.DefaultBindIP"/> without one.</summary>
    private string? OrDefaultBind(string? address) => string.IsNullOrEmpty(address) ? Config.DefaultBindIP : address;

    private uint ConnectEndPoint(IPEndPoint to, IPEndPoint? bind, uint dwTaskId, bool bKeepAlive)
    {
        SockStream sock = new(this);
        if (!sock.Connect(bind, to))
        {
            if (bKeepAlive)
                _keepAlive.Add(to, bind, dwTaskId, 0);
            return 0;
        }

        if (dwTaskId == 0)
            dwTaskId = Config.Sockets[(int)SockRole.Connected].SessionTaskId;
        // The keep-alive entry is published before a concurrent close can clear the new ID.
        lock (_sessions.Sync)
        {
            uint dwSessionId = _sessions.CreateNewSession(sock, dwTaskId);
            if (dwSessionId == 0)
                sock.Close();
            if (bKeepAlive)
                _keepAlive.Add(to, bind, dwTaskId, dwSessionId);
            return dwSessionId;
        }
    }

    /// <summary>Listens on the address (null: any) with the configured number of pending accepts.</summary>
    public bool Listen(string? ip, ushort wPort)
    {
        if ((Config.Flags & NetEngineFlags.Server) == 0)
            return false;
        IPAddress? address = ResolveHostIPv4(OrDefaultBind(ip));
        if (address == null)
            return false;

        StopListening();
        Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            listener.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Bind(new IPEndPoint(address, wPort));
            listener.Listen(int.MaxValue);
        }
        catch (Exception)
        {
            listener.Dispose();
            return false;
        }

        _listener = listener;
        _listenCancel = new CancellationTokenSource();
        int nAccepts = Math.Max(Config.AcceptCount, 10);
        for (int i = 0; i < nAccepts; ++i)
            _ = AcceptLoopAsync(listener, _listenCancel.Token);
        return true;
    }

    private void StopListening()
    {
        _listenCancel?.Cancel();
        _listener?.Dispose();
        _listener = null;
    }

    private async Task AcceptLoopAsync(Socket listener, CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            Socket accepted;
            try
            {
                accepted = await listener.AcceptAsync(cancel).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            SockStream sock = new(this);
            sock.Accept(accepted);
            if (_sessions.CreateNewSession(sock, Config.Sockets[(int)SockRole.Accepted].SessionTaskId) == 0)
                sock.Close();
        }
    }

    /// <summary>Closes the session of a socket after an I/O error (Proactor_NotifyHandlerClosed).</summary>
    internal void CloseHandler(SockStream sock, uint dwReason)
    {
        if (s_bShutdown)
            return;
        DisconnectSession(sock.GetOwnerSessionId(), dwReason);
    }

    // ---------------------------------------------------------------------------------------
    // Keep-alive targets

    public void AddKeepAliveTarget(string host, ushort wPort, string? bindIP, uint dwTaskId, uint dwSessionId)
    {
        IPAddress? bind = ResolveHostIPv4(OrDefaultBind(bindIP));
        IPAddress? to = ResolveHostIPv4(host);
        if (to == null || bind == null)
            return;
        _keepAlive.Add(new IPEndPoint(to, wPort), BindEndPoint(bind), dwTaskId, dwSessionId);
    }

    public bool RemoveKeepAliveTarget(uint dwSessionId) => _keepAlive.Remove(dwSessionId);

    internal void ClearKeepAliveSession(uint dwSessionId) => _keepAlive.ClearSession(dwSessionId);

    /// <summary>Reconnects every target without a session (KeepAlive_TryConnect, maintainer thread).</summary>
    internal void TryKeepAliveConnect()
    {
        foreach (KeepAliveList.Entry entry in _keepAlive.TakeDisconnected())
        {
            SockStream sock = new(this);
            if (sock.Connect(entry.Bind, entry.To))
            {
                lock (_sessions.Sync)
                {
                    uint dwTask = entry.TaskId != 0 ? entry.TaskId : Config.Sockets[(int)SockRole.Connected].SessionTaskId;
                    entry.SessionId = _sessions.CreateNewSession(sock, dwTask);
                    if (entry.SessionId != 0)
                    {
                        entry.FailCount = 0;
                        _keepAlive.Return(entry);
                        continue;
                    }
                }
                sock.Close();
            }

            if (++entry.FailCount < 0)
                entry.FailCount = 0;
            if (entry.FailCount > KeepAliveList.QuietFailures)
            {
                string bind = entry.Bind?.Address.ToString() ?? "0.0.0.0";
                NetEngineLog.Write(LogFlags.FatalToFile,
                    $"cannot establish keep alive session : {entry.To.Address} {entry.To.Port} (bind {bind})");
            }
            _keepAlive.Return(entry);
        }
    }
}
