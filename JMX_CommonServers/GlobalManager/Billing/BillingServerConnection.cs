using OpenVSRO.GlobalManager.Users;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Billing;

/// <summary>
/// The connection to the billing server through AlphegaNet.dll and AlphegaTimer.dll (CBaseBillingMgr).
/// </summary>
/// <remarks>
/// Both libraries post their events to a completion port that a worker thread reads. Timers and
/// connection events are handled on that worker. Received packets are read there too, but their
/// handlers run on the main process thread (<see cref="ServerProcessBase.PostToProcess"/>): they
/// change the content users and reply through the main process, as its other handlers do. The
/// original ran them on the worker, concurrently with the main thread.
/// </remarks>
public abstract unsafe class BillingServerConnection : IBillingManager
{
    protected const int StateIdle = 0;
    protected const int StateConnected = 1;
    protected const int StateActivated = 2;
    protected const int StateStopping = 3;

    protected const int HeartBeatTimer = 0;
    protected const int HeartBeatAckTimer = 1;
    protected const int ReconnectTimer = 2;

    // The completion keys the libraries post: bits 1..4 the source, then for timers bits 5..9
    // the timer index; for the network bits 5..9 the unit, bits 10..15 the event, bits 16..31
    // the session.
    private const uint KeyTimer = 1;
    private const uint KeyNet = 2;
    private const uint NetConnected = 1;
    private const uint NetClosed = 2;
    private const uint NetReceived = 3;
    private const uint NetClosed2 = 6;

    private readonly Dictionary<ushort, Action<BillingPacket>> _handlers = [];
    private readonly ManualResetEventSlim _running = new(false);
    private nint _completionPort;
    private Thread? _worker;
    private volatile bool _workerStop;
    private AlphegaNet? _net;
    private AlphegaTimer? _timer;
    private uint _unit = uint.MaxValue;
    private uint _session = uint.MaxValue;
    private string _address = string.Empty;
    private ushort _port;
    private int _state;

    protected BillingServerConnection(ServerProcessBase owner, ContentUserRegistry users)
    {
        Owner = owner;
        Users = users;
    }

    /// <summary>The main process: replies and relays go through it.</summary>
    protected ServerProcessBase Owner { get; }
    protected ContentUserRegistry Users { get; }
    protected uint[] TimerIndex { get; } = [uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue];

    protected int State
    {
        get => Volatile.Read(ref _state);
        set => Interlocked.Exchange(ref _state, value);
    }

    public abstract string Name { get; }

    /// <summary>The billing server accepted this server.</summary>
    public bool IsReady => State == StateActivated;

    /// <summary>"BillingMgr- text" through the log.</summary>
    public static void BillingLog(uint flags, string text) =>
        Log.Printf(flags, $"BillingMgr- {(text.Length > 0x3FF ? text[..0x3FF] : text)}");

    protected void SetHandler(ushort opcode, Action<BillingPacket> handler) => _handlers[opcode] = handler;

    // ---------------------------------------------------------------------------------------
    // IBillingManager

    /// <summary>The worker, then the network unit and the timers (each failure logged).</summary>
    public virtual bool Initialize(BillingSettings settings)
    {
        _address = settings.Address.Length > 15 ? settings.Address[..15] : settings.Address;
        _port = settings.Port;
        if (!CreateWorker())
        {
            BillingLog(Log.FatalFlags, "Failed to Create Notifier!");
            return false;
        }
        if (!InitNetwork(settings.PoolSize))
        {
            BillingLog(Log.FatalFlags, "Failed to Initialize Network!");
            return false;
        }
        if (!InitTimer())
        {
            BillingLog(Log.FatalFlags, "Failed to Initialize Timer!");
            return false;
        }
        return true;
    }

    public abstract bool Start();
    public abstract void Stop();

    public void Dispose()
    {
        CleanupTimer();
        CleanupNetwork();
        DeleteWorker();
        GC.SuppressFinalize(this);
    }

    public abstract BillingDecision UserLoggedIn(ContentUser user);
    public abstract void UsersLoggedOut(ReadOnlySpan<uint> jids, bool single);
    public abstract void ShardUsersAdded();
    public abstract BillingDecision RequestUserInfo(uint jid);
    public abstract BillingDecision ForwardUserEvent(uint first, uint second, uint third);

