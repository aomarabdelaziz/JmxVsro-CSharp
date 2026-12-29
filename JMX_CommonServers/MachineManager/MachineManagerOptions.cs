using JmxVsro.ServerFramework;

namespace JmxVsro.MachineManager;

/// <summary>Settings of the MachineManager's own block in Server.cfg.</summary>
/// <param name="ShutdownTimeoutMs">
/// <c>ShutdownProcessTimeout</c>: milliseconds a stopped module may take to exit before it is
/// terminated, and again for the termination. <see cref="Timeout.Infinite"/> waits forever.
/// Without the key a module that takes the stop request gets <see cref="StopRequestTimeoutMs"/>.
/// </param>
public sealed record MachineManagerOptions(int ShutdownTimeoutMs)
{
    public const string ShutdownTimeoutKey = "ShutdownProcessTimeout";
    public const int DefaultShutdownTimeoutMs = 15000;

    /// <summary>
    /// The default for a module that was asked through its stop event: SR_ShardManager writes its data
    /// back first, which takes longer than the original's 15 s.
    /// </summary>
    public const int StopRequestTimeoutMs = 120000;

    public static readonly MachineManagerOptions Default = new(DefaultShutdownTimeoutMs);

    /// <summary>True when Server.cfg set the timeout.</summary>
    public bool ShutdownTimeoutConfigured { get; init; }

    public static MachineManagerOptions FromServerConfig() => Parse(ServerGlobals.FindExtraValue);

    /// <summary>
    /// Reads the options with the given lookup. The value is read like the original (C atol,
    /// stored unsigned): negative or above int.MaxValue means wait forever.
    /// </summary>
    public static MachineManagerOptions Parse(Func<string, string?> findValue)
    {
        string? text = findValue(ShutdownTimeoutKey);
        if (text is null)
            return Default;
        uint value = unchecked((uint)ServerConfig.Atol(text));
        int timeout = value > int.MaxValue ? Timeout.Infinite : (int)value;
        return new MachineManagerOptions(timeout) { ShutdownTimeoutConfigured = true };
    }
}
