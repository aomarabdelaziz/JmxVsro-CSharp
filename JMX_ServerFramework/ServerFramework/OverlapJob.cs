using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Overlap jobs: work a server process hands to another task and gets an answer for.
//
// Local jobs (OverlapJobLocal) run on the overlap process: the owner sends 0x6009 {job} to the
// overlap task, which calls Prepare and Execute and answers 0xA009 {job ID} to the owner's queue;
// the owner then calls OnComplete or OnFail.
//
// Relay jobs (OverlapJobRelayMsg) remember a message relayed to another server body (0x6008)
// until its answer (0xA008) arrives or the session of the route is lost.
//
// Jobs are registered by ID in the OverlapJobManager of the owning process. IDs come from one
// process-wide FIFO pool.
public abstract class OverlapJob
{
    public const int StatePrepare = 1;  // Prepare is running (or failed)
    public const int StateExecute = 2;  // Execute is running (or failed)
    public const int StateDone = 3;

    private static readonly object s_idSync = new();
    private static readonly Queue<uint> s_freeIds = new();
    private static uint s_nextId = 1;

    public uint Id { get; private set; }
    public ProcessTask? Owner { get; private set; }
    public bool TimedOut { get; protected set; }
    public bool CheckTimeout { get; protected set; }
    public long StartTick { get; private set; }
    public uint Timeout { get; private set; }
    public virtual bool IsRelayJob => false;

    // Takes an ID from the pool (refilled in steps of 500).
    public void AcquireId()
    {
        lock (s_idSync)
        {
            if (s_freeIds.Count == 0)
            {
                for (int i = 0; i < 500; ++i)
                    s_freeIds.Enqueue(s_nextId++);
            }
            Id = s_freeIds.Dequeue();
        }
    }

    // Returns the ID to the pool.
    public void ReleaseId()
    {
        if (Id == 0)
            return;
        lock (s_idSync)
            s_freeIds.Enqueue(Id);
        Id = 0;
    }

    // Sets the owner task and starts the clock (no timeout).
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

    // Releases the ID (the original also returned the job to its class pool).
    public virtual void ReturnToPool() => ReleaseId();
}

// Job run by the overlap process (0x6009). Every step returns true on success.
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
    // Owner side, after the answer: state StateDone and not timed out.
    public abstract bool OnComplete();
    // Owner side, after the answer, otherwise.
    public abstract bool OnFail();
}

// Initialisation of the local data after certification: Execute passes 0x200C to the server
// application on the overlap thread.
public sealed class OverlapJobInitializeLocalData : OverlapJobLocal
{
    public static OverlapJobInitializeLocalData Alloc()
    {
        OverlapJobInitializeLocalData job = new();
        job.AcquireId();
        return job;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        ServerApp.Current!.OnControlMsg(new Msg(ServerApp.ControlInitLocalData));
        return true;
    }

    public override bool OnComplete() => true;
    public override bool OnFail() => true;
}

// A message relayed to another server body, waiting for its 0xA008 answer.
public sealed class OverlapJobRelayMsg : OverlapJob
{
    public ushort TargetBody { get; private set; }  // body the message went to
    public ushort SourceBody { get; private set; }  // body the relay came from, 0 when it started here
    public uint SourceJobId { get; private set; }   // job ID of the relay at SourceBody
    public ushort Opcode { get; private set; }      // opcode of the relayed message
    public uint Context { get; private set; }       // passed back to the handler of the answer
    public override bool IsRelayJob => true;

    public static OverlapJobRelayMsg Alloc()
    {
        OverlapJobRelayMsg job = new();
        job.AcquireId();
        return job;
    }

    public void Setup(ProcessTask? owner, ushort wTargetBody, ushort wOpcode, ushort wSourceBody,
                      uint dwSourceJobId, uint dwContext)
    {
        Init(owner);
        TargetBody = wTargetBody;
        Opcode = wOpcode;
        SourceBody = wSourceBody;
        SourceJobId = dwSourceJobId;
        CheckTimeout = true;
        Context = dwContext;
    }
}

// The jobs a server process waits for, by ID.
public sealed class OverlapJobManager
{
    internal readonly object Sync = new();
    internal readonly SortedDictionary<uint, OverlapJob> Jobs = [];

    public ProcessTask? Owner { get; set; }

    public void Insert(OverlapJob job)
    {
        lock (Sync)
            Jobs.TryAdd(job.Id, job);
    }

    // Unregisters the job and returns it to its pool.
    public void RemoveAndRelease(OverlapJob job)
    {
        lock (Sync)
        {
            Jobs.Remove(job.Id);
            job.ReturnToPool();
        }
    }

    // Unregisters and returns the job, null if unknown.
    public OverlapJob? Remove(uint dwId)
    {
        lock (Sync)
            return Jobs.Remove(dwId, out OverlapJob? job) ? job : null;
    }

    public void ReleaseAll()
    {
        lock (Sync)
        {
            foreach (OverlapJob job in Jobs.Values)
                job.ReturnToPool();
            Jobs.Clear();
        }
    }
}
