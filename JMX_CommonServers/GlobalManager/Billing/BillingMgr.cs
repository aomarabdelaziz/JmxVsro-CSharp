using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Billing;

// IBillingMgr: the billing manager of the main process, created from ./billing.ini: type 1 is
// StandardBillingMgr (the external billing server), everything else DummyBillingMgr.
public interface IBillingMgr
{
    // Address and port of the billing server, pool size of the network unit.
    bool Initialize(string address, ushort wPort, ushort wPoolSize);
    void Cleanup();
    bool Start();
    void Stop();
    void Release();
    bool IsReady();
    // A message of the main process (0x6201, 0x6202, 0x620C, 0x6900, 0x6904): 2 when it was
    // taken, 0 otherwise (DummyBillingMgr: 1).
    int ProcessMsg(Msg msg, uint dwSessionId, uint dwRelayId);
}

// No billing server.
public sealed class DummyBillingMgr : IBillingMgr
{
    public bool Initialize(string address, ushort wPort, ushort wPoolSize) => true;
    public void Cleanup() { }
    public bool Start() => true;
    public void Stop() { }
    public void Release() { }
    public bool IsReady() => true;
    public int ProcessMsg(Msg msg, uint dwSessionId, uint dwRelayId) => 1;
}

// A packet of the billing protocol (4096 bytes): WORD size of the data, WORD opcode, data. The
// size word is not sent; the network library frames the opcode and the data. Reading past the
// end throws (a deliberate crash in the original), as does writing past 4096 bytes.
public sealed class BillingPacket
{
    public const int Capacity = 4096;

    public readonly byte[] Data = new byte[Capacity];
    public int ReadPos = 4;
    public int WritePos = 4;

    public ushort Size
    {
        get => BinaryPrimitives.ReadUInt16LittleEndian(Data);
        set => BinaryPrimitives.WriteUInt16LittleEndian(Data, value);
    }

    public ushort Opcode
    {
        get => BinaryPrimitives.ReadUInt16LittleEndian(Data.AsSpan(2));
        set => BinaryPrimitives.WriteUInt16LittleEndian(Data.AsSpan(2), value);
    }

    public void Reset()
    {
        WritePos = 4;
        ReadPos = 4;
        Data.AsSpan(0, 4).Clear();
    }

    // After a receive the size counted the opcode.
    public void AdjustReceived()
    {
        Size = (ushort)(Size - 2);
        WritePos = (ushort)(WritePos + Size);
    }

    public void Write(ReadOnlySpan<byte> src)
    {
        if (src.Length + WritePos > Capacity)
            throw new InvalidOperationException("billing packet overflow");
        src.CopyTo(Data.AsSpan(WritePos));
        WritePos += src.Length;
        Size = (ushort)(WritePos - 4);
    }

    public void WriteByte(byte b) => Write([b]);

    public void WriteUInt16(ushort w)
    {
        Span<byte> t = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(t, w);
        Write(t);
    }

    public void WriteUInt32(uint dw)
    {
        Span<byte> t = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(t, dw);
        Write(t);
    }

    // WORD length and text (cut so that the packet stays below 4096 bytes).
    public void WriteString(string? text)
    {
        byte[] bytes = string.IsNullOrEmpty(text) ? [] : Ansi.Encoding.GetBytes(text);
        int nLen = (ushort)bytes.Length;
        if (nLen + 2 + WritePos >= Capacity)
            nLen = WritePos < 4093 ? 4093 - WritePos : 0;
        WriteUInt16((ushort)nLen);
        if (nLen != 0)
            Write(bytes.AsSpan(0, nLen));
    }

    private ReadOnlySpan<byte> Take(int n)
    {
        if (ReadPos + n > WritePos)
            throw new InvalidOperationException("billing packet read past its end");
        ReadOnlySpan<byte> s = Data.AsSpan(ReadPos, n);
        ReadPos += n;
        return s;
    }

