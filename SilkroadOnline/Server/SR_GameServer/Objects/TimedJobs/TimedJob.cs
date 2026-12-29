using System.Globalization;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTimedJob (TimedJob.cpp; vftable 0xB04EEC): a timed effect of a player or a pet, kept in a
/// _TIMEDJOB / _TIMEDJOBFORPET record over logins. The keepers (CTJ_*) derive from it; the
/// manager (<see cref="TimedJobManager"/>) makes them by the record's category, runs them each
/// second and saves their records.
/// </summary>
/// <remarks>
/// The original keeps every job class in a pool; the port makes a job per record and
/// <see cref="Release"/> is CTimedJob::ReturnToPool (the cleanup of slot 9).
/// </remarks>
public abstract class TimedJob
{
    /// <summary>+04 m_pOwner: the player or the pet.</summary>
    public CharacterObject? Owner { get; private set; }
    /// <summary>+08 m_pRecord: the record.</summary>
    public TimedJobRecord? Record { get; private set; }
    /// <summary>+0C m_f0C: the seconds the keeper counts (each keeper uses it its own way).</summary>
    public float Elapsed { get; set; }
    /// <summary>+10 m_pPeer: the manager.</summary>
    public TimedJobManager? Manager { get; private set; }

    /// <summary>CTimedJob::GetRecordID (sub_650C00): the record's ID, 0 without a record.</summary>
    public int RecordID => Record?.ID ?? 0;

    /// <summary>Slot 4 (0x6500A0): the record's TimeToKeep.</summary>
    public virtual int TimeToKeep => Record!.TimeToKeep;

    /// <summary>Slot 5 (0x6500B0): the record's Data1.</summary>
    public virtual int Data1 => Record!.Data1;

    /// <summary>
    /// Slot 1 (0x650C90): the save statement of a record with an ID (the update of every dirty
    /// group); empty otherwise.
    /// </summary>
    public virtual string BuildSaveQuery()
    {
        if (Record == null || Record.ID == 0)
            return string.Empty;
        Record.BuildUpdate(out string sql, -1);
        return sql;
    }

