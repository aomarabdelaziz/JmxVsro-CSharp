using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.TrainingCamps;

/// <summary>
/// AQ_TrainingCampQuery (AsyncQuery.cpp; type 21): kind 0 the honor ranks of the camps (the rows
/// of _TRAININGCAMPHONORRANK "WHERE CampID IS NOT NULL", connection 6), kind 1 the save of a
/// trainee's save-up buff record, kind 2 the save of an exp buff record (the UPDATE of the dirty
/// groups, built on the main thread, executed on connection 7). The answer goes to
/// <see cref="TrainingCampManager.OnQueryDone"/> on the main thread.
/// </summary>
public sealed class TrainingCampQueryJob : OverlapJobLocal
{
    /// <summary>The kinds of the query.</summary>
    public const int KindHonorRanks = 0, KindSaveUpBuff = 1, KindExpBuff = 2;

    private readonly TrainingCampManager _manager;
    private readonly Action? _countQuery;

    private TrainingCampQueryJob(TrainingCampManager manager, Action? countQuery)
    {
        _manager = manager;
        _countQuery = countQuery;
    }

    /// <summary>+28 m_nKind (3 until Init).</summary>
    public int Kind { get; private set; } = 3;
    /// <summary>m_dwCharID: the member of the buff record.</summary>
    public uint CharID { get; private set; }
    /// <summary>m_dwDonorCharID: the donor of the buff (kind 2).</summary>
    public uint DonorCharID { get; private set; }
    /// <summary>m_byBuffType: the buff kind of the change (10: a plain save).</summary>
    public byte BuffType { get; private set; }
    /// <summary>m_str44: the description of the char log (the old points or the value as decimal text).</summary>
    public string Description { get; private set; } = string.Empty;
    /// <summary>m_strQuery: the UPDATE statement of kinds 1 / 2.</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>m_listHonorRank: the rows of kind 0.</summary>
    public List<InstanceTrainingCampHonorRank> HonorRanks { get; } = [];

