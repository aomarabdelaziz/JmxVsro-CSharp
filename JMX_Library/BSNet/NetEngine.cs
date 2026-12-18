using System.Net;
using System.Net.Sockets;
using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

// Counters of NetEngine.GetStatistics (NETENGINE_STATISTICS, the parts that still exist).
public struct NetEngineStatistics
{
    public uint SessionUsed;
    public uint OpenFiles;
    public uint FileUsers;
    public ulong FileCacheLimit;
    public ulong FileCacheUsed;
    public uint AcceptCount;
}

// The network engine (CNetEngine / IBSNet): sessions over TCP streams with the SRO packet
// security, a listener, outgoing connections kept alive by the maintainer, and file streaming.
// One engine per process (g_pNetEngine).
public sealed class NetEngine
{
    // A connection the engine keeps up (KEEPALIVE_ENTRY).
    private sealed class KeepAliveEntry
    {
        public required IPEndPoint To;
        public IPEndPoint? Bind;
        public uint TaskId;
        public uint SessionId;     // 0: not connected
        public int FailCount;      // failed reconnects in a row; logged after 15
    }

    private static volatile bool s_bShutdown;

    private readonly SessionTable _sessions;
    private readonly object _keepAliveSync = new();
    private readonly List<KeepAliveEntry> _keepAlive = [];
    private Socket? _listener;
    private CancellationTokenSource? _listenCancel;

    public NetEngine()
    {
        _sessions = new SessionTable(this);
        Current = this;
    }

    public static NetEngine? Current { get; private set; }

    // g_bNetEngineShutdown: sessions no longer post events or reset their sockets.
    public static bool IsShuttingDown => s_bShutdown;

    public NetEngineConfig Config { get; private set; } = new();
    public SessionTable Sessions => _sessions;

    // ---------------------------------------------------------------------------------------
    // Setup

    public bool Initialize(NetEngineConfig config)
    {
        Config = config;
        if (config.Log != null)
            NetEngineLog.Receiver = config.Log;

        if ((config.Flags & NetEngineFlags.Server) != 0 && !RegisterProactor(NetEngineTask.Listen, new ProactorJob(), null))
            return false;
        if (!RegisterProactor(NetEngineTask.IO, new ProactorJob(), null))
            return false;
        if (config.Maintainer.Flags != MaintainerConfig.JobFlags.None
            && !RegisterProactor(NetEngineTask.Maintainer, new Maintainer(this), config.Maintainer))
        {
            return false;
        }

        uint dwSlots = (config.Flags & NetEngineFlags.Server) != 0 && (config.Flags & NetEngineFlags.Large) != 0 ? 5000u : 50u;
        if (!_sessions.Initialize(dwSlots))
            return false;

        ulong qwAvailableHalf = (ulong)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2;
        ulong qwLimit = config.FileCacheLimit;
        if (qwLimit > qwAvailableHalf)
            qwLimit = qwAvailableHalf;
        return FileSystem.Instance.Initialize(qwLimit);
    }

    public void Shutdown()
    {
        if (Current != this)
            return;
        s_bShutdown = true;
        _listenCancel?.Cancel();
        _listener?.Dispose();
        _listener = null;
        _sessions.DisconnectAll();
        TaskManager.StopAll();
        _sessions.CloseAll();
        Current = null;
    }

    // Registers a task with the job; the workers start with StartProactorWorkers.
    public bool RegisterProactor(uint dwId, ServiceObject job, object? param)
    {
        ProcessTask task = new(dwId, job);
        if (!job.Initialize(task, param))
            return false;
        return TaskManager.Add(dwId, task);
    }

    // Starts nCount workers (nCount <= 0: two per processor).
    public bool StartProactorWorkers(uint dwId, int nCount)
    {
        ProcessTask? task = TaskManager.Find(dwId);
        if (task == null)
            return false;
        if (nCount <= 0)
            nCount = 2 * Environment.ProcessorCount;
        return task.StartThreads(nCount);
    }

    public ProcessTask? GetProactor(uint dwId) => TaskManager.Find(dwId);

    public bool UnregisterProactor(uint dwId) => TaskManager.Remove(dwId);

    public void SetSecurityMode(SecurityMode mode) => Config.SecurityMode = mode;

