using System.Globalization;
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
/// The subjects of the sub record kinds are the records themselves (the original's pooled holders
/// SiegeFortressItemForge, SiegeFortressBattleRecord, SiegeFortressStoneState point to them), the
/// request blocks (<see cref="SiegeObjectRequest"/>, <see cref="SiegeStructRequest"/>) and the
/// siege objects. The original keeps the job in a class pool; the port makes a job per query.
/// </remarks>
public sealed class SiegeQueryJob : OverlapJobLocal
{
    /// <summary>The kinds of the query (QUERY_SIEGE_*).</summary>
    public const int KindTaxRatio = 0, KindTaxAccumulate = 1, KindTaxCollect = 2, KindHiredNpc = 3, KindTemporalOwner = 4,
                     KindModifyIntroduction = 5, Kind6 = 6, Kind7 = 7, Kind8 = 8, Kind9 = 9, KindRequestAdd = 10,
                     KindRequestRemove = 11, KindItemForgeAdd = 12, KindItemForgeRemove = 13, KindItemForgeUpdate = 14,
                     KindItemForgeCollect = 15, KindObjectAdd = 16, KindObjectRemove = 17, KindObjectUpdate = 18,
                     KindStructAdd = 19, KindStructUpdate = 20, KindStructRemove = 21, KindStructUpgrade = 22,
                     KindBattleRecordAdd = 23, Kind24 = 24, KindBattleRecordUpdate = 25, KindStoneStateAdd = 26,
                     Kind27 = 27, KindStoneStateUpdate = 28, KindTempFinished = 29, KindFinished = 30, KindNone = 31;

