using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

// Bits of NetEngineConfig.Flags (BSNET_FLAG_*).
[Flags]
public enum NetEngineFlags : uint
{
    None = 0,
    Server = 0x01,      // listener (Listen works only then)
    Large = 0x10,       // server: 5000 session slots instead of 50
}

// Task IDs registered by the engine. Sessions only accept task IDs with one of the bits
// 0x11000000.
public static class NetEngineTask
{
    public const uint Listen = 0x10000001;
    public const uint IO = 0x10000002;
    public const uint Maintainer = 0x10000003;
    public const uint Mask = 0x11000000;
}

// One periodic job of the maintainer: period in milliseconds and its parameter.
public struct MaintainerJob
{
    public uint Period;
    public uint Param;
}

// Configuration of the maintainer (MAINTAINER_CONFIG).
public sealed class MaintainerConfig
{
    [Flags]
    public enum JobFlags : uint
    {
        None = 0,
        ReapSessions = 0x01,    // Jobs[0]: reap sessions idle for more than Jobs[0].Param ms
        KeepAlive = 0x04,       // Jobs[2]: reconnect the keep-alive targets
    }

    public uint WaitTimeout = 1000;     // worker wait in milliseconds (the tick granularity)
    public JobFlags Flags;
    public MaintainerJob[] Jobs =
    [
        new() { Period = 60000, Param = 60000 },
        new() { Period = uint.MaxValue, Param = 0 },
        new() { Period = uint.MaxValue, Param = 0 },
    ];
}

// Per stream role settings (NETENGINE_SOCKET_CONFIG), indexed by the socket role
// (0 accepted, 1 connected).
public sealed class SocketConfig
{
    public int SendQueueLimit = -1;     // -1: unlimited
    public uint SessionTaskId;          // task that receives the sessions' messages and events
    public uint SendMode = 1;           // 0: one send per message, 1: queued and coalesced
}

// The parameters of NetEngine.Initialize (BSNET_INIT_PARAM).
public sealed class NetEngineConfig
{
    public SecurityMode SecurityMode = SecurityMode.Basic;
    public NetEngineFlags Flags;
    public int AcceptCount;                 // pending accepts / listen backlog
    public uint MaxConnectTime = 60;        // seconds; uint.MaxValue disables the check
    public ulong FileCacheLimit;            // at most half the available physical memory
    public FileKind SendFileKind = FileKind.Legacy;     // used when SendFile gets no kind
    public FileKind RecvFileKind = FileKind.Legacy;     // used when BeginSessionFileTransfer gets none
    public NetEngineLogHandler? Log;
    public MaintainerConfig Maintainer = new();
    public SocketConfig[] Sockets = [new(), new()];
    // BSDebug flag words of the engine (kept for parity, not used).
    public uint DebugFlagsDebuggerPresent;
    public uint DebugFlagsStandAlone;
    // Log flags of "NERR_PEER_DOESNT_RESPONSE" (0x2000001 in the 2011 framework, AgentServer
    // 0x464ef0).
    public uint PeerNotRespondingLogFlags = LogFlags.Warning;

    /// <summary>
    /// The local address of the listener and of every outgoing connection that names no bind
    /// address of its own (null: any address, the system chooses). Lets several instances of a
    /// module run on one machine with an address each, as ForceBindIP did for the originals.
    /// </summary>
    public string? DefaultBindIP;
}