    // ---------------------------------------------------------------------------------------
    // Events

    protected abstract void OnTimer(uint index);
    protected abstract void OnConnected();
    protected abstract void OnDisconnected();

    private void OnReceived(uint unit, uint session)
    {
        if (_net is null)
            return;
        BillingPacket packet = new();
        try
        {
            bool received;
            fixed (byte* p = packet.Data)
                received = _net.Receive(unit, session, p + 2, (ushort*)p);
            if (!received)
                return;
            packet.AdjustReceived();
        }
        catch (Exception)
        {
            BillingLog(Log.FatalFlags, $"An Exception to process packet[{packet.Opcode}]");
            return;
        }
        Owner.PostToProcess(() => Handle(packet));
    }

    // A handler's exception is logged with the opcode and swallowed, as in the original.
    private void Handle(BillingPacket packet)
    {
        try
        {
            if (_handlers.TryGetValue(packet.Opcode, out Action<BillingPacket>? handler))
                handler(packet);
            else
                BillingLog(Log.WarningFlags, $"Unhandled Billing Msg [0x{packet.Opcode:x}]!");
        }
        catch (Exception)
        {
            BillingLog(Log.FatalFlags, $"An Exception to process packet[{packet.Opcode}]");
        }
    }

    // ---------------------------------------------------------------------------------------
    // Worker

