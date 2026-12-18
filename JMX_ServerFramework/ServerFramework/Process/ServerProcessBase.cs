using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>
/// Message handler. Packets come as <paramref name="msg"/> (massive null), reassembled 0x600D
/// messages as <paramref name="massive"/> (msg null). <paramref name="dwRelayId"/> is the relay
/// job ID of a message that arrived relayed (0x6008) or of the relay an answer (0xA008) belongs
/// to; <paramref name="dwContext"/> the context of that relay.
/// </summary>
public delegate void MsgHandler(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive);

/// <summary>Periodic callback of the process timer (checked once a second); false removes the timer.</summary>
public delegate bool ProcessTimerHandler(byte byTimerId);

/// <summary>
/// A process with the handler table, the timers and the overlap jobs it waits for
/// (CServerProcessBase). It pops the messages of its task queue (session events, packets of the
/// sessions bound to the task, internal messages) and dispatches them by opcode. The timers are
/// in <c>.Timers</c>, the relays (0x6008 / 0xA008) and overlap jobs in <c>.Relay</c>.
/// </summary>
public partial class ServerProcessBase : ServiceObject
{
    public const ushort MsgTimerTick = FrameworkOpcodes.TimerTick;
    public const ushort MsgRelayReq = FrameworkOpcodes.RelayReq;
    public const ushort MsgRelayAck = FrameworkOpcodes.RelayAck;
    public const ushort MsgOverlapJobReq = FrameworkOpcodes.OverlapJobReq;
    public const ushort MsgOverlapJobAck = FrameworkOpcodes.OverlapJobAck;
    public const byte RelayResultOk = RelayResult.Ok;
    public const byte RelayResultFailed = RelayResult.Failed;

    /// <summary>
    /// Internal message (never on the wire): runs an action on the process's thread. Posted by
    /// <see cref="PostToProcess"/>; a packet with this opcode from a session is ignored.
    /// </summary>
    public const ushort MsgInvoke = FrameworkOpcodes.Invoke;

    private readonly MsgHandlerTable _handlers = new();

    /// <summary>Set by a process with timers (the 1 s tick starts in <see cref="Initialize"/>).</summary>
    protected bool UseTimer;
    /// <summary>Set by a process that sends overlap jobs or relays.</summary>
    protected bool UseOverlapJob;
    /// <summary>The message loop keeps running after the stop flag until its queue stops.</summary>
    protected bool RunAfterStop;

    public OverlapJobManager OverlapJobs { get; } = new();
    protected ProcessTask? OverlapTask { get; private set; }

    protected static NetEngine Engine => NetEngine.Current!;

    /// <summary>The class name of the logs (GetRuntimeClass()->m_lpszClassName).</summary>
    protected virtual string RuntimeClassName => "CServerProcessBase";

    /// <summary>
    /// Registers the handlers (<see cref="InitMsgHandlers"/>), starts the 1 s timer
    /// (<see cref="UseTimer"/>) and prepares the overlap jobs (<see cref="UseOverlapJob"/>).
    /// </summary>
    public override bool Initialize(ProcessTask owner, object? param)
    {
        base.Initialize(owner, param);
        InitMsgHandlers();
        if (UseTimer)
            StartTickTimer();
        if (UseOverlapJob)
        {
            OverlapJobs.Owner = owner;
            RegisterTimer(TimerOverlap, 5000, OnOverlapTimer);
            OverlapTask = Engine.GetProactor(ServerApp.TaskOverlap);
        }
        return true;
    }

