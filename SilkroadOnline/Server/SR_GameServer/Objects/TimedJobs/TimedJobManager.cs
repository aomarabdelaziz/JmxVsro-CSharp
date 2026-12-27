using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTimedJobManager (TimedJobManager.cpp; vftable 0xB04EBC): the timed jobs of a character (the
/// player's <see cref="TimedJobManagerForPC"/>, the pet's manager). Every job is in the job list;
/// some keepers also register in a kind list (kind 7: the PK state handlers).
/// </summary>
/// <remarks>
/// Deviation: the original keeps the jobs in a std::set ordered by their addresses; the port keeps
/// them in the order they joined, so <see cref="Start"/>, <see cref="Update"/> and the saves run
/// in a fixed order.
/// </remarks>
public abstract class TimedJobManager
{
    /// <summary>The kinds of the kind lists (TIMED_JOB_KIND_COUNT).</summary>
    public const int KindCount = 17;
    /// <summary>The kind of the PK state handlers (CTimedJobManagerForPC::OnPKStateChanged).</summary>
    public const int KindPKState = 7;

    private readonly List<TimedJob> _jobs = [];
    private readonly List<TimedJob>[] _jobsByKind = new List<TimedJob>[KindCount];

    /// <summary>sub_655970: the job list and the kind lists.</summary>
    protected TimedJobManager()
    {
        for (int i = 0; i < KindCount; ++i)
            _jobsByKind[i] = [];
    }

    /// <summary>+04 m_pOwner: the player or the pet.</summary>
    public CharacterObject? Owner { get; private set; }

    /// <summary>+08 m_setJobs: every job.</summary>
    public IReadOnlyList<TimedJob> Jobs => _jobs;

    /// <summary>The jobs of a kind list.</summary>
    public IReadOnlyList<TimedJob> JobsOfKind(int nKind) => _jobsByKind[nKind];

    /// <summary>
    /// CTimedJobManager::vf01 (0x6565F0): the job of the category (<see cref="Game.TimedJobKeepers"/>);
    /// null for category 1 and the unknown categories (8 and above 12 also assert and log).
    /// </summary>
    public virtual TimedJob? CreateJob(Game? game, byte byCategory, int nJobID) =>
        (game?.TimedJobKeepers ?? new TimedJobFactory()).Create(game, Owner, byCategory, nJobID);

    /// <summary>Slot 2: a new record of the manager's table (of the game's shard DB).</summary>
    protected abstract TimedJobRecord CreateRecord(Game game);

    /// <summary>Slot 3: a new insert job (AQ_TimedJob of the manager's class).</summary>
    protected abstract TimedJobInsertJob CreateInsertJob(Game game);

    /// <summary>Slot 4: the record of a removed job is deleted.</summary>
    protected abstract void DeleteJobRecord(Game game, TimedJob job);

    /// <summary>Slot 5: an item log of the owner (CLogBuilder::LogItem).</summary>
    public abstract void LogItem(Game game, byte byOperation, byte byFrom, byte byTo, uint dw64, int n68,
                                 GameObject? other, object? item, object? param);

    /// <summary>Slot 6: a char log of the owner (CLogBuilder::LogChar).</summary>
    public abstract void LogChar(Game game, byte byOperation, uint dw10, uint dw14, string? desc);

    /// <summary>Slot 7: a message of the owner's client (null without one).</summary>
    public abstract Msg? AllocMsg(ushort wOpcode);

    /// <summary>Slot 8: the message to the owner's client.</summary>
    public abstract void SendMsg(Msg msg);

    /// <summary>Slot 9: posts the insert job; true on success (a job not posted is given back).</summary>
    protected abstract bool PostInsertJob(Game game, TimedJobInsertJob job);

    /// <summary>
    /// sub_655AC0 (CGObjPC::Release, CGObjCOS_Pet::Release): the owner is cleared, the kind lists
    /// are emptied, every job is released, the job list is emptied.
    /// </summary>
    public void Clear()
    {
        Owner = null;
        foreach (List<TimedJob> kind in _jobsByKind)
            kind.Clear();
        foreach (TimedJob job in _jobs.ToArray())
            job.Release();
        _jobs.Clear();
    }

    /// <summary>
    /// sub_655F10 (CGObjPC::vf212, the COS spawn): the owner, then a job (by the record's category
    /// and job ID) for every record of the list; the record leaves the list. A record without a job
    /// is skipped, asserted and logged ("Oops, there is an unknown TimedJob!!! [Job Category: %d]";
    /// it stays in the list). False when a job fails to initialize. Without a game (a load outside
    /// one) every category gets its pending job.
    /// </summary>
    public bool Init<T>(Game? game, CharacterObject owner, List<T> records) where T : TimedJobRecord
    {
        Owner = owner;
        int i = 0;
        while (i < records.Count)
        {
            T record = records[i];
            byte byCategory = record.Category;
            if (CreateJob(game, byCategory, record.JobID) is not { } job)
            {
                Diagnostics.AssertFail("CTimedJobManager::Init: no job");
                Diagnostics.Log(LogFlags.Fatal, $"Oops, there is an unknown TimedJob!!! [Job Category: {byCategory}]");
                ++i;
                continue;
            }
            if (!job.Initialize(this, owner, record, 0))
            {
                Diagnostics.AssertFail("CTimedJobManager::Init: initialize");
                job.Release();
                return false;
            }
            _jobs.Add(job);
            records.RemoveAt(i);
        }
        return true;
    }

    /// <summary>sub_656060 (CGObjPC::OnTownGuardCreated, the COS spawn): every job starts (its result is not read).</summary>
    public void Start(Game game)
    {
        foreach (TimedJob job in _jobs.ToArray())
            job.Start(game);
    }

    /// <summary>
    /// sub_6560C0 (CGObjPC::OnTick1s / CGObjCOS_Pet::OnTick1s with 1.0): every job runs; a job that
    /// ends has its record deleted, leaves the list and is released.
    /// </summary>
    public void Update(Game game, float fElapsed)
    {
        foreach (TimedJob job in _jobs.ToArray())
        {
            if (job.Update(game, fElapsed))
                continue;
            DeleteJobRecord(game, job);
            _jobs.Remove(job);
            job.Release();
        }
    }

    /// <summary>
    /// sub_656170 (RenewTradeTimedJob): the first job of category 7 with job ID 0 has its record
    /// deleted, leaves the list and is released.
    /// </summary>
    public void RemoveTradeJob(Game game)
    {
        foreach (TimedJob job in _jobs)
        {
            if (job.Record is { Category: TimedJobCategory.SpecialTrade, JobID: 0 })
            {
                DeleteJobRecord(game, job);
                _jobs.Remove(job);
                job.Release();
                return;
            }
        }
    }

    /// <summary>sub_656220 (the save part 0x100): the save statement of every job that has one.</summary>
    public void CollectUpdateQueries(List<string> queries)
    {
        foreach (TimedJob job in _jobs)
        {
            string sql = job.BuildSaveQuery();
            if (sql.Length != 0)
                queries.Add(sql);
        }
    }

    /// <summary>
    /// sub_656370 (the answer of the insert job): the inserted job gets the record ID. A result of
    /// 0 asserts and logs ("Ouch! TimedJob DB Insert succeeded but the ID is NULL?"); a job that
    /// is not in the list asserts and logs the report line. False then.
    /// </summary>
    public bool OnJobInserted(int nResult, TimedJob? job)
    {
        if (nResult == 0)
        {
            Diagnostics.AssertFail("CTimedJobManager::OnJobInserted: no ID");
            Diagnostics.Log(LogFlags.Fatal, "Ouch! TimedJob DB Insert succeeded but the ID is NULL?");
            return false;
        }
        if (job != null && HasJob(job))
        {
            job.SetRecordID(nResult);
            return true;
        }
        Diagnostics.AssertFail("CTimedJobManager::OnJobInserted: not found");
        uint dwCharID = Owner is PlayerCharacter pc ? pc.CharID : 0;
        Diagnostics.Log(LogFlags.Fatal,
            $"[Timed Job ReportLog] [CTimedJobManager::AQJobCompleted] [Not found job] [InstanceID:{nResult}] [CharID:{dwCharID}]");
        return false;
    }

    /// <summary>sub_6508F0: the job is in the list.</summary>
    public bool HasJob(TimedJob job) => _jobs.Contains(job);

    /// <summary>
    /// sub_655DA0 (CGuild::RemoveMember of a member not online, through an online member's
    /// manager): a guild leave penalty (category 2, job ID 1, 259200 s, Data1 1) for the CharID,
    /// inserted with an insert job that releases the job when the player is not found. The job does
    /// not join the list. True when posted.
    /// </summary>
    public bool AddGuildLeaveJob(Game game, uint dwCharID)
    {
        if (CreateJob(game, TimedJobCategory.Penalty, 1) is not { } job)
            return false;
        TimedJobRecord record = CreateRecord(game);
        record.CharID = unchecked((int)dwCharID);
        record.Category = TimedJobCategory.Penalty;
        record.JobID = 1;
        record.TimeToKeep = 259200;
        record.Data1 = 1;
        record.Data2 = 0;
        record.Data3 = 0;
        record.Data4 = 0;
        record.Data5 = 0;
        record.Data6 = 0;
        record.Data7 = 0;
        record.Data8 = 0;
        record.Serial64 = 0;
        record.ClearAllDirty();
        if (!job.Initialize(this, Owner!, record, 1))
        {
            if (job.Record == null)
                record.Owner?.FreeRecord(record);
            job.Release();
            return false;
        }
        TimedJobInsertJob insert = CreateInsertJob(game);
        if (!insert.Init(Owner!, job))
        {
            insert.ReturnToPool();
            job.Release();
            return false;
        }
        insert.ReleaseIfNoPlayer = true;
        if (!PostInsertJob(game, insert))
        {
            job.Release();
            return false;
        }
        insert.OnUnpost();
        return true;
    }

    /// <summary>
    /// sub_655BE0 (CGObjPC::RegisterTimedJob, OffsetPKPenaltyPoint, the long cool times ...): a new
    /// job of the category and job ID with a new record (the owner's CharID, the values, Data6 ..
    /// Data8 0, the dirty bits cleared), initialized and started; then its insert job is posted and
    /// the job joins the list. False when a step fails.
    /// </summary>
    public bool AddJob(Game game, byte byCategory, int nJobID, int nTimeToKeep, int nData1, int nData2, int nData3,
                       int nData4, int nData5, long nSerial64, int nJID)
    {
        if (Owner == null || CreateJob(game, byCategory, nJobID) is not { } job)
            return false;
        TimedJobRecord record = CreateRecord(game);
        record.CharID = unchecked((int)OwnerCharID(Owner));
        record.Category = byCategory;
        record.JobID = nJobID;
        record.TimeToKeep = nTimeToKeep;
        record.Data1 = nData1;
        record.Data2 = nData2;
        record.Data3 = nData3;
        record.Data4 = nData4;
        record.Data5 = nData5;
        record.Data6 = 0;
        record.Data7 = 0;
        record.Data8 = 0;
        record.Serial64 = nSerial64;
        record.JID = nJID;
        record.ClearAllDirty();
        if (!job.Initialize(this, Owner, record, 1))
        {
            if (job.Record == null)
                record.Owner?.FreeRecord(record);
            job.Release();
            return false;
        }
        if (!job.Start(game))
        {
            job.Release();
            return false;
        }
        TimedJobInsertJob insert = CreateInsertJob(game);
        if (!insert.Init(Owner, job))
        {
            insert.ReturnToPool();
            job.Release();
            return false;
        }
        if (!PostInsertJob(game, insert))
        {
            job.Release();
            return false;
        }
        _jobs.Add(job);
        return true;
    }

    /// <summary>GObj_Cast(owner)->GetID64(): the CharID of a player, the COS ID of a pet.</summary>
    protected virtual uint OwnerCharID(CharacterObject owner) => owner is PlayerCharacter pc ? pc.CharID : 0;

    /// <summary>sub_656570: a job's record has the category.</summary>
    public bool HasJobOfCategory(byte byCategory) => _jobs.Exists(job => job.Record?.Category == byCategory);

    /// <summary>sub_6563F0 (CTJ_PenaltyKeeper slot 13): the job joins the PK state handlers once ("already registered timed job state handler !!!").</summary>
    public void RegisterPKStateJob(TimedJob job)
    {
        List<TimedJob> kind = _jobsByKind[KindPKState];
        if (kind.Contains(job))
        {
            Diagnostics.Log(0x1000000, "already registered timed job state handler !!!");
            return;
        }
        kind.Add(job);
    }

    /// <summary>sub_656470 (CTimedJob slot 9): the job leaves every kind list it is in.</summary>
    public void RemoveFromKinds(TimedJob job)
    {
        foreach (List<TimedJob> kind in _jobsByKind)
            kind.Remove(job);
    }

    /// <summary>sub_411440: a job of the category with the job ID.</summary>
    public bool HasJobWithID(byte byCategory, int nJobID) => FindJobWithID(byCategory, nJobID) != null;

    /// <summary>sub_4114D0: the job of the category with the job ID, null for none.</summary>
    public TimedJob? FindJobWithID(byte byCategory, int nJobID) =>
        _jobs.Find(job => job.Record is { } r && r.Category == byCategory && r.JobID == nJobID);

    /// <summary>sub_477520: the first job of the category, null for none.</summary>
    public TimedJob? FindByCategory(byte byCategory) => _jobs.Find(job => job.Record?.Category == byCategory);

    /// <summary>sub_49A1D0 (the open market ticket use): an open market ticket with a job ID other than <paramref name="nJobID"/>.</summary>
    public bool HasOtherOpenMarketTicket(int nJobID) =>
        _jobs.Exists(job => job.Record is { Category: TimedJobCategory.OpenMarketTicket } r && r.JobID != nJobID);

    /// <summary>sub_49A260: a char param job of the parameter code (its Data1).</summary>
    public bool HasCharParamJob(int nParamCode) =>
        _jobs.Exists(job => job.Record is { Category: TimedJobCategory.CharParam } r && r.Data1 == nParamCode);

    /// <summary>sub_49A2F0: the first composite item job of the work kind (Data1) and the ID (Data2), null for none.</summary>
    public TimedJob? FindCompositeItemJob(int nWorkKind, int nID) =>
        _jobs.Find(job => job.Record is { Category: TimedJobCategory.CompositeItem } r && r.Data1 == nWorkKind && r.Data2 == nID);
}

/// <summary>TIMED_JOB_CATEGORY (TimedJobManager.h): the record's Category.</summary>
public static class TimedJobCategory
{
    /// <summary>CTJ_SkillKeeper: a skill buff kept over logins.</summary>
    public const byte Skill = 0;
    /// <summary>No job.</summary>
    public const byte None = 1;
    /// <summary>CTJ_PenaltyKeeper: the PK and guild leave penalties.</summary>
    public const byte Penalty = 2;
    /// <summary>CTJ_PremiumKeeper: the premium (gold time) ticket.</summary>
    public const byte Premium = 3;
    /// <summary>CTJ_NoneSkillExpDateJob.</summary>
    public const byte NoneSkillExpDate = 4;
    /// <summary>CTJ_CompositeItemKeeper: the limited use and buff items.</summary>
    public const byte CompositeItem = 5;
    /// <summary>CTJ_CoolTimeKeeper: the long item and skill cool times.</summary>
    public const byte CoolTime = 6;
    /// <summary>CTJ_SpecialTradeKeeper.</summary>
    public const byte SpecialTrade = 7;
    /// <summary>CTJ_PremiumKeeper as well.</summary>
    public const byte Premium9 = 9;
    /// <summary>CTJ_CharParamKeeper: a timed character parameter.</summary>
    public const byte CharParam = 10;
    /// <summary>CTJ_OpenMarketTicketKeeper: the open market ticket.</summary>
    public const byte OpenMarketTicket = 11;
    /// <summary>CTJ_EnterWorldGroupKeeper.</summary>
    public const byte EnterWorldGroup = 12;
}