    public static void PrintVersion() => NetEngineLog.Write(0, "netengine(ver 1.54)");

    // ResolveHostIPv4: null/empty is "any" (0); dotted quads or a host name.
    public static IPAddress? ResolveHostIPv4(string? host)
    {
        if (string.IsNullOrEmpty(host))
            return IPAddress.Any;
        if (IPAddress.TryParse(host, out IPAddress? address) && address.AddressFamily == AddressFamily.InterNetwork)
            return address;
        try
        {
            foreach (IPAddress candidate in Dns.GetHostAddresses(host))
            {
                if (candidate.AddressFamily == AddressFamily.InterNetwork)
                    return candidate;
            }
        }
        catch (Exception)
        {
        }
        return null;
    }

    // ---------------------------------------------------------------------------------------
    // Connections

    // Connects to the host (blocking) and creates a session for the task (0: the configured
    // task of connected sockets). nKeepAlive 1 also adds a keep-alive entry, connected or not.
    public uint Connect(string host, ushort wPort, string? bindIP, uint dwTaskId, int nKeepAlive)
    {
        IPAddress? bind = ResolveHostIPv4(bindIP);
        IPAddress? to = ResolveHostIPv4(host);
        if (to == null || bind == null)
            return 0;
        return ConnectEndPoint(new IPEndPoint(to, wPort),
                               bind.Equals(IPAddress.Any) ? null : new IPEndPoint(bind, 0), dwTaskId, nKeepAlive);
    }

    private uint ConnectEndPoint(IPEndPoint to, IPEndPoint? bind, uint dwTaskId, int nKeepAlive)
    {
        uint dwSessionId = 0;
        SockStream sock = new(this);
        if (sock.Connect(bind, to))
        {
            if (dwTaskId == 0)
                dwTaskId = Config.Sockets[(int)SockRole.Connected].SessionTaskId;
            // Publish the keep-alive entry before a concurrent close can clear the new ID.
            lock (_sessions.Sync)
            {
                dwSessionId = _sessions.CreateNewSession(sock, dwTaskId);
                if (dwSessionId == 0)
                    sock.Close();
                if (nKeepAlive == 1)
                    AddKeepAliveEntry(new KeepAliveEntry { To = to, Bind = bind, TaskId = dwTaskId, SessionId = dwSessionId });
            }
            return dwSessionId;
        }

        if (nKeepAlive == 1)
            AddKeepAliveEntry(new KeepAliveEntry { To = to, Bind = bind, TaskId = dwTaskId, SessionId = 0 });
        return 0;
    }

    // Listens on the address (null: any) with the configured number of pending accepts.
    public bool Listen(string? ip, ushort wPort)
    {
        if ((Config.Flags & NetEngineFlags.Server) == 0)
            return false;
        IPAddress? address = ResolveHostIPv4(ip);
        if (address == null)
            return false;

        _listenCancel?.Cancel();
        _listener?.Dispose();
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
            _listener = null;
            return false;
        }

