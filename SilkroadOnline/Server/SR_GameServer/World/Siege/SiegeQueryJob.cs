using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.World.Siege;

/// <summary>
/// AQ_Siege (AsyncQuery_Siege.cpp; type AQ_TYPE_SIEGE): a statement of a fortress built on the main
/// thread (<see cref="SiegeFortress.BuildQuery"/>, the request's add / remove), run on the overlap
/// task 1, answered on the main thread to the fortress (<see cref="SiegeFortress.OnQueryDone"/>).
/// </summary>
/// <remarks>
/// The kinds of the siege objects, structures, item forges, battle records and stone states have
/// no builder in the port (their objects are not ported): their Init fails, logged like a failed
/// build. The original keeps the job in a class pool; the port makes a job per query.
/// </remarks>
public sealed class SiegeQueryJob : OverlapJobLocal
{
    /// <summary>The kinds of the query (QUERY_SIEGE_*).</summary>
    public const int KindTaxRatio = 0, KindTaxAccumulate = 1, KindTaxCollect = 2, KindHiredNpc = 3, KindTemporalOwner = 4,
                     KindModifyIntroduction = 5, Kind6 = 6, Kind7 = 7, Kind8 = 8, Kind9 = 9, KindRequestAdd = 10,
                     KindRequestRemove = 11, KindItemForgeCollect = 15, KindBattleRecordAdd = 23, Kind24 = 24,
                     KindBattleRecordUpdate = 25, KindTempFinished = 29, KindFinished = 30, KindNone = 31;

    /// <summary>SQL_NO_DATA: a statement without rows succeeds.</summary>
    private const int SqlNoData = 100;

    private readonly SiegeFortressManager _manager;
    private readonly Game _game;

    private SiegeQueryJob(SiegeFortressManager manager, Game game)
    {
        _manager = manager;
        _game = game;
    }

    /// <summary>+28 m_nKind (31 by the ctor).</summary>
    public int Kind { get; private set; } = KindNone;
    /// <summary>+2C m_dwFortressID.</summary>
    public uint FortressID { get; private set; }
    /// <summary>+30 m_dwJID: the JID of the player of the query (0 without one).</summary>
    public uint JID { get; private set; }
    /// <summary>m_dwCharID: the CharID of the player of the query (0 without one).</summary>
    public uint CharID { get; private set; }
    /// <summary>m_pSubject: the fortress, or the request of REQUEST_ADD / REQUEST_REMOVE.</summary>
    public object? Subject { get; private set; }
    /// <summary>m_nValue.</summary>
    public long Value { get; private set; }
    /// <summary>m_wValue.</summary>
    public ushort WValue { get; private set; }
    /// <summary>m_nResult: the procedure's return value.</summary>
    public int Result { get; private set; }
    /// <summary>m_nOut2 / m_nOut3 / m_byOut4: the outputs of ITEM_FORGE_COLLECT.</summary>
    public long Out2 { get; private set; }
    /// <inheritdoc cref="Out2"/>
    public long Out3 { get; private set; }
    /// <inheritdoc cref="Out2"/>
    public byte Out4 { get; private set; }
    /// <summary>m_strQuery: the statement.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>AQ_Siege::Alloc: a new job with its ID, owned by the main task.</summary>
    public static SiegeQueryJob Create(SiegeFortressManager manager, Game game)
    {
        SiegeQueryJob job = new(manager, game);
        job.AcquireId();
        job.Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        return job;
    }