    /// <summary>AQ_TrainingCampQuery::Alloc (sub_441480): a new job with its ID, owned by the task.</summary>
    public static TrainingCampQueryJob Create(TrainingCampManager manager, ProcessTask? owner, Action? countQuery)
    {
        TrainingCampQueryJob job = new(manager, countQuery);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <summary>
    /// AQ_TrainingCampQuery::Init: the values; kind 1 builds the UPDATE of the CharID's save-up
    /// buff record, kind 2 sets the donor (0 for the kinds without donor) and, unless
    /// <paramref name="nRemainBuffPoint"/> is -1, the points of the donor's buff record (else of a
    /// free one for kind 0) and builds its UPDATE. False (logged) without the camp, the member, the
    /// buff or the statement.
    /// </summary>
    public bool Init(int nKind, uint dwCharID, uint dwDonorCharID, byte byBuffType, string description, int nRemainBuffPoint)
    {
        Kind = nKind;
        CharID = dwCharID;
        BuffType = byBuffType;
        DonorCharID = dwDonorCharID;
        Description = description;
        Query = string.Empty;
        if (Kind == KindSaveUpBuff)
        {
            if (_manager.FindCampByCharID(CharID) is not { } camp)
            {
                Diagnostics.Log(LogFlags.Fatal, "QUERY_UPDATE_EXP_SAVEUP ( NULL == pCamp )");
                return false;
            }
            if (camp.FindMember(CharID) is not { } member)
            {
                Diagnostics.Log(LogFlags.Fatal, "QUERY_UPDATE_EXP_SAVEUP ( NULL == pMember )");
                return false;
            }
            if (member.Buffs.Count == 0)
            {
                Diagnostics.Log(LogFlags.Fatal, "QUERY_UPDATE_EXP_SAVEUP ( NULL == pBuffData )");
                return false;
            }
            if (member.GetSaveUpBuff().Record?.BuildUpdate(out string sql, -1) != 1)
            {
                Diagnostics.Log(LogFlags.Fatal, "QUERY_UPDATE_EXP_SAVEUP Failed to build update query");
                return false;
            }
            Query = sql;
        }
        else if (Kind == KindExpBuff)
        {
            if (_manager.FindCampByCharID(CharID) is not { } camp)
            {
                Diagnostics.Log(LogFlags.Fatal, "QUERY_UPDATE_EXP_BUFF ( NULL == pCamp )");
                return false;
            }
            if (camp.FindMember(CharID) is not { } member)
            {
                Diagnostics.Log(LogFlags.Fatal, "QUERY_UPDATE_EXP_BUFF ( NULL == pMember )");
                return false;
            }
            var buff = member.FindBuffByDonor(DonorCharID);
            if (BuffType == 0 && buff == null)
                buff = member.FindFreeBuff();
            if (buff == null)
            {
                Diagnostics.Log(LogFlags.Fatal, "pMember->GetExpBuffData( dwDonorCharID ) / NULL == pBuff");
                return false;
            }
            if (buff.Record is not { } record)
            {
                Diagnostics.Log(LogFlags.Fatal, "pMember->GetExpBuffData( dwDonorCharID ) / NULL == pBuff->m_pBuffData");
                return false;
            }
            uint dwDonor = TrainingCampBuffKind.IsWithoutDonor(byBuffType) ? 0 : DonorCharID;
            record.DonorCharID = (int)dwDonor;
            if (nRemainBuffPoint != -1)
                record.RemainBuffPoint = nRemainBuffPoint;
            if (record.BuildUpdate(out string sql, -1) != 1)
            {
                Diagnostics.Log(LogFlags.Fatal, "QUERY_UPDATE_EXP_BUFF Failed to build update query");
                return false;
            }
            Query = sql;
        }
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_TrainingCampQuery::Execute (the overlap task): kind 0 selects the honor ranks (a failed
    /// select frees the rows: false); kinds 1 / 2 run the statement (none: true), success when the
    /// ODBC result is 0 or 1. Another kind asserts.
    /// </summary>
    public override bool Execute()
    {
        ITrainingCampStore store = _manager.Store;
        if (Kind == KindHonorRanks)
        {
            _countQuery?.Invoke();
            if (store.SelectWhere(ShardTableSlot.TrainingCampHonorRank, "WHERE CampID IS NOT NULL", HonorRanks))
                return true;
            store.FreeRecords(ShardTableSlot.TrainingCampHonorRank, HonorRanks);
            return false;
        }
        if (Kind is not (KindSaveUpBuff or KindExpBuff))
        {
            Diagnostics.AssertFail("AQ_TrainingCampQuery::Execute: kind " + Kind);
            return false;
        }
        _countQuery?.Invoke();
        if (Query.Length == 0)
            return true;
        int nResult = store.Execute(Query);
        return (nResult & ~1) == 0;
    }

    /// <summary>AQ_TrainingCampQuery::OnComplete: CTrainingCampManager::OnQueryDone (true).</summary>
    public override bool OnComplete()
    {
        _manager.OnQueryDone(this, true);
        return true;
    }

    /// <summary>AQ_TrainingCampQuery::OnFail: CTrainingCampManager::OnQueryDone (false).</summary>
    public override bool OnFail()
    {
        _manager.OnQueryDone(this, false);
        return true;
    }

    /// <summary>AQ_TrainingCampQuery::ReleaseId: kind 0 gives its rows back (kinds 1 / 2 nothing, another asserts).</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        switch (Kind)
        {
            case KindHonorRanks:
                _manager.Store.FreeRecords(ShardTableSlot.TrainingCampHonorRank, HonorRanks);
                break;
            case KindSaveUpBuff:
            case KindExpBuff:
                break;
            default:
                Diagnostics.AssertFail("AQ_TrainingCampQuery::ReleaseId: kind " + Kind);
                break;
        }
    }

    /// <summary>sub_5E13C0: the failure of the kind is logged.</summary>
    public void LogUpdateFailure()
    {
        switch (Kind)
        {
            case KindHonorRanks:
                Diagnostics.Log(LogFlags.Warning, "Failed To Update Training Camp Honor Ranking, AQ_TrainingCampQuery failed!");
                break;
            case KindSaveUpBuff:
                Diagnostics.Log(LogFlags.Warning, "Failed To Update Training Camp Exp Saveup Data, AQ_TrainingCampQuery failed!");
                break;
            case KindExpBuff:
                Diagnostics.Log(LogFlags.Warning, "Failed To Update Training Camp Exp Buff Data, AQ_TrainingCampQuery failed!");
                break;
        }
    }
}