        _listener = listener;
        _listenCancel = new CancellationTokenSource();
        int nAccepts = Math.Max(Config.AcceptCount, 10);
        for (int i = 0; i < nAccepts; ++i)
            _ = AcceptLoopAsync(listener, _listenCancel.Token);
        return true;
    }

    public IPEndPoint? ListenEndPoint => _listener?.LocalEndPoint as IPEndPoint;

    private async Task AcceptLoopAsync(Socket listener, CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            Socket accepted;
            try
            {
                accepted = await listener.AcceptAsync(cancel).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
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

    // Closes the session of a socket after an I/O error (Proactor_NotifyHandlerClosed).
    internal void CloseHandler(SockStream sock, uint dwReason)
    {
        if (s_bShutdown)
            return;
        DisconnectSession(sock.GetOwnerSessionId(), dwReason);
    }

    // ---------------------------------------------------------------------------------------
    // Sessions

    public bool GetSessionPeerAddress(uint dwSessionId, out string ip, out ushort wPort)
    {
        ip = string.Empty;
        wPort = 0;
        SockStream? sock = _sessions.Find(dwSessionId)?.Socket;
        if (sock == null)
            return false;
        ip = sock.PeerAddress.Address.ToString();
        wPort = (ushort)sock.PeerAddress.Port;
        return true;
    }

    // Sends the server's handshake request; a failure disconnects the session.
    public bool StartHandshake(uint dwSessionId, HandshakeParam param)
    {
        Session? session = _sessions.Find(dwSessionId);
        if (session == null)
            return false;
        if (session.StartHandshake(param))
            return true;

        SockStream? sock = session.Socket;
        if (sock == null)
            return false;
        if (sock.DisconnectReuse(CloseReason.DisconnectDone) != 0)
            return true;
        return DisconnectSession(sock.GetOwnerSessionId(), sock.CloseState) != 0;
    }

    // Sends the message (its read position moves to the end); an error result disconnects the
    // session (reason 1).
    public int SendMsg(uint dwSessionId, Msg msg)
    {
        msg.SkipRemaining();
        Session? session = _sessions.Find(dwSessionId);
        if (session == null)
            return SockError.Null;
        int nResult = session.SendMsg(msg);
        if (SockError.IsError(nResult))
            DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
        return nResult;
    }

    // Prepares the session to receive a file of dwSize bytes into strPath (kind null: the
    // configured receive kind).
    public bool BeginSessionFileTransfer(uint dwSessionId, string strPath, uint dwSize, uint dwOffset,
                                         FileKind? kind = null)
    {
        Session? session = _sessions.Find(dwSessionId);
        if (session == null)
            return false;
        return session.BeginFileTransfer(kind ?? Config.RecvFileKind, strPath, dwSize, dwOffset);
    }

    // Streams the file to the session (kind null: the configured send kind).
    public bool SendFile(uint dwSessionId, string strPath, uint dwOffset, FileKind? kind = null)
    {
        Session? session = _sessions.Find(dwSessionId);
        if (session == null)
        {
            NetEngineLog.Write(0x2000000, "Tried to send a file but the session was not found!");
            return false;
        }
        return session.SendFile(dwOffset, kind ?? Config.SendFileKind, strPath);
    }

    public int DisconnectSession(uint dwSessionId, uint dwReason) => _sessions.Close(dwSessionId, dwReason);

    // Closes the session's transfer file, or (session 0 / gone) the file system entry.
    public int CloseSessionTransferFile(uint dwSessionId, uint dwFileHandle)
    {
        if (dwSessionId != 0)
        {
            Session? session = _sessions.Find(dwSessionId);
            if (session != null)
                return session.CloseTransferFile();
        }
        return FileSystem.Instance.CloseFile(dwFileHandle, dwSessionId);
    }

    // Marks the session trusted: no packet security, never reaped.
    public void ExcludeSessionFromCleanup(uint dwSessionId)
    {
        Session? session = _sessions.Find(dwSessionId);
        if (session != null)
            session.Trusted = true;
    }

    // The socket role of the session, -1 if there is none.
    public int GetSessionSocketState(uint dwSessionId)
    {
        SockStream? sock = _sessions.Find(dwSessionId)?.Socket;
        return sock == null ? -1 : (int)sock.Role;
    }

    public void CloseAllFiles() => FileSystem.Instance.Cleanup();

    public void CleanupDisconnectedSessions() => _sessions.ReapClosedSessions();

    internal void ReapExpiredSessions(uint dwTimeout) => _sessions.ReapExpiredSessions(dwTimeout);

    public NetEngineStatistics GetStatistics()
    {
        FileSystem fs = FileSystem.Instance;
        return new NetEngineStatistics
        {
            SessionUsed = (uint)_sessions.Count,
            OpenFiles = (uint)fs.OpenFileCount,
            FileCacheLimit = fs.CacheLimit,
            FileCacheUsed = fs.CacheUsed,
            AcceptCount = (uint)Config.AcceptCount,
        };
    }

    // ---------------------------------------------------------------------------------------
    // Keep-alive list

    private void AddKeepAliveEntry(KeepAliveEntry entry)
    {
        lock (_keepAliveSync)
            _keepAlive.Add(entry);
    }

    public void AddKeepAliveTarget(string host, ushort wPort, string? bindIP, uint dwTaskId, uint dwSessionId)
    {
        IPAddress? bind = ResolveHostIPv4(bindIP);
        IPAddress? to = ResolveHostIPv4(host);
        if (to == null || bind == null)
            return;
        AddKeepAliveEntry(new KeepAliveEntry
        {
            To = new IPEndPoint(to, wPort),
            Bind = bind.Equals(IPAddress.Any) ? null : new IPEndPoint(bind, 0),
            TaskId = dwTaskId,
            SessionId = dwSessionId,
        });
    }

    public bool RemoveKeepAliveTarget(uint dwSessionId)
    {
        lock (_keepAliveSync)
        {
            int nIndex = _keepAlive.FindIndex(e => e.SessionId == dwSessionId);
            if (nIndex < 0)
                return false;
            _keepAlive.RemoveAt(nIndex);
            return true;
        }
    }

    internal void ClearKeepAliveSession(uint dwSessionId)
    {
        lock (_keepAliveSync)
        {
            KeepAliveEntry? entry = _keepAlive.Find(e => e.SessionId == dwSessionId);
            if (entry != null)
                entry.SessionId = 0;
        }
    }

    // Reconnects every entry without a session (KeepAlive_TryConnect).
    internal void TryKeepAliveConnect()
    {
        List<KeepAliveEntry> pending = [];
        lock (_keepAliveSync)
        {
            for (int i = 0; i < _keepAlive.Count;)
            {
                if (_keepAlive[i].SessionId == 0)
                {
                    pending.Add(_keepAlive[i]);
                    _keepAlive.RemoveAt(i);
                }
                else
                {
                    ++i;
                }
            }
        }

        foreach (KeepAliveEntry entry in pending)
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
                        AddKeepAliveEntry(entry);
                        continue;
                    }
                }
                sock.Close();
            }

            if (++entry.FailCount < 0)
                entry.FailCount = 0;
            if (entry.FailCount > 15)
            {
                string bind = entry.Bind?.Address.ToString() ?? "0.0.0.0";
                NetEngineLog.Write(0x2000001,
                    $"cannot establish keep alive session : {entry.To.Address} {entry.To.Port} (bind {bind})");
            }
            AddKeepAliveEntry(entry);
        }
    }
}

