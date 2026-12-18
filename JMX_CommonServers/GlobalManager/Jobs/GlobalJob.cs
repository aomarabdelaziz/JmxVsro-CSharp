using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Jobs;

/// <summary>
/// Base of the GlobalManager's overlap jobs: database work that runs on the overlap process
/// (<see cref="OverlapJobLocal.Execute"/>) and then completes on the owner's thread
/// (<see cref="OverlapJobLocal.OnComplete"/> or <see cref="OverlapJobLocal.OnFail"/>).
/// </summary>
public abstract class GlobalJob : OverlapJobLocal
{
    /// <summary>The process that posted the job (replies and relays go through it).</summary>
    protected ServerProcessBase? Process => JobOwner.Process(this);

    /// <summary>A job with an ID, owned by the task.</summary>
    protected static T Create<T>(ProcessTask? owner) where T : GlobalJob, new()
    {
        T job = new();
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    public override bool Prepare() => true;
    public override bool OnComplete() => true;
    public override bool OnFail() => true;
}

/// <summary>The owner process of a job (the task's job).</summary>
internal static class JobOwner
{
    public static ServerProcessBase? Process(OverlapJob job) => job.Owner?.Job as ServerProcessBase;
}
