using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Transactions;

/// <summary>
/// The running transactions of the shard (COverlappedJobMgr, OverlappedJobMgr.cpp;
/// g_pOverlappedJobMgr). A job is registered under its ID when it starts, answered by the 0xBC00
/// acks of the other users and timed out by the 1-second timer of the main process.
/// </summary>
public sealed class TransactionManager
{
    private readonly SortedDictionary<uint, Transaction> _jobs = [];
    private uint _nextJobID;

    /// <summary>COverlappedJobMgr_StaticInit (0x421ba0): the tick of the last <see cref="Tick"/> starts now.</summary>
    public TransactionManager(Func<uint>? now = null)
    {
        Now = now ?? (static () => (uint)Environment.TickCount64);
        LastTick = Now();
    }

    /// <summary>GetTickCount.</summary>
    public Func<uint> Now { get; }
    /// <summary>+04 the tick of the last <see cref="Tick"/>.</summary>
    public uint LastTick { get; private set; }
    /// <summary>The registered jobs.</summary>
    public IReadOnlyDictionary<uint, Transaction> Jobs => _jobs;

    /// <summary>
    /// The ID of a new transaction (CIDPool::Alloc). The original's pooled jobs keep the ID they
    /// took once; the C# jobs are not pooled and take a new ID each (never 0).
    /// </summary>
    public uint AllocJobID()
    {
        ++_nextJobID;
        if (_nextJobID == 0)
            ++_nextJobID;
        return _nextJobID;
    }

    /// <summary>COverlappedJobMgr::DestroyAllJobs (0x421d30).</summary>
    public void DestroyAllJobs()
    {
        foreach (Transaction job in _jobs.Values)
            job.Release();
        _jobs.Clear();
    }

    /// <summary>
    /// COverlappedJobMgr::Tick (0x421de0): the seconds since the last tick are added to every
    /// job; a job past its timeout gets OnTimeout and RemovePending and is unregistered.
    /// </summary>
    public void Tick()
    {
        uint dwNow = Now();
        uint dwElapsed = dwNow - LastTick;
        LastTick = dwNow;
        float fSeconds = (float)(dwElapsed / 1000.0);
        List<Transaction>? expired = null;
        foreach (Transaction job in _jobs.Values)
        {
            job.Elapsed += fSeconds;
            if (job.Timeout >= job.Elapsed)
                continue;
            (expired ??= []).Add(job);
        }
        if (expired == null)
            return;
        foreach (Transaction job in expired)
        {
            job.OnTimeout();
            job.RemovePending();
            if (!UnregisterJob(job.JobID))
                Diagnostics.AssertFail("COverlappedJobMgr::Tick: unregister");
        }
    }

    /// <summary>
    /// COverlappedJobMgr::OnAuthorizeAck_BC00 (0x421f70): the answer {DWORD JID, WORD opcode |
    /// 0x8000, ...} of a user to the job; true when the job took it. The last answer ends the job.
    /// </summary>
    public bool OnAuthorizeAck(uint dwJobID, Msg msg)
    {
        if (dwJobID == 0)
        {
            Log.Printf(LogFlags.FatalToFile, $"dwOverlappedJobID is Zero!! MsgID : 0x{msg.Opcode:x}");
            msg.SkipRemaining();
            return false;
        }
        Transaction? job = FindJob(dwJobID);
        if (job == null)
        {
            msg.SkipRemaining();
            return false;
        }
        if (!ValidateAck(msg, job, out uint dwJID))
        {
            Diagnostics.AssertFail("COverlappedJobMgr::OnAuthorizeAck_BC00: invalid ack");
            Log.Printf(LogFlags.FatalToFile,
                $"Authorizing Overlapped Job Failed!! MSGID[{job.Opcode}] RegisterJID[{job.RequesterJID}] TARGET[{job.TargetJID}] DATA1[{job.Data1}] DATA2[{job.Data2}]");
            // The job stays registered and runs into its timeout.
            msg.SkipRemaining();
            return false;
        }
        if (job.Participants.Count == 0)
            job.RemovePending();
        job.OnAnswer(msg, dwJID);
        if (job.Participants.Count == 0)
            UnregisterJob(dwJobID);
        return true;
    }

    /// <summary>
    /// COverlappedJobMgr_ValidateAck (0x421ec0): the answer must come from a participant or the
    /// requester and match the job's opcode (the answer bit 0x8000); it removes the participant.
    /// </summary>
    public static bool ValidateAck(Msg msg, Transaction job, out uint dwJID)
    {
        dwJID = 0;
        uint dwAnswerJID = msg.ReadUInt32();
        ushort wOpcode = msg.ReadUInt16();
        if ((wOpcode & 0x8000) == 0)
            Diagnostics.AssertFail("COverlappedJobMgr_ValidateAck: no answer bit");
        ushort wRequest = (ushort)((wOpcode & 0x3FFF) | 0x4000);
        if ((!job.HasParticipantJID(dwAnswerJID) && job.RequesterJID != dwAnswerJID) || job.Opcode != wRequest)
            return false;
        dwJID = dwAnswerJID;
        job.RemoveParticipantJID(dwAnswerJID);
        return true;
    }

    /// <summary>COverlappedJobMgr::FindJob (0x422090).</summary>
    public Transaction? FindJob(uint dwJobID) => _jobs.GetValueOrDefault(dwJobID);

    /// <summary>COverlappedJobMgr::TryRegisterJob (0x4220f0).</summary>
    private bool TryRegisterJob(Transaction job, User user)
    {
        if (FindJob(job.JobID) != null || !job.AddPending(user))
            return false;
        _jobs.Add(job.JobID, job);
        return true;
    }

    /// <summary>COverlappedJobMgr::StartJob (0x422150): registers the job for the user and sends its request; false when it was not registered.</summary>
    public bool StartJob(Transaction job, User user, Msg? msg)
    {
        if (!TryRegisterJob(job, user))
            return false;
        return job.SendRequest(msg);
    }

    /// <summary>COverlappedJobMgr::UnregisterJob (0x422180): the job released and erased; false for an unknown ID.</summary>
    public bool UnregisterJob(uint dwJobID)
    {
        if (dwJobID == 0)
            Diagnostics.AssertFail("COverlappedJobMgr::UnregisterJob: ID 0");
        if (!_jobs.Remove(dwJobID, out Transaction? job))
            return false;
        job.Release();
        return true;
    }
}