// The engine's housekeeping worker (CMaintainer): session reaping and keep-alive reconnects on
// timers, ticked by the time spent waiting.
internal sealed class Maintainer : ServiceObject
{
    private sealed class Schedule
    {
        public uint Elapsed;
        public uint Period;
        public required Action Callback;
    }

    private readonly NetEngine _engine;
    private readonly AutoResetEvent _stop = new(false);
    private readonly List<Schedule> _schedules = [];
    private MaintainerConfig _config = new();

    public Maintainer(NetEngine engine)
    {
        _engine = engine;
    }

    public override bool Initialize(ProcessTask owner, object? param)
    {
        base.Initialize(owner, param);
        _config = (MaintainerConfig)param!;
        if ((_config.Flags & MaintainerConfig.JobFlags.ReapSessions) != 0)
            _schedules.Add(new Schedule { Period = _config.Jobs[0].Period, Callback = () => _engine.ReapExpiredSessions(_config.Jobs[0].Param) });
        if ((_config.Flags & MaintainerConfig.JobFlags.KeepAlive) != 0)
            _schedules.Add(new Schedule { Period = _config.Jobs[2].Period, Callback = _engine.TryKeepAliveConnect });
        return true;
    }

    public override void Run(ProcessTask task, int nIndex)
    {
        while (!task.IsStopping)
        {
            long qwStart = Environment.TickCount64;
            if (_stop.WaitOne((int)Math.Min(_config.WaitTimeout, int.MaxValue)))
                break;
            Tick((uint)(Environment.TickCount64 - qwStart));
        }
    }

    // Adds the elapsed time to every entry and runs the ones that reached their period.
    private void Tick(uint dwElapsed)
    {
        if (dwElapsed == 0)
            return;
        foreach (Schedule s in _schedules)
        {
            s.Elapsed += dwElapsed;
            if (s.Elapsed >= s.Period)
            {
                s.Elapsed -= s.Period;
                try
                {
                    s.Callback();
                }
                catch (Exception e)
                {
                    NetEngineLog.Write(0x2000000, $"maintainer job failed: {e.Message}");
                }
            }
        }
    }

    public override void SignalStop() => _stop.Set();
}
