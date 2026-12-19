using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Transactions;

/// <summary>
/// A request of a user that needs the answer of other users (transaction, Transaction.h; vftable
/// 0x78361c): friend request, party match join, mentor application, guild war, call user. The
/// <see cref="TransactionManager"/> registers the job, sends the request as 0x7C00 to the other
/// users' game servers (<see cref="SendRequest"/>), passes their answers (0xBC00,
/// <see cref="OnAnswer"/>) and times the job out (<see cref="OnTimeout"/>).
/// </summary>
public abstract class Transaction
{
    /// <summary>The answer of a timed out job.</summary>
    public const byte AnswerTimeout = 2;

    private readonly List<uint> _participants = [];

    /// <summary>transaction::ctor (0x420670): a job ID from the manager, reset.</summary>
    protected Transaction(ShardServices services)
    {
        Services = services;
        JobID = services.Transactions.AllocJobID();
    }

    /// <summary>The services of the shard.</summary>
    protected ShardServices Services { get; }

    /// <summary>+04 the job ID.</summary>
    public uint JobID { get; }
    /// <summary>+08 the requester.</summary>
    public uint RequesterJID { get; protected set; }
    /// <summary>+0C the request opcode.</summary>
    public ushort Opcode { get; protected set; }
    /// <summary>+10 the target user.</summary>
    public uint TargetJID { get; protected set; }
    /// <summary>+14 the users whose answer is awaited.</summary>
    public IReadOnlyList<uint> Participants => _participants;
    /// <summary>+24 data 1.</summary>
    public uint Data1 { get; protected set; }
    /// <summary>+28 data 2.</summary>
    public uint Data2 { get; protected set; }
    /// <summary>+2C seconds.</summary>
    public float Timeout { get; protected set; }
    /// <summary>+30 seconds elapsed.</summary>
    public float Elapsed { get; set; }
    /// <summary>+34 the job is handed out (the pool's in-use flag).</summary>
    public bool InUse { get; private set; } = true;
    /// <summary>+38 the game server of the target.</summary>
    public uint TargetSessionID { get; set; }

    /// <summary>transaction::vf01 (0x4206f0).</summary>
    public virtual void Init(uint dwRequesterJID, ushort wOpcode, uint dwTargetJID, float fTimeout, uint dwData1, uint dwData2)
    {
        Timeout = fTimeout;
        RequesterJID = dwRequesterJID;
        TargetJID = dwTargetJID;
        Opcode = wOpcode;
        Data1 = dwData1;
        Data2 = dwData2;
    }

    /// <summary>transaction::vf02 (0x420720): every value cleared, the participants emptied.</summary>
    public virtual void Reset()
    {
        Timeout = 0;
        RequesterJID = 0;
        TargetJID = 0;
        Elapsed = 0;
        Opcode = 0;
        Data2 = 0;
        Data1 = 0;
        _participants.Clear();
    }

    /// <summary>The job data of the class cleared (trs_*_job::vf03 before the pool).</summary>
    protected virtual void ResetJobData()
    {
    }

    /// <summary>
    /// trs_*_job::vf03: the job data and the values reset, the job released. A second release
    /// does nothing (the original's FreePtr checks the in-use flag).
    /// </summary>
    public void Release()
    {
        ResetJobData();
        if (!InUse)
            return;
        InUse = false;
        Reset();
    }

    /// <summary>trs_*_job::vf09 (Delete): "why do you about to delete already deleted" for a released job.</summary>
    public void Delete()
    {
        if (!InUse)
        {
            Log.Printf(LogFlags.Fatal, $"why do you about to delete already deleted !!! [{GetType().Name}]");
            Diagnostics.AssertFail("transaction::Delete: released");
            return;
        }
        InUse = false;
        Reset();
    }

    /// <summary>No answer in time.</summary>
    public virtual void OnTimeout()
    {
    }

    /// <summary>The answer of a participant (0xBC00).</summary>
    public abstract void OnAnswer(Msg msg, uint dwAnswerJID);

    /// <summary>The 0x7C00 request to the other users; <paramref name="msg"/> holds the requester's data.</summary>
    public abstract bool SendRequest(Msg? msg);

    /// <summary>The job is noted in the pending list of the requester.</summary>
    public abstract bool AddPending(User user);

    /// <summary>The job leaves the pending list of the requester.</summary>
    public abstract void RemovePending();

    /// <summary>transaction::AddParticipantJID (0x420750): asserts when listed.</summary>
    public void AddParticipantJID(uint dwJID)
    {
        if (_participants.Contains(dwJID))
            Diagnostics.AssertFail("transaction::AddParticipantJID: listed");
        else
            _participants.Add(dwJID);
    }

    /// <summary>transaction::RemoveParticipantJID (0x4207c0).</summary>
    public void RemoveParticipantJID(uint dwJID) => _participants.Remove(dwJID);

    /// <summary>transaction::HasParticipantJID (0x420850).</summary>
    public bool HasParticipantJID(uint dwJID) => _participants.Contains(dwJID);

    /// <summary>
    /// Transaction_SendAuthorizeReq_7C00 (0x422230): a new 0x7C00 {WORD opcode, DWORD target,
    /// DWORD job ID, DWORD requester}.
    /// </summary>
    public static Msg BuildAuthorizeReq(ushort wOpcode, uint dwTargetJID, uint dwJobID, uint dwRequesterJID) =>
        new Msg(ShardOpcodes.AuthorizeReq).WriteUInt16(wOpcode).WriteUInt32(dwTargetJID).WriteUInt32(dwJobID).WriteUInt32(dwRequesterJID);

    /// <summary>The requester (or null).</summary>
    protected User? FindRequester() => Services.Users.FindUserByJID(RequesterJID);

    /// <summary>The unread data of the request appended (the copy of the original), without marking it read.</summary>
    protected static void AppendUnreadKeep(Msg msg, Msg src)
    {
        if (src.UnreadSize != 0)
            msg.WriteBytes(src.UnreadSpan);
    }
}
