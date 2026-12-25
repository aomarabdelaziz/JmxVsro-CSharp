using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Trade;

/// <summary>
/// transaction (Transaction.cpp:2164): a question of the server to a player that waits for its
/// answer, under the game ID of its owner, for at most 30 s.
/// </summary>
public abstract class Transaction(Game game, uint dwOwnerID, ushort wOpcode)
{
    /// <summary>The game of the owner.</summary>
    protected Game Game { get; } = game;
    /// <summary>m_dwOwnerID: the game ID the manager keeps the transaction under.</summary>
    public uint OwnerID { get; } = dwOwnerID;
    /// <summary>m_wOpcode: the opcode of the question (and of the failure answer).</summary>
    public ushort Opcode { get; } = wOpcode;
    /// <summary>m_fTimeout: the seconds the transaction waits.</summary>
    public float Timeout { get; protected set; } = 30.0f;
    /// <summary>m_fElapsed: the seconds it has waited.</summary>
    public float Elapsed { get; set; }

    /// <summary>Sends the question; 1 when it was sent (then <see cref="Lock"/>).</summary>
    public abstract int Request();
    /// <summary>The answer was yes (result byte 1); the rest of the answer is in the message.</summary>
    public abstract void OnSuccess(Msg msg);

    /// <summary>Slot 6 (nullsub for the transactions of the port).</summary>
    public virtual void Lock()
    {
    }

    /// <summary>Slot 7 (nullsub for the transactions of the port).</summary>
    public virtual void Unlock()
    {
    }

    /// <summary>transaction::OnTimeout: an owner that is a player is disconnected (logged).</summary>
    public virtual void OnTimeout()
    {
        if (Game.FindPlayerByGameID(OwnerID) is { } owner)
        {
            Diagnostics.Log(LogFlags.Notify, "DISCONNECT FROM transaction::OnTimeout() ");
            Game.DisconnectPlayer(owner, 4);
        }
    }

    /// <summary>transaction::OnFailure: the owner gets {2, 0x1811} with the opcode.</summary>
    public virtual void OnFailure(ushort wError)
    {
        Game.FindPlayerByGameID(OwnerID)?.SendError(Opcode, TradeError.Internal);
    }

    /// <summary>
    /// The answer opcode the manager takes for this transaction (COverlappedJobMgr::OnJobResult
    /// compares the message's opcode with <see cref="Opcode"/>).
    /// </summary>
    public virtual bool AcceptsAnswer(ushort wOpcode) => wOpcode == Opcode;

    /// <summary>
    /// transaction::Start (sub_4E7310): the manager starts it; otherwise OnFailure (2) and false
    /// (the caller drops it).
    /// </summary>
    public bool Start()
    {
        if (Game.Transactions.Start(this) == 1)
            return true;
        OnFailure(2);
        return false;
    }
}

/// <summary>
/// trs_wait_response (Transaction.cpp:2206): the question 0x3080 {query type, requester} to a
/// player; the answer 0x7080 {result, ...} ends it. The port has the query type 1 (the exchange
/// invitation); the other types come with their features.
/// </summary>
/// <remarks>
/// Query types 2 / 3 (party, Phase 5), 4 / 8 (resurrection, Phase 4), 5 / 6 / 10 (guild, Phase 5),
/// 7 (game worlds, Phase 7) and 9 (training camp, Phase 7) are not there yet: <see cref="Post"/>
/// asserts for them and posts nothing.
/// </remarks>
public sealed class WaitResponse : Transaction
{
    /// <summary>The query type of the exchange invitation.</summary>
    public const byte QueryTrade = 1;

    private WaitResponse(Game game, uint dwOwnerID) : base(game, dwOwnerID, TradeOpcodes.WaitResponseNotice)
    {
        Timeout = 30.0f;
    }

