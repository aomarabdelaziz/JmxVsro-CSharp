using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;
using static JmxVsro.MachineManager.Interop.NativeMethods;

namespace JmxVsro.MachineManager.Processes;

/// <summary>Outcome of a (re)start request (0x6301).</summary>
public enum RestartResult
{
    Started,
    /// <summary>The path is too long, or the running instance could not be stopped.</summary>
    CannotPrepare,
    /// <summary>The program could not be started.</summary>
    StartFailed,
}

/// <summary>Outcome of a stop request (0x6302).</summary>
public enum StopResult
{
    Stopped,
    NotRunning,
    Failed,
}

/// <summary>
/// Starts and stops the server modules of this machine. A module is the program
/// <c>&lt;module folder&gt;\&lt;module name&gt;.exe</c>; it counts as running while its
/// single-instance semaphore (named after the module) exists. A MachineManager copy
/// (MachineManager_2.exe) uses the copies with its suffix (AgentServer_2.exe) where they exist.
/// </summary>
/// <remarks>
/// The methods block (stopping waits for the process to exit): call them from a worker, not from
/// the main process thread. See <see cref="ModuleOperationQueue"/>.
/// </remarks>
public sealed class ModuleProcessManager(string moduleFolder, MachineManagerOptions options)
{
    // MAX_PATH of the original, counted in ANSI bytes.
    private const int MaxPath = 260;

    // How often a module that does not take the stop request yet is asked again.
    private const int StopRetryMs = 250;

    public string ModuleFolder { get; } = moduleFolder;
    public MachineManagerOptions Options { get; } = options;

    /// <summary>
    /// The instance suffix of this MachineManager: "_2" for MachineManager_2.exe, "" for the
    /// plain one (see <see cref="ServerGlobals.InstanceName"/>).
    /// </summary>
    public string InstanceSuffix { get; init; } = SuffixOf(ServerGlobals.InstanceName, "MachineManager");

    /// <summary>The part of an instance name after the module name ("" when it is the module itself).</summary>
    public static string SuffixOf(string instance, string module) =>
        instance.Length > module.Length && instance.StartsWith(module, StringComparison.OrdinalIgnoreCase)
            ? instance[module.Length..]
            : string.Empty;

    /// <summary>
    /// The program that stands for the module on this machine: &lt;module&gt;&lt;suffix&gt; (e.g.
    /// AgentServer_2 for MachineManager_2) when that exe exists in the module folder, else the module.
    /// </summary>
    public string ResolveInstance(string module)
    {
        if (InstanceSuffix.Length == 0)
            return module;
        string instance = module + InstanceSuffix;
        return File.Exists(Path.Combine(ModuleFolder, instance + ".exe")) ? instance : module;
    }

    /// <summary>&lt;module folder&gt;\&lt;name&gt;.exe; null when it does not fit MAX_PATH (the original asserted).</summary>
    public string? GetExecutablePath(string module)
    {
        string path = ModuleFolder + "\\" + module + ".exe";
        return Ansi.Encoding.GetByteCount(path) < MaxPath ? path : null;
    }

    /// <summary>
    /// True when the module's single-instance semaphore exists: by its plain name (session
    /// namespace, the original's check) or in the global namespace, where the modules of the 2011
    /// framework and every C# module have theirs (not in the original, which could not stop those
    /// and started a second one). It is only opened, never created: the original created it for a
    /// moment, which could make a module that started at that moment think it already ran.
    /// </summary>
    public static bool IsRunning(string module) => SemaphoreExists(module) || SemaphoreExists("Global\\" + module);