    public byte ReadByte() => Take(1)[0];
    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    public void Skip(int n) => Take(n);
}

// The connection to the billing server and the handler table of its opcodes (CBaseBillingMgr).
public abstract unsafe class BaseBillingMgr : IBillingMgr
{
    public const int StateIdle = 0;
    public const int StateConnected = 1;
    public const int StateActivated = 2;
    public const int StateStopping = 3;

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

    private readonly Action<BillingPacket>?[] _handlers = new Action<BillingPacket>?[0x10000];
    private nint _iocp;
    private Thread? _worker;
    private readonly ManualResetEventSlim _running = new(false);
    private volatile bool _workerStop;

    internal AlphegaNet? Net;
    internal AlphegaTimer? Timer;
    protected readonly ServerProcessBase Owner;    // the main process
    protected int State;
    protected uint Unit = uint.MaxValue;
    protected uint Session = uint.MaxValue;
    protected readonly uint[] TimerIndex = [uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue];
    protected string Address = string.Empty;
    protected ushort Port;

    protected BaseBillingMgr(ServerProcessBase owner)
    {
        Owner = owner;
    }

    // "BillingMgr- %s" through LogPrintf.
    public static void BillingLog(uint dwLevel, string text)
    {
        if (text.Length > 0x3FF)
            text = text[..0x3FF];
        Log.Printf(dwLevel, $"BillingMgr- {text}");
    }

    protected void SetHandler(ushort wOpcode, Action<BillingPacket> handler) => _handlers[wOpcode] = handler;

    // Every opcode gets OnUnhandledPacket.
    protected virtual void InitHandlers()
    {
        for (int i = 0; i < 0xFFFF; ++i)
            _handlers[i] = OnUnhandledPacket;
    }

    protected virtual void OnUnhandledPacket(BillingPacket packet) =>
        BillingLog(0x1000000, $"Unhandled Billing Msg [0x{packet.Opcode:x}]!");

    // A completion of the port.
    private void DoWork(nuint key)
    {
        uint dwKey = (uint)key;
        switch ((dwKey >> 1) & 0xF)
        {
            case KeyTimer:
                OnTimer((dwKey >> 5) & 0x1F);
                break;
            case KeyNet:
                {
                    uint dwUnit = (dwKey >> 5) & 0x1F;
                    uint dwSession = dwKey >> 16;
                    uint dwEvent = (dwKey >> 10) & 0x3F;
                    switch (dwEvent)
                    {
                        case NetConnected:
                            OnConnected(dwUnit, dwSession);
                            break;
                        case NetClosed:
                        case NetClosed2:
                            OnDisconnected(dwUnit, dwSession);
                            break;
                        case NetReceived:
                            OnReceived(dwUnit, dwSession);
                            break;
                    }
                }
                break;
        }
    }

    protected abstract void OnTimer(uint dwIndex);
    protected abstract void OnConnected(uint dwUnit, uint dwSession);
    protected abstract void OnDisconnected(uint dwUnit, uint dwSession);

    // Takes the packet from the network library and calls its handler; an exception of the
    // receive or of the handler is logged with the opcode and swallowed.
    protected virtual void OnReceived(uint dwUnit, uint dwSession)
    {
        if (Net == null)
            return;
        BillingPacket packet = new();
        try
        {
            bool bReceived;
            fixed (byte* p = packet.Data)
                bReceived = Net.Receive(dwUnit, dwSession, p + 2, (ushort*)p);
            if (bReceived)
            {
                packet.AdjustReceived();
                (_handlers[packet.Opcode] ?? OnUnhandledPacket)(packet);
            }
        }
        catch (Exception)
        {
            BillingLog(0x2000000, $"An Exception to process packet[{packet.Opcode}]");
        }
    }

