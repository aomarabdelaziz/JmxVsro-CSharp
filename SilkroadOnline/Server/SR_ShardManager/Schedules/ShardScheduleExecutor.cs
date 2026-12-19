using OpenVSRO.BSLib.NewSchedule;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Schedules;

/// <summary>
/// The schedule jobs of the shard (CShard_ScheduleExecutor g_ShardScheduleExecutor, vftable
/// 0x795fdc; ShardSchedule.cpp): the prototypes of every job class and the running jobs by
/// schedule ID.
/// </summary>
public sealed class ShardScheduleExecutor(ShardServices services) : ScheduleExecutor
{
    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>+14 m_bVerboseLog: EnableScheduleJobLogFatal of Server.cfg (the schedule logs go out with 0x2000001, else 0).</summary>
    public bool VerboseLog { get; set; }

    /// <summary>The number of jobs of the job list (m_pJobList->size(); 0 without a list).</summary>
    public int JobCount => JobList?.Count ?? 0;

    /// <summary>Not in the original: receives the 0x34FE notices of the jobs instead of the game servers (tests).</summary>
    internal Action<Msg>? NotifySink { get; set; }

    /// <summary>
    /// RegisterDefaultJobs (0x666be0): one prototype of every job class into the job list
    /// (<see cref="ScheduleExecutor.CreateJobList"/> must have run); a failed registration is
    /// logged. Always true.
    /// </summary>
    public bool RegisterDefaultJobs()
    {
        RegisterDefaultJob(new MentorHonorScheduleJob(services));
        RegisterDefaultJob(new SiegeRequestPeriodScheduleJob(services));
        RegisterDefaultJob(new SiegePeriodScheduleJob(services));
        RegisterDefaultJob(new SiegeFortressStatusUpdateScheduleJob(services));
        RegisterDefaultJob(new SiegeTaxPeriodScheduleJob(services));
        RegisterDefaultJob(new RocScheduleJob(services));
        RegisterDefaultJob(new ChinsTombScheduleJob(services));
        RegisterDefaultJob(new SelkisAndNeithGateScheduleJob(services));
        RegisterDefaultJob(new AnubisAndIsisGateScheduleJob(services));
        RegisterDefaultJob(new HaroerisGateScheduleJob(services));
        RegisterDefaultJob(new FlagWorldParticipationScheduleJob(services));
        RegisterDefaultJob(new FlagWorldGameScheduleJob(services));
        RegisterDefaultJob(new BattleArenaParticipationScheduleJob(services, 0));
        RegisterDefaultJob(new BattleArenaGameScheduleJob(services, 0));
        RegisterDefaultJob(new BattleArenaParticipationScheduleJob(services, 1));
        RegisterDefaultJob(new BattleArenaGameScheduleJob(services, 1));
        RegisterDefaultJob(new BattleArenaParticipationScheduleJob(services, 2));
        RegisterDefaultJob(new BattleArenaGameScheduleJob(services, 2));
        RegisterDefaultJob(new BattleArenaParticipationScheduleJob(services, 3));
        RegisterDefaultJob(new BattleArenaGameScheduleJob(services, 3));
        RegisterDefaultJob(new BattleArenaMatchScheduleJob(services, Arena.BattleArenaMatchJob.MatchPoint));
        RegisterDefaultJob(new BattleArenaMatchScheduleJob(services, Arena.BattleArenaMatchJob.MatchFlag));
        RegisterDefaultJob(new EUBusinessEventUpdateScheduleJob(services));
        RegisterDefaultJob(new UniqueSpawnScheduleJob(services));
        return true;
    }

    /// <summary>RegisterDefaultJob: one prototype; a failed registration is logged.</summary>
    private void RegisterDefaultJob(ShardScheduleJob job)
    {
        if (!RegisterJob(job))
            Log.Printf(LogFlags.FatalToFile, $"ScheduleExecutor : {job.ClassName} Default ScheduleJob Register Failed !!!");
    }

    /// <summary>
    /// GetWorkingStateWhenServiceStart (0x667310): the service-start flag of the registered job of
    /// the define, -1 (logged) without one.
    /// </summary>
    public int GetWorkingStateWhenServiceStart(string define)
    {
        if (FindRegisteredJob(define) is not ShardScheduleJob job)
        {
            Log.Printf(LogFlags.FatalToFile, $"ScheduleExecutor : Don't Exist ScheduleJob - {define} in GetWorkingStateWhenServiceStart()");
            return -1;
        }
        return job.WorkingStateWhenServiceStart;
    }

