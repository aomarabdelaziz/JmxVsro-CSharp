using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Message handler. Packets come as msg (massive null), reassembled 0x600D messages as massive
// (msg null). dwRelayId is the relay job ID of a message that arrived relayed (0x6008) or of the
// relay an answer (0xA008) belongs to; dwContext the context of that relay.
public delegate void MsgHandler(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive);

// Periodic callback of the process timer (checked once a second); false removes the timer.
public delegate bool ProcessTimerHandler(byte byTimerId);

// Process with the handler table, the timer and the overlap jobs it waits for
// (CServerProcessBase). A process pops the messages of its task queue (session events, packets
// of the sessions bound to the task, internal messages) and dispatches them by opcode.
public class ServerProcessBase : ServiceObject
{
    public const ushort MsgTimerTick = 0x2007;      // posted by the 1 s timer
    public const ushort MsgRelayReq = 0x6008;
    public const ushort MsgRelayAck = 0xA008;
    public const ushort MsgOverlapJobReq = 0x6009;
    public const ushort MsgOverlapJobAck = 0xA009;
    public const byte RelayResultOk = 1;
    public const byte RelayResultFailed = 2;
    public const byte TimerOverlap = 1;             // 5 s, registered with overlap jobs

    /// <summary>
    /// Internal message (never on the wire): runs an action on the process's thread. Posted by
    /// <see cref="PostToProcess"/>; a packet with this opcode from a session is ignored.
    /// </summary>
    public const ushort MsgInvoke = 0x20F0;

    private sealed class ProcessTimer
    {
        public long LastTick;
        public uint Period;
        public required ProcessTimerHandler Handler;
    }

    private readonly MsgHandler?[] _handlers = new MsgHandler?[0x10000];
    private readonly SortedDictionary<byte, ProcessTimer> _timers = [];
    private Timer? _tickTimer;

    protected bool UseTimer;
    protected bool UseOverlapJob;
    protected bool RunAfterStop;
    public OverlapJobManager OverlapJobs { get; } = new();
    protected ProcessTask? OverlapTask { get; private set; }

    protected static NetEngine Engine => NetEngine.Current!;

    // The class name of the logs (GetRuntimeClass()->m_lpszClassName).
    protected virtual string RuntimeClassName => "CServerProcessBase";

    // Fills the handler table with OnUnhandledMsg, calls InitMsgHandlers, starts the 1 s timer
    // (UseTimer) and prepares the overlap jobs (UseOverlapJob).
    public override bool Initialize(ProcessTask owner, object? param)
    {
        base.Initialize(owner, param);
        InitMsgHandlers();
        if (UseTimer)
            _tickTimer = new Timer(_ => PostTimerTick(), null, 1000, 1000);
        if (UseOverlapJob)
        {
            OverlapJobs.Owner = owner;
            RegisterTimer(TimerOverlap, 5000, OnOverlapTimer);
            OverlapTask = TaskManager.Find(ServerApp.TaskOverlap);
        }
        return true;
    }

