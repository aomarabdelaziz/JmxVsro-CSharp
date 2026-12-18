using System.Net;
using System.Net.Sockets;
using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

/// <summary>Counters of <see cref="NetEngine.GetStatistics"/> (NETENGINE_STATISTICS, the parts that still exist).</summary>
public struct NetEngineStatistics
{
    public uint SessionUsed;
    public uint OpenFiles;
    public uint FileUsers;
    public ulong FileCacheLimit;
    public ulong FileCacheUsed;
    public uint AcceptCount;
}

/// <summary>
/// The network engine (CNetEngine / IBSNet): sessions over TCP streams with the SRO packet
/// security, a listener, outgoing connections kept alive by the maintainer, and file streaming.
/// One engine per process (g_pNetEngine, <see cref="Current"/>). The parts live in the partial
/// files <c>.Connections</c> (connect, listen, keep-alive) and <c>.Sessions</c> (operations on a
/// session by ID).
/// </summary>
public sealed partial class NetEngine
{
    private static volatile bool s_bShutdown;

    private readonly SessionTable _sessions;

    public NetEngine()
    {
        _sessions = new SessionTable(this);
        Current = this;
    }

    /// <summary>The process's engine (g_pNetEngine); null after <see cref="Shutdown"/>.</summary>
    public static NetEngine? Current { get; private set; }

    /// <summary>g_bNetEngineShutdown: sessions no longer post events or reset their sockets.</summary>
    public static bool IsShuttingDown => s_bShutdown;

    public NetEngineConfig Config { get; private set; } = new();
    public SessionTable Sessions => _sessions;

    /// <summary>The engine's tasks: its own I/O tasks and the server processes.</summary>
    public TaskRegistry Tasks { get; } = new();

    // ---------------------------------------------------------------------------------------
    // Setup

    public bool Initialize(NetEngineConfig config)
    {
        Config = config;
        if (config.Log != null)
            NetEngineLog.Receiver = config.Log;

        bool bServer = (config.Flags & NetEngineFlags.Server) != 0;
        if (bServer && !RegisterProactor(NetEngineTask.Listen, new ProactorJob(), null))
            return false;
        if (!RegisterProactor(NetEngineTask.IO, new ProactorJob(), null))
            return false;
        if (config.Maintainer.Flags != MaintainerConfig.JobFlags.None
            && !RegisterProactor(NetEngineTask.Maintainer, new Maintainer(this), config.Maintainer))
        {
            return false;
        }

        uint dwSlots = bServer && (config.Flags & NetEngineFlags.Large) != 0 ? 5000u : 50u;
        if (!_sessions.Initialize(dwSlots))
            return false;

        ulong qwAvailableHalf = (ulong)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2;
        return FileSystem.Instance.Initialize(Math.Min(config.FileCacheLimit, qwAvailableHalf));
    }

    public void Shutdown()
    {
        if (Current != this)
            return;
        s_bShutdown = true;
        StopListening();
        _sessions.DisconnectAll();
        Tasks.StopAll();
        _sessions.CloseAll();
        Current = null;
    }

    /// <summary>Registers a task with the job; the workers start with <see cref="StartProactorWorkers"/>.</summary>
    public bool RegisterProactor(uint dwId, ServiceObject job, object? param)
    {
        ProcessTask task = new(dwId, job);
        if (!job.Initialize(task, param))
            return false;
        return Tasks.Add(dwId, task);
    }

    /// <summary>Starts <paramref name="nCount"/> workers (0 or less: two per processor).</summary>
    public bool StartProactorWorkers(uint dwId, int nCount)
    {
        ProcessTask? task = Tasks.Find(dwId);
        if (task == null)
            return false;
        if (nCount <= 0)
            nCount = 2 * Environment.ProcessorCount;
        return task.StartThreads(nCount);
    }

    public ProcessTask? GetProactor(uint dwId) => Tasks.Find(dwId);

    public bool UnregisterProactor(uint dwId) => Tasks.Remove(dwId);

    public void SetSecurityMode(SecurityMode mode) => Config.SecurityMode = mode;

    public static void PrintVersion() => NetEngineLog.Write(LogFlags.Notify, "netengine(ver 1.54)");

    /// <summary>ResolveHostIPv4: null/empty is "any"; dotted quads or a host name; null when unresolved.</summary>
    public static IPAddress? ResolveHostIPv4(string? host)
    {
        if (string.IsNullOrEmpty(host))
            return IPAddress.Any;
        if (IPAddress.TryParse(host, out IPAddress? address) && address.AddressFamily == AddressFamily.InterNetwork)
            return address;
        try
        {
            return Array.Find(Dns.GetHostAddresses(host), a => a.AddressFamily == AddressFamily.InterNetwork);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public NetEngineStatistics GetStatistics()
    {
        FileSystem fs = FileSystem.Instance;
        return new NetEngineStatistics
        {
            SessionUsed = (uint)_sessions.Count,
            OpenFiles = (uint)fs.OpenFileCount,
            FileCacheLimit = fs.CacheLimit,
            FileCacheUsed = fs.CacheUsed,
            AcceptCount = (uint)Config.AcceptCount,
        };
    }

    public void CloseAllFiles() => FileSystem.Instance.Cleanup();
}
