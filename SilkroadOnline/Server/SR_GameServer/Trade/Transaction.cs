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
/// One query type of a wait-response question (the switch arms of trs_wait_response): what the
/// question carries, the error of its timeout, and where its answer and its failure go. Each
/// feature registers its own (<see cref="TransactionManager.RegisterQuery"/>).
/// </summary>
public interface IWaitResponseQuery
{
    /// <summary>The error trs_wait_response::OnTimeout fails with; 0 lets the timeout do nothing (types 4, 7 and 8).</summary>
    ushort TimeoutError { get; }

    /// <summary>
    /// trs_wait_response::Request: the part of the question 0x3080 after {type, requester}; false
    /// takes the question back (nothing is sent, the transaction does not start).
    /// </summary>
    bool WriteQuestion(Game game, WaitResponse job, PlayerCharacter target, Msg msg) => true;

    /// <summary>trs_wait_response::OnSuccess: the answer byte of the target, who is still there.</summary>
    void OnAnswer(Game game, WaitResponse job, CharacterObject target, byte byAnswer);

    /// <summary>trs_wait_response::OnSuccess without the target: the failure with error 3 (trade has its own).</summary>
    void OnTargetGone(Game game, WaitResponse job) => OnFailed(game, job, 3);

    /// <summary>trs_wait_response::Fail: the timeout or the failure with its error.</summary>
    void OnFailed(Game game, WaitResponse job, ushort wError);
}

/// <summary>
/// trs_wait_response (Transaction.cpp:2206): the question 0x3080 {query type, requester, ...} to
/// a player; the answer 0x7080 {result, ...} ends it. Each query type has its
/// <see cref="IWaitResponseQuery"/>; the class is also the base of the jobs to the shard manager
/// (trs_sm_*), which override the request and the answers.
/// </summary>
/// <remarks>
/// Each feature registers its query types: 1 (the exchange invitation), 2 / 3 (the party
/// invitations), 4 / 8 (resurrection, the skill engine), 5 / 6 / 10 (guild), 7 (game worlds) and
/// 9 (training camp). <see cref="Post"/> asserts for a type without a registered query and posts
/// nothing.
/// </remarks>
public class WaitResponse : Transaction
{
    /// <summary>The query type of the exchange invitation.</summary>
    public const byte QueryTrade = 1;
    /// <summary>The query type of the invitation to a new party (CPartyManager::InviteToNewParty).</summary>
    public const byte QueryPartyCreate = 2;
    /// <summary>The query type of the invitation into a party (CPartyManager::InviteToParty).</summary>
    public const byte QueryPartyJoin = 3;

    /// <summary>trs_wait_response::ctor (0x46C7E0): the question of a target (opcode 0x3080).</summary>
    private WaitResponse(Game game, uint dwOwnerID) : this(game, dwOwnerID, TradeOpcodes.WaitResponseNotice)
    {
    }

    /// <summary>trs_wait_response::ctor for the jobs to the shard manager: their answer opcode.</summary>
    protected WaitResponse(Game game, uint dwOwnerID, ushort wOpcode) : base(game, dwOwnerID, wOpcode)
    {
        Timeout = 30.0f;
    }

    /// <summary>+28 m_byQueryType: 0xFF until set.</summary>
    public byte QueryType { get; init; } = 0xFF;
    /// <summary>+2C m_dwRequester: the game ID (or, in the shard jobs, the JID) of the player who asks.</summary>
    public uint Requester { get; init; }
    /// <summary>+30 m_dwTarget: the game ID (or JID) of the player who answers.</summary>
    public uint Target { get; init; }
    /// <summary>+24 m_dwSubjectID: what the question is about (the trade, party or guild ID).</summary>
    public uint SubjectID { get; set; }
    /// <summary>+34 m_dwParam1: a value of the query type (the party type of type 2, the flags of type 3).</summary>
    public uint Param1 { get; init; }
    /// <summary>
    /// +38 m_dwParam2: the HP of a resurrection (query types 4 / 8); in the training camp jobs the
    /// target's CharID (type 2), the remove / graduate kind (3 / 4), the new camp ID (type 0 answer).
    /// </summary>
    public uint Param2 { get; set; }
    /// <summary>+3C m_dwParam3: the MP of a resurrection; the camp jobs' trainee flag (type 3) or rating (type 4).</summary>
    public uint Param3 { get; set; }
    /// <summary>+40 m_dwParam4: the 'rmut' skill of a resurrection (query type 8), 0 for none; the camp jobs' trainee flag (type 4).</summary>
    public uint Param4 { get; set; }
    /// <summary>+48 m_GuildJob: the war request of the guild war question (query type 10).</summary>
    public JmxVsro.ServerCommon.Guilds.GuildJobData GuildJob { get; init; }

