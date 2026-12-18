using OpenVSRO.ServerFramework;

namespace OpenVSRO.DownloadServer;

/// <summary>
/// Settings of the DownloadServer's own block in Server.cfg.
/// </summary>
/// <param name="ConfiguredUserLimit">
/// The value of <c>USER_LIMIT</c> as the original read it (C <c>atol</c>), or null without the line.
/// </param>
public sealed record DownloadServerOptions(int? ConfiguredUserLimit)
{
    public const string UserLimitKey = "USER_LIMIT";

    /// <summary>
    /// The most client sessions at a time, or null for no limit. "-1" means no limit, as in the
    /// original (it stored the value as an unsigned number and compared it with 0xFFFFFFFF).
    /// </summary>
    public uint? UserLimit =>
        ConfiguredUserLimit is int value && unchecked((uint)value) != uint.MaxValue
            ? unchecked((uint)value)
            : null;

    /// <summary>Reads the options from the parsed Server.cfg.</summary>
    public static DownloadServerOptions FromServerConfig() => Parse(ServerGlobals.FindExtraValue);

    /// <summary>Reads the options with the given lookup of the module block's extra keys.</summary>
    public static DownloadServerOptions Parse(Func<string, string?> findValue)
    {
        string? userLimit = findValue(UserLimitKey);
        return new DownloadServerOptions(userLimit is null ? null : ServerConfig.Atol(userLimit));
    }
}