    /// <summary>m_byQueryType.</summary>
    public byte QueryType { get; private set; } = 0xFF;
    /// <summary>m_dwRequester: the game ID of the player who asks.</summary>
    public uint Requester { get; private set; }
    /// <summary>m_dwTarget: the game ID of the player who answers.</summary>
    public uint Target { get; private set; }
    /// <summary>m_dwSubjectID: what the question is about (the trade ID for type 1).</summary>
    public uint SubjectID { get; private set; }

    /// <summary>
    /// trs_wait_response::Post (sub_4EA0D0): a transaction of the query type owned by the target,
    /// started; false when it does not start.
    /// </summary>
    public static bool Post(Game game, byte byQueryType, PlayerCharacter target, uint dwRequesterID, uint dwRequestValue)
    {
        if (byQueryType != QueryTrade)
        {
            Diagnostics.AssertFail("trs_wait_response::Post: query type " + byQueryType + " is not ported yet");
            return false;
        }
        WaitResponse job = new(game, target.GameID)
        {
            Requester = dwRequesterID,
            SubjectID = dwRequestValue,
            QueryType = byQueryType,
            Target = target.GameID,
        };
        return job.Start();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Resolved: the current C++ compares the answer's opcode with the transaction's 0x3080, which
    /// would refuse every client answer 0x7080 (the only one this transaction gets, through
    /// CGObjPC::OnOverlappedJobResultReq). The port takes 0x7080 for the question 0x3080.
    /// </remarks>
    public override bool AcceptsAnswer(ushort wOpcode) => wOpcode == Opcode || wOpcode == TradeOpcodes.JobResultReq;

    /// <summary>trs_wait_response::Request: 0x3080 {type, requester} to the target; 0 when it is gone.</summary>
    public override int Request()
    {
        if (Game.FindPlayerByGameID(Target) is not { } target)
            return 0;
        if (QueryType == 0xFF)
            Diagnostics.AssertFail("trs_wait_response::Request: no query type");
        if (target.AllocClientMsg(TradeOpcodes.WaitResponseNotice) is not { } msg)
            return 1;
        msg.WriteByte(QueryType).WriteUInt32(Requester);
        target.SendClientMsg(msg);
        return 1;
    }

    /// <summary>trs_wait_response::Fail: type 1 closes the trade with the error.</summary>
    private void Fail(ushort wError)
    {
        if (QueryType == QueryTrade)
            Game.Trades.CloseTradeSession(0, SubjectID, wError);
        else
            Diagnostics.AssertFail("trs_wait_response::Fail: query type " + QueryType);
    }

    /// <summary>trs_wait_response::OnTimeout: type 1 fails with 0x1826.</summary>
    public override void OnTimeout()
    {
        if (QueryType == QueryTrade)
            Fail(TradeError.TimedOut);
        else
            Diagnostics.AssertFail("trs_wait_response::OnTimeout: query type " + QueryType);
    }

    /// <summary>trs_wait_response::OnFailure: <see cref="Fail"/>.</summary>
    public override void OnFailure(ushort wError) => Fail(wError);

    /// <summary>
    /// trs_wait_response::OnSuccess (type 1): a gone target closes the trade (0x1820); then the
    /// answer byte: a target not alive closes it with 0x1840, a refusal with 0x1828, a yes opens
    /// the trade (EstablishTradeSession).
    /// </summary>
    public override void OnSuccess(Msg msg)
    {
        if (Game.FindPlayerByGameID(Target) is not { } target)
        {
            if (QueryType == QueryTrade)
                Game.Trades.CloseTradeSession(0, SubjectID, TradeError.OtherGone);
            else
                Diagnostics.AssertFail("trs_wait_response::OnSuccess: query type " + QueryType);
            msg.SkipRemaining();
            return;
        }
        byte byAnswer = msg.ReadByte();
        if (QueryType != QueryTrade)
        {
            Diagnostics.AssertFail("trs_wait_response::OnSuccess: query type " + QueryType);
            return;
        }
        if (target.LifeState != 1)
        {
            Game.Trades.CloseTradeSession(0, SubjectID, TradeError.TargetDead);
            return;
        }
        if (byAnswer != 1)
        {
            Game.Trades.CloseTradeSession(0, SubjectID, TradeError.Declined);
            return;
        }
        if (Target == 0 || SubjectID == 0)
            Diagnostics.AssertFail("trs_wait_response::OnSuccess: no target or subject");
        Game.Trades.EstablishTradeSession(Target, SubjectID);
    }
}

/// <summary>
/// COverlappedJobMgr (OverlappedJobMgr.cpp, CGame::m_OverlappedJobMgr): the running transactions,
/// one per owner; the 1 s timer expires them.
/// </summary>
public sealed class TransactionManager(Game game)
{
    private readonly Dictionary<uint, Transaction> _jobs = [];
    private uint _lastTick = game.TickCount;