    /// <summary>
    /// trs_wait_response::Post (sub_4EA0D0): a question of the query type owned by the target
    /// (value <paramref name="dwParam1"/>, subject <paramref name="dwRequestValue"/>; the war
    /// request <paramref name="guildJob"/> of query type 10), started; false when it does not start.
    /// </summary>
    public static bool Post(Game game, byte byQueryType, uint dwParam1, PlayerCharacter target, uint dwRequesterID, uint dwRequestValue,
                            JmxVsro.ServerCommon.Guilds.GuildJobData guildJob = default) =>
        Post(game, byQueryType, dwParam1, target, dwRequesterID, dwRequestValue, 0, 0, 0, guildJob);

    /// <summary>
    /// trs_wait_response::Post with the values <paramref name="dwParam2"/> .. <paramref name="dwParam4"/>
    /// (the HP, MP and 'rmut' skill of a resurrection, query types 4 / 8).
    /// </summary>
    public static bool Post(Game game, byte byQueryType, uint dwParam1, PlayerCharacter target, uint dwRequesterID, uint dwRequestValue,
                            uint dwParam2, uint dwParam3, uint dwParam4, JmxVsro.ServerCommon.Guilds.GuildJobData guildJob = default)
    {
        if (game.Transactions.FindQuery(byQueryType) == null)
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
            Param1 = dwParam1,
            Param2 = dwParam2,
            Param3 = dwParam3,
            Param4 = dwParam4,
            GuildJob = guildJob,
        };
        return job.Start();
    }

    // The query of the type; an unregistered one asserts (the default arms of the original).
    private IWaitResponseQuery? Query(string where)
    {
        IWaitResponseQuery? query = Game.Transactions.FindQuery(QueryType);
        if (query == null)
            Diagnostics.AssertFail($"trs_wait_response::{where}: query type {QueryType}");
        return query;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Resolved: the current C++ compares the answer's opcode with the transaction's 0x3080, which
    /// would refuse every client answer 0x7080 (the only one this transaction gets, through
    /// CGObjPC::OnOverlappedJobResultReq). The port takes 0x7080 for the question 0x3080.
    /// </remarks>
    public override bool AcceptsAnswer(ushort wOpcode) =>
        wOpcode == Opcode || (Opcode == TradeOpcodes.WaitResponseNotice && wOpcode == TradeOpcodes.JobResultReq);

    /// <summary>
    /// trs_wait_response::Request (vf04, 0x46C8E0): 0x3080 {type, requester, the query's part} to
    /// the target; 0 when it is gone or the query takes the question back.
    /// </summary>
    public override int Request()
    {
        if (Game.FindPlayerByGameID(Target) is not { } target)
            return 0;
        if (QueryType == 0xFF)
            Diagnostics.AssertFail("trs_wait_response::Request: no query type");
        if (target.AllocClientMsg(TradeOpcodes.WaitResponseNotice) is not { } msg)
            return 1;
        msg.WriteByte(QueryType).WriteUInt32(Requester);
        if (Query("Request") is { } query && !query.WriteQuestion(Game, this, target, msg))
            return 0;
        target.SendClientMsg(msg);
        return 1;
    }

    /// <summary>trs_wait_response::Fail (sub_46CEC0): the failure to the query of the type.</summary>
    private void Fail(ushort wError) => Query("Fail")?.OnFailed(Game, this, wError);

    /// <summary>trs_wait_response::OnTimeout (vf01, 0x46CE20): the failure with the query's timeout error.</summary>
    public override void OnTimeout()
    {
        if (Query("OnTimeout") is { TimeoutError: not 0 } query)
            Fail(query.TimeoutError);
    }

    /// <summary>trs_wait_response::OnFailure (vf03): <see cref="Fail"/>.</summary>
    public override void OnFailure(ushort wError) => Fail(wError);

    /// <summary>
    /// trs_wait_response::OnSuccess (vf02, 0x46CB30): without the target the query's
    /// OnTargetGone (the rest of the answer skipped); else its answer byte goes to the query.
    /// </summary>
    public override void OnSuccess(Msg msg)
    {
        IWaitResponseQuery? query = Query("OnSuccess");
        if (Game.FindObject(Target) is not CharacterObject target)
        {
            if (query != null)
                query.OnTargetGone(Game, this);
            msg.SkipRemaining();
            return;
        }
        byte byAnswer = msg.ReadByte();
        query?.OnAnswer(Game, this, target, byAnswer);
    }

    /// <summary>
    /// The head of a job to the shard manager (Transaction.cpp's NewShardRequest): the opcode, the
    /// query type and the owner ID.
    /// </summary>
    protected Msg NewShardRequest(ushort wOpcode)
    {
        Msg msg = new(wOpcode);
        msg.WriteByte(QueryType).WriteUInt32(OwnerID);
        return msg;
    }
}

