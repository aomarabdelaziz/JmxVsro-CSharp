namespace OpenVSRO.ServerFramework;

/// <summary>
/// Opcodes of the messages every server module handles (the framework's handlers). Session
/// events (0x1001..0x1006) are in <see cref="OpenVSRO.BSNet.SessionEvent"/>.
/// </summary>
public static class FrameworkOpcodes
{
    /// <summary>{string module, BYTE not certified}: a server introduces itself.</summary>
    public const ushort ServerIntroduction = 0x2001;
    public const ushort ServerGoodbye = 0x2002;

    /// <summary>{string module, string public IP}: certification request.</summary>
    public const ushort CertificationReq = 0x6003;
    /// <summary>(massive) {BYTE result, architecture}: the certification answer.</summary>
    public const ushort CertificationAck = 0xA003;

    /// <summary>{DWORD file ID, DWORD offset}: request of a patch file.</summary>
    public const ushort FileReq = 0x6004;
    /// <summary>{BYTE result}: end of a file transfer, or its failure.</summary>
    public const ushort FileAck = 0xA004;

    /// <summary>(massive) body states and cord statuses.</summary>
    public const ushort ServerStatus = 0x2005;
    /// <summary>(massive) query of body states and cord statuses, answered with 0x2005.</summary>
    public const ushort ServerStatusQuery = 0x6005;
    public const ushort Unused6006 = 0x6006;
    public const ushort UnusedA006 = 0xA006;

    /// <summary>Internal: the 1 s tick of the process timers.</summary>
    public const ushort TimerTick = 0x2007;

    /// <summary>{DWORD relay ID, WORD target body, WORD opcode, data}: a message relayed to a body.</summary>
    public const ushort RelayReq = 0x6008;
    /// <summary>{BYTE result, DWORD relay ID, WORD opcode, data}: the answer of a relay.</summary>
    public const ushort RelayAck = 0xA008;

    /// <summary>Internal: a local overlap job for the overlap task.</summary>
    public const ushort OverlapJobReq = 0x6009;
    /// <summary>Internal: {DWORD job ID}, the overlap job is done.</summary>
    public const ushort OverlapJobAck = 0xA009;

    /// <summary>Header and parts of a massive message.</summary>
    public const ushort Massive = 0x600D;

    /// <summary>Internal: runs an action on the process's thread (never on the wire).</summary>
    public const ushort Invoke = 0x20F0;

    /// <summary>(relayed) alive check, answered with 0xA300 {1}.</summary>
    public const ushort PingReq = 0x6300;
    public const ushort PingAck = 0xA300;

    /// <summary>(relayed) {BYTE mode}: service mode change (1 running, 2 standby).</summary>
    public const ushort ModeChangeReq = 0x6303;
    public const ushort ModeChangeAck = 0xA303;

    /// <summary>{WORD shard, BYTE type, string name | WORD max user}: a shard was changed.</summary>
    public const ushort ShardChanged = 0x2311;

    /// <summary>Sets server state 7 (not in the 2007 framework).</summary>
    public const ushort SetState7 = 0x631D;

    /// <summary>Asks the GlobalManager for the patch file data (no payload).</summary>
    public const ushort PatchDataReq = 0x6306;
}

/// <summary>Results of a relay answer (0xA008).</summary>
public static class RelayResult
{
    public const byte Ok = 1;
    public const byte Failed = 2;
}

/// <summary>The server states of <see cref="ServerBody.State"/> the framework sets.</summary>
public static class ServerState
{
    public const int Down = 0;
    public const int Initializing = 2;
    public const int Certifying = 3;
    public const int Standby = 4;
    public const int Running = 5;
    public const int State7 = 7;
    public const int Stopped = 8;
}