    /// <summary>The running transactions.</summary>
    public int Count => _jobs.Count;

    /// <summary>COverlappedJobMgr::Find: the transaction of the owner (taken out with <paramref name="bErase"/>).</summary>
    public Transaction? Find(uint dwID, bool bErase = false)
    {
        if (!_jobs.TryGetValue(dwID, out Transaction? job))
            return null;
        if (bErase)
            _jobs.Remove(dwID);
        return job;
    }

    /// <summary>COverlappedJobMgr::Register: false when the owner has one already.</summary>
    public bool Register(Transaction job) => _jobs.TryAdd(job.OwnerID, job);

    /// <summary>
    /// COverlappedJobMgr::Start: registered, then the request; 1 locks it, another result takes it
    /// out again. 0 when the owner has a transaction already.
    /// </summary>
    public int Start(Transaction job)
    {
        if (!Register(job))
            return 0;
        int nResult = job.Request();
        if (nResult == 1)
            job.Lock();
        else
            Find(job.OwnerID, true);
        return nResult;
    }

    /// <summary>COverlappedJobMgr::Remove: the transaction of the owner is dropped; false when there is none.</summary>
    public bool Remove(uint dwID)
    {
        if (dwID == 0)
            Diagnostics.AssertFail("COverlappedJobMgr::Remove: ID 0");
        return _jobs.Remove(dwID);
    }

    /// <summary>
    /// COverlappedJobMgr::Update (the end of CGame::OnTimer_1s): the seconds since the last call
    /// are added to every transaction; the expired ones are taken out first, then each gets
    /// OnTimeout and Unlock.
    /// </summary>
    public void Update()
    {
        uint dwNow = game.TickCount;
        uint dwElapsed = unchecked(dwNow - _lastTick);
        _lastTick = dwNow;
        float fSeconds = (float)(dwElapsed / 1000.0);
        List<Transaction> expired = [];
        foreach (Transaction job in _jobs.Values)
        {
            job.Elapsed += fSeconds;
            if (job.Timeout < job.Elapsed)
                expired.Add(job);
        }
        foreach (Transaction job in expired)
            _jobs.Remove(job.OwnerID);
        foreach (Transaction job in expired)
        {
            job.OnTimeout();
            job.Unlock();
        }
    }

    /// <summary>
    /// COverlappedJobMgr::OnJobResult: the answer of the owner's transaction: {1, ...} OnSuccess,
    /// else {result, WORD error} OnFailure; then Unlock and the transaction is gone. An answer
    /// without a transaction, or of another opcode, is skipped (false).
    /// </summary>
    public bool OnJobResult(uint dwJobID, Msg msg)
    {
        if (dwJobID == 0)
            Diagnostics.AssertFail("COverlappedJobMgr::OnJobResult: ID 0");
        Transaction? job = Find(dwJobID);
        if (job == null || !job.AcceptsAnswer(msg.Opcode))
        {
            msg.SkipRemaining();
            return false;
        }
        Find(dwJobID, true);
        byte byResult = msg.ReadByte();
        if (byResult == 1)
            job.OnSuccess(msg);
        else
            job.OnFailure(msg.ReadUInt16());
        job.Unlock();
        return true;
    }
}