/// <summary>
/// Query type 1 of trs_wait_response: the exchange invitation (the trade arms of
/// Transaction.cpp). A gone target closes the trade with 0x1820; a target not alive with 0x1840,
/// a refusal with 0x1828; a yes opens the trade (EstablishTradeSession). The timeout fails with
/// 0x1826; a failure closes the trade with its error.
/// </summary>
public sealed class TradeWaitQuery : IWaitResponseQuery
{
    /// <inheritdoc/>
    public ushort TimeoutError => TradeError.TimedOut;

    /// <inheritdoc/>
    public void OnTargetGone(Game game, WaitResponse job) =>
        game.Trades.CloseTradeSession(0, job.SubjectID, TradeError.OtherGone);

    /// <inheritdoc/>
    public void OnAnswer(Game game, WaitResponse job, CharacterObject target, byte byAnswer)
    {
        if (target.LifeState != 1)
        {
            game.Trades.CloseTradeSession(0, job.SubjectID, TradeError.TargetDead);
            return;
        }
        if (byAnswer != 1)
        {
            game.Trades.CloseTradeSession(0, job.SubjectID, TradeError.Declined);
            return;
        }
        if (job.Target == 0 || job.SubjectID == 0)
            Diagnostics.AssertFail("trs_wait_response::OnSuccess: no target or subject");
        game.Trades.EstablishTradeSession(job.Target, job.SubjectID);
    }

    /// <inheritdoc/>
    public void OnFailed(Game game, WaitResponse job, ushort wError) =>
        game.Trades.CloseTradeSession(0, job.SubjectID, wError);
}

/// <summary>
/// COverlappedJobMgr (OverlappedJobMgr.cpp, CGame::m_OverlappedJobMgr): the running transactions,
/// one per owner; the 1 s timer expires them.
/// </summary>
public sealed class TransactionManager(Game game)
{
    private readonly Dictionary<uint, Transaction> _jobs = [];
    private readonly Dictionary<byte, IWaitResponseQuery> _queries = new() { [WaitResponse.QueryTrade] = new TradeWaitQuery(), [World.Instances.GameWorldWaitQuery.QueryType] = new World.Instances.GameWorldWaitQuery() };
    private uint _lastTick = game.TickCount;

    /// <summary>The running transactions.</summary>
    public int Count => _jobs.Count;

    /// <summary>The wait-response query of a query type joins the manager (by its feature).</summary>
    public void RegisterQuery(byte byQueryType, IWaitResponseQuery query) => _queries[byQueryType] = query;

    /// <summary>The wait-response query of the type; null when no feature registered it.</summary>
    public IWaitResponseQuery? FindQuery(byte byQueryType) => _queries.GetValueOrDefault(byQueryType);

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