    /// <summary>
    /// AQ_Siege::Init: the values and the statement of the kind. TAX_RATIO, TAX_COLLECT, HIRED_NPC
    /// and REQUEST_ADD assert without a player. False (asserted) when the statement cannot be
    /// built; an unknown kind asserts and passes with an empty statement (Execute then fails).
    /// </summary>
    public bool Init(object? subject, PlayerCharacter? pc, int nKind, uint dwFortressID, long nValue, ushort wValue)
    {
        Kind = nKind;
        FortressID = dwFortressID;
        Subject = subject;
        JID = pc?.JID ?? 0;
        CharID = pc?.CharID ?? 0;
        Value = nValue;
        WValue = wValue;
        Out4 = 0;
        Query = string.Empty;

        string? query;
        switch (Kind)
        {
            case KindTaxRatio:
            case KindTaxCollect:
            case KindHiredNpc:
                if (pc == null)
                    Diagnostics.AssertFail("AQ_Siege::Init: no player " + Kind);
                query = (subject as SiegeFortress)?.BuildQuery(Kind, Value, pc);
                break;
            case KindTaxAccumulate:
            case KindTemporalOwner:
            case Kind6:
            case Kind7:
            case Kind8:
                query = (subject as SiegeFortress)?.BuildQuery(Kind, Value, pc);
                break;
            case KindModifyIntroduction:
                query = (subject as SiegeFortress)?.BuildQuery(KindModifyIntroduction, Value, null);
                break;
            case Kind9:
                query = (subject as SiegeFortress)?.BuildQuery(Kind9, 0, null);
                break;
            case KindRequestAdd:
                if (pc == null)
                    Diagnostics.AssertFail("AQ_Siege::Init: no player " + Kind);
                query = subject is InstanceSiegeFortressRequest request ? _manager.BuildRequestAdd(request, pc?.CharID ?? 0) : null;
                break;
            case KindRequestRemove:
                query = subject is InstanceSiegeFortressRequest removed ? SiegeFortressManager.BuildRequestRemove(removed) : null;
                break;
            case KindTempFinished:
                query = (subject as SiegeFortress)?.BuildTempFinished();
                break;
            case KindFinished:
                query = (subject as SiegeFortress)?.BuildFinished();
                break;
            case > KindFinished or < 0:
                Diagnostics.AssertFail("AQ_Siege::Init: kind " + Kind);
                return true;
            default:
                // The objects, structures, item forges, battle records and stone states (12 .. 28).
                _manager.NoteSubRecordQueries();
                query = null;
                break;
        }
        if (query == null)
        {
            Diagnostics.AssertFail("AQ_Siege::Init: build " + Kind);
            return false;
        }
        Query = query;
        return true;
    }