    private bool CreateWorker()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        _completionPort = AlphegaCom.CreateIoCompletionPort(new nint(-1), 0, 0, 0);
        if (_completionPort == 0)
            return false;
        _workerStop = false;
        _worker = new Thread(WorkLoop) { IsBackground = true, Name = "BillingMgr" };
        _worker.Start();
        return true;
    }

    // Waits while suspended; ends on an empty completion.
    private void WorkLoop()
    {
        for (;;)
        {
            _running.Wait();
            if (_workerStop)
                return;
            if (!AlphegaCom.GetQueuedCompletionStatus(_completionPort, out uint bytes, out nuint key, out nint overlapped, uint.MaxValue))
            {
                if (overlapped == 0)
                    return;
                continue;
            }
            if (key == 0 && bytes == 0 && overlapped == 0)
                return;
            Dispatch((uint)key);
        }
    }

    private void Dispatch(uint key)
    {
        switch ((key >> 1) & 0xF)
        {
            case KeyTimer:
                OnTimer((key >> 5) & 0x1F);
                break;
            case KeyNet:
                uint unit = (key >> 5) & 0x1F;
                uint session = key >> 16;
                switch ((key >> 10) & 0x3F)
                {
                    case NetConnected:
                        OnConnected();
                        break;
                    case NetClosed:
                    case NetClosed2:
                        OnDisconnected();
                        break;
                    case NetReceived:
                        OnReceived(unit, session);
                        break;
                }
                break;
        }
    }

    protected bool ResumeWorker()
    {
        _running.Set();
        return _worker is not null;
    }

    protected void SuspendWorker() => _running.Reset();

    // Wakes the worker with an empty completion and waits up to 5 s for it.
    private void DeleteWorker()
    {
        if (_worker is null)
            return;
        _workerStop = true;
        _running.Set();
        AlphegaCom.PostQueuedCompletionStatus(_completionPort, 0, 0, 0);
        _worker.Join(5000);
        _worker = null;
        AlphegaCom.CloseHandle(_completionPort);
        _completionPort = 0;
    }

    // ---------------------------------------------------------------------------------------
    // Network

    private bool InitNetwork(ushort poolSize)
    {
        if (!AlphegaCom.LoadComDll("AlphegaNet.dll", AlphegaCom.CLSID_AlphegaNet, AlphegaCom.IID_IAlphegaNet, out nint obj))
        {
            BillingLog(Log.FatalFlags, Environment.Is64BitProcess
                ? "Initializing AlphegaNet.dll Failed!! (the library is 32-bit: run an x86 build)"
                : "Initializing AlphegaNet.dll Failed!!");
            return false;
        }
        _net = new AlphegaNet(obj);
        AlphegaNet.Init init = new() { IOCP = _completionPort, By4 = 2, By5 = 1, By6 = 0 };
        if (!_net.Initialize(&init))
        {
            BillingLog(Log.FatalFlags, "AlphegaNet: Cannot Initialize AlphegaNet");
            ReleaseNet();
            return false;
        }
        AlphegaNet.Unit unit = new()
        {
            W0 = 50,
            W2 = 0x1000,
            W4 = 0x8000,
            PoolSize = poolSize,
            W8 = 0x4000,
            WA = 0x4000,
            WC = (ushort)(poolSize >> 1),
            WE = (ushort)(poolSize >> 1),
        };
        _unit = _net.CreateUnit(&unit);
        if (_unit == uint.MaxValue)
        {
            BillingLog(Log.FatalFlags, "AlphegaNet: Failed to create net unit!");
            ReleaseNet();
            return false;
        }
        return _net.Start();
    }

    private void ReleaseNet()
    {
        _net?.Release();
        _net = null;
    }

    private void CleanupNetwork()
    {
        if (_net is null)
            return;
        _net.Shutdown(uint.MaxValue);
        _net.Cleanup();
        ReleaseNet();
    }

    /// <summary>Connects to the billing server.</summary>
    protected bool Connect()
    {
        if (_net is null || _unit == uint.MaxValue)
            return false;
        _session = _net.Connect(_unit, _address, _port);
        return _session != uint.MaxValue;
    }

    /// <summary>Disconnects while active or stopping.</summary>
    protected void CloseSession()
    {
        if (State is not (StateStopping or StateActivated))
            return;
        if (_net is null || _unit == uint.MaxValue || _session == uint.MaxValue)
            return;
        _net.Disconnect(_unit, _session);
        BillingLog(Log.WarningFlags, "Closing Session!");
    }

    /// <summary>Sends the packet while connected or activated.</summary>
    protected void SendPacket(BillingPacket packet)
    {
        if (_net is null || _unit == uint.MaxValue || _session == uint.MaxValue)
            return;
        if (State is not (StateActivated or StateConnected))
            return;
        bool sent;
        fixed (byte* p = packet.Data)
            sent = _net.Send(_unit, _session, p + 2, (uint)packet.Size + 2);
        if (!sent)
            BillingLog(Log.WarningFlags, "SendBillingPacket Failed! Check Connection.");
    }

    // ---------------------------------------------------------------------------------------
    // Timers

    private bool InitTimer()
    {
        if (!AlphegaCom.LoadComDll("AlphegaTimer.dll", AlphegaCom.CLSID_AlphegaTimer, AlphegaCom.IID_IAlphegaTimer, out nint obj))
        {
            BillingLog(Log.FatalFlags, "Initializing AlphegaTimer.dll Failed!!");
            return false;
        }
        _timer = new AlphegaTimer(obj);
        AlphegaTimer.Init init = new() { IOCP = _completionPort, By4 = 1, By5 = 3 };
        if (_timer.Initialize(&init) && _timer.Start(0))
            return true;
        _timer.Release();
        _timer = null;
        return false;
    }

    private void CleanupTimer()
    {
        if (_timer is null)
            return;
        _timer.Shutdown(uint.MaxValue);
        _timer.Release();
        _timer = null;
    }

    /// <summary>A timer with the interval; -1 (and the timer library released) on failure.</summary>
    protected uint CreateTimer(uint intervalMs)
    {
        if (_timer is null)
            return uint.MaxValue;
        AlphegaTimer.Desc desc = new() { Interval = intervalMs };
        uint index = _timer.CreateTimer(&desc);
        if (index == uint.MaxValue)
        {
            BillingLog(Log.FatalFlags, "Failed To Create Timer!");
            _timer.Release();
            _timer = null;
        }
        return index;
    }

    protected bool ActivateTimer(int timer) => _timer is null || _timer.ActivateTimer(TimerIndex[timer]);

    protected bool DeactivateTimer(int timer) => _timer is null || _timer.DeactivateTimer(TimerIndex[timer]);
}
