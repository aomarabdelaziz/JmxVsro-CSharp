using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Relays and overlap jobs.
//
// A message for a body without a direct cord travels as 0x6008 {relay ID, target body, opcode,
// data} from cord to cord; every hop registers a relay job, and the answer 0xA008 {result,
// relay ID, opcode, data} goes back the same way. The server where the relay started passes the
// answer to the handler of its opcode (or OnRelayFailed).
public partial class ServerProcessBase
{
    /// <summary>The body at the other end of a cord, seen from this server.</summary>
    private static ushort CordPeerBody(ServerCord cord) =>
        cord.ToId == ServerArch.SelfBody!.Id ? cord.FromId : cord.ToId;

    /// <summary>True when the relay started on this server (its answer is handled here).</summary>
    private static bool StartedHere(OverlapJobRelayMsg job) =>
        job.SourceBody == ServerArch.SelfBody!.Id || job.SourceBody == 0;

    // -------------------------------------------------------------------------------------------
    // 0x6008: a relayed message

    private void OnRelayRequest(Msg? msg, uint dwRelayIdArg, uint dwContextArg, MassiveMsg? massive)
    {
        if (msg != null)
            OnRelayRequest(msg);
        else if (massive != null)
            OnRelayRequest(massive);
    }

    /// <summary>Handled here when this server is the target, relayed on otherwise; 0xA008 {2} when that fails.</summary>
    private void OnRelayRequest(Msg msg)
    {
        uint dwRelayId = msg.ReadUInt32();
        ushort wTarget = msg.ReadUInt16();
        ushort wOpcode = msg.ReadUInt16();
        msg.Opcode = wOpcode;
        ServerCord? cord = ServerArch.FindCordBySession(msg.SessionId);
        if (cord == null)
        {
            msg.SkipRemaining();
            return;
        }
        if (wTarget == ServerArch.SelfBody!.Id)
            Dispatch(msg, dwRelayId, 0, null);
        else if (!RelayMsgToBody(msg, wTarget, CordPeerBody(cord), dwRelayId, 0))
            Engine.SendMsg(msg.SessionId, FrameworkMessages.RelayFailure(dwRelayId, wOpcode));
    }

    private void OnRelayRequest(MassiveMsg massive)
    {
        uint dwRelayId = massive.ReadUInt32();
        ushort wTarget = massive.ReadUInt16();
        ushort wOpcode = massive.ReadUInt16();
        massive.Opcode = wOpcode;
        ServerCord? cord = ServerArch.FindCordBySession(massive.SessionId);
        if (cord == null)
            return;
        if (wTarget == ServerArch.SelfBody!.Id)
        {
            Dispatch(null, dwRelayId, 0, massive);
            return;
        }
        MassiveMsg copy = new(MassiveMode.Write) { Opcode = wOpcode };
        if (!copy.AppendFrom(massive, true) || !RelayMassiveMsgToBody(copy, wTarget, CordPeerBody(cord), dwRelayId, 0))
            Engine.SendMsg(massive.SessionId, FrameworkMessages.RelayFailure(dwRelayId, wOpcode));
    }

    // -------------------------------------------------------------------------------------------
    // 0xA008: the answer of a relay

    private void OnRelayAnswer(Msg? msg, uint dwRelayIdArg, uint dwContextArg, MassiveMsg? massive)
    {
        if (msg != null)
            OnRelayAnswer(msg);
        else if (massive != null)
            OnRelayAnswer(massive);
    }

    /// <summary>
    /// Passed to the opcode's handler (or <see cref="OnRelayFailed"/>) when the relay started
    /// here, forwarded to the body it came from otherwise.
    /// </summary>
    private void OnRelayAnswer(Msg msg)
    {
        byte bResult = msg.ReadByte();
        uint dwRelayId = msg.ReadUInt32();
        ushort wOpcode = msg.ReadUInt16();
        if (OverlapJobs.Remove(dwRelayId) is not OverlapJobRelayMsg job)
        {
            msg.SkipRemaining();
            return;
        }

        if (StartedHere(job))
        {
            if (bResult == RelayResult.Ok)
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
            Msg forward = FrameworkMessages.RelayAnswerHeader(bResult, job.SourceJobId, wOpcode);
            forward.WriteBytes(msg.UnreadSpan);
            msg.SkipRemaining();
            ServerArch.SendToBody(job.SourceBody, forward);
        }
        job.ReturnToPool();
    }

