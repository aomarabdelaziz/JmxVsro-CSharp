using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using OpenVSRO.Certification.Data;
using OpenVSRO.Certification.Net;

namespace OpenVSRO.Certification;

public sealed class HostStartException(string message) : Exception(message);

public enum HostState
{
    Stopped,
    Starting,
    Running,
    Stopping,
}

// The certification server and the billing pages of one Certification.xml: loads the tables, listens
// for the modules, serves the billing pages. The console server and the portal both run it.
public sealed class CertificationHost : IAsyncDisposable
{
    private const string LogProgram = "Program";
    private const string LogManager = "CertificationManager";
    private const string LogBilling = "BillingManager";

    private readonly ConcurrentDictionary<uint, CertSession> _sessions = new();
    private readonly List<Task> _tasks = [];
    private CancellationTokenSource? _cts;
    private TcpListener? _listener;
    private TcpListener? _billingListener;
    private SqlDatabase? _certDb;
    private SqlDatabase? _accountDb;
    private uint _nextSession;
    internal long _certificationRequests;

    public CertificationHost(CertificationConfig config) => Config = config;

    public CertificationConfig Config { get; private set; }
    public HostState State { get; private set; }
    public bool IsRunning => State == HostState.Running;

    // Locks Topology; take it to read the topology from another thread.
    public object TopologyLock { get; } = new();
    public Topology? Topology { get; private set; }
    public DateTime? TopologyLoaded { get; private set; }

    public IPEndPoint? ListenEndPoint { get; private set; }
    public IPEndPoint? BillingEndPoint { get; private set; }
    public BillingServer? Billing { get; private set; }
    public string? LastError { get; private set; }
    public DateTime? Started { get; private set; }

    // Database state: null untested, true last access worked, false failed.
    public bool? DatabaseOk { get; private set; }

    public long CertificationRequests => Interlocked.Read(ref _certificationRequests);

    // State, topology (also body / cord states) and session changes. Raised on any thread.
    public event Action? StateChanged;
    public event Action? TopologyChanged;
    public event Action? SessionsChanged;

    internal void RaiseTopologyChanged() => TopologyChanged?.Invoke();
    internal void RaiseSessionsChanged() => SessionsChanged?.Invoke();

    private void SetState(HostState s)
    {
        State = s;
        StateChanged?.Invoke();
    }

    public List<SessionInfo> Sessions() => [.. _sessions.Values.Select(s => s.Info).OrderBy(i => i.Id)];

    // Uses another configuration from the next start on.
    public void Reconfigure(CertificationConfig config)
    {
        if (State != HostState.Stopped)
            throw new InvalidOperationException("stop the server first");
        Config = config;
    }

    // Loads the tables and starts listening. With a preloaded topology (tests) the database is not
    // used: shard updates change the loaded topology only. Throws HostStartException after logging
    // the reason as Fatal.
    public async Task StartAsync(Topology? preloaded = null, ISilkSource? silkSource = null)
    {
        if (State != HostState.Stopped)
            return;
        SetState(HostState.Starting);
        LastError = null;
        try
        {
            await StartCoreAsync(preloaded, silkSource).ConfigureAwait(false);
            Started = DateTime.Now;
            SetState(HostState.Running);
        }
        catch (HostStartException e)
        {
            LastError = e.Message;
            await CleanupAsync().ConfigureAwait(false);
            SetState(HostState.Stopped);
            throw;
        }
    }

    private Exception Fail(string logger, string message)
    {
        Log.Fatal(logger, message);
        return new HostStartException(message);
    }

    private async Task StartCoreAsync(Topology? preloaded, ISilkSource? silkSource)
    {
        CertificationConfig cfg = Config;
        if (cfg.SecurityMode == CertSecurityMode.Basic)
            Log.Info(LogProgram, "security mode Basic: Blowfish and count/CRC bytes");

        Topology topo;
        if (preloaded != null)
        {
            topo = preloaded;
        }
        else
        {
            _certDb = new SqlDatabase(cfg.CertificationConnectionString, cfg.CertificationOdbcDriver);
            topo = await LoadAsync(_certDb).ConfigureAwait(false);
        }
        lock (TopologyLock)
        {
            Topology = topo;
            TopologyLoaded = DateTime.Now;
        }
        TopologyChanged?.Invoke();

        ServerMachine machine = topo.CertMachine!;
        ServerBody body = topo.CertBody!;
        string listenIP = cfg.ListenIP ?? machine.PrivateIP;
        int listenPort = cfg.ListenPort ?? body.BindPort;
        if (!IPAddress.TryParse(listenIP, out IPAddress? ip))
            throw Fail(LogProgram, $"cannot listen on {listenIP}:{listenPort}: not an IP address");
        _cts = new CancellationTokenSource();
        try
        {
            _listener = new TcpListener(ip, listenPort);
            _listener.Start();
        }
        catch (SocketException e)
        {
            throw Fail(LogProgram, $"cannot listen on {listenIP}:{listenPort}: {e.Message}");
        }
        ListenEndPoint = (IPEndPoint)_listener.LocalEndpoint;
        Track(AcceptLoopAsync(_listener, _cts.Token));
        Track(PollStatesAsync(_cts.Token));

        if (cfg.Billing is { } b)
            StartBilling(b, silkSource);

        Log.Info(LogProgram, $"Certification server started on {ListenEndPoint}");
    }