    // Keeps the address and the port, creates the worker, then the network unit and the
    // timers. Logged on every failure (a message box too in the original).
    public virtual bool Initialize(string address, ushort wPort, ushort wPoolSize)
    {
        Address = address.Length > 15 ? address[..15] : address;
        Port = wPort;
        if (!CreateEventNotifier())
        {
            BillingLog(0x2000000, "Failed to Create Notifier!");
            return false;
        }
        if (!InitNetwork(wPoolSize))
        {
            BillingLog(0x2000000, "Failed to Initialize Network!");
            return false;
        }
        if (!InitTimer())
        {
            BillingLog(0x2000000, "Failed to Initialize Timer!");
            return false;
        }
        return true;
    }

    public virtual void Cleanup()
    {
        CleanupTimer();
        CleanupNetwork();
        DeleteEventNotifier();
    }

    public abstract bool Start();
    public abstract void Stop();

    public virtual void Release() => Cleanup();

    // The billing server accepted the client.
    public virtual bool IsReady() => Volatile.Read(ref State) == StateActivated;

    public abstract int ProcessMsg(Msg msg, uint dwSessionId, uint dwRelayId);

    // The completion port and its worker (created suspended).
    private bool CreateEventNotifier()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        _iocp = AlphegaCom.CreateIoCompletionPort(new nint(-1), 0, 0, 0);
        if (_iocp == 0)
            return false;
        _workerStop = false;
        _worker = new Thread(WorkLoop) { IsBackground = true, Name = "BillingMgr" };
        _worker.Start();
        return true;
    }

    // The loop of the worker; ends on an empty completion.
    private void WorkLoop()
    {
        for (;;)
        {
            _running.Wait();
            if (_workerStop)
                return;
            if (!AlphegaCom.GetQueuedCompletionStatus(_iocp, out uint dwBytes, out nuint key, out nint overlapped, uint.MaxValue))
            {
                if (overlapped == 0)
                    return;
                continue;
            }
            if (key == 0 && dwBytes == 0 && overlapped == 0)
                return;
            DoWork(key);
        }
    }

    protected bool ResumeWorker()
    {
        _running.Set();
        return _worker != null;
    }

    protected bool SuspendWorker()
    {
        _running.Reset();
        return true;
    }

    // Resumes the worker, posts an empty completion and waits up to 5 s for it.
    private void DeleteEventNotifier()
    {
        if (_worker == null)
            return;
        _workerStop = true;
        _running.Set();
        AlphegaCom.PostQueuedCompletionStatus(_iocp, 0, 0, 0);
        _worker.Join(5000);
        _worker = null;
        AlphegaCom.CloseHandle(_iocp);
        _iocp = 0;
    }

    // AlphegaNet.dll, its initialisation, the unit and the start.
    private bool InitNetwork(ushort wPoolSize)
    {
        if (!AlphegaCom.LoadComDll("AlphegaNet.dll", AlphegaCom.CLSID_AlphegaNet, AlphegaCom.IID_IAlphegaNet, out nint obj))
        {
            BillingLog(0x2000000, Environment.Is64BitProcess
                ? "Initializing AlphegaNet.dll Failed!! (the library is 32-bit: run an x86 build)"
                : "Initializing AlphegaNet.dll Failed!!");
            return false;
        }
        Net = new AlphegaNet(obj);
        AlphegaNet.Init init = new() { IOCP = _iocp, By4 = 2, By5 = 1, By6 = 0 };
        if (!Net.Initialize(&init))
        {
            BillingLog(0x2000000, "AlphegaNet: Cannot Initialize AlphegaNet");
            Net.Release();
            Net = null;
            return false;
        }
        AlphegaNet.Unit unit = new()
        {
            W0 = 50,
            W2 = 0x1000,
            W4 = 0x8000,
            PoolSize = wPoolSize,
            W8 = 0x4000,
            WA = 0x4000,
            WC = (ushort)(wPoolSize >> 1),
            WE = (ushort)(wPoolSize >> 1),
        };
        Unit = Net.CreateUnit(&unit);
        if (Unit == uint.MaxValue)
        {
            BillingLog(0x2000000, "AlphegaNet: Failed to create net unit!");
            Net.Release();
            Net = null;
            return false;
        }
        return Net.Start();
    }

    private void CleanupNetwork()
    {
        if (Net == null)
            return;
        Net.Shutdown(uint.MaxValue);
        Net.Cleanup();
        Net.Release();
        Net = null;
    }

    // AlphegaTimer.dll, its initialisation and start.
    private bool InitTimer()
    {
        if (!AlphegaCom.LoadComDll("AlphegaTimer.dll", AlphegaCom.CLSID_AlphegaTimer, AlphegaCom.IID_IAlphegaTimer, out nint obj))
        {
            BillingLog(0x2000000, "Initializing AlphegaTimer.dll Failed!!");
            return false;
        }
        Timer = new AlphegaTimer(obj);
        AlphegaTimer.Init init = new() { IOCP = _iocp, By4 = 1, By5 = 3 };
        if (Timer.Initialize(&init) && Timer.Start(0))
            return true;
        Timer.Release();
        Timer = null;
        return false;
    }

    private void CleanupTimer()
    {
        if (Timer == null)
            return;
        Timer.Shutdown(uint.MaxValue);
        Timer.Release();
        Timer = null;
    }

    // A timer with the interval; -1 (and the timer library released) on failure.
    protected uint CreateTimer(uint dwInterval)
    {
        if (Timer == null)
            return uint.MaxValue;
        AlphegaTimer.Desc desc = new() { Interval = dwInterval };
        uint dwIndex = Timer.CreateTimer(&desc);
        if (dwIndex == uint.MaxValue)
        {
            BillingLog(0x2000000, "Failed To Create Timer!");
            Timer.Release();
            Timer = null;
        }
        return dwIndex;
    }

    protected bool ActivateTimer(uint dwIndex) => Timer == null || Timer.ActivateTimer(dwIndex);

    protected bool DeactivateTimer(uint dwIndex) => Timer == null || Timer.DeactivateTimer(dwIndex);

    // Connects the session to the billing server.
    protected bool ActivateNetwork()
    {
        if (Net == null || Unit == uint.MaxValue)
            return false;
        Session = Net.Connect(Unit, Address, Port);
        return Session != uint.MaxValue;
    }

    // Disconnects on shutdown or a heartbeat timeout of an active session.
    protected void CloseSession()
    {
        int nState = Volatile.Read(ref State);
        if (nState != StateStopping && nState != StateActivated)
            return;
        if (Net == null || Unit == uint.MaxValue || Session == uint.MaxValue)
            return;
        Net.Disconnect(Unit, Session);
        BillingLog(0x1000000, "Closing Session!");
    }

    // Sends the packet while connected or activated.
    protected void SendPacket(BillingPacket packet)
    {
        if (Net == null || Unit == uint.MaxValue || Session == uint.MaxValue)
            return;
        int nState = Volatile.Read(ref State);
        if (nState != StateActivated && nState != StateConnected)
            return;
        bool bSent;
        fixed (byte* p = packet.Data)
            bSent = Net.Send(Unit, Session, p + 2, (uint)packet.Size + 2);
        if (!bSent)
            BillingLog(0x1000000, "SendBillingPacket Failed! Check Connection.");
    }
}

