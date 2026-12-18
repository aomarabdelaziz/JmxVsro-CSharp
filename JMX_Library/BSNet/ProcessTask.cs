namespace OpenVSRO.BSNet;

// Message queue of a task (CQueMT<CMsg*>): any thread pushes, the task's workers pop. Once
// stopped, pushes are refused and pops return false.
public sealed class MsgQueue
{
    private readonly Queue<Msg> _queue = new();
    private bool _stopped;

    public int Count
    {
        get { lock (_queue) return _queue.Count; }
    }

    public bool Push(Msg msg)
    {
        lock (_queue)
        {
            if (_stopped)
                return false;
            _queue.Enqueue(msg);
            Monitor.Pulse(_queue);
            return true;
        }
    }

    // Waits up to nTimeout ms (-1: forever) for a message. False when the queue is stopped
    // (or the wait timed out; msg is null then).
    public bool Pop(out Msg? msg, int nTimeout = Timeout.Infinite)
    {
        lock (_queue)
        {
            while (_queue.Count == 0)
            {
                if (_stopped || !Monitor.Wait(_queue, nTimeout))
                {
                    msg = null;
                    return false;
                }
            }
            msg = _queue.Dequeue();
            return true;
        }
    }

    public void Stop()
    {
        lock (_queue)
        {
            _stopped = true;
            _queue.Clear();
            Monitor.PulseAll(_queue);
        }
    }
}

// The job a task's threads run (CServiceObject).
public abstract class ServiceObject
{
    public ProcessTask? Owner { get; private set; }
    public object? Param { get; private set; }

    // Called once when the task is registered.
    public virtual bool Initialize(ProcessTask owner, object? param)
    {
        Owner = owner;
        Param = param;
        return true;
    }

    // The thread function of every worker of the task; returns when the task stops.
    public abstract void Run(ProcessTask task, int nIndex);

    // Asks Run to return (the task also stops its queue).
    public virtual void SignalStop()
    {
    }
}

// A task (CTask): an ID, a message queue and worker threads running the job.
public sealed class ProcessTask
{
    private readonly List<Thread> _threads = [];
    private volatile bool _stop;

    public ProcessTask(uint dwId, ServiceObject job)
    {
        Id = dwId;
        Job = job;
    }

    public uint Id { get; }
    public ServiceObject Job { get; }
    public MsgQueue Queue { get; } = new();
    public bool IsStopping => _stop;

    // StartThreads: nCount worker threads running Job.Run.
    public bool StartThreads(int nCount)
    {
        lock (_threads)
        {
            for (int i = 0; i < nCount; ++i)
            {
                int nIndex = _threads.Count + 1;
                Thread thread = new(() => Job.Run(this, nIndex))
                {
                    IsBackground = true,
                    Name = $"{Job.GetType().Name}#{nIndex}",
                };
                _threads.Add(thread);
                thread.Start();
            }
        }
        return true;
    }

    // Raises the stop flag, signals the job and stops the queue, then waits for the workers.
    public void Stop(int nWaitMs = 5000)
    {
        _stop = true;
        Job.SignalStop();
        Queue.Stop();
        Thread[] threads;
        lock (_threads)
            threads = [.. _threads];
        foreach (Thread thread in threads)
        {
            if (thread != Thread.CurrentThread)
                thread.Join(nWaitMs);
        }
    }
}
