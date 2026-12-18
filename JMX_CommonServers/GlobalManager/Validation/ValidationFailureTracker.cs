using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Validation;

/// <summary>The checks a GatewayServer reports failures of (0x6111).</summary>
public enum ValidationCheck : byte
{
    Login = 0,
    IBUV = 1,
    MOTP = 2,
}

/// <summary>
/// How a check is punished: after <see cref="Tolerance"/> failures the account is blocked for
/// <see cref="BlockTimeMinutes"/> with the guide and description texts.
/// </summary>
public sealed record ValidationPolicy(uint Tolerance, uint BlockTimeMinutes, string Guide, string Description)
{
    /// <summary>Tolerance 3, 10 minutes, the key names as texts.</summary>
    public static ValidationPolicy Default(string prefix, string description) =>
        new(3, 10, prefix + "PunishmentGuide", description) { KeyPrefix = prefix };

    /// <summary>The Server.cfg key prefix ("Login", "IBUV", "MOTP").</summary>
    public string KeyPrefix { get; init; } = string.Empty;

    /// <summary>The policy with the Server.cfg keys &lt;prefix&gt;FailureTolerance, FailureBlockTimeMin, PunishmentGuide, PunishmentDescription.</summary>
    public static ValidationPolicy Parse(ValidationPolicy defaults, Func<string, string?> find)
    {
        string prefix = defaults.KeyPrefix;
        return defaults with
        {
            Tolerance = find(prefix + "FailureTolerance") is { } t ? (uint)ServerConfig.Atol(t) : defaults.Tolerance,
            BlockTimeMinutes = find(prefix + "FailureBlockTimeMin") is { } b ? (uint)ServerConfig.Atol(b) : defaults.BlockTimeMinutes,
            Guide = find(prefix + "PunishmentGuide") ?? defaults.Guide,
            Description = find(prefix + "PunishmentDescription") ?? defaults.Description,
        };
    }
}

/// <summary>The outcome of a reported failure.</summary>
public readonly record struct ValidationFailureResult(bool Punished, uint Failures, uint Tolerance);

/// <summary>
/// Counts the failed validations of the accounts (login, IBUV and MOTP checks the GatewayServers
/// report). An account that fails a check as often as its tolerance is punished automatically and
/// its count starts again. A passed validation (0x6112) forgets the account; all counts are
/// forgotten when the day of the week changes.
/// </summary>
/// <remarks>Used by the main process thread only.</remarks>
public sealed class ValidationFailureTracker(IReadOnlyList<ValidationPolicy> policies, Func<string, ValidationPolicy, bool> punish)
{
    private readonly Dictionary<string, uint>[] _failures =
        [new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal)];
    private DayOfWeek _day = DateTime.Now.DayOfWeek;

    public IReadOnlyList<ValidationPolicy> Policies { get; } = policies;

    public static bool IsKnown(byte check) => check <= (byte)ValidationCheck.MOTP;

    /// <summary>
    /// 0x6111: counts a failure. The first failure is only counted; reaching the tolerance
    /// punishes the account and forgets its count.
    /// </summary>
    public ValidationFailureResult RecordFailure(string account, ValidationCheck check)
    {
        ValidationPolicy policy = Policies[(int)check];
        Dictionary<string, uint> failures = _failures[(int)check];
        if (!failures.TryGetValue(account, out uint previous))
        {
            failures[account] = 1;
            return new ValidationFailureResult(false, 1, policy.Tolerance);
        }

        uint count = previous + 1;
        if (count < policy.Tolerance)
        {
            failures[account] = count;
            return new ValidationFailureResult(false, count, policy.Tolerance);
        }
        punish(account, policy);
        failures.Remove(account);
        return new ValidationFailureResult(true, count, policy.Tolerance);
    }

    /// <summary>0x6112: the account passed; its failures of every check are forgotten.</summary>
    public void Forget(string account)
    {
        foreach (Dictionary<string, uint> failures in _failures)
            failures.Remove(account);
    }

    /// <summary>Timer: forgets every count when the day of the week has changed.</summary>
    public void CheckDayChange()
    {
        DayOfWeek today = DateTime.Now.DayOfWeek;
        if (today != _day)
        {
            foreach (Dictionary<string, uint> failures in _failures)
                failures.Clear();
            Log.Notify("UserValidationHistoryMgr processed Expire history!!");
        }
        _day = today;
    }
}