    /// <summary>The statement buffer of the builders (SIEGE_SQL_SIZE / SIEGE_QUERY_SIZE, 0xC00 characters).</summary>
    private const int SqlSize = 0xC00;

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
            case KindItemForgeAdd:
                query = subject is InstanceSiegeFortressItemForge forgeAdd ? BuildForgeAdd(forgeAdd) : null;
                break;
            case KindItemForgeRemove:
                query = subject is InstanceSiegeFortressItemForge forgeRemove
                    ? Finish(string.Create(CultureInfo.InvariantCulture, $"DELETE _SiegeFortressItemForge WHERE FortressID = {forgeRemove.FortressID} AND ItemRefID = {forgeRemove.ItemRefID}"))
                    : null;
                break;
            case KindItemForgeUpdate:
            case KindBattleRecordUpdate:
            case KindStoneStateUpdate:
                query = subject is DBRecord updated ? BuildUpdate(updated) : null;
                break;
            case KindItemForgeCollect:
                query = subject is InstanceSiegeFortressItemForge forgeCollect
                    ? Finish(string.Create(CultureInfo.InvariantCulture,
                        $"{{CALL _SiegeFortressCollectForgedItem (?, ?, ?, ?, {unchecked((int)CharID)}, {forgeCollect.FortressID}, {forgeCollect.ItemRefID}, {(int)WValue}) }}"))
                    : null;
                break;
            case KindObjectAdd:
            {
                if (subject is not SiegeObjectRequest obj)
                {
                    Diagnostics.AssertFail("AQ_Siege::Init: no object");
                    return false;
                }
                // The original reads the block through the record layout at +08: its "ID" is the
                // block's dwFortressID, its "FortressID" the block's dwID (unused by the statement).
                query = Finish(string.Create(CultureInfo.InvariantCulture,
                    $"{{?=CALL _AddSiegeFortressObject({unchecked((int)obj.FortressID)},{unchecked((int)obj.OwnerGuildID)},{unchecked((int)obj.RefObjID)},{obj.HP},{(int)obj.Region},{obj.PosX:F6},{obj.PosY:F6},{obj.PosZ:F6},{obj.Direction:F6},{(int)obj.OwnerLevel})}}"));
                if (query == null)
                    return false;
                Query = query;
                return true;
            }
            case KindObjectRemove:
                query = (subject as Objects.Siege.SiegeObject)?.BuildDeleteQuery();
                break;
            case KindObjectUpdate:
                query = (subject as Objects.Siege.SiegeObject)?.BuildUpdateQuery();
                break;
            case KindStructAdd:
            case KindStructUpgrade:
            {
                if (subject is not SiegeStructRequest st)
                {
                    Diagnostics.AssertFail("AQ_Siege::Init: no structure");
                    return false;
                }
                string date = FormatTimestamp(st.MakeDate);
                query = Finish(Kind == KindStructAdd
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"{{?=CALL _SiegeFortressStructInsert({unchecked((int)st.FortressID)},{unchecked((int)st.OwnerGuildID)},{unchecked((int)st.RefEventStructID)},{unchecked((int)st.RefObjID)},{st.HP},'{date}',{(int)st.State})}}")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"UPDATE _SiegeFortressStruct SET OwnerGuildID={unchecked((int)st.OwnerGuildID)},RefObjID={unchecked((int)st.RefObjID)},HP={st.HP},State={(int)st.State}, MakeDate='{date}' WHERE RefEventStructID={unchecked((int)st.RefEventStructID)}"));
                if (query == null)
                    return false;
                Query = query;
                return true;
            }
            case KindStructUpdate:
                query = (subject as Objects.Siege.SiegeStructObject)?.BuildUpdateQuery();
                break;
            case KindStructRemove:
                query = (subject as Objects.Siege.SiegeStructObject)?.BuildDeleteQuery();
                break;
            case KindBattleRecordAdd:
                query = subject is InstanceSiegeFortressBattleRecord battleAdd
                    ? Finish(string.Create(CultureInfo.InvariantCulture,
                        $"INSERT INTO _SiegeFortressBattleRecord VALUES ({battleAdd.FortressID},{battleAdd.CharID},{battleAdd.KillCount},{battleAdd.KilledCount},'{FormatTimestamp(battleAdd.RankUpDate)}',{(int)battleAdd.CurRank})"))
                    : null;
                break;
            case Kind24:
                query = subject is InstanceSiegeFortressBattleRecord battleRemove
                    ? Finish(string.Create(CultureInfo.InvariantCulture, $"DELETE _SiegeFortressBattleRecord WHERE FortressID = {battleRemove.FortressID} AND CharID = {battleRemove.CharID}"))
                    : null;
                break;
            case KindStoneStateAdd:
                query = subject is InstanceSiegeFortressStoneState stoneAdd
                    ? Finish(string.Create(CultureInfo.InvariantCulture, $"INSERT INTO _SiegeFortressStoneState VALUES ({stoneAdd.FortressID},{stoneAdd.GuildID},{stoneAdd.AccumulateDamage})"))
                    : null;
                break;
            case Kind27:
                query = subject is InstanceSiegeFortressStoneState stoneRemove
                    ? Finish(string.Create(CultureInfo.InvariantCulture, $"DELETE _SiegeFortressStoneState WHERE FortressID = {stoneRemove.FortressID} AND GuildID = {stoneRemove.GuildID}"))
                    : null;
                break;
            default:
                Diagnostics.AssertFail("AQ_Siege::Init: kind " + Kind);
                return true;
        }
        if (query == null)
        {
            Diagnostics.AssertFail("AQ_Siege::Init: build " + Kind);
            return false;
        }
        Query = query;
        return true;
    }

    // DB_Insert_SiegeFortressItemForge (0x628040): "INSERT INTO _SiegeFortressItemForge VALUES (%d, %d, %d, %d, '%s', '%s')".
    private static string? BuildForgeAdd(InstanceSiegeFortressItemForge forge) =>
        Finish(string.Create(CultureInfo.InvariantCulture,
            $"INSERT INTO _SiegeFortressItemForge VALUES ({forge.FortressID}, {forge.ItemRefID}, {(int)unchecked((ushort)forge.Amount)}, {(int)forge.Finished}, '{FormatTimestamp(forge.StartDate)}', '{FormatTimestamp(forge.FinishDate)}')"));

    // sub_628700 (SiegeFortressSubRecord::BuildUpdate): CDBRecord::BuildUpdate with every group;
    // null when it fails (an empty statement passes and fails in Execute).
    private static string? BuildUpdate(DBRecord record) => record.BuildUpdate(out string sql, -1) != 0 ? sql : null;

    // GS_FormatTimestamp: "%d-%02d-%02d %02d:%02d:%02d".
    private static string FormatTimestamp(DBTimestamp t) =>
        string.Create(CultureInfo.InvariantCulture, $"{t.Year}-{t.Month:D2}-{t.Day:D2} {t.Hour:D2}:{t.Minute:D2}:{t.Second:D2}");

    // SiegeQuery_Finish: a statement that does not fit the buffer fails (StringCchPrintfA).
    private static string? Finish(string text) => text.Length < SqlSize ? text : null;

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