    private async Task<Topology> LoadAsync(SqlDatabase db)
    {
        Topology topo;
        try
        {
            topo = await Task.Run(() => CertificationDb.LoadTopology(db, Config.CertificationModule)).ConfigureAwait(false);
            DatabaseOk = true;
        }
        catch (OdbcException e)
        {
            DatabaseOk = false;
            throw Fail(LogManager, $"loading {db.Name} failed: {e.Message}");
        }
        List<string> warnings;
        try
        {
            warnings = topo.FinishLoad();
        }
        catch (TopologyException e)
        {
            throw Fail(LogManager, e.Message);
        }
        foreach (string w in warnings)
            Log.Fatal(LogManager, w);
        Log.Info(LogManager, $"loaded {db.Name}: {topo.Summary}");
        return topo;
    }

    private void StartBilling(BillingConfig b, ISilkSource? silkSource)
    {
        List<IPAddress> ips = [];
        foreach (string s in b.WhitelistIPs)
        {
            if (IPAddress.TryParse(s, out IPAddress? a))
                ips.Add(a);
            else
                Log.Warn(LogBilling, $"WhitelistIPs: '{s}' is not an address");
        }
        string? key = LoadSilkKey(b);
        if (silkSource == null)
        {
            _accountDb = new SqlDatabase(b.ConnectionString, b.OdbcDriver);
            silkSource = new SqlSilkSource(_accountDb);
        }
        Billing = new BillingServer(b.WhitelistHosts, ips, key, silkSource);
        if (key == null)
            Log.Warn(LogBilling, "no silk hash key: billing_silkdatacall.asp answers -5");
        if (!IPAddress.TryParse(b.IP, out IPAddress? ip))
        {
            Log.Error(LogBilling, $"cannot listen on {b.IP}:{b.Port}: not an IP address");
            return;
        }
        try
        {
            _billingListener = new TcpListener(ip, b.Port);
            _billingListener.Start();
            BillingEndPoint = (IPEndPoint)_billingListener.LocalEndpoint;
            Track(Billing.RunAsync(_billingListener, _cts!.Token));
        }
        catch (SocketException e)
        {
            Log.Error(LogBilling, $"cannot listen on {b.IP}:{b.Port}: {e.Message}");
            _billingListener = null;
        }
    }

