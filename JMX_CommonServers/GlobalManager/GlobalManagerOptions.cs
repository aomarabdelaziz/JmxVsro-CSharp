using OpenVSRO.GlobalManager.Validation;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

/// <summary>
/// Settings of the GlobalManager's own block in Server.cfg (besides the framework's keys).
/// </summary>
public sealed record GlobalManagerOptions
{
    /// <summary><c>MaxUserForNonePCBangIP</c>: users per client address outside the franchise addresses; null for no limit.</summary>
    public int? MaxUsersPerAddress { get; init; }

    /// <summary><c>AccountDBConfig</c>: ODBC connection of the account DB; null uses the division DB.</summary>
    public string? AccountDbConnection { get; init; }

    /// <summary><c>SilkDBConfig</c>: ODBC connection of the silk DB; null uses the account DB.</summary>
    public string? SilkDbConnection { get; init; }

    /// <summary><c>AutomatedPunisher</c>: the punisher name of the automated punishments.</summary>
    public string AutomatedPunisher { get; init; } = "AutomatedPunisher";

    /// <summary>The policies of the login, IBUV and MOTP checks, indexed by <see cref="ValidationCheck"/>.</summary>
    public IReadOnlyList<ValidationPolicy> ValidationPolicies { get; init; } = DefaultPolicies;

    private static readonly ValidationPolicy[] DefaultPolicies =
    [
        ValidationPolicy.Default("Login", "LoginPunishmentDescription"),
        ValidationPolicy.Default("IBUV", "IBUVPunishmentDescription"),
        // The default description is spelled like this in the original.
        ValidationPolicy.Default("MOTP", "MOTPPunishmenDescription"),
    ];

    public static GlobalManagerOptions FromServerConfig() => Parse(ServerGlobals.FindExtraValue);

    public static GlobalManagerOptions Parse(Func<string, string?> find) => new()
    {
        MaxUsersPerAddress = find("MaxUserForNonePCBangIP") is { } max ? ServerConfig.Atol(max) : null,
        AccountDbConnection = find("AccountDBConfig"),
        SilkDbConnection = find("SilkDBConfig"),
        AutomatedPunisher = find("AutomatedPunisher") ?? "AutomatedPunisher",
        ValidationPolicies = [.. DefaultPolicies.Select(p => ValidationPolicy.Parse(p, find))],
    };
}