    // MessageLoop: dispatches the task's messages until the queue stops (or the task stops and
    // RunAfterStop is not set). A handler that fails closes the message's session.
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
            Log.Printf(0x1000000, $"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
            if (NetEngine.Current != null && msg.SessionId != 0)
                Engine.DisconnectSession(msg.SessionId, CloseReason.IntentionalKill);
            msg.SkipRemaining();
        }
    }

    // Timer entries and overlap jobs are released. Does not stop Run.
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

    // Registers the framework handlers: 0x2007, 0xA008, 0x6008, 0xA009.
    protected virtual void InitMsgHandlers()
    {
        HandlePacket(MsgInvoke, OnInvoke);
        RegisterHandler(MsgTimerTick, OnTimerTick);
        RegisterHandler(MsgRelayAck, OnMsg_A008);
        RegisterHandler(MsgRelayReq, OnMsg_6008);
        RegisterHandler(MsgOverlapJobAck, OnMsg_A009);
    }

    // Slot 0xFFFF held the timer handle in the original: it always goes to OnUnhandledMsg.
    protected void RegisterHandler(ushort wOpcode, MsgHandler handler)
    {
        if (wOpcode != 0xFFFF)
            _handlers[wOpcode] = handler;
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

    // Calls the handler of the massive message's (if set) or the message's opcode.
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

    // Logs "unhandled msg received <class> : <message>" and discards the data.
    protected virtual void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (msg != null)
        {
            Log.Printf(0x1000000, $"unhandled msg received {RuntimeClassName} : {FormatMsgDesc(msg)}");
            msg.SkipRemaining();
        }
        if (massive != null)
        {
            Log.Printf(0x1000000, $"unhandled msg received {RuntimeClassName} : {massive.FormatDesc()}");
            massive.ReleaseMsgs();
        }
    }

    // The description of a message in the logs: CMsg::FormatDebugString, or in the 2011 framework
    // Msg_FormatDebugString (AgentServer 0x42b520) with the peer address and the inner opcode
    // of an engine message 0x2209.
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

    // Logs a message the last holder did not read completely.
    public static void CheckMsgFullyConsumed(Msg msg)
    {
        if (!msg.Retained && msg.WritePos != msg.ReadPos)
        {
            Log.Printf(0x1000000, $"msg is not completely used : {FormatMsgDesc(msg)}");
            msg.SkipRemaining();
        }
    }

    // -------------------------------------------------------------------------------------------
    // Timers

    // Posts 0x2007 to the own queue.
    protected virtual bool PostTimerTick() => Owner?.Queue.Push(new Msg(MsgTimerTick)) ?? false;

    // 0x2007: runs the due timers.
    protected virtual void OnTimerTick(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        // The table is locked: modules may register timers from another task (GlobalManager
        // registers its punishment timer in OnLocalDataInitialized on the overlap task).
        KeyValuePair<byte, ProcessTimer>[] timers;
        lock (_timers)
            timers = [.. _timers];
        foreach ((byte byId, ProcessTimer timer) in timers)
        {
            if (Environment.TickCount64 - timer.LastTick >= timer.Period)
            {
                timer.LastTick = Environment.TickCount64;
                if (!timer.Handler(byId))
                {
                    lock (_timers)
                        _timers.Remove(byId);
                }
            }
        }
    }

    // Adds a timer entry (last tick now); an existing entry of the ID is kept.
    public void RegisterTimer(byte byTimerId, uint dwPeriod, ProcessTimerHandler handler)
    {
        lock (_timers)
            _timers.TryAdd(byTimerId, new ProcessTimer { LastTick = Environment.TickCount64, Period = dwPeriod, Handler = handler });
    }

    public void SetTimerPeriod(byte byTimerId, uint dwPeriod)
    {
        lock (_timers)
        {
            if (_timers.TryGetValue(byTimerId, out ProcessTimer? timer))
                timer.Period = dwPeriod;
        }
    }

    public void EraseTimer(byte byTimerId)
    {
        lock (_timers)
            _timers.Remove(byTimerId);
    }

    public void ClearTimers()
    {
        lock (_timers)
        {
            if (_timers.Count == 0)
                return;
            _timers.Clear();
        }
        _tickTimer?.Dispose();
        _tickTimer = null;
    }

    // The overlap timer does nothing and stays.
    protected bool OnOverlapTimer(byte byTimerId) => true;

    // -------------------------------------------------------------------------------------------
    // Relays

    private static ServerCord? FindSessionCord(uint dwSessionId) => ServerArch.FindCordBySession(dwSessionId);

    // The body at the other end of a cord seen from this server.
    private static ushort CordPeerBody(ServerCord cord) =>
        cord.ToId == ServerArch.SelfBody!.Id ? cord.FromId : cord.ToId;

    private static void SendRelayFailure(uint dwSessionId, uint dwRelayId, ushort wOpcode)
    {
        Msg reply = new(MsgRelayAck);
        reply.WriteByte(RelayResultFailed);
        reply.WriteUInt32(dwRelayId);
        reply.WriteUInt16(wOpcode);
        Engine.SendMsg(dwSessionId, reply);
    }

    // 0x6008 {DWORD relay ID, WORD target body, WORD opcode, data}: handled here when this
    // server is the target, relayed on otherwise; 0xA008 {2, ID, opcode} when that fails.
    protected virtual void OnMsg_6008(Msg? msg, uint dwRelayIdArg, uint dwContextArg, MassiveMsg? massive)
    {
        uint dwRelayId;
        ushort wTarget;
        ushort wOpcode;
        if (msg != null)
        {
            dwRelayId = msg.ReadUInt32();
            wTarget = msg.ReadUInt16();
            wOpcode = msg.ReadUInt16();
            msg.Opcode = wOpcode;
            ServerCord? cord = FindSessionCord(msg.SessionId);
            if (cord == null)
            {
                msg.SkipRemaining();
                return;
            }
            ushort wSource = CordPeerBody(cord);
            if (wTarget == ServerArch.SelfBody!.Id)
            {
                Dispatch(msg, dwRelayId, 0, null);
                return;
            }
            if (RelayMsgToBody(msg, wTarget, wSource, dwRelayId, 0))
                return;
            SendRelayFailure(msg.SessionId, dwRelayId, wOpcode);
            return;
        }

        if (massive == null)
            return;
        dwRelayId = massive.ReadUInt32();
        wTarget = massive.ReadUInt16();
        wOpcode = massive.ReadUInt16();
        massive.Opcode = wOpcode;
        ServerCord? massiveCord = FindSessionCord(massive.SessionId);
        if (massiveCord == null)
            return;
        ushort wMassiveSource = CordPeerBody(massiveCord);
        if (wTarget == ServerArch.SelfBody!.Id)
        {
            Dispatch(null, dwRelayId, 0, massive);
            return;
        }
        MassiveMsg copy = new(MassiveMode.Write) { Opcode = wOpcode };
        if (copy.AppendFrom(massive, true) && RelayMassiveMsgToBody(copy, wTarget, wMassiveSource, dwRelayId, 0))
            return;
        SendRelayFailure(massive.SessionId, dwRelayId, wOpcode);
    }

    // 0xA008 {BYTE result, DWORD relay ID, WORD opcode, data}: the answer of a relay. Passed to
    // the opcode's handler (or OnRelayFailed) when the relay started here, forwarded to the body
    // it came from otherwise.
    protected virtual void OnMsg_A008(Msg? msg, uint dwRelayIdArg, uint dwContextArg, MassiveMsg? massive)
    {
        byte bResult;
        uint dwRelayId;
        ushort wOpcode;
        if (msg != null)
        {
            bResult = msg.ReadByte();
            dwRelayId = msg.ReadUInt32();
            wOpcode = msg.ReadUInt16();
            if (OverlapJobs.Remove(dwRelayId) is not OverlapJobRelayMsg job)
            {
                msg.SkipRemaining();
                return;
            }
            ushort wSource = job.SourceBody;
            if (wSource == ServerArch.SelfBody!.Id || wSource == 0)
            {
                if (bResult == RelayResultOk)
                {
                    msg.Opcode = wOpcode;
                    Dispatch(msg, dwRelayId, job.Context, null);
                }
                else
                {
                    OnRelayFailed(wOpcode, job.Context);
                }
            }
            else
            {
                Msg forward = new(MsgRelayAck);
                forward.WriteByte(bResult);
                forward.WriteUInt32(job.SourceJobId);
                forward.WriteUInt16(wOpcode);
                forward.WriteBytes(msg.UnreadSpan);
                msg.SkipRemaining();
                ServerArch.SendToBody(wSource, forward);
            }
            job.ReturnToPool();
            return;
        }

        if (massive == null)
            return;
        bResult = massive.ReadByte();
        dwRelayId = massive.ReadUInt32();
        wOpcode = massive.ReadUInt16();
        if (OverlapJobs.Remove(dwRelayId) is not OverlapJobRelayMsg massiveJob)
            return;
        ushort wMassiveSource = massiveJob.SourceBody;
        if (wMassiveSource == ServerArch.SelfBody!.Id || wMassiveSource == 0)
        {
            if (bResult == RelayResultOk)
            {
                massive.Opcode = wOpcode;
                Dispatch(null, dwRelayId, massiveJob.Context, massive);
            }
            else
            {
                OnRelayFailed(wOpcode, massiveJob.Context);
            }
            massiveJob.ReturnToPool();
            return;
        }

        MassiveMsg forwardMassive = new(MassiveMode.Write) { Opcode = MsgRelayAck };
        forwardMassive.WriteByte(bResult);
        forwardMassive.WriteUInt32(massiveJob.SourceJobId);
        forwardMassive.WriteUInt16(wOpcode);
        ServerCord? route = ServerArch.FindRoute(wMassiveSource);
        if (forwardMassive.AppendFrom(massive, true))
        {
            if (route != null && route.SessionId != 0)
                forwardMassive.SendTo(route.SessionId, false);
            massiveJob.ReturnToPool();
            return;
        }
        if (route != null && route.SessionId != 0)
        {
            Msg fail = new(MsgRelayAck);
            fail.WriteByte(RelayResultFailed);
            fail.WriteUInt32(massiveJob.SourceJobId);
            fail.WriteUInt16(wOpcode);
            Engine.SendMsg(route.SessionId, fail);
        }
        massiveJob.ReturnToPool();
    }

    // 0xA009 {DWORD job ID}: answer of a local overlap job.
    protected virtual void OnMsg_A009(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwId = msg!.ReadUInt32();
        if (OverlapJobs.Remove(dwId) is not OverlapJobLocal job)
        {
            Log.Printf(0x2000000, "overlapjob local ack : pOverlapJob is NULL");
            return;
        }
        if (job.TimedOut || job.State != OverlapJob.StateDone)
            job.OnFail();
        else
            job.OnComplete();
        job.ReturnToPool();
    }

    // Answer to a relayed massive request: 0xA008 {1, relay ID, opcode, data}, or
    // 0xA008 {2, ...} when the data cannot be copied.
    public virtual void SendRelayReplyMassive(uint dwSessionId, uint dwRelayId, MassiveMsg reply)
    {
        MassiveMsg ack = new(MassiveMode.Write) { Opcode = MsgRelayAck };
        ushort wOpcode = reply.Opcode;
        ack.WriteByte(RelayResultOk);
        ack.WriteUInt32(dwRelayId);
        ack.WriteUInt16(wOpcode);
        if (ack.AppendFrom(reply, false))
        {
            ack.SendTo(dwSessionId, false);
            reply.ReleaseMsgs();
            return;
        }
        reply.ReleaseMsgs();
        Msg fail = new(MsgRelayAck);
        fail.WriteByte(RelayResultFailed);
        fail.WriteUInt32(dwRelayId);
        fail.WriteUInt16(wOpcode);
        Engine.SendMsg(dwSessionId, fail);
    }

    // Answer to a relayed request: 0xA008 {1, relay ID, opcode of the reply, rest of the reply}.
    public virtual void SendRelayReply(uint dwSessionId, uint dwRelayId, Msg reply)
    {
        Msg ack = new(MsgRelayAck);
        ack.WriteByte(RelayResultOk);
        ack.WriteUInt32(dwRelayId);
        ack.WriteUInt16(reply.Opcode);
        ack.WriteBytes(reply.UnreadSpan);
        reply.SkipRemaining();
        Engine.SendMsg(dwSessionId, ack);
    }

    // A relay started here failed (no route, lost session or failure answer). Nothing here.
    protected virtual void OnRelayFailed(ushort wOpcode, uint dwContext)
    {
    }

    // Sends the message to every session of the list. Returns the failures (sends that
    // returned 0, as the original counted them).
    public virtual int BroadcastMsg(Msg msg, IEnumerable<uint> sessions)
    {
        int nFailed = 0;
        foreach (uint dwSessionId in sessions)
        {
            if (Engine.SendMsg(dwSessionId, msg) == 0)
                ++nFailed;
        }
        return nFailed;
    }

    // Registers the local job and sends 0x6009 {job} to the task (the overlap task when null).
    public virtual bool SendOverlapJob(OverlapJobLocal job, ProcessTask? task)
    {
        if (job.Owner == null)
            return false;
        Msg msg = new(MsgOverlapJobReq) { Attachment = job };
        OverlapJobs.Insert(job);
        task ??= OverlapTask;
        if (task == null || !task.Queue.Push(msg))
        {
            OverlapJobs.RemoveAndRelease(job);
            return false;
        }
        return true;
    }

    // RelayMsgToBody_6008: sends 0x6008 {relay ID, target, opcode, unread data} on the route to
    // the body and registers a relay job for the answer. False without route or when the send
    // failed.
    public bool RelayMsgToBody(Msg msg, ushort wTargetBody, ushort wSourceBody, uint dwSourceJobId, uint dwContext)
    {
        ServerCord? cord = ServerArch.FindRoute(wTargetBody);
        if (cord == null || cord.SessionId == 0 || msg.UnreadSize + Msg.HeaderSize + 8 > Msg.InlineCapacity)
        {
            msg.SkipRemaining();
            return false;
        }

        OverlapJobRelayMsg job = OverlapJobRelayMsg.Alloc();
        job.Setup(Owner, wTargetBody, msg.Opcode, wSourceBody, dwSourceJobId, dwContext);
        OverlapJobs.Insert(job);

        Msg relay = new(MsgRelayReq);
        relay.WriteUInt32(job.Id);
        relay.WriteUInt16(wTargetBody);
        relay.WriteUInt16(msg.Opcode);
        relay.WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        if (!ServerArch.SendToBody(wTargetBody, relay))
        {
            OverlapJobs.RemoveAndRelease(job);
            return false;
        }
        return true;
    }

    // RelayMassiveMsgToBody_6008: the same for a massive message (whole data).
    public bool RelayMassiveMsgToBody(MassiveMsg massive, ushort wTargetBody, ushort wSourceBody,
                                      uint dwSourceJobId, uint dwContext)
    {
        ServerCord? cord = ServerArch.FindRoute(wTargetBody);
        if (cord == null || cord.SessionId == 0)
        {
            Log.Printf(0x2000000, $"FindServerCordToRouteServer Failed !!! ({wSourceBody} -> {wTargetBody})");
            massive.ReleaseMsgs();
            return false;
        }

        OverlapJobRelayMsg job = OverlapJobRelayMsg.Alloc();
        job.Setup(Owner, wTargetBody, massive.Opcode, wSourceBody, dwSourceJobId, dwContext);
        OverlapJobs.Insert(job);

        MassiveMsg relay = new(MassiveMode.Write) { Opcode = MsgRelayReq };
        relay.WriteUInt32(job.Id);
        relay.WriteUInt16(wTargetBody);
        relay.WriteUInt16(massive.Opcode);
        if (relay.AppendFrom(massive, false))
        {
            relay.SendTo(cord.SessionId, false);
            massive.ReleaseMsgs();
            return true;
        }
        OverlapJobs.RemoveAndRelease(job);
        massive.ReleaseMsgs();
        return false;
    }
}

