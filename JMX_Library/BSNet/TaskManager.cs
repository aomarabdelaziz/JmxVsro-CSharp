namespace OpenVSRO.BSNet;

// The process-wide task registry (CSystem::m_pTaskManager): tasks by ID.
public static class TaskManager
{
    private static readonly Dictionary<uint, ProcessTask> s_tasks = [];

    public static bool Add(uint dwId, ProcessTask task)
    {
        lock (s_tasks)
            return s_tasks.TryAdd(dwId, task);
    }

    public static ProcessTask? Find(uint dwId)
    {
        lock (s_tasks)
            return s_tasks.GetValueOrDefault(dwId);
    }

    // Stops and removes the task.
    public static bool Remove(uint dwId)
    {
        ProcessTask? task;
        lock (s_tasks)
        {
            if (!s_tasks.Remove(dwId, out task))
                return false;
        }
        task.Stop();
        return true;
    }

    // ReleaseSubsystems: stops every task (in reverse order of registration).
    public static void StopAll()
    {
        ProcessTask[] tasks;
        lock (s_tasks)
        {
            tasks = [.. s_tasks.Values];
            s_tasks.Clear();
        }
        for (int i = tasks.Length - 1; i >= 0; --i)
            tasks[i].Stop(1000);
    }
}

// Job of the engine's own I/O tasks (the proactors): the sockets run on the thread pool, so the
// task only exists to be found by ID.
internal sealed class ProactorJob : ServiceObject
{
    private readonly ManualResetEventSlim _stop = new();

    public override void Run(ProcessTask task, int nIndex) => _stop.Wait();

    public override void SignalStop() => _stop.Set();
}
