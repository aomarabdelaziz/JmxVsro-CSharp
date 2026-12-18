using System.Runtime.CompilerServices;

namespace OpenVSRO.BSNet;

/// <summary><c>await ThreadPoolHop.Instance</c> continues on a thread-pool thread.</summary>
internal sealed class ThreadPoolHop : ICriticalNotifyCompletion
{
    public static readonly ThreadPoolHop Instance = new();

    public ThreadPoolHop GetAwaiter() => this;
    public bool IsCompleted => false;
    public void GetResult() { }

    public void OnCompleted(Action continuation) =>
        ThreadPool.QueueUserWorkItem(static c => ((Action)c!)(), continuation);

    public void UnsafeOnCompleted(Action continuation) =>
        ThreadPool.UnsafeQueueUserWorkItem(static c => ((Action)c!)(), continuation);
}