    /// <summary>Slot 0 Dispatch (0x6673e0): the begin (state 1) or end (0) of a schedule event; asserts on another state.</summary>
    public override void Dispatch(ScheduleInfo info)
    {
        switch (info.State)
        {
            case ScheduleNotifyStates.End:
                EndScheduleJob(info, 0, 0);
                break;
            case ScheduleNotifyStates.Begin:
                BeginScheduleJob(info, 0, 0);
                break;
            default:
                Diagnostics.AssertFail("CShard_ScheduleExecutor::Dispatch: state");
                break;
        }
    }

    /// <summary>
    /// Slot 1 OnScheduleMsg (0x667420): a schedule message (the 0x34FE head) into a cleared info,
    /// then begin (state 1), end (0) or tick (2); asserts and gives true on another state. Nothing
    /// of the shard manager sends it.
    /// </summary>
    public bool OnScheduleMsg(Msg? msg)
    {
        ScheduleInfo info = msg != null ? ScheduleMessages.ReadHead(msg) : new ScheduleInfo();
        switch (info.State)
        {
            case ScheduleNotifyStates.End:
                return EndScheduleJob(info, 0, 0);
            case ScheduleNotifyStates.Begin:
                return BeginScheduleJob(info, 0, 0);
            case ScheduleNotifyStates.Tick:
                return TickScheduleJob(info, 0, 0);
            default:
                Diagnostics.AssertFail("CShard_ScheduleExecutor::OnScheduleMsg: state");
                return true;
        }
    }

    /// <summary>
    /// Slot 2 BeginScheduleJob (0x6675c0): the running copy of the registered job
    /// (CreateInstance, SetScheduleInfo, OnBeginParam, AddJob); the executor owns the copy once it
    /// runs. False when the schedule runs already, without a registered job or when the job does
    /// not begin (logged).
    /// </summary>
    public bool BeginScheduleJob(ScheduleInfo info, uint dw1, uint dw2)
    {
        if (FindJob(info.ScheduleID) != null)
            return false;
        ScheduleJob? prototype = FindRegisteredJob(info.Define);
        if (prototype == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"ScheduleExecutor : Don't Exist ScheduleJob - {info.Define}");
            return false;
        }
        ShardScheduleJob job = (ShardScheduleJob)prototype.CreateInstance();
        // A prototype can have several schedule IDs; the running map owns each copy.
        prototype.Instance = null;
        if (!job.SetScheduleInfo(info))
            return false;
        job.OnBeginParam(dw1, dw2);
        if (!AddJob(job, info))
        {
            Log.Printf(LogFlags.FatalToFile, $"ScheduleExecutor : Instance Schedule Job Insert Failed - {info.Define}");
            return false;
        }
        return true;
    }

    /// <summary>Slot 3 EndScheduleJob (0x667690): OnEndParam, EndJob (OnEnd); false (logged) when the job does not run.</summary>
    public bool EndScheduleJob(ScheduleInfo info, uint dw1, uint dw2)
    {
        if (FindJob(info.ScheduleID) is not ShardScheduleJob job)
        {
            Log.Printf(LogFlags.FatalToFile,
                       $"ScheduleExecutor : Find Failed In Schedule Exe - End(STATE) {info.Define}(DEFINE) {(int)info.ScheduleID}(SCHIDX)");
            return false;
        }
        job.OnEndParam(dw1, dw2);
        EndJob(info.ScheduleID, info);
        return true;
    }

    /// <summary>Slot 4 TickScheduleJob (0x667720): OnTickParam of the running job (not OnTick); false (logged with the end text) when it does not run.</summary>
    public bool TickScheduleJob(ScheduleInfo info, uint dw1, uint dw2)
    {
        if (FindJob(info.ScheduleID) is not ShardScheduleJob job)
        {
            Log.Printf(LogFlags.FatalToFile,
                       $"ScheduleExecutor : Find Failed In Schedule Exe - End(STATE) {info.Define}(DEFINE) {(int)info.ScheduleID}(SCHIDX)");
            return false;
        }
        job.OnTickParam(dw1, dw2);
        return true;
    }
}