// The billing server protocol (CStandardBillingMgr). The client certifies itself (0x2001), the
// server answers with 0x4001; then the list of logged-in users is sent (0x8007, unless the
// server said it does not want it) and a heartbeat (0x2003, answer 0x4003) runs every 30 s.
// Logins, logouts and the other user events of the AgentServers are forwarded; the server's
// answers go back to the AgentServers and shard managers.
public sealed class StandardBillingMgr : BaseBillingMgr
{
    // "아~~ 큰일이다.. OverlapJob 정보가 없다.. ㅠㅠ": the user of the billing answer is not
    // logged in.
    private const string NoUser = "아~~ 큰일이다.. OverlapJob 정보가 없다.. ㅠㅠ";

    private bool _noActiveUserList;     // the server does not want the user list

    public StandardBillingMgr(ServerProcessBase owner) : base(owner)
    {
        InitHandlers();
    }

    protected override void InitHandlers()
    {
        base.InitHandlers();
        SetHandler(0x4001, OnCertifyAck);
        SetHandler(0x4002, OnLoginAck);
        SetHandler(0x4003, OnHeartBeatAck);
        SetHandler(0x8004, On8004);
        SetHandler(0x8005, On8005);
        SetHandler(0x4006, On4006);
        SetHandler(0x8009, On8009);
        SetHandler(0x200B, OnOnlineStatusReq);
    }

