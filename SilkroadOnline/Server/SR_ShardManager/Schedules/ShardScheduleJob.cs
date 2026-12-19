using OpenVSRO.BSLib.NewSchedule;
using OpenVSRO.BSLib.Util;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Schedules;

/// <summary>
/// The job base of SR_ShardManager (IShard_ScheduleJob, vftable 0x795fac; ShardScheduleJob.h).
/// Each job class registers one prototype for its _RefScheduleDefine code name
/// (<see cref="ShardScheduleExecutor.RegisterDefaultJobs"/>); <see cref="CreateInstance"/> makes
/// the running copy that the executor runs. A job tells the game servers about its schedule with
/// 0x34FE and writes a _LogSchedule row at begin and end. Slots 4, 6 and 7 are the shared
/// "return TRUE" / no-op functions unless a job overrides them.
/// </summary>
public abstract class ShardScheduleJob : ScheduleJob, IShardScheduleJobHost
{
    /// <summary>The job of the define with its service-start flag (the constructors 0x664620..0x666030).</summary>
    protected ShardScheduleJob(ShardServices services, string define, byte byWorkingStateWhenServiceStart)
    {
        Services = services;
        SetDefineName(define);
        WorkingStateWhenServiceStart = byWorkingStateWhenServiceStart;
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services { get; }

    /// <summary>
    /// +74 m_bWorkingStateWhenServiceStart: 0 lets a period that runs at service start begin
    /// (GetWorkingStateWhenServiceStart).
    /// </summary>
    public byte WorkingStateWhenServiceStart { get; protected set; }

    /// <summary>The class name of the original (the registration log of RegisterDefaultJobs).</summary>
    public abstract string ClassName { get; }

    /// <summary>
    /// Slot 2 (SHARD_SCHEDULE_JOB_CREATE): a new job of the class, kept in
    /// <see cref="ScheduleJob.Instance"/>.
    /// </summary>
    public sealed override ScheduleJob CreateInstance()
    {
        ShardScheduleJob job = NewInstance();
        Instance = job;
        return job;
    }

    /// <summary>A new job of the class (operator new).</summary>
    protected abstract ShardScheduleJob NewInstance();

    /// <summary>Slot 3 (0x664980): the running copy is dropped.</summary>
    public override void DeleteInstance() => Instance = null;

    /// <summary>Slot 4 (0x6649b0): TRUE.</summary>
    public override bool CanBegin() => true;

    /// <summary>Slot 6 (0x664720): TRUE.</summary>
    public override bool OnTick(DateTime32 now) => true;

    /// <summary>Slot 7 (0x664720): nothing.</summary>
    public override void OnEnd(DateTime32 now)
    {
    }

    /// <summary>Slot 8 (0x664530): after SetScheduleInfo, before OnBegin; empty in every job.</summary>
    public virtual void OnBeginParam(uint dw1, uint dw2)
    {
    }

    /// <summary>Slot 9: the tick of a 0x34FE message (OnScheduleMsg); empty in every job.</summary>
    public virtual void OnTickParam(uint dw1, uint dw2)
    {
    }

    /// <summary>Slot 10: before OnEnd; empty in every job.</summary>
    public virtual void OnEndParam(uint dw1, uint dw2)
    {
    }

    // ---- IShardScheduleJobHost -----------------------------------------------------------------

    /// <inheritdoc/>
    public uint Begin => Info.Begin;

    /// <inheritdoc/>
    public uint End => Info.End;

    /// <inheritdoc/>
    public string Define => Info.Define;

    /// <inheritdoc/>
    public string Param => Info.Name;

    /// <inheritdoc/>
    public bool IsDefineRunning() => Services.ScheduleExecutor.FindJobByName(Info.Define) != null;

    /// <inheritdoc/>
    public Msg BeginNotify(bool bTick)
    {
        if (!bTick)
            return BeginNotify(Info);
        ScheduleInfo info = Info.Clone();
        info.State = ScheduleNotifyStates.Tick;
        return BeginNotify(info);
    }

    /// <summary>IShard_ScheduleJob::BeginNotify_34FE (0x666130): a new 0x34FE message with the head of <paramref name="info"/>.</summary>
    public static Msg BeginNotify(ScheduleInfo info) => ScheduleMessages.BuildNotify(info);

    /// <inheritdoc/>
    public void BroadcastNotify(Msg msg)
    {
        if (Services.ScheduleExecutor.NotifySink is { } sink)
            sink(msg);
        else if (Services.HasMain)
            Services.Main.BroadcastToAllGameServers(msg);
        else
            Diagnostics.AssertFail("ShardSJ_BroadcastToGameServers: no main process");
    }

    /// <inheritdoc/>
    public void LogSchedule(string? text)
    {
        if (text != null)
            Log.Printf(ShardScheduleLog.Flags(Services), text);
        LogScheduleRow();
    }

    /// <summary>
    /// The _LogSchedule row of LogSchedule: "SR_ShardManager", the body ID of this server (-1
    /// before it is known), the define, the schedule and "Start" (state 1) or "End".
    /// </summary>
    public void LogScheduleRow()
    {
        string state = Info.State != 1 ? "End" : "Start";
        int nServerID = ServerArch.SelfBody is { } self ? self.Id : -1;
        ShardLogJobs.InsertScheduleLog(Services, "SR_ShardManager", nServerID, Info.Define, Info.ScheduleID, state);
    }
}
