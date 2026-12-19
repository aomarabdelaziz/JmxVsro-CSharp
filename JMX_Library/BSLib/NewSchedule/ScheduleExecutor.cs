using OpenVSRO.BSLib.Util;

namespace OpenVSRO.BSLib.NewSchedule;

/// <summary>
/// A schedule job (IScheduleJob, vftable 0x795f80; BSLib NewSchedule\ScheduleExecutor.cpp): the
/// application derives the jobs. A registered job is a prototype; <see cref="CreateInstance"/>
/// makes the running copy.
/// </summary>
public abstract class ScheduleJob
{
    /// <summary>+04 m_Info.</summary>
    public ScheduleInfo Info { get; set; } = new();

    /// <summary>+50 m_strDefine: the code name of the schedule group the job serves.</summary>
    public string DefineName { get; protected set; } = string.Empty;

    /// <summary>+6C m_pInstance: the running copy (application).</summary>
    public ScheduleJob? Instance { get; set; }

    /// <summary>Slot 0 SetDefineName (0x664330).</summary>
    public virtual void SetDefineName(string define) => DefineName = define;

    /// <summary>Slot 1 SetScheduleInfo (0x6c7510): a copy of the info.</summary>
    public virtual bool SetScheduleInfo(ScheduleInfo info)
    {
        Info = info.Clone();
        return true;
    }

    /// <summary>Slot 2: the running copy of the prototype (also kept in <see cref="Instance"/>).</summary>
    public abstract ScheduleJob CreateInstance();

    /// <summary>Slot 3: drops <see cref="Instance"/>.</summary>
    public abstract void DeleteInstance();

    /// <summary>Slot 4: asked by <see cref="ScheduleExecutor.AddJob"/> before the job starts.</summary>
    public abstract bool CanBegin();

    /// <summary>Slot 5.</summary>
    public abstract bool OnBegin();

    /// <summary>Slot 6.</summary>
    public abstract bool OnTick(DateTime32 now);

    /// <summary>Slot 7.</summary>
    public abstract void OnEnd(DateTime32 now);
}

/// <summary>
/// The running jobs by schedule ID and the list of job prototypes the application registers
/// (CScheduleExecutor, vftable 0x795fa4; 0x6bea60..0x6befc0).
/// </summary>
public abstract class ScheduleExecutor
{
    /// <summary>+04 m_mapJob: the running jobs by schedule ID (ordered as std::map: the tick order).</summary>
    public SortedDictionary<uint, ScheduleJob> Jobs { get; } = [];

    /// <summary>+10 m_pJobList: the prototypes; null until <see cref="CreateJobList"/>.</summary>
    public List<ScheduleJob>? JobList { get; private set; }

    /// <summary>_time32(NULL). Not in the original: a test hook.</summary>
    public Func<DateTime32> Clock { get; set; } = static () => DateTime32.Now;

    /// <summary>Slot 0 Dispatch: a begin or end event of the schedule manager.</summary>
    public abstract void Dispatch(ScheduleInfo info);

    /// <summary>CreateJobList (0x6beb20).</summary>
    public bool CreateJobList()
    {
        JobList ??= [];
        return true;
    }

    /// <summary>DeleteAllJobs (0x6bebf0): the running jobs and the list go.</summary>
    public void DeleteAllJobs()
    {
        Jobs.Clear();
        JobList = null;
    }

    /// <summary>
    /// TickAllJobs (0x6bed30): OnTick(now) of every running job. Not in the original: a job that
    /// a tick ends or adds does not break the pass (the jobs of the pass are taken first).
    /// </summary>
    public void TickAllJobs()
    {
        if (Jobs.Count == 0)
            return;
        DateTime32 now = Clock();
        _tickJobs.Clear();
        _tickJobs.AddRange(Jobs.Values);
        foreach (ScheduleJob job in _tickJobs)
            job.OnTick(now);
        _tickJobs.Clear();
    }

    /// <summary>The jobs of one <see cref="TickAllJobs"/> pass (kept to avoid per-tick allocations).</summary>
    private readonly List<ScheduleJob> _tickJobs = [];

    /// <summary>FindJob (0x6bee00).</summary>
    public ScheduleJob? FindJob(uint dwScheduleID) => Jobs.TryGetValue(dwScheduleID, out ScheduleJob? job) ? job : null;

    /// <summary>FindJobByName (0x6bee60): the first running job of the code name.</summary>
    public ScheduleJob? FindJobByName(string define)
    {
        foreach (ScheduleJob job in Jobs.Values)
        {
            if (job.DefineName == define)
                return job;
        }
        return null;
    }

    /// <summary>AddJob (0x6bef50): CanBegin, the info, OnBegin, then the job runs under its schedule ID.</summary>
    public bool AddJob(ScheduleJob job, ScheduleInfo info)
    {
        if (!job.CanBegin())
            return false;
        job.Info = info.Clone();
        if (!job.OnBegin())
            return false;
        Jobs.TryAdd(job.Info.ScheduleID, job);
        return true;
    }

    /// <summary>EndJob (0x6befc0): the info and OnEnd(now) of the running job, which leaves the map.</summary>
    public void EndJob(uint dwScheduleID, ScheduleInfo info)
    {
        DateTime32 now = Clock();
        if (!Jobs.TryGetValue(dwScheduleID, out ScheduleJob? job))
            return;
        job.Info = info.Clone();
        job.OnEnd(now);
        Jobs.Remove(dwScheduleID);
    }

    /// <summary>RegisterJob (0x6bede0): a prototype into the list (CreateJobList must have run).</summary>
    public bool RegisterJob(ScheduleJob? job)
    {
        if (job == null || JobList == null)
            return false;
        JobList.Add(job);
        return true;
    }

    /// <summary>FindRegisteredJob (0x6bedd0): the first prototype of the code name.</summary>
    public ScheduleJob? FindRegisteredJob(string define)
    {
        if (JobList == null)
            return null;
        foreach (ScheduleJob job in JobList)
        {
            if (job.DefineName == define)
                return job;
        }
        return null;
    }
}
