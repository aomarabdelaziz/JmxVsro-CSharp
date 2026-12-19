using System.Diagnostics;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Maintenance;

/// <summary>
/// The silk (cash) history requests of the game servers, one at a time (COneByOneProcessor,
/// OneByOneProcessor.cpp / OneByOneProcessorMain.cpp; task 0x0100000E). The main process posts
/// 0x791F {DWORD 1, BYTE operation, request} (0 registers a job per 8-byte key, 0xFF cancels it)
/// and 0xB91F {DWORD 1, BYTE result, QWORD key} (the answer of the GlobalManager, the session
/// as queue metadata) into its queue. The jobs start one at a time (0x631A relayed to the
/// GlobalManager) and end with the answer, a cancel, a failed relay or a 60 s timeout.
/// </summary>
public sealed class OneByOneProcessor(ShardServices services) : ServerProcessBase
{
    /// <summary>The request message 0x791F.</summary>
    public const ushort MsgRequest = 0x791F;
    /// <summary>The result message 0xB91F.</summary>
    public const ushort MsgResult = 0xB91F;
    /// <summary>CASH_OP_REGISTER.</summary>
    public const byte OpRegister = 0;
    /// <summary>CASH_OP_CANCEL.</summary>
    public const byte OpCancel = 0xFF;
    /// <summary>SILK_QUERY_RELAY_FAILED: the result of a job whose relay could not start.</summary>
    public const byte ResultRelayFailed = 0xA1;
    /// <summary>ONE_BY_ONE_JOB_SILK_HISTORY.</summary>
    public const int JobSilkHistory = 1;
    /// <summary>ONE_BY_ONE_JOB_TIMEOUT (ms).</summary>
    public const long JobTimeout = 60000;

    /// <summary>
    /// _HISTORY_FOR_BUYING_SILK_DATA (0x14 bytes): the request kept as job parameter (the session
    /// of the request in dwJID).
    /// </summary>
    public sealed class SilkHistoryData
    {
        /// <summary>dwJID: the session of the request.</summary>
        public uint JID { get; init; }
        /// <summary>qwKey: the two DWORDs of the request.</summary>
        public ulong Key { get; init; }
        /// <summary>by10.</summary>
        public byte By10 { get; init; }
        /// <summary>by11: the operation of the request.</summary>
        public byte By11 { get; init; }

        /// <summary>sSilkHistoryData_Write (0x41fbf0): the JID, the key (two DWORDs) and the two BYTEs.</summary>
        public void Write(Msg msg) => msg.WriteUInt32(JID).WriteUInt32((uint)Key).WriteUInt32((uint)(Key >> 32)).WriteByte(By10).WriteByte(By11);
    }

    /// <summary>_JOB_DATA (0x28 bytes): a registered job.</summary>
    public sealed class JobData
    {
        /// <summary>m_nType.</summary>
        public int Type { get; init; }
        /// <summary>m_qwKey.</summary>
        public ulong Key { get; init; }
        /// <summary>m_bDispatched: started (its relay sent).</summary>
        public bool Dispatched { get; set; }
        /// <summary>m_pParam.</summary>
        public SilkHistoryData? Param { get; set; }
        /// <summary>m_qwStartMs: the registration time (ms).</summary>
        public long StartMs { get; init; }
    }

    private readonly Dictionary<ulong, JobData> _jobs = [];
    private readonly LinkedList<ulong> _pending = new();
    // s_lSilkRelay / s_dwNextSilkTicket (statics of the original): the ticket of the running relay
    // (0 idle, -1 failed); the main thread marks a failure through NotifyRelayFailure.
    private int _silkRelay;
    private uint _nextSilkTicket;

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>m_bBusy: a job is running.</summary>
    public bool Busy { get; private set; }

    /// <summary>The registered jobs (m_mapJob).</summary>
    public IReadOnlyDictionary<ulong, JobData> Jobs => _jobs;

    /// <summary>The keys waiting for their start (m_deqPending).</summary>
    public IReadOnlyCollection<ulong> Pending => _pending;

    /// <summary>Not in the original: the clock in ms (OneByOne_GetPerfMs; tests set it).</summary>
    internal Func<long> ClockMs { get; set; } = () => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;

    /// <summary>
    /// Not in the original: the start of a silk job (the 0x631A relay and its ticket) goes here
    /// instead of the GlobalManager (tests); the result says whether the relay was sent.
    /// </summary>
    internal Func<Msg, uint, bool>? RelaySink { get; set; }

    /// <summary>Not in the original: the division of this server (g_dwSelfDivisionID; tests set it).</summary>
    internal Func<uint> SelfDivision { get; set; } = () => ServerGlobals.SelfDivisionId;

    protected override string RuntimeClassName => "COneByOneProcessor";

    /// <summary>vf06 (0x41cbc0): only the two requests of the processor (no framework handlers).</summary>
    protected override void InitMsgHandlers()
    {
        HandlePacket(MsgRequest, OnMsg_791F);
        HandlePacket(MsgResult, OnMsg_B91F);
    }

