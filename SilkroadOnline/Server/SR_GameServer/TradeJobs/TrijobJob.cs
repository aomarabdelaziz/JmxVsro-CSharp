using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.TradeJobs;

/// <summary>The kinds of an AQ_Trijob (TRIJOB_*, AsyncQuery_Trijob.h; Init / Execute switch over 0 .. 7).</summary>
public enum TrijobJobKind : byte
{
    /// <summary>TRIJOB_QUERY_OLD_INFO: _QueryOldTrijobInfo, three outputs (the join).</summary>
    QueryOldInfo = 0,
    /// <summary>TRIJOB_CAN_ASSIGN_NICKNAME: _CanAssignThisNickName, the return value.</summary>
    CanAssignNickName = 1,
    /// <summary>TRIJOB_ASSIGN_NICKNAME: _AssignNickName, the return value.</summary>
    AssignNickName = 2,
    /// <summary>TRIJOB_ADD_REWARD: _AddTrijobReward.</summary>
    AddReward = 3,
    /// <summary>TRIJOB_DELETE_OLD_DATA: _DeleteOldTrijobData.</summary>
    DeleteOldData = 4,
    /// <summary>TRIJOB_GET_OLD_DATA: _GetOldTrijobData, seven outputs.</summary>
    GetOldData = 5,
    /// <summary>TRIJOB_INSERT_SAFE_TRADE: _InsertCharTrijobSafeTradeData, a return value of 0 or more.</summary>
    InsertSafeTrade = 6,
    /// <summary>TRIJOB_DELETE_SAFE_TRADE: _DeleteCharTrijobSafeTradeData, a return value of 0 or more.</summary>
    DeleteSafeTrade = 7,
    /// <summary>A free job (0xFF).</summary>
    Free = 0xFF,
}

/// <summary>
/// TRIJOB_JOB_DATA (the 64 bytes the caller passes by value): the job type (kinds 0, 6, 7), the nick
/// name (kinds 1, 2) or the reward value (kind 3).
/// </summary>
/// <param name="Value">byValue / dwValue: the job type or the reward.</param>
/// <param name="Name">szName: the nick name (63 characters at most).</param>
public readonly record struct TrijobJobData(uint Value, string Name)
{
    /// <summary>The data of a job type (byte 0).</summary>
    public static TrijobJobData OfType(byte byType) => new(byType, string.Empty);
    /// <summary>The data of a nick name.</summary>
    public static TrijobJobData OfName(string name) => new(0, name);
    /// <summary>byValue: the low byte.</summary>
    public byte ByteValue => unchecked((byte)Value);
}

