using JmxVsro.ServerFramework;
using JmxVsro.BSNet;
using JmxVsro.MachineManager;
using JmxVsro.MachineManager.Performance;
using JmxVsro.MachineManager.Processes;
using JmxVsro.MachineManager.Protocol;

namespace JmxVsro.Tests;

internal static class MachineManagerTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    // The single-instance check, the module path, the options and the process snapshot.
    public static void ProcessesAndOptions()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string name = "JmxVsro_Test_" + Environment.ProcessId;
        Check(!ModuleProcessManager.IsRunning(name), "no semaphore yet");
        using (Semaphore semaphore = new(0, 1, name))
            Check(ModuleProcessManager.IsRunning(name), "semaphore found");
        Check(!ModuleProcessManager.IsRunning(name), "the check did not leave a semaphore behind");
        using (Semaphore semaphore = new(0, 1, "Global\\" + name))
            Check(ModuleProcessManager.IsRunning(name), "global semaphore found");

        // The stop event of a server process.
        string stopEvent = "Global\\OpenVSRO.Stop." + Environment.ProcessId;
        Check(!ServerStop.Request(Environment.ProcessId), "a process that does not listen");
        using (EventWaitHandle stop = new(false, EventResetMode.ManualReset, stopEvent))
            Check(ServerStop.Request(Environment.ProcessId) && stop.WaitOne(0), "the stop event is set");

        ModuleProcessManager processes = new("C:\\Servers", MachineManagerOptions.Default);
        Check(processes.GetExecutablePath("AgentServer") == "C:\\Servers\\AgentServer.exe", "module exe path");
        Check(processes.GetExecutablePath(new string('x', 300)) is null, "path longer than MAX_PATH");
        Check(processes.Stop(name) == StopResult.NotRunning, "stopping a module that does not run");

        static MachineManagerOptions Parse(string? value) =>
            MachineManagerOptions.Parse(key => key == MachineManagerOptions.ShutdownTimeoutKey ? value : null);
        Check(Parse(null) is { ShutdownTimeoutMs: 15000, ShutdownTimeoutConfigured: false }, "default timeout");
        Check(Parse("3000") is { ShutdownTimeoutMs: 3000, ShutdownTimeoutConfigured: true }, "timeout 3000");
        Check(Parse("-1").ShutdownTimeoutMs == Timeout.Infinite, "-1 waits forever");

        Dictionary<string, int> ids = ModuleProcessManager.SnapshotProcessIds();
        Check(ids.Count > 0 && !ids.ContainsValue(Environment.ProcessId), "process snapshot without this process");
    }

    public static void AnswersAndOperationOrder()
    {
        Msg ok = MachineMessages.CreateStartAck(null);
        Check(ok.Opcode == 0xA301 && ok.ReadByte() == 1 && ok.UnreadSize == 0, "0xA301 {1}");
        Msg failed = MachineMessages.CreateStopAck(ProcessError.NotCertified);
        Check(failed.Opcode == 0xA302 && failed.ReadByte() == 2 && failed.ReadByte() == 3, "0xA302 {2, 3}");

        Msg perf = MachineMessages.CreatePerformanceAck(new MachineCounters(new(10, 1, 20, 5), new(100, 50, 150, 75)));
        Check(perf.Opcode == 0xA304 && perf.ReadByte() == 1, "0xA304 {1, ...}");
        int[] values = [.. Enumerable.Range(0, 8).Select(_ => perf.ReadInt32())];
        Check(values.SequenceEqual([10, 1, 20, 5, 100, 50, 150, 75]) && perf.UnreadSize == 0, "processor, then committed bytes");

        // Operations run one at a time, in the order they were queued.
        ModuleOperationQueue queue = new();
        List<int> order = [];
        int running = 0, overlap = 0;
        Task<int>[] tasks = [.. Enumerable.Range(0, 5).Select(i => queue.Enqueue(() =>
        {
            if (Interlocked.Increment(ref running) > 1)
                Interlocked.Increment(ref overlap);
            Thread.Sleep(20);
            lock (order)
                order.Add(i);
            Interlocked.Decrement(ref running);
            return i;
        }))];
        Check(Task.WaitAll(tasks, TimeSpan.FromSeconds(10)), "operations finished");
        Check(overlap == 0 && order.SequenceEqual([0, 1, 2, 3, 4]), "in order, never two at once");
        Check(queue.Pending == 0, "nothing pending");
    }

    // PDH (English counter names, so on every Windows language).
    public static void PerformanceCounters()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using PerformanceSampler sampler = new();
        Check(sampler.Current == MachineCounters.Empty, "zeros before the query is open");
        Check(sampler.Open(), "PDH query opened");
        for (int i = 0; i < 4; ++i)
        {
            sampler.Collect();
            Thread.Sleep(250);
        }
        MachineCounters counters = sampler.Collect();
        Console.WriteLine($"       processor {counters.Processor}");
        Console.WriteLine($"       committed bytes {counters.CommittedBytes}");
        Check(counters.CommittedBytes.Value != 0, "committed bytes counter registered");
        Check(counters.Processor.Min <= counters.Processor.Max, "processor statistics");
    }
}