    /// <summary>AQ_Siege::GetPlayer: the player of the JID, null without one.</summary>
    public PlayerCharacter? GetPlayer() => JID == 0 ? null : _game.FindPlayerByJID(JID);

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_Siege::Execute (the overlap task): an empty statement fails. The kinds without a return
    /// value succeed with the ODBC results 0 / 1 / SQL_NO_DATA ("AQ_Siege::DB Query Error(%d): %s"
    /// otherwise); the procedures also need a return value of 1 or more ("Failed to Siege
    /// AQ_Job[%d]. SP Return Value : %d. Func Return Value : %d. Query : %s"). Each run counts a
    /// query.
    /// </summary>
    public override bool Execute()
    {
        if (Query.Length == 0)
            return false;
        ISiegeStore store = _manager.Store;
        switch (Kind)
        {
            case KindTaxAccumulate:
            case KindTemporalOwner:
            case KindModifyIntroduction:
            case Kind7:
            case Kind9:
            case KindRequestRemove:
            case 12: case 13: case 14: case 17: case 18: case 20: case 21: case 22:
            case KindBattleRecordAdd:
            case Kind24:
            case KindBattleRecordUpdate:
            case 26: case 27: case 28:
            {
                _game.CountQuery();
                int nResult = store.Execute(Query);
                if ((nResult & ~1) == 0 || nResult == SqlNoData)
                    return true;
                Diagnostics.Log(LogFlags.FatalToFile, $"AQ_Siege::DB Query Error({nResult}): {Query}");
                return false;
            }
            case KindTaxRatio:
            case KindTaxCollect:
            case KindHiredNpc:
            case Kind6:
            case Kind8:
            case KindRequestAdd:
            case 16:
            case 19:
            case KindTempFinished:
            case KindFinished:
            {
                _game.CountQuery();
                int nResult = store.ExecuteWithReturnValue(Query, out int nValue);
                Result = nValue;
                if ((nResult & ~1) != 0 && nResult != SqlNoData)
                {
                    Diagnostics.Log(LogFlags.FatalToFile, $"AQ_Siege::DB Query Error({nResult}): {Query}");
                    return false;
                }
                if (Result >= 1)
                    return true;
                Diagnostics.Log(LogFlags.FatalToFile, $"Failed to Siege AQ_Job[{Kind}]. SP Return Value : {Result}. Func Return Value : {nResult}. Query : {Query}");
                return false;
            }
            case KindItemForgeCollect:
            {
                _game.CountQuery();
                List<DBParam> parameters =
                [
                    new() { Type = DBParamType.Integer, IOType = DBParamIO.Output },
                    new() { Type = DBParamType.BigInt, IOType = DBParamIO.Output },
                    new() { Type = DBParamType.BigInt, IOType = DBParamIO.Output },
                    new() { Type = DBParamType.TinyInt, IOType = DBParamIO.Output },
                ];
                int nResult = store.ExecuteWithParams(Query, parameters);
                if ((nResult & ~1) != 0)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
                    return false;
                }
                Result = unchecked((int)parameters[0].Value);
                if (Result < 1)
                    return false;
                Out2 = parameters[1].Value;
                if (Out2 <= 0)
                    return false;
                Out3 = parameters[2].Value;
                Out4 = unchecked((byte)parameters[3].Value);
                return true;
            }
            default:
                Diagnostics.AssertFail("AQ_Siege::Execute: kind " + Kind);
                return false;
        }
    }

    /// <summary>AQ_Siege::OnComplete: OnUnpost, then the fortress's OnQueryDone (true); an unknown kind or fortress asserts.</summary>
    public override bool OnComplete() => Done(true);

    /// <summary>AQ_Siege::OnFail: OnUnpost, then the fortress's OnQueryDone (false).</summary>
    public override bool OnFail() => Done(false);

    private bool Done(bool bSucceeded)
    {
        OnUnpost();
        if (unchecked((uint)Kind) > KindFinished)
        {
            Diagnostics.AssertFail("AQ_Siege::OnComplete: kind " + Kind);
            return false;
        }
        if (_manager.FindFortress(FortressID) is not { } fortress)
        {
            Diagnostics.AssertFail("AQ_Siege::OnComplete: fortress " + FortressID);
            return false;
        }
        fortress.OnQueryDone(_game, this, bSucceeded);
        return true;
    }

    // Siege_HasPlayer: the kinds whose player is marked busy while the job runs.
    private static bool HasPlayer(int nKind) =>
        nKind is not (KindTemporalOwner or Kind7 or Kind9 or KindBattleRecordAdd or Kind24 or KindBattleRecordUpdate
                      or KindTempFinished or KindFinished);

    /// <summary>AQ_Siege::OnPost: the player of a kind with a player gets the async query pending flag.</summary>
    public void OnPost()
    {
        if (unchecked((uint)Kind) > KindFinished)
        {
            Diagnostics.AssertFail("AQ_Siege::OnPost: kind " + Kind);
            return;
        }
        if (HasPlayer(Kind))
            GetPlayer()?.SetAsyncQueryPending(1);
    }

    /// <summary>AQ_Siege::OnUnpost: the flag of <see cref="OnPost"/> is cleared.</summary>
    public void OnUnpost()
    {
        if (unchecked((uint)Kind) > KindFinished)
        {
            Diagnostics.AssertFail("AQ_Siege::OnUnpost: kind " + Kind);
            return;
        }
        if (HasPlayer(Kind))
            GetPlayer()?.SetAsyncQueryPending(0);
    }
}