    /// <summary>Slot 2 (0x650C20): the record (asserted, and asserted to have no ID yet) gets the ID.</summary>
    public virtual void SetRecordID(int nID)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CTimedJob::SetRecordID: no record");
            return;
        }
        if (Record.ID != 0)
            Diagnostics.AssertFail("CTimedJob::SetRecordID: the record has an ID");
        Record.ID = nID;
    }

    /// <summary>
    /// Slot 3 (0x650C50; CTimedJobManager::Init / AddJob): the manager, the owner and the record
    /// (a record already set asserts), then <see cref="OnInitialized"/>. True.
    /// </summary>
    public virtual bool Initialize(TimedJobManager manager, CharacterObject owner, TimedJobRecord record, int nArg4)
    {
        if (Record != null)
            Diagnostics.AssertFail("CTimedJob::Initialize: a record is set");
        Manager = manager;
        Owner = owner;
        Record = record;
        OnInitialized();
        return true;
    }

    /// <summary>
    /// Slot 6 (0x650980): "{?=CALL _ADDTIMEDJOB (...)}" of the record (CharID, category, job ID,
    /// TimeToKeep, Data1 .. Data8, Serial64, JID). Null (asserted) for an owner that is no
    /// player.
    /// </summary>
    public virtual string? BuildInsertQuery()
    {
        if (Owner is not PlayerCharacter)
        {
            Diagnostics.AssertFail("CTimedJob::BuildInsertQuery: not a player");
            return null;
        }
        TimedJobRecord r = Record!;
        return string.Create(CultureInfo.InvariantCulture,
            $"{{?=CALL _ADDTIMEDJOB ({r.CharID},{r.Category},{r.JobID},{r.TimeToKeep},{r.Data1},{r.Data2},{r.Data3},{r.Data4},{r.Data5},{r.Data6},{r.Data7},{r.Data8},{r.Serial64},{r.JID})}}");
    }

    /// <summary>
    /// Slot 7 (0x650AF0): "DELETE _TIMEDJOB WHERE ID = %d". Null for an owner that is no player
    /// (asserted) or a record without an ID.
    /// </summary>
    public virtual string? BuildDeleteQuery()
    {
        if (Owner is not PlayerCharacter)
        {
            Diagnostics.AssertFail("CTimedJob::BuildDeleteQuery: not a player");
            return null;
        }
        if (RecordID == 0)
            return null;
        return string.Create(CultureInfo.InvariantCulture, $"DELETE _TIMEDJOB WHERE ID = {RecordID}");
    }

    /// <summary>Slot 8: the job runs <paramref name="fElapsed"/> seconds; false when it ends.</summary>
    public abstract bool Update(Game game, float fElapsed);

    /// <summary>
    /// Slot 9 (0x650BA0): the record goes back to its table (a record without a table is
    /// logged), the job leaves the kind lists of its manager, the owner and the count are
    /// cleared.
    /// </summary>
    public virtual void Clear()
    {
        if (Record is { } record)
        {
            if (record.Owner is { } table)
                table.FreeRecord(record);
            else
                Diagnostics.Log(LogFlags.Fatal, "TimedJob is being deleted, m_pData is not NULL but its OwnerTable is not found!");
            Record = null;
        }
        if (Manager != null)
        {
            Manager.RemoveFromKinds(this);
            Manager = null;
        }
        Owner = null;
        Elapsed = 0f;
    }

    /// <summary>Slot 10 (ReturnToPool): the job is done with (<see cref="Clear"/>).</summary>
    public virtual void Release() => Clear();

    /// <summary>Slot 11 (ReturnConst_0_6, 0x559C70): 0 in the base (CTJ_CharParamKeeper ends its time).</summary>
    public virtual bool Slot11() => false;

    /// <summary>Slot 12: starts the job; false when it could not start.</summary>
    public abstract bool Start(Game game);

    /// <summary>Slot 13 (nullsub_1): the last step of <see cref="Initialize"/>.</summary>
    protected virtual void OnInitialized()
    {
    }

    /// <summary>Slot 14 (empty in the base): a state of the owner changed (kind 7: the PK state).</summary>
    public virtual void OnOwnerStateChanged(int nKind, int nValue)
    {
    }

    /// <summary>
    /// sub_655640: the seconds from <paramref name="nNow"/> to <paramref name="nTimeToKeep"/>
    /// (a CTimeSpan of the difference).
    /// </summary>
    public static int GetRemainSeconds(int nTimeToKeep, int nNow) => nTimeToKeep - nNow;

    /// <summary>
    /// sub_65FC60 (slot 6 of the pet jobs): "{?=CALL _ADDTIMEDJOBFORPET (...)}" of the record
    /// (CharID, category, job ID, TimeToKeep, Data1 .. Data8, Serial64). Null (asserted) for a
    /// job of no pet.
    /// </summary>
    public static string? BuildPetInsertQuery(TimedJob? job)
    {
        if (job?.Owner is not { IsPet: true } || job.Record is not { } r)
        {
            Diagnostics.AssertFail("CTimedJob::BuildPetInsertQuery: not a pet");
            return null;
        }
        return string.Create(CultureInfo.InvariantCulture,
            $"{{?=CALL _ADDTIMEDJOBFORPET ({r.CharID},{r.Category},{r.JobID},{r.TimeToKeep},{r.Data1},{r.Data2},{r.Data3},{r.Data4},{r.Data5},{r.Data6},{r.Data7},{r.Data8},{r.Serial64})}}");
    }

    /// <summary>
    /// DB_Delete_TIMEDJOBFORPET (0x65FDC0; slot 7 of the pet jobs): "DELETE _TIMEDJOBFORPET WHERE
    /// ID = %d". Null for a job of no pet (asserted) or a record without an ID.
    /// </summary>
    public static string? BuildPetDeleteQuery(TimedJob? job)
    {
        if (job?.Owner is not { IsPet: true })
        {
            Diagnostics.AssertFail("CTimedJob::BuildPetDeleteQuery: not a pet");
            return null;
        }
        if (job.RecordID == 0)
            return null;
        return string.Create(CultureInfo.InvariantCulture, $"DELETE _TIMEDJOBFORPET WHERE ID = {job.RecordID}");
    }
}