    private void OnRelayAnswer(MassiveMsg massive)
    {
        byte bResult = massive.ReadByte();
        uint dwRelayId = massive.ReadUInt32();
        ushort wOpcode = massive.ReadUInt16();
        if (OverlapJobs.Remove(dwRelayId) is not OverlapJobRelayMsg job)
            return;

        if (StartedHere(job))
        {
            if (bResult == RelayResult.Ok)
            {
                massive.Opcode = wOpcode;
                Dispatch(null, dwRelayId, job.Context, massive);
            }
            else
            {
                OnRelayFailed(wOpcode, job.Context);
            }
            job.ReturnToPool();
            return;
        }

        // Forwarded whole; a failure answer when the data cannot be copied.
        uint dwRouteSession = ServerArch.FindRoute(job.SourceBody)?.SessionId ?? 0;
        MassiveMsg forward = FrameworkMessages.MassiveRelayAnswerHeader(bResult, job.SourceJobId, wOpcode);
        if (forward.AppendFrom(massive, true))
        {
            if (dwRouteSession != 0)
                forward.SendTo(dwRouteSession, false);
        }
        else if (dwRouteSession != 0)
        {
            Engine.SendMsg(dwRouteSession, FrameworkMessages.RelayFailure(job.SourceJobId, wOpcode));
        }
        job.ReturnToPool();
    }

    /// <summary>A relay started here failed (no route, lost session or failure answer). Nothing here.</summary>
    protected virtual void OnRelayFailed(ushort wOpcode, uint dwContext)
    {
    }

    // -------------------------------------------------------------------------------------------
    // Answering a relayed request

    /// <summary>Answer to a relayed request: 0xA008 {1, relay ID, opcode of the reply, rest of the reply}.</summary>
    public virtual void SendRelayReply(uint dwSessionId, uint dwRelayId, Msg reply)
    {
        Msg ack = FrameworkMessages.RelayAnswerHeader(RelayResult.Ok, dwRelayId, reply.Opcode);
        ack.WriteBytes(reply.UnreadSpan);
        reply.SkipRemaining();
        Engine.SendMsg(dwSessionId, ack);
    }

    /// <summary>
    /// Answer to a relayed massive request: 0xA008 {1, relay ID, opcode, data}, or 0xA008 {2, ...}
    /// when the data cannot be copied.
    /// </summary>
    public virtual void SendRelayReplyMassive(uint dwSessionId, uint dwRelayId, MassiveMsg reply)
    {
        ushort wOpcode = reply.Opcode;
        MassiveMsg ack = FrameworkMessages.MassiveRelayAnswerHeader(RelayResult.Ok, dwRelayId, wOpcode);
        bool bCopied = ack.AppendFrom(reply, false);
        reply.ReleaseMsgs();
        if (bCopied)
            ack.SendTo(dwSessionId, false);
        else
            Engine.SendMsg(dwSessionId, FrameworkMessages.RelayFailure(dwRelayId, wOpcode));
    }

    // -------------------------------------------------------------------------------------------
    // Starting a relay

    /// <summary>
    /// RelayMsgToBody_6008: sends 0x6008 {relay ID, target, opcode, unread data} on the route to
    /// the body and registers a relay job for the answer. False without route or when the send
    /// failed.
    /// </summary>
    public bool RelayMsgToBody(Msg msg, ushort wTargetBody, ushort wSourceBody, uint dwSourceJobId, uint dwContext)
    {
        ServerCord? cord = ServerArch.FindRoute(wTargetBody);
        if (cord == null || cord.SessionId == 0 || msg.UnreadSize + Msg.HeaderSize + 8 > Msg.InlineCapacity)
        {
            msg.SkipRemaining();
            return false;
        }

        OverlapJobRelayMsg job = StartRelayJob(wTargetBody, msg.Opcode, wSourceBody, dwSourceJobId, dwContext);
        Msg relay = FrameworkMessages.RelayHeader(job.Id, wTargetBody, msg.Opcode);
        relay.WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        if (!ServerArch.SendToBody(wTargetBody, relay))
        {
            OverlapJobs.RemoveAndRelease(job);
            return false;
        }
        return true;
    }

