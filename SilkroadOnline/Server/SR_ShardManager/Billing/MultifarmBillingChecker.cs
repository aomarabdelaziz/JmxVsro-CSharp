using JmxVsro.ServerCommon.Billing;

namespace JmxVsro.ShardManager.Billing;

/// <summary>
/// The task that watches the billing server of a multi-farm shard
/// (CMultifarmBillingServerActivatedChecker, MultifarmBillingChecker.cpp; task 0x01000010). It is
/// registered with the other tasks and started by InitGameWorld.
/// </summary>
public sealed class MultifarmBillingChecker(CgiCallForMultiFarmManager billing) : ServiceObject
{
    private readonly ManualResetEventSlim _stop = new();

    /// <summary>
    /// vf03 (0x41c720): asks the billing web every 60 s. A dead billing server stops the process
    /// on purpose (the original writes to address 0; here <see cref="Environment.FailFast(string)"/>).
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        if (task.IsStopping)
            return;
        for (;;)
        {
            if (!billing.CheckBillingServerState())
            {
                Log.Printf(LogFlags.FatalToFile, "BillingServer is Dead!!");
                Log.AppendFatalLine("BillingServer is Dead!!");
                Environment.FailFast("BillingServer is Dead!!");
                break;
            }
            _stop.Wait(60000);
            if (task.IsStopping)
                break;
        }
        Log.Printf(LogFlags.Fatal, "CMultifarmBillingServerActivatedChecker Thread Closed!");
    }

    /// <summary>Not in the original (its Sleep(60000) delays the stop): the wait ends at once.</summary>
    public override void SignalStop() => _stop.Set();
}
