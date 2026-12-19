namespace OpenVSRO.ShardManager.Protocol;

/// <summary>
/// The result codes of the login and character lobby requests (0x6204, 0x7001, 0x7007;
/// ClientManager.h SHARD_RESULT_* / SHARD_ERR_* and the bare codes of the handlers).
/// </summary>
public static class ShardResults
{
    public const ushort Ok = 0x401;
    public const ushort InvalidName = 0x402;
    public const ushort InvalidCreateData = 0x403;
    public const ushort NoCreateData = 0x404;
    public const ushort TooManyChars = 0x405;
    public const ushort CreateFailed = 0x406;
    public const ushort NoUser = 0x407;
    /// <summary>The delete of an empty or injected name; SelectCharacter: no character / renamed.</summary>
    public const ushort SelectNoCharacter = 0x408;
    /// <summary>SelectCharacter: the region has no game server.</summary>
    public const ushort SelectNoServer = 0x409;
    /// <summary>SelectCharacter: the game server of the region is not set or not reachable.</summary>
    public const ushort SelectServer = 0x40A;
    public const ushort NoCharacter = 0x40B;
    /// <summary>CheckCharNameAvailable: not 3..12 characters.</summary>
    public const ushort NameLength = 0x40C;
    /// <summary>CheckCharNameAvailable: a space, an injection token or a filtered word.</summary>
    public const ushort NameNotAllowed = 0x40D;
    public const ushort Busy = 0x40E;
    public const ushort PrepareBody = 0x40F;
    /// <summary>CheckCharNameAvailable: the name is taken.</summary>
    public const ushort NameTaken = 0x410;
    public const ushort PrepareDuplicated = 0x411;
    public const ushort PrepareCreate = 0x412;
    public const ushort PrepareMaxUser = 0x414;
    /// <summary>Restore: no deleted character of that name.</summary>
    public const ushort NoDeletedChar = 0x419;
}