    /// <summary>RelayMassiveMsgToBody_6008: the same for a massive message (whole data).</summary>
    public bool RelayMassiveMsgToBody(MassiveMsg massive, ushort wTargetBody, ushort wSourceBody,
                                      uint dwSourceJobId, uint dwContext)
    {
        ServerCord? cord = ServerArch.FindRoute(wTargetBody);
        if (cord == null || cord.SessionId == 0)
        {
            Log.Fatal($"FindServerCordToRouteServer Failed !!! ({wSourceBody} -> {wTargetBody})");
            massive.ReleaseMsgs();
            return false;
        }

        OverlapJobRelayMsg job = StartRelayJob(wTargetBody, massive.Opcode, wSourceBody, dwSourceJobId, dwContext);
        MassiveMsg relay = FrameworkMessages.MassiveRelayHeader(job.Id, wTargetBody, massive.Opcode);
        bool bCopied = relay.AppendFrom(massive, false);
        massive.ReleaseMsgs();
        if (!bCopied)
        {
            OverlapJobs.RemoveAndRelease(job);
            return false;
        }
        relay.SendTo(cord.SessionId, false);
        return true;
    }

    private OverlapJobRelayMsg StartRelayJob(ushort wTargetBody, ushort wOpcode, ushort wSourceBody, uint dwSourceJobId, uint dwContext)
    {
        OverlapJobRelayMsg job = OverlapJobRelayMsg.Create(Owner, wTargetBody, wOpcode, wSourceBody, dwSourceJobId, dwContext);
        OverlapJobs.Insert(job);
        return job;
    }

    /// <summary>
    /// The relays routed through the cord fail: locally (<see cref="OnRelayFailed"/>) when they
    /// started here, with 0xA008 {2} to their source otherwise.
    /// </summary>
    protected void FailRelaysThrough(ServerCord cord)
    {
        foreach (OverlapJobRelayMsg relay in OverlapJobs.RemoveRelaysThrough(cord))
        {
            if (StartedHere(relay))
                OnRelayFailed(relay.Opcode, relay.Context);
            else
                ServerArch.SendToBody(relay.SourceBody, FrameworkMessages.RelayFailure(relay.SourceJobId, relay.Opcode));
            relay.ReturnToPool();
        }
    }

    // -------------------------------------------------------------------------------------------
    // Local overlap jobs

    /// <summary>Registers the local job and sends 0x6009 {job} to the task (the overlap task when null).</summary>
    public virtual bool SendOverlapJob(OverlapJobLocal job, ProcessTask? task)
    {
        if (job.Owner == null)
            return false;
        OverlapJobs.Insert(job);
        task ??= OverlapTask;
        if (task == null || !task.Queue.Push(new Msg(MsgOverlapJobReq) { Attachment = job }))
        {
            OverlapJobs.RemoveAndRelease(job);
            return false;
        }
        return true;
    }

    /// <summary>0xA009 {DWORD job ID}: the answer of a local overlap job; its OnComplete or OnFail runs here.</summary>
    private void OnOverlapJobAnswer(Msg msg)
    {
        uint dwId = msg.ReadUInt32();
        if (OverlapJobs.Remove(dwId) is not OverlapJobLocal job)
        {
            Log.Fatal("overlapjob local ack : pOverlapJob is NULL");
            return;
        }
        if (job.TimedOut || job.State != OverlapJob.StateDone)
            job.OnFail();
        else
            job.OnComplete();
        job.ReturnToPool();
    }
}
