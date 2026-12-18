namespace OpenVSRO.BSNet;

/// <summary>
/// The tasks of an engine by ID (CSystem::m_pTaskManager). The original kept one registry per
/// process; here each <see cref="NetEngine"/> owns its own, so two engines (a test client and a
/// server in one process) cannot see each other's tasks.
/// </summary>
public sealed class TaskRegistry
{
    private readonly Dictionary<uint, ProcessTask> _tasks = [];
    private readonly List<ProcessTask> _order = [];     // registration order, for StopAll

    public bool Add(uint dwId, ProcessTask task)
    {
        lock (_tasks)
        {
            if (!_tasks.TryAdd(dwId, task))
                return false;
            _order.Add(task);
            return true;
        }
    }

    public ProcessTask? Find(uint dwId)
    {
        lock (_tasks)
            return _tasks.GetValueOrDefault(dwId);
    }

    /// <summary>Stops and removes the task.</summary>
    public bool Remove(uint dwId)
    {
        ProcessTask? task;
        lock (_tasks)
        {
            if (!_tasks.Remove(dwId, out task))
                return false;
            _order.Remove(task);
        }
        task.Stop();
        return true;
    }

    /// <summary>ReleaseSubsystems: stops every task, the last registered first.</summary>
    public void StopAll()
    {
        ProcessTask[] tasks;
        lock (_tasks)
        {
            tasks = [.. _order];
            _tasks.Clear();
            _order.Clear();
        }
        for (int i = tasks.Length - 1; i >= 0; --i)
            tasks[i].Stop(1000);
    }
}

/// <summary>
/// Job of the engine's own I/O tasks (the proactors): the sockets run on the thread pool, so the
/// task only exists to be found by ID.
/// </summary>
internal sealed class ProactorJob : ServiceObject
{
    private readonly ManualResetEventSlim _stop = new();

    public override void Run(ProcessTask task, int nIndex) => _stop.Wait();

    public override void SignalStop() => _stop.Set();
}