    private static bool SemaphoreExists(string name)
    {
        try
        {
            if (!Semaphore.TryOpenExisting(name, out Semaphore? semaphore))
                return false;
            semaphore.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // It exists but belongs to another user.
            return true;
        }
        catch (Exception e) when (e is PlatformNotSupportedException or IOException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>0x6301: stops a running instance, then starts the module.</summary>
    public RestartResult Restart(string module, out string? path)
    {
        module = ResolveInstance(module);
        path = GetExecutablePath(module);
        if (path is null || (IsRunning(module) && !TryStop(module)))
            return RestartResult.CannotPrepare;
        return Start(path) ? RestartResult.Started : RestartResult.StartFailed;
    }

    /// <summary>0x6302: stops the module if it runs.</summary>
    public StopResult Stop(string module)
    {
        module = ResolveInstance(module);
        if (!IsRunning(module))
            return StopResult.NotRunning;
        return TryStop(module) ? StopResult.Stopped : StopResult.Failed;
    }

    /// <summary>
    /// Starts the program with the module folder as current directory, in a console of its own (a
    /// Ctrl+C in MachineManager's console does not stop it; no effect on a window program).
    /// </summary>
    public bool Start(string path)
    {
        StartupInfo startup = new() { Size = (uint)Marshal.SizeOf<StartupInfo>() };
        char[] commandLine = [.. path, '\0'];      // the function may write to it
        if (!CreateProcess(path, commandLine, 0, 0, false, CreateNewConsole, 0, ModuleFolder, startup, out ProcessInformation process))
            return false;
        // The module runs on its own: its handles are not kept.
        CloseHandle(process.Thread);
        CloseHandle(process.Process);
        return true;
    }

    /// <summary>
    /// Asks the running module to stop (<see cref="ServerStop.Request"/>, with or without a window)
    /// and waits for it. An original server knows only its window (class and title = module name):
    /// it gets WM_CLOSE. The process is terminated when it has not exited in time. True only once
    /// it has exited. (The original only posted WM_CLOSE: a server without a window never got it and
    /// was always terminated, MM-003 of the C++ OpenVSRO.)
    /// </summary>
    public bool TryStop(string module)
    {
        nint window = FindWindow(module, module);
        using Process? process = (window != 0 ? ProcessOfWindow(window) : null) ?? FindOtherProcess(module);
        if (process is null)
            return false;
        try
        {
            _ = process.SafeHandle;     // opened now: the ID stays this process's
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            if (HasExited(process))
                return true;
            Log.Warning($"cannot open server process : {module} (error {(e as Win32Exception)?.NativeErrorCode ?? 0})");
            return false;
        }

        bool asked = ServerStop.Request(process.Id);
        int timeout = asked && !Options.ShutdownTimeoutConfigured ? MachineManagerOptions.StopRequestTimeoutMs : Options.ShutdownTimeoutMs;
        if (!asked && window != 0)
        {
            PostMessage(window, WmClose, 0, 0);
            asked = true;
        }
        try
        {
            if (WaitForStop(process, asked, timeout))
                return true;
            process.Kill();
            Log.Warning($"terminate server process abnormaly : {module}");
            return process.WaitForExit(Options.ShutdownTimeoutMs);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // No access to the process, or it is gone without an exit we could see.
            return HasExited(process);
        }
    }

    // Waits for the exit. A server that is still starting cannot be asked yet: tried again until it can.
    private static bool WaitForStop(Process process, bool asked, int timeout)
    {
        long start = Environment.TickCount64;
        while (!asked)
        {
            if (process.WaitForExit(StopRetryMs))
                return true;
            asked = ServerStop.Request(process.Id);
            if (timeout != Timeout.Infinite && Environment.TickCount64 - start >= timeout)
                return false;
        }
        return process.WaitForExit(timeout);
    }

    /// <summary>
    /// The process IDs of the running programs, by exe name (any case), from one snapshot of the
    /// process list. This process is left out.
    /// </summary>
    public static Dictionary<string, int> SnapshotProcessIds()
    {
        Dictionary<string, int> ids = new(StringComparer.OrdinalIgnoreCase);
        int self = Environment.ProcessId;
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id != self && process.Id != 0)
                    ids.TryAdd(process.ProcessName, process.Id);
            }
        }
        return ids;
    }

    private static Process? ProcessOfWindow(nint window)
    {
        if (GetWindowThreadProcessId(window, out uint processId) == 0)
            return null;
        try
        {
            return Process.GetProcessById((int)processId);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // Another process whose exe is "<module>.exe" (any case).
    private static Process? FindOtherProcess(string module)
    {
        Process? found = null;
        int self = Environment.ProcessId;
        foreach (Process process in Process.GetProcessesByName(module))
        {
            if (found is null && process.Id != self && process.Id != 0)
                found = process;
            else
                process.Dispose();
        }
        return found;
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }
}