    // The silk hash key of the configuration: the key itself, or read from SR_GameServer.exe.
    public string? LoadSilkKey(BillingConfig b)
    {
        if (b.SilkHashKey != null)
            return b.SilkHashKey;
        if (b.SilkHashKeySource == null)
            return null;
        try
        {
            return SilkHashKey.Load(Config.ResolvePath(b.SilkHashKeySource));
        }
        catch (InvalidDataException e)
        {
            Log.Error(LogBilling, "silk hash key not loaded: " + e.Message);
            return null;
        }
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException e)
            {
                Log.Error("ServerInterface", "accept failed: " + e.Message);
                await Task.Delay(100, CancellationToken.None).ConfigureAwait(false);
                continue;
            }
            uint id = Interlocked.Increment(ref _nextSession);
            CertSession session = new(this, id, client);
            _sessions[id] = session;
            Log.Info("ServerInterface", $"session created [{id}] {session.Info.Remote}");
            SessionsChanged?.Invoke();
            Task t = Task.Run(async () =>
            {
                string reason = await session.RunAsync(ct).ConfigureAwait(false);
                session.Close();
                _sessions.TryRemove(id, out _);
                if (session.Info.BodyId is { } body && !_sessions.Values.Any(s => s.Info.BodyId == body))
                    SetOwnCordState(body, BodyState.CordBlind);
                Log.Info("ServerInterface", $"Session Lost [{id}]: {reason}");
                SessionsChanged?.Invoke();
            }, CancellationToken.None);
            Track(t);
        }
    }

    // Seconds between two status queries to the GlobalManager.
    public static TimeSpan StatusPollInterval { get; set; } = TimeSpan.FromSeconds(2);

    // Not in the Rust tool: the GlobalManager reports only its own state to the certification server,
    // and the other modules report theirs to the GlobalManager. To show every body and cord, the
    // states are asked from each certified GlobalManager session with the framework's status query
    // (0x6005, answered with 0x2005, the same query modules send each other when a cord opens).
    private async Task PollStatesAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(StatusPollInterval, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            byte[] query;
            lock (TopologyLock)
            {
                if (Topology == null)
                    continue;
                query = Topology.StatusQuery();
            }
            foreach (CertSession s in _sessions.Values.Where(s => s.Info.Handshaked
                         && string.Equals(s.Info.Module, "GlobalManager", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    await s.SendAsync(new Packet(Opcode.ServerStatusReq) { Payload = query, Massive = true }, ct).ConfigureAwait(false);
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
                {
                    // the session ends on its own task
                }
            }
        }
    }

    // State of the cords between the certification body and a body certified here.
    internal void SetOwnCordState(ushort body, uint state)
    {
        bool changed = false;
        lock (TopologyLock)
        {
            ushort? cert = Topology?.CertBody?.Id;
            foreach (ServerCord c in Topology?.Cords.Where(c => (c.ChildId == body && c.ParentId == cert)
                                                               || (c.ParentId == body && c.ChildId == cert)) ?? [])
            {
                changed |= c.State != state;
                c.State = state;
            }
        }
        if (changed)
            TopologyChanged?.Invoke();
    }

    private void Track(Task t)
    {
        lock (_tasks)
        {
            _tasks.RemoveAll(x => x.IsCompleted);
            _tasks.Add(t);
        }
    }

    // Changes a shard in the database (when there is one) and in the loaded topology.
    internal async Task<bool> StoreShardAsync(ushort shard, string? name, short? maxUser)
    {
        if (_certDb is { } db)
        {
            try
            {
                long n = await Task.Run(() => name != null
                    ? CertificationDb.UpdateShardName(db, shard, name)
                    : CertificationDb.UpdateShardMaxUser(db, shard, maxUser!.Value)).ConfigureAwait(false);
                DatabaseOk = true;
                if (n <= 0)
                {
                    Log.Error(LogManager, $"shard {shard} not updated (no row)");
                    return false;
                }
            }
            catch (OdbcException e)
            {
                DatabaseOk = false;
                Log.Error(LogManager, $"shard {shard} update failed: {e.Message}");
                return false;
            }
        }
        lock (TopologyLock)
        {
            if (Topology?.Shards.FirstOrDefault(s => s.Id == shard) is { } s)
            {
                if (name != null)
                {
                    Log.Info(LogManager, $"shard [{shard}] name changed : {s.Name} -> {name}");
                    s.Name = name;
                }
                if (maxUser is { } m)
                {
                    Log.Info(LogManager, $"shard [{s.Name}] max user changed : {s.MaxUser} -> {m}");
                    s.MaxUser = unchecked((ushort)m);
                }
            }
        }
        TopologyChanged?.Invoke();
        return true;
    }

    // Reads the tables again while running: modules certified from now on get the new tables; the
    // live states of bodies and cords that are still there are kept. Sessions stay open.
    public async Task<bool> ReloadTopologyAsync()
    {
        if (State != HostState.Running || _certDb == null)
            return false;
        Topology fresh;
        try
        {
            fresh = await LoadAsync(_certDb).ConfigureAwait(false);
        }
        catch (HostStartException)
        {
            return false;
        }
        lock (TopologyLock)
        {
            if (Topology != null)
                fresh.TakeStatesFrom(Topology);
            Topology = fresh;
            TopologyLoaded = DateTime.Now;
        }
        Log.Info(LogManager, "topology reloaded");
        TopologyChanged?.Invoke();
        return true;
    }

    public async Task StopAsync()
    {
        if (State != HostState.Running)
            return;
        SetState(HostState.Stopping);
        lock (TopologyLock)
        {
            if (Topology?.CertBody is { } b)
                b.State = BodyState.Exit;
        }
        await CleanupAsync().ConfigureAwait(false);
        Log.Info(LogProgram, "Certification server stopped");
        SetState(HostState.Stopped);
        TopologyChanged?.Invoke();
    }

    private async Task CleanupAsync()
    {
        _cts?.Cancel();
        _listener?.Stop();
        _billingListener?.Stop();
        foreach (CertSession s in _sessions.Values)
            s.Close();
        Task[] tasks;
        lock (_tasks)
            tasks = [.. _tasks];
        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
        }
        lock (_tasks)
            _tasks.Clear();
        _sessions.Clear();
        _listener = null;
        _billingListener = null;
        ListenEndPoint = null;
        BillingEndPoint = null;
        Billing = null;
        Started = null;
        _certDb?.Dispose();
        _certDb = null;
        _accountDb?.Dispose();
        _accountDb = null;
        _cts?.Dispose();
        _cts = null;
        SessionsChanged?.Invoke();
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);
}
