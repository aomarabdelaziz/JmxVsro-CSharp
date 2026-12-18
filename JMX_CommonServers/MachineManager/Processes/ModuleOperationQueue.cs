namespace OpenVSRO.MachineManager.Processes;

/// <summary>
/// Runs the start and stop operations one after the other on a worker thread.
/// </summary>
/// <remarks>
/// The original ran them on the main thread, which stopped all message handling while a module
/// shut down (up to twice the shutdown timeout). Here the main thread stays free, and the
/// operations still run in the order they were requested, so a stop and a start of the same
/// module cannot overlap. Requests from the GlobalManager and from the module window share the
/// queue.
/// </remarks>
public sealed class ModuleOperationQueue
{
    private readonly object _sync = new();
    private Task _tail = Task.CompletedTask;
    private int _pending;

    /// <summary>Operations queued or running.</summary>
    public int Pending => Volatile.Read(ref _pending);

    /// <summary>Queues the operation; the task completes with its result.</summary>
    public Task<T> Enqueue<T>(Func<T> operation)
    {
        Interlocked.Increment(ref _pending);
        lock (_sync)
        {
            Task<T> next = _tail.ContinueWith(
                _ =>
                {
                    try
                    {
                        return operation();
                    }
                    finally
                    {
                        Interlocked.Decrement(ref _pending);
                    }
                },
                CancellationToken.None,
                // A stop may wait for seconds: a dedicated thread, not a pool thread.
                TaskContinuationOptions.LongRunning,
                TaskScheduler.Default);
            _tail = next;
            return next;
        }
    }
}