    /// <summary>vf09 (0x41cd60): "COneByOneProcessor detect Unhandled Msg (0x%x)".</summary>
    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wOpcode = msg?.Opcode ?? massive?.Opcode ?? 0;
        Log.Printf(LogFlags.Fatal, $"COneByOneProcessor detect Unhandled Msg (0x{wOpcode:x})");
        msg?.SkipRemaining();
        massive?.ReleaseMsgs();
    }

    /// <summary>
    /// vf03 (0x41cbf0): every 10 ms the queued messages, the job timeouts and the next pending
    /// job; a stopped queue ends the thread with "One By One Processor Thread Closed!". The queue
    /// is waited on for up to 10 ms instead of a fixed 10 ms sleep.
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        while (!task.IsStopping)
        {
            if (task.Queue.Pop(out Msg? msg, 10))
            {
                if (msg != null)
                    DispatchQueued(msg);
                int nCount = task.Queue.Count;
                for (int i = 0; i < nCount && task.Queue.Pop(out msg, 0); ++i)
                {
                    if (msg != null)
                        DispatchQueued(msg);
                }
            }
            Tick();
        }
        Log.Printf(LogFlags.FatalToFile, "One By One Processor Thread Closed!");
    }

    private void DispatchQueued(Msg msg)
    {
        try
        {
            Dispatch(msg, 0, 0, null);
            CheckMsgFullyConsumed(msg);
        }
        catch (MsgReadException e)
        {
            // Not in the original (a short message threw out of the thread's loop).
            Log.Warning($"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
            msg.SkipRemaining();
        }
    }

    /// <summary>The part of the loop after the messages: the timeouts, then the next pending job when idle.</summary>
    internal void Tick()
    {
        CheckJobTimeouts();
        if (!Busy && _pending.Count != 0)
            DispatchJob(PopPendingKey());
    }

    /// <summary>
    /// COneByOneProcessor::PostMsg (0x413e90): the message into the queue of the processor's task
    /// (the processor owns it even when the queue refuses it).
    /// </summary>
    public void PostMsg(Msg msg) => Owner?.Queue.Push(msg);

    /// <summary>
    /// COneByOneProcessor::NotifyRelayFailure (main thread, CMainProcess::OnRelayFailed of 0x631A):
    /// the relay of the ticket failed; the running job ends at the next timeout check. A ticket
    /// that is not the running one (cancelled, timed out, reused) changes nothing.
    /// </summary>
    public void NotifyRelayFailure(uint dwTicket)
    {
        if (dwTicket != 0 && dwTicket <= 0x7FFFFFFF)
            Interlocked.CompareExchange(ref _silkRelay, -1, (int)dwTicket);
    }

    /// <summary>The ticket state of the running relay (0 idle, -1 failed).</summary>
    internal int SilkRelayTicket => Volatile.Read(ref _silkRelay);

    /// <summary>0x41cd90: DWORD 1 -> OnCashRequest.</summary>
    internal void OnMsg_791F(Msg msg)
    {
        uint dwType = msg.ReadUInt32();
        if (dwType == 1)
            OnCashRequest(msg);
    }

    /// <summary>0x41cdd0: DWORD 1 -> OnCashResult_B91F.</summary>
    internal void OnMsg_B91F(Msg msg)
    {
        uint dwType = msg.ReadUInt32();
        if (dwType == 1)
            OnCashResult(msg);
    }

    /// <summary>
    /// COneByOneProcessor::OnCashRequest (0x41ce10): {BYTE operation, session, DWORD, DWORD, BYTE,
    /// BYTE}; the key is the two DWORDs. 0 registers a job, 0xFF cancels the job of the key when it
    /// belongs to the session; another operation is logged.
    /// </summary>
    private void OnCashRequest(Msg msg)
    {
        byte byOperation = msg.ReadByte();
        uint dwSessionID = msg.ReadUInt32();
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        byte by1 = msg.ReadByte();
        byte byReqOperation = msg.ReadByte();
        ulong qwKey = ((ulong)dw2 << 32) | dw1;
        if (byOperation == OpRegister)
        {
            RegisterJob(qwKey, new SilkHistoryData { JID = dwSessionID, By10 = by1, Key = qwKey, By11 = byReqOperation });
        }
        else if (byOperation == OpCancel)
        {
            if (_jobs.TryGetValue(qwKey, out JobData? job) && job.Param?.JID == dwSessionID)
                CompleteJob(qwKey);
        }
        else
        {
            Log.Printf(LogFlags.Fatal, $"UnRegistered Operation was detected!! ({byOperation})");
        }
    }

    /// <summary>
    /// COneByOneProcessor::OnCashResult_B91F (0x41cf10): {BYTE result, QWORD key}: completes the
    /// started job of the key when it belongs to the message's session.
    /// </summary>
    private void OnCashResult(Msg msg)
    {
        msg.ReadByte();
        uint dwLow = msg.ReadUInt32();
        uint dwHigh = msg.ReadUInt32();
        ulong qwKey = ((ulong)dwHigh << 32) | dwLow;
        if (_jobs.TryGetValue(qwKey, out JobData? job) && job.Dispatched && job.Param?.JID == msg.SessionId)
            CompleteJob(qwKey);
    }

    /// <summary>COneByOneProcessor::CheckJobTimeouts (0x41cf90): completes the jobs older than 60 s and a started job whose relay failed.</summary>
    internal void CheckJobTimeouts()
    {
        if (_jobs.Count == 0)
            return;
        List<ulong>? done = null;
        foreach (JobData job in _jobs.Values)
        {
            long nAge = ClockMs() - job.StartMs;
            if (nAge > JobTimeout || (job.Dispatched && Interlocked.CompareExchange(ref _silkRelay, 0, -1) == -1))
                (done ??= []).Add(job.Key);
        }
        if (done == null)
            return;
        foreach (ulong qwKey in done)
            CompleteJob(qwKey);
    }

    /// <summary>
    /// COneByOneProcessor::RegisterJob (0x41d050): a queued job for a new key; a repeated key is
    /// ignored (its parameter dropped).
    /// </summary>
    internal void RegisterJob(ulong qwKey, SilkHistoryData param)
    {
        if (_jobs.ContainsKey(qwKey))
            return;
        _jobs.Add(qwKey, new JobData { Type = JobSilkHistory, Key = qwKey, Param = param, StartMs = ClockMs() });
        _pending.AddLast(qwKey);
    }

    /// <summary>COneByOneProcessor::DispatchJob (0x41d0f0): the job started (busy) by its start handler.</summary>
    private void DispatchJob(ulong qwKey)
    {
        if (!_jobs.TryGetValue(qwKey, out JobData? job))
            return;
        job.Dispatched = true;
        Busy = true;
        if (job.Type == JobSilkHistory)
            StartSilkQuery(job);
    }

    /// <summary>
    /// COneByOneProcessor::CompleteJob (0x41d160): a started job frees the processor (and the
    /// relay ticket), a queued one leaves the pending keys; the completion handler (FreeJobParam
    /// 0x41d3b0) drops the parameter and the key is forgotten.
    /// </summary>
    private void CompleteJob(ulong qwKey)
    {
        if (!_jobs.TryGetValue(qwKey, out JobData? job))
            return;
        if (job.Dispatched)
        {
            Interlocked.Exchange(ref _silkRelay, 0);
            Busy = false;
        }
        else
        {
            _pending.Remove(qwKey);
        }
        if (job.Type == JobSilkHistory)
            job.Param = null;
        _jobs.Remove(qwKey);
    }

    /// <summary>COneByOneProcessor::PopPendingKey (0x41d1f0).</summary>
    private ulong PopPendingKey()
    {
        ulong qwKey = _pending.First!.Value;
        _pending.RemoveFirst();
        return qwKey;
    }

    /// <summary>The 0x631A request of a silk job: {DWORD 1, WORD body ID of this server, silk history data}.</summary>
    public static Msg BuildSilkHistoryQuery(ushort wSelfBodyID, SilkHistoryData param)
    {
        Msg msg = new Msg(ShardOpcodes.SilkHistoryReq).WriteUInt32(1).WriteUInt16(wSelfBodyID);
        param.Write(msg);
        return msg;
    }

    /// <summary>The local result of a job whose relay could not start: 0xB91F {1, 0xA1, key}, the session of the job.</summary>
    public static Msg BuildRelayFailedResult(uint dwSessionID, ulong qwKey) =>
        new Msg(MsgResult) { SessionId = dwSessionID }.WriteUInt32(1).WriteByte(ResultRelayFailed)
            .WriteUInt32((uint)qwKey).WriteUInt32((uint)(qwKey >> 32));

    /// <summary>
    /// COneByOneProcessor::StartSilkQuery_631A (0x41d280): 0x631A relayed to the GlobalManager with
    /// a new ticket as context (not in the division group 3). Without the relay the job gets the
    /// local result 0xB91F {1, 0xA1, key} through the own queue (completed at once when that
    /// fails).
    /// </summary>
    private void StartSilkQuery(JobData job)
    {
        SilkHistoryData param = job.Param!;
        if (!IsSelfDivisionInGroup3(SelfDivision()) && (RelaySink != null || services.HasMain))
        {
            Msg request = BuildSilkHistoryQuery(ServerArch.SelfBody?.Id ?? 0, param);
            if (++_nextSilkTicket > 0x7FFFFFFF)
                _nextSilkTicket = 1;
            Interlocked.Exchange(ref _silkRelay, (int)_nextSilkTicket);
            bool bSent = RelaySink != null
                ? RelaySink(request, _nextSilkTicket)
                : services.Main.RelayMsgToBody(request, ShardMainProcess.GlobalManagerID, 0, 0, _nextSilkTicket);
            if (bSent)
                return;
        }

        Msg result = BuildRelayFailedResult(param.JID, job.Key);
        if (Owner == null || !Owner.Queue.Push(result))
            CompleteJob(job.Key);
    }

    /// <summary>SelfDivision_IsInGroup3: the divisions 3, 5, 9, 10, 26, 27 and 34.</summary>
    public static bool IsSelfDivisionInGroup3(uint dwDivisionID) =>
        dwDivisionID is 5 or 9 or 26 or 10 or 3 or 27 or 34;
}
