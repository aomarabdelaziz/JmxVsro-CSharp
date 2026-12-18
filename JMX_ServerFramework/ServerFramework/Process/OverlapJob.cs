using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>
/// Work a server process hands to another task and gets an answer for.
/// </summary>
/// <remarks>
/// Local jobs (<see cref="OverlapJobLocal"/>) run on the overlap process: the owner sends 0x6009
/// {job} to the overlap task, which calls Prepare and Execute and answers 0xA009 {job ID} to the
/// owner's queue; the owner then calls OnComplete or OnFail.
/// <para>Relay jobs (<see cref="OverlapJobRelayMsg"/>) remember a message relayed to another
/// server body (0x6008) until its answer (0xA008) arrives or the session of the route is lost.</para>
/// <para>Jobs are registered by ID in the <see cref="OverlapJobManager"/> of the owning process;
/// the IDs come from one process-wide FIFO pool.</para>
/// </remarks>
public abstract class OverlapJob
{
    public const int StatePrepare = 1;  // Prepare is running (or failed)
    public const int StateExecute = 2;  // Execute is running (or failed)
    public const int StateDone = 3;

    private const int IdPoolStep = 500;
    private static readonly Queue<uint> s_freeIds = new();
    private static uint s_nextId = 1;

    public uint Id { get; private set; }
    public ProcessTask? Owner { get; private set; }
    public bool TimedOut { get; protected set; }
    public bool CheckTimeout { get; protected set; }
    public long StartTick { get; private set; }
    public uint Timeout { get; private set; }
    public virtual bool IsRelayJob => false;

    /// <summary>Takes an ID from the pool (refilled in steps of 500).</summary>
    public void AcquireId()
    {
        lock (s_freeIds)
        {
            if (s_freeIds.Count == 0)
            {
                for (int i = 0; i < IdPoolStep; ++i)
                    s_freeIds.Enqueue(s_nextId++);
            }
            Id = s_freeIds.Dequeue();
        }
    }

    /// <summary>Returns the ID to the pool.</summary>
    public void ReleaseId()
    {
        if (Id == 0)
            return;
        lock (s_freeIds)
            s_freeIds.Enqueue(Id);
        Id = 0;
    }

    /// <summary>Sets the owner task and starts the clock (no timeout).</summary>
    public void Init(ProcessTask? owner)
    {
        Owner = owner;
        TimedOut = false;
        StartTick = Environment.TickCount64;
        Timeout = uint.MaxValue;
    }

    public bool CheckTimedOut(long qwTick)
    {
        TimedOut = qwTick - StartTick > Timeout;
        return TimedOut;
    }

    /// <summary>Releases the ID (the original also returned the job to its class pool).</summary>
    public virtual void ReturnToPool() => ReleaseId();
}

/// <summary>A job run by the overlap process (0x6009). Every step returns true on success.</summary>
public abstract class OverlapJobLocal : OverlapJob
{
    private int _state;

    public int State
    {
        get => Volatile.Read(ref _state);
        set => Interlocked.Exchange(ref _state, value);
    }

    public abstract bool Prepare();
    public abstract bool Execute();
    /// <summary>Owner side, after the answer: state <see cref="OverlapJob.StateDone"/> and not timed out.</summary>
    public abstract bool OnComplete();
    /// <summary>Owner side, after the answer, otherwise.</summary>
    public abstract bool OnFail();
}

/// <summary>
/// Initialisation of the local data after certification: Execute passes 0x200C to the server
/// application on the overlap thread.
/// </summary>
public sealed class OverlapJobInitializeLocalData : OverlapJobLocal
{
    public static OverlapJobInitializeLocalData Create(ProcessTask? owner)
    {
        OverlapJobInitializeLocalData job = new();
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        ServerApp.Current!.InitializeLocalData();
        return true;
    }

    public override bool OnComplete() => true;
    public override bool OnFail() => true;
}

/// <summary>A message relayed to another server body, waiting for its 0xA008 answer.</summary>
public sealed class OverlapJobRelayMsg : OverlapJob
{
    public ushort TargetBody { get; private set; }  // body the message went to
    public ushort SourceBody { get; private set; }  // body the relay came from, 0 when it started here
    public uint SourceJobId { get; private set; }   // job ID of the relay at SourceBody
    public ushort Opcode { get; private set; }      // opcode of the relayed message
    public uint Context { get; private set; }       // passed back to the handler of the answer
    public override bool IsRelayJob => true;

    public static OverlapJobRelayMsg Create(ProcessTask? owner, ushort wTargetBody, ushort wOpcode, ushort wSourceBody,
                                            uint dwSourceJobId, uint dwContext)
    {
        OverlapJobRelayMsg job = new()
        {
            TargetBody = wTargetBody,
            Opcode = wOpcode,
            SourceBody = wSourceBody,
            SourceJobId = dwSourceJobId,
            CheckTimeout = true,
            Context = dwContext,
        };
        job.AcquireId();
        job.Init(owner);
        return job;
    }
}

/// <summary>The jobs a server process waits for, by ID.</summary>
public sealed class OverlapJobManager
{
    private readonly SortedDictionary<uint, OverlapJob> _jobs = [];

    public ProcessTask? Owner { get; set; }

    public int Count
    {
        get { lock (_jobs) return _jobs.Count; }
    }

    public void Insert(OverlapJob job)
    {
        lock (_jobs)
            _jobs.TryAdd(job.Id, job);
    }

    /// <summary>Unregisters the job and returns it to its pool.</summary>
    public void RemoveAndRelease(OverlapJob job)
    {
        lock (_jobs)
        {
            _jobs.Remove(job.Id);
            job.ReturnToPool();
        }
    }

    /// <summary>Unregisters and returns the job, null if unknown.</summary>
    public OverlapJob? Remove(uint dwId)
    {
        lock (_jobs)
            return _jobs.Remove(dwId, out OverlapJob? job) ? job : null;
    }

    /// <summary>Unregisters the relay jobs whose target is reached through the cord (in ID order).</summary>
    public List<OverlapJobRelayMsg> RemoveRelaysThrough(ServerCord cord)
    {
        List<OverlapJobRelayMsg> removed = [];
        lock (_jobs)
        {
            foreach (OverlapJob job in _jobs.Values)
            {
                if (job is OverlapJobRelayMsg relay && ServerArch.FindRoute(relay.TargetBody) == cord)
                    removed.Add(relay);
            }
            foreach (OverlapJobRelayMsg relay in removed)
                _jobs.Remove(relay.Id);
        }
        return removed;
    }

    public void ReleaseAll()
    {
        lock (_jobs)
        {
            foreach (OverlapJob job in _jobs.Values)
                job.ReturnToPool();
            _jobs.Clear();
        }
    }
}