    // Base initialisation and the three timers.
    public override bool Initialize(string address, ushort wPort, ushort wPoolSize)
    {
        if (!base.Initialize(address, wPort, wPoolSize))
        {
            BillingLog(0x2000000, "Failed To Initialize!");
            return false;
        }
        TimerIndex[HeartBeatTimer] = CreateTimer(30000);
        TimerIndex[HeartBeatAckTimer] = CreateTimer(3000);
        TimerIndex[ReconnectTimer] = CreateTimer(10000);
        return true;
    }

    // Worker and connection.
    public override bool Start()
    {
        if (!ResumeWorker())
        {
            BillingLog(0x2000000, "Failed m_pEventNotifier->ResumeTask()!");
            return false;
        }
        if (!ActivateNetwork())
        {
            BillingLog(0x2000000, "Failed ActivateNetwork()!");
            return false;
        }
        return true;
    }

    // Timers stop, session closed, worker suspended.
    public override void Stop()
    {
        Interlocked.Exchange(ref State, StateStopping);
        DeactivateTimer(TimerIndex[HeartBeatTimer]);
        DeactivateTimer(TimerIndex[HeartBeatAckTimer]);
        DeactivateTimer(TimerIndex[ReconnectTimer]);
        CloseSession();
        SuspendWorker();
        Interlocked.Exchange(ref State, StateIdle);
    }

    public override int ProcessMsg(Msg msg, uint dwSessionId, uint dwRelayId)
    {
        switch (msg.Opcode)
        {
            case 0x620C:
                RefreshActiveUserList();
                return 2;
            case 0x6201:
                OnUserLogin(msg);
                return 2;
            case 0x6202:
                OnUserLogout(msg);
                return 2;
            case 0x6900:
                On6900(msg);
                return 2;
            case 0x6904:
                On6904(msg);
                return 2;
        }
        return 0;
    }

    // Heartbeat, heartbeat timeout, reconnect.
    protected override void OnTimer(uint dwIndex)
    {
        if (dwIndex == HeartBeatTimer)
        {
            SendHeartBeat();
        }
        else if (dwIndex == HeartBeatAckTimer)
        {
            BillingLog(0x1000000, "Heartbeat Timeout!");
            DeactivateTimer(TimerIndex[HeartBeatTimer]);
            DeactivateTimer(TimerIndex[HeartBeatAckTimer]);
            CloseSession();
            if (Volatile.Read(ref State) != StateStopping)
                ActivateTimer(TimerIndex[ReconnectTimer]);
        }
        else if (dwIndex == ReconnectTimer)
        {
            if (Volatile.Read(ref State) == StateIdle && !ActivateNetwork())
                BillingLog(0x2000000, "Failed ActivateNetwork()!");
        }
    }

    // "Session Established!", then the certification request.
    protected override void OnConnected(uint dwUnit, uint dwSession)
    {
        DeactivateTimer(TimerIndex[ReconnectTimer]);
        Interlocked.Exchange(ref State, StateConnected);
        SendCertifyReq();
        BillingLog(0, "Session Established!");
    }