    /// <summary>
    /// MessageLoop: dispatches the task's messages until the queue stops (or the task stops and
    /// <see cref="RunAfterStop"/> is not set). A handler that fails closes the message's session.
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        while (!task.IsStopping || RunAfterStop)
        {
            if (!task.Queue.Pop(out Msg? msg))
                break;
            if (msg != null)
                DispatchProtected(msg);
        }
    }

    private void DispatchProtected(Msg msg)
    {
        try
        {
            Dispatch(msg, 0, 0, null);
            CheckMsgFullyConsumed(msg);
        }
        catch (Exception e)
        {
            // Not in the original (it caught the fault silently): the reason is logged.
            Log.Warning($"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
            if (NetEngine.Current != null && msg.SessionId != 0)
                Engine.DisconnectSession(msg.SessionId, CloseReason.IntentionalKill);
            msg.SkipRemaining();
        }
    }

    /// <summary>Releases the timers and the overlap jobs. Does not stop <see cref="Run"/>.</summary>
    public override void SignalStop()
    {
        if (UseTimer)
            ClearTimers();
        if (UseOverlapJob)
        {
            OverlapJobs.ReleaseAll();
            UseOverlapJob = false;
        }
    }

    /// <summary>Registers the handlers; the framework's: invoke, timer tick, relays and overlap job answers.</summary>
    protected virtual void InitMsgHandlers()
    {
        HandlePacket(MsgInvoke, OnInvoke);
        RegisterHandler(MsgTimerTick, (_, _, _, _) => RunDueTimers());
        RegisterHandler(MsgRelayAck, OnRelayAnswer);
        RegisterHandler(MsgRelayReq, OnRelayRequest);
        HandlePacket(MsgOverlapJobAck, OnOverlapJobAnswer);
    }

    // -------------------------------------------------------------------------------------------
    // Handler registration and dispatch

    /// <summary>Sets the handler of the opcode. 0xFFFF (the timer handle's slot in the original) always goes to <see cref="OnUnhandledMsg"/>.</summary>
    protected void RegisterHandler(ushort wOpcode, MsgHandler handler)
    {
        if (wOpcode != 0xFFFF)
            _handlers[wOpcode] = handler;
    }

    /// <summary>Handles a normal packet. A massive message with this opcode is treated as unhandled.</summary>
    protected void HandlePacket(ushort opcode, Action<Msg> handler) =>
        RegisterHandler(opcode, (msg, relayId, context, massive) =>
        {
            if (msg != null)
                handler(msg);
            else
                OnUnhandledMsg(null, relayId, context, massive);
        });

    /// <summary>Handles a packet that may arrive relayed (0x6008); the handler gets the relay ID to answer with.</summary>
    protected void HandleRelayedPacket(ushort opcode, Action<Msg, uint> handler) =>
        RegisterHandler(opcode, (msg, relayId, context, massive) =>
        {
            if (msg != null)
                handler(msg, relayId);
            else
                OnUnhandledMsg(null, relayId, context, massive);
        });

    /// <summary>Handles a reassembled massive message (0x600D). A normal packet with this opcode is treated as unhandled.</summary>
    protected void HandleMassive(ushort opcode, Action<MassiveMsg> handler) =>
        RegisterHandler(opcode, (msg, relayId, context, massive) =>
        {
            if (massive != null)
                handler(massive);
            else
                OnUnhandledMsg(msg, relayId, context, null);
        });

    /// <summary>Calls the handler of the massive message's (if set) or the message's opcode.</summary>
    public virtual void Dispatch(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wOpcode = massive?.Opcode ?? msg!.Opcode;
        MsgHandler? handler = wOpcode != 0xFFFF ? _handlers[wOpcode] : null;
        if (handler == null)
            OnUnhandledMsg(massive != null ? null : msg, dwRelayId, dwContext, massive);
        else if (massive != null)
            handler(null, dwRelayId, dwContext, massive);
        else
            handler(msg, dwRelayId, dwContext, null);
    }

    /// <summary>Logs "unhandled msg received &lt;class&gt; : &lt;message&gt;" and discards the data.</summary>
    protected virtual void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (msg != null)
        {
            Log.Warning($"unhandled msg received {RuntimeClassName} : {FormatMsgDesc(msg)}");
            msg.SkipRemaining();
        }
        if (massive != null)
        {
            Log.Warning($"unhandled msg received {RuntimeClassName} : {massive.FormatDesc()}");
            massive.ReleaseMsgs();
        }
    }

    /// <summary>
    /// Runs the action on this process's thread, after the messages already queued. Callable from
    /// any thread: background work hands its result back this way, so handlers and the server
    /// state are only touched by the process thread. False when the process is not running.
    /// </summary>
    public bool PostToProcess(Action action) =>
        Owner?.Queue.Push(new Msg(MsgInvoke) { Attachment = action }) ?? false;

    private static void OnInvoke(Msg msg)
    {
        // Only internal posts carry an action; a session cannot send one.
        if (msg.SessionId == 0 && msg.Attachment is Action action)
            action();
        else
            msg.SkipRemaining();
    }

    // -------------------------------------------------------------------------------------------
    // Log helpers

    /// <summary>
    /// The description of a message in the logs: <see cref="Msg.FormatDebugString"/>, or in the
    /// 2011 framework Msg_FormatDebugString (AgentServer 0x42b520) with the peer address and the
    /// inner opcode of an engine message 0x2209.
    /// </summary>
    public static string FormatMsgDesc(Msg msg)
    {
        if (!ServerGlobals.Framework2011)
            return msg.FormatDebugString();
        string ip = string.Empty;
        NetEngine.Current?.GetSessionPeerAddress(msg.SessionId, out ip, out _);
        ushort wOpcode = msg.Opcode;
        ushort wInner = 0;
        if (wOpcode == 0x2209 && msg.Capacity >= 12 && msg.WritePos >= 12)
            wInner = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(msg.Data.AsSpan(10));
        string dir = (wOpcode & Msg.OpRequest) != 0 ? "Req" : (wOpcode & Msg.OpAck) != 0 ? "Ack" : "NoDir";
        return $"IP:{ip} {dir}:0x{wOpcode & 0xFFF:X4} (0x{wInner:X4}) (MsgType:{wOpcode >> 12}), {msg.SizeField & Msg.SizeMask} - {msg.WritePos - msg.ReadPos}";
    }

    /// <summary>Logs a message the last holder did not read completely.</summary>
    public static void CheckMsgFullyConsumed(Msg msg)
    {
        if (!msg.Retained && msg.WritePos != msg.ReadPos)
        {
            Log.Warning($"msg is not completely used : {FormatMsgDesc(msg)}");
            msg.SkipRemaining();
        }
    }

    /// <summary>
    /// Sends the message to every session of the list. Returns the failures (sends that returned
    /// 0, as the original counted them).
    /// </summary>
    public virtual int BroadcastMsg(Msg msg, IEnumerable<uint> sessions) =>
        sessions.Count(dwSessionId => Engine.SendMsg(dwSessionId, msg) == 0);
}
