using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.SMC.Core;

// The console's connection to its division manager (the GlobalManager of ServiceManager.cfg):
// the network engine and the session (CSMNet). The plugins send their requests through it.
public sealed class SmcNet
{
    public const uint TaskMain = 0x01000000;       // the console's task (SmcProcess)
    public const uint TimerPeriod = 1666;          // 0x2007: user counts and keep-alive
    public const uint KeepAliveInterval = 5000;    // a keep-alive (0x2002) when nothing was sent for this long
    public const ushort MsgRelayToBody = 0x7203;   // {WORD body, WORD opcode, payload}

    public static SmcNet Instance { get; } = new();

    private NetEngine? _engine;
    private volatile bool _connected;
    private long _lastSendTick;

    public NetEngine? Engine => _engine;
    public uint SessionId { get; private set; }     // the division manager, 0 before the connect
    public SmcArchitecture? Architecture { get; set; }

    // Starts the network engine, registers the console's task (whose UI messages go to the
    // frame) and connects to the division manager. 0 on success, else the step that failed:
    // 5 Initialize, 6 I/O workers, 7 RegisterProactor, 8 task workers, 9 Connect.
    public byte Start(SmcSetting setting, ISmcFrame frame)
    {
        _engine = new NetEngine();
        NetEngineConfig config = new()
        {
            Flags = NetEngineFlags.None,        // no listener
            FileCacheLimit = 0,
            DebugFlagsDebuggerPresent = 0x112,
            DebugFlagsStandAlone = 0x12A,
            Log = (dwFlags, text) => SmcLog.Write(dwFlags, text),
        };
        config.Sockets[1].SendMode = 1;
        config.Sockets[0].SendMode = 0;
        config.Sockets[1].SessionTaskId = TaskMain;
        config.Sockets[1].SendQueueLimit = -1;
        if (!_engine.Initialize(config))
        {
            Shutdown();
            return 5;
        }
        if (!_engine.StartProactorWorkers(NetEngineTask.IO, 0))
        {
            Shutdown();
            return 6;
        }
        if (!_engine.RegisterProactor(TaskMain, new SmcProcess(this, setting), frame))
            return 7;
        if (!_engine.StartProactorWorkers(TaskMain, 1))
            return 8;
        SessionId = _engine.Connect(setting.DivisionManagerIP, setting.DivisionManagerPort, null, TaskMain, 0);
        if (SessionId == 0)
            return 9;
        _lastSendTick = 0;
        return 0;
    }

    public void Shutdown()
    {
        _engine?.Shutdown();
    }

    // An unencrypted message with the opcode set.
    public Msg AllocMsg(ushort wOpcode) => new(wOpcode);

    // Sends the message to the division manager. False while there is no session. Renews the
    // last send tick.
    public bool SendMsg(Msg msg)
    {
        if (SessionId == 0 || _engine == null)
            return false;
        _engine.SendMsg(SessionId, msg);
        UpdateLastSendTick();
        return true;
    }

    // A massive message to the division manager.
    public bool SendMassive(MassiveMsg msg)
    {
        if (SessionId == 0 || _engine == null)
            return false;
        msg.SendTo(SessionId, false);
        UpdateLastSendTick();
        return true;
    }

    // Relays the message to the body that manages the shard: 0x7203 {WORD body ID, WORD opcode,
    // payload} to the division manager. False when the shard or its manager is unknown.
    public bool SendMsgToShardManager(ushort wShardId, Msg msg)
    {
        CertShard? shard = Architecture?.FindShard(wShardId);
        ServerBody? manager = shard != null ? Architecture!.FindServerBody(shard.ManagerId) : null;
        if (manager == null || _engine == null)
            return false;
        return SendMsgToBody(manager.Id, msg);
    }

    // 0x7203 {WORD body, WORD opcode, payload} to the division manager, which relays it to the
    // body; the answer comes back as 0xB203.
    public bool SendMsgToBody(ushort wBodyId, Msg msg)
    {
        if (_engine == null)
            return false;
        Msg relay = new(MsgRelayToBody);
        relay.WriteUInt16(wBodyId);
        relay.WriteUInt16(msg.Opcode);
        relay.WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        _engine.SendMsg(SessionId, relay);
        return true;
    }

    public bool IsConnected
    {
        get => _connected;
        set => _connected = value;
    }

    public void UpdateLastSendTick() => Interlocked.Exchange(ref _lastSendTick, Environment.TickCount64);
    public long LastSendTick => Interlocked.Read(ref _lastSendTick);
}