    // Logged; unless stopping the reconnect timer runs.
    protected override void OnDisconnected(uint dwUnit, uint dwSession)
    {
        int nState = Volatile.Read(ref State);
        if (nState == StateActivated || nState == StateConnected)
            BillingLog(0x2000000, "Billing Server Session Closed!");
        else
            BillingLog(0x2000000, "Failed To Connect Billing Server!");
        if (nState != StateStopping)
        {
            Interlocked.Exchange(ref State, StateIdle);
            DeactivateTimer(TimerIndex[HeartBeatTimer]);
            DeactivateTimer(TimerIndex[HeartBeatAckTimer]);
            ActivateTimer(TimerIndex[ReconnectTimer]);
        }
    }

    // 0x2001 {DWORD 103}.
    private void SendCertifyReq()
    {
        BillingPacket packet = new() { Opcode = 0x2001 };
        packet.WriteUInt32(103);
        SendPacket(packet);
    }

    // 0x2003 {BYTE 0}, then the answer timer.
    private void SendHeartBeat()
    {
        BillingPacket packet = new() { Opcode = 0x2003 };
        packet.WriteByte(0);
        SendPacket(packet);
        ActivateTimer(TimerIndex[HeartBeatAckTimer]);
    }

    // 0x4001 {BYTE result, BYTE no user list}: activated (user list unless refused, heartbeat,
    // heartbeat timer). A failure stops the manager (and breaks into the debugger in the
    // original).
    private void OnCertifyAck(BillingPacket packet)
    {
        byte byResult = packet.ReadByte();
        if (byResult != 0)
        {
            packet.Skip(1);
            Stop();
            BillingLog(0x2000000, $"Billing server refused the certification ({byResult})");
            return;
        }
        _noActiveUserList = packet.ReadByte() == 1;
        Interlocked.Exchange(ref State, StateActivated);
        BillingLog(0, "Service Activated");
        RefreshActiveUserList();
        SendHeartBeat();
        ActivateTimer(TimerIndex[HeartBeatTimer]);
    }

