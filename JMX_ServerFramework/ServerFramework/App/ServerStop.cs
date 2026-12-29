namespace JmxVsro.ServerFramework;

/// <summary>
/// The stop request of another process (not in the original): an event named after the process ID.
/// MachineManager sets it to end a server with or without a window; the name is the one of the C++
/// OpenVSRO, so the MachineManager of either side can stop the servers of the other.
/// </summary>
/// <remarks>Named events exist on Windows only; elsewhere nothing listens and a request fails.</remarks>
public static class ServerStop
{
    private static EventWaitHandle? s_event;
    private static RegisteredWaitHandle? s_wait;

    /// <summary>True once another process asked this one to stop (the module window closes itself then).</summary>
    public static bool WasRequested { get; private set; }

    private static string EventName(int nProcessId) => $"Global\\OpenVSRO.Stop.{(uint)nProcessId}";

    /// <summary>The event exists from now on; once it is set <see cref="ServerApp.PostQuit"/> runs.</summary>
    internal static void Listen()
    {
        try
        {
            s_event ??= new EventWaitHandle(false, EventResetMode.ManualReset, EventName(Environment.ProcessId));
        }
        catch (Exception e) when (e is PlatformNotSupportedException or UnauthorizedAccessException or IOException
                                      or WaitHandleCannotBeOpenedException)
        {
            return;
        }
        s_wait = ThreadPool.RegisterWaitForSingleObject(s_event, static (_, _) =>
        {
            WasRequested = true;
            Log.Notify("stop requested by another process");
            ServerApp.PostQuit();
        }, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>
    /// Stops listening. The event stays until the process ends, so that a second request still finds
    /// it and waits for the process instead of trying another way.
    /// </summary>
    internal static void EndListen()
    {
        s_wait?.Unregister(null);
        s_wait = null;
    }

    /// <summary>Asks a server process to stop; false when it does not listen (yet).</summary>
    public static bool Request(int nProcessId)
    {
        if (!OperatingSystem.IsWindows())
            return false;
        try
        {
            if (!EventWaitHandle.TryOpenExisting(EventName(nProcessId), out EventWaitHandle? handle))
                return false;
            using (handle)
                return handle.Set();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