// Runs the local overlap jobs (task SERVER_TASK_OVERLAP); keeps running after the stop flag
// until its queue stops (CServerProcessOverlap).
public class ServerProcessOverlap : ServerProcessBase
{
    protected override string RuntimeClassName => "CServerProcessOverlap";

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(MsgOverlapJobReq, OnMsg_6009);
        RunAfterStop = true;
    }

    private static void PostOverlapJobAck(OverlapJobLocal job)
    {
        Msg ack = new(MsgOverlapJobAck);
        ack.WriteUInt32(job.Id);
        if (job.Owner != null && job.Owner.Queue.Push(ack))
            return;
        // Only the owner may remove the job and invoke its callbacks.
        Log.Printf(0x2000000, $"Cannot queue local overlap job acknowledgement {job.Id}");
    }

    // 0x6009 {job}: Prepare and Execute (state 1, 2, 3), then 0xA009 {job ID} to the job's owner.
    protected virtual void OnMsg_6009(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (msg!.Attachment is not OverlapJobLocal job)
        {
            Log.Printf(0x2000000, "local overlap job pointer is null !!!");
            return;
        }
        if (job.Owner == null)
        {
            Log.Printf(0x2000000, "local overlap job's owner task is null !!!! overlap job may be leak");
            return;
        }
        try
        {
            job.State = OverlapJob.StatePrepare;
            if (job.Prepare())
            {
                job.State = OverlapJob.StateExecute;
                if (job.Execute())
                    job.State = OverlapJob.StateDone;
            }
            PostOverlapJobAck(job);
        }
        catch (Exception e)
        {
            Log.Printf(0x2000000, $"local overlap job exception!! : {RuntimeClassName} : {e.Message}");
            PostOverlapJobAck(job);
        }
    }
}