/// <summary>
/// AQ_Trijob (AsyncQuery_Trijob.cpp; vftable 0xAE59F0; job type 13): the job (trader / thief /
/// hunter) statements of a player. The statement is built on the main task (<see cref="Init"/>), run
/// on an overlap task, and the player of the JID gets the answer
/// (<see cref="TrijobAnswers.OnJobResult"/>).
/// </summary>
/// <remarks>
/// The original keeps the job in a class pool; the port makes one per request. Deviation: the output
/// parameters of kinds 0 and 5 run on connection 0 of the shard queries (the original's
/// connection 1); the other kinds use the original's connections.
/// </remarks>
public sealed class TrijobJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_TRIJOB: the job type CGObjPC::OnQuerySucceeded / OnQueryFailed switch on.</summary>
    public const int QueryType = 13;

    /// <summary>+28 m_byKind.</summary>
    public TrijobJobKind Kind { get; private set; } = TrijobJobKind.Free;
    /// <summary>+2C m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>+30 m_Data.</summary>
    public TrijobJobData Data { get; private set; }
    /// <summary>+70 m_strQuery.</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>+90 m_nResult: the return value, the first output or the count of the old jobs.</summary>
    public long Result { get; private set; }
    /// <summary>+98 m_aOldJob: the three old jobs (kind 5; kind 0 fills the first): the TINYINT and INT outputs.</summary>
    public (byte Level, int Exp)[] OldJobs { get; } = new (byte, int)[3];

    private static string D(int v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// AQ_Trijob::Init (sub_465440): the values and the statement of the kind, then the owner task.
    /// False (asserted) without a player, a CharID or a trijob record; false for an unknown kind or a
    /// statement that cannot be built (asserted).
    /// </summary>
    public bool Init(PlayerCharacter? pc, TrijobJobKind kind, TrijobJobData data)
    {
        if (pc == null || pc.CharID == 0)
        {
            Diagnostics.AssertFail("AQ_Trijob::Init: no player");
            return false;
        }
        Kind = kind;
        JID = pc.JID;
        Data = data;
        Result = 0;
        Array.Clear(OldJobs);
        if (pc.Trijob is not { } trijob)
        {
            Diagnostics.AssertFail("AQ_Trijob::Init: no trijob record");
            return false;
        }
        InstanceCharTrijobSafeTrade? safeTrade = pc.SafeTrade;
        int nCharID = trijob.CharID;
        string? query = kind switch
        {
            TrijobJobKind.QueryOldInfo => data.ByteValue is > 0 and <= 3
                ? $"{{CALL _QueryOldTrijobInfo ({D(nCharID)}, {data.ByteValue}, ?, ?, ?)}}" : null,
            TrijobJobKind.CanAssignNickName => data.Name.Length != 0 ? $"{{?=CALL _CanAssignThisNickName ('{data.Name}')}}" : null,
            TrijobJobKind.AssignNickName => data.Name.Length != 0 ? $"{{?=CALL _AssignNickName ({D(nCharID)}, '{data.Name}')}}" : null,
            TrijobJobKind.AddReward => trijob.JobType switch
            {
                1 => $"EXEC _AddTrijobReward {3}, {D(unchecked((int)data.Value))}",
                2 => $"EXEC _AddTrijobReward {2}, {D(unchecked((int)data.Value))}",
                _ => null,
            },
            TrijobJobKind.DeleteOldData => $"EXEC _DeleteOldTrijobData {D(nCharID)}",
            TrijobJobKind.GetOldData => $"{{CALL _GetOldTrijobData ({D(nCharID)}, ?, ?, ?, ?, ?, ?, ?)}}",
            TrijobJobKind.InsertSafeTrade => data.ByteValue == 1 && safeTrade == null
                ? $"{{?=CALL _InsertCharTrijobSafeTradeData ({D(nCharID)}, {0}, {0})}}" : null,
            TrijobJobKind.DeleteSafeTrade => data.ByteValue == 1 && safeTrade != null
                ? $"{{?=CALL _DeleteCharTrijobSafeTradeData ({D(nCharID)})}}" : null,
            _ => string.Empty,
        };
        if (query == null)
        {
            Diagnostics.AssertFail("AQ_Trijob::Init: the statement of kind " + (int)kind);
            return false;
        }
        if (query.Length == 0)
            return false;
        Query = query;
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_Trijob::Execute (vf06, 0x465D90): the statement of the kind; false without a JID or a
    /// statement and for an unknown kind. An ODBC error logs "DB Query Error(%d): %s". Kinds 0 / 5
    /// read their outputs (kind 5 the old jobs only for a count above 0), kinds 1 / 2 the return
    /// value, kinds 3 / 4 nothing, kinds 6 / 7 a return value that must not be negative.
    /// </summary>
    public override bool Execute()
    {
        if (JID == 0 || Query.Length == 0)
            return false;
        game.CountQuery();
        IShardQueries db = game.Services.Queries;
        int nResult;
        switch (Kind)
        {
            case TrijobJobKind.QueryOldInfo:
            {
                DBParam[] parameters = [Output(DBParamType.Integer), Output(DBParamType.TinyInt), Output(DBParamType.Integer)];
                nResult = db.ExecuteWithParams(Query, parameters);
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                Result = unchecked((int)parameters[0].Value);
                OldJobs[0] = (unchecked((byte)parameters[1].Value), unchecked((int)parameters[2].Value));
                return true;
            }
            case TrijobJobKind.CanAssignNickName:
            case TrijobJobKind.AssignNickName:
            {
                nResult = db.ExecuteWithReturnValue(Query, out int nValue);
                Result = nValue;
                return (nResult & ~1) == 0 || QueryError(nResult);
            }
            case TrijobJobKind.AddReward:
            case TrijobJobKind.DeleteOldData:
                nResult = db.Execute(Query);
                return (nResult & ~1) == 0 || QueryError(nResult);
            case TrijobJobKind.GetOldData:
            {
                DBParam[] parameters =
                [
                    Output(DBParamType.Integer),
                    Output(DBParamType.TinyInt), Output(DBParamType.Integer),
                    Output(DBParamType.TinyInt), Output(DBParamType.Integer),
                    Output(DBParamType.TinyInt), Output(DBParamType.Integer),
                ];
                nResult = db.ExecuteWithParams(Query, parameters);
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                Result = unchecked((int)parameters[0].Value);
                if (unchecked((int)Result) > 0)
                {
                    for (int i = 0; i < 3; ++i)
                        OldJobs[i] = (unchecked((byte)parameters[1 + 2 * i].Value), unchecked((int)parameters[2 + 2 * i].Value));
                }
                return true;
            }
            case TrijobJobKind.InsertSafeTrade:
            {
                nResult = db.ExecuteWithReturnValue(Query, out int nValue);
                Result = nValue;
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                return nValue >= 0;
            }
            case TrijobJobKind.DeleteSafeTrade:
            {
                nResult = db.CallWithReturnValue(Query, false, out long nValue);
                Result = nValue;
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                return unchecked((int)nValue) >= 0;
            }
            default:
                return false;
        }
    }

    private static DBParam Output(DBParamType type) => new() { Type = type, IOType = DBParamIO.Output };

    private bool QueryError(int nResult)
    {
        Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_Trijob::OnComplete (sub_451150): the player of the JID gets the answer (succeeded). True.</summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            TrijobAnswers.OnJobResult(game, pc, this, true);
        return true;
    }

    /// <summary>AQ_Trijob::OnFail: the player of the JID gets the answer (failed). True.</summary>
    public override bool OnFail()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            TrijobAnswers.OnJobResult(game, pc, this, false);
        return true;
    }

    /// <summary>AQ_Trijob::OnPost (sub_451180): the player of the JID is busy.</summary>
    public void OnPost() => game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);

    /// <summary>AQ_Trijob::OnUnpost (sub_465670): the player of the JID is free again.</summary>
    public void OnUnpost() => game.FindPlayerByJID(JID)?.SetAsyncQueryPending(0);

    /// <summary>AQ_Trijob::ReleaseId (vf02, 0x465610): the values, the data and the statement are cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        JID = 0;
        Kind = TrijobJobKind.Free;
        Result = 0;
        Array.Clear(OldJobs);
        Data = default;
        Query = string.Empty;
    }
}