    // 0x4002 {JID, BYTE result[, BYTE]}: 0xA201 to the AgentServer of the login; a refused user
    // is unregistered.
    private void OnLoginAck(BillingPacket packet)
    {
        uint dwJID = packet.ReadUInt32();
        byte byResult = packet.ReadByte();
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user == null)
        {
            BillingLog(0x2000000, NoUser);
            return;
        }
        uint dwSessionId = user.SessionId;
        uint dwRelayId = user.RelayId;
        Msg msg = new(0xA201);
        if (byResult != 0)
        {
            packet.Skip(1);
            msg.WriteUInt32(dwJID);
            msg.WriteByte(2);
            msg.WriteByte(6);
            ContentUserManager.Instance.Unregister(dwJID, out _);
        }
        else
        {
            user.B5D = 1;
            msg.WriteUInt32(dwJID);
            msg.WriteByte(1);
            msg.WriteByte(user.IPType);
            msg.WriteUInt16(user.PlayTime.PlayTime);
        }
        Owner.SendRelayReply(dwSessionId, dwRelayId, msg);
    }

    // 0x4003: the heartbeat answer timer stops.
    private void OnHeartBeatAck(BillingPacket packet) => Timer?.DeactivateTimer(TimerIndex[HeartBeatAckTimer]);

    // 0x8004 {JID, BYTE, DWORD}: stored, 0x6902 {JID, 2, BYTE, DWORD} to the user's AgentServer.
    private void On8004(BillingPacket packet)
    {
        uint dwJID = packet.ReadUInt32();
        byte by = packet.ReadByte();
        uint dw = packet.ReadUInt32();
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user == null)
            return;
        user.B5C = by;
        user.Dw60 = dw;
        Msg msg = new(0x6902);
        msg.WriteUInt32(dwJID);
        msg.WriteByte(2);
        msg.WriteByte(by);
        msg.WriteUInt32(dw);
        Owner.RelayMsgToBody(msg, user.AgentBodyId, 0, 0, 0);
    }

    // 0x8005 {JID, BYTE, DWORD}: 0x6902 {JID, 1, BYTE, DWORD}.
    private void On8005(BillingPacket packet)
    {
        uint dwJID = packet.ReadUInt32();
        byte by = packet.ReadByte();
        uint dw = packet.ReadUInt32();
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user == null)
            return;
        Msg msg = new(0x6902);
        msg.WriteUInt32(dwJID);
        msg.WriteByte(1);
        msg.WriteByte(by);
        msg.WriteUInt32(dw);
        Owner.RelayMsgToBody(msg, user.AgentBodyId, 0, 0, 0);
    }

    // 0x4006: 0xA900 to the AgentServer of the request, then 0x6905 or 0x6902 and 0x6903
    // (shard manager).
    private void On4006(BillingPacket packet)
    {
        byte byType2 = 0;
        byte byType1 = 0;
        uint dwValue = 0;
        uint dwJID = packet.ReadUInt32();
        byte byFlag = packet.ReadByte();
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user == null)
        {
            BillingLog(0x2000000, NoUser);
            return;
        }
        Msg msg = new(0xA900);
        msg.WriteUInt32(dwJID);
        msg.WriteByte(byFlag);
        byte byExtra = 0;
        if (byFlag != 0)
        {
            msg.WriteByte(packet.ReadByte());
        }
        else
        {
            byType1 = packet.ReadByte();
            byType2 = packet.ReadByte();
            dwValue = packet.ReadUInt32();
            byExtra = packet.ReadByte();
            msg.WriteByte(byType1);
            msg.WriteByte(byType2);
            msg.WriteUInt32(dwValue);
            msg.WriteUInt32(byExtra);
        }
        Owner.SendRelayReply(user.SessionId, user.RelayId, msg);
        if (byFlag != 0)
        {
            Msg relay = new(0x6905);
            relay.WriteUInt32(dwJID);
            Owner.RelayMsgToBody(relay, user.AgentBodyId, 0, 0, 0);
            return;
        }
        if (byType1 != 1)
        {
            Msg relay = new(0x6902);
            relay.WriteUInt32(dwJID);
            relay.WriteByte(0);
            relay.WriteByte(byType2);
            relay.WriteUInt32(dwValue);
            Owner.RelayMsgToBody(relay, user.AgentBodyId, 0, 0, 0);
        }
        user.B5C = byType2;
        user.Dw60 = dwValue;
        user.Tick68 = (uint)Environment.TickCount;
        user.Dw64 = byExtra;
        user.B5D = 2;
        if (byExtra == 0)
            return;
        CertShard? shard = ServerArch.FindShard(user.ShardId);
        if (shard == null)
            return;
        Msg extra = new(0x6903);
        extra.WriteUInt32(dwJID);
        extra.WriteUInt32(byExtra);
        Owner.RelayMsgToBody(extra, shard.ManagerId, 0, 0, 0);
    }

    // 0x8009 {JID, BYTE}: 0x6905 {JID} to the user's AgentServer.
    private void On8009(BillingPacket packet)
    {
        uint dwJID = packet.ReadUInt32();
        packet.Skip(1);
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user == null)
            return;
        Msg msg = new(0x6905);
        msg.WriteUInt32(dwJID);
        Owner.RelayMsgToBody(msg, user.AgentBodyId, 0, 0, 0);
    }

    // 0x200B {JID}: 0x400B with the user's data.
    private void OnOnlineStatusReq(BillingPacket packet)
    {
        uint dwJID = packet.ReadUInt32();
        BillingPacket answer = new() { Opcode = 0x400B };
        answer.WriteUInt32(dwJID);
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user != null)
        {
            answer.WriteByte(0);
            answer.WriteUInt32(user.IP);
            answer.WriteUInt32(user.ContentId);
            answer.WriteUInt32(user.ShardId);
            answer.WriteString(user.MAC);
        }
        else
        {
            answer.WriteByte(1);
        }
        SendPacket(answer);
    }

    // 0x620C: the logged-in users in 0x8007 packets of up to 90 users.
    private void RefreshActiveUserList()
    {
        if (_noActiveUserList)
            return;
        MassiveMsg list = new(MassiveMode.Write);
        ContentUserManager.Instance.WriteBillingUserList(list);
        list.BeginRead();
        ushort wLeft = list.ReadUInt16();
        BillingPacket packet = new();
        while (wLeft != 0)
        {
            ushort wCount = wLeft >= 90 ? (ushort)90 : wLeft;
            packet.Reset();
            packet.Opcode = 0x8007;
            packet.WriteUInt16(wCount);
            for (int i = 0; i < wCount; ++i)
            {
                uint dwIP = list.ReadUInt32();
                uint dwJID = list.ReadUInt32();
                uint dwContent = list.ReadUInt32();
                uint dwShard = list.ReadUInt32();
                byte by = list.ReadByte();
                uint dwValue = list.ReadUInt32();
                uint dwTime = list.ReadUInt32();
                string mac = GmUtil.ReadMassiveString(list);
                packet.WriteUInt32(dwJID);
                packet.WriteUInt32(dwIP);
                packet.WriteUInt32(dwContent);
                packet.WriteUInt32(dwShard);
                packet.WriteByte(by);
                packet.WriteUInt32(dwValue);
                packet.WriteUInt32(dwTime);
                packet.WriteString(mac);
            }
            SendPacket(packet);
            BillingLog(0, $"RefreshActiveUserList Sent!! [Data Size: {packet.Size}Bytes]");
            wLeft = (ushort)(wLeft - wCount);
        }
        list.ReleaseMsgs();
    }

    // 0x6201: 0x2002 login (the message is read again from the start).
    private void OnUserLogin(Msg msg)
    {
        msg.ReadPos = Msg.HeaderSize;
        uint dwFirst = msg.ReadUInt32();
        uint dwSecond = msg.ReadUInt32();
        msg.ReadString();
        byte by = msg.ReadByte();
        ushort w1 = msg.ReadUInt16();
        msg.ReadUInt16();
        string mac = msg.ReadString();
        BillingPacket packet = new() { Opcode = 0x2002 };
        packet.WriteUInt32(dwSecond);
        packet.WriteUInt32(dwFirst);
        packet.WriteUInt32(by);
        packet.WriteUInt32(w1);
        packet.WriteString(mac);
        SendPacket(packet);
    }

    // 0x6900: 0x2006 {JID} of a logged-in user.
    private void On6900(Msg msg)
    {
        msg.ReadPos = Msg.HeaderSize;
        uint dwJID = msg.ReadUInt32();
        if (ContentUserManager.Instance.Find(dwJID) == null)
            return;
        BillingPacket packet = new() { Opcode = 0x2006 };
        packet.WriteUInt32(dwJID);
        SendPacket(packet);
    }

    // 0x6904: 0x800A {DWORD, BYTE, DWORD}.
    private void On6904(Msg msg)
    {
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        uint dw3 = msg.ReadUInt32();
        BillingPacket packet = new() { Opcode = 0x800A };
        packet.WriteUInt32(dw1);
        packet.WriteByte((byte)dw2);
        packet.WriteUInt32(dw3);
        SendPacket(packet);
    }

    // 0x6202: 0x8008 logout {BYTE type, JID or WORD count and JIDs}.
    private void OnUserLogout(Msg msg)
    {
        byte byType = msg.ReadByte();
        BillingPacket packet = new() { Opcode = 0x8008 };
        packet.WriteByte(byType);
        if (byType == 2)
        {
            ushort wCount = msg.ReadUInt16();
            packet.WriteUInt16(wCount);
            for (int i = 0; i < wCount; ++i)
                packet.WriteUInt32(msg.ReadUInt32());
        }
        else
        {
            packet.WriteUInt32(msg.ReadUInt32());
        }
        SendPacket(packet);
    }
}
