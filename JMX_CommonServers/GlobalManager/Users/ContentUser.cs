namespace OpenVSRO.GlobalManager.Users;

/// <summary>
/// The play time of a user: when the count was last restarted (Unix seconds, 0 = not counted)
/// and the seconds played that day before it.
/// </summary>
public struct PlayTimeCounter
{
    public int StartedAt;
    public ushort EarlierSeconds;

    /// <summary>Restarts the count now.</summary>
    public void RestartNow()
    {
        StartedAt = GmUtil.Now32();
        EarlierSeconds = 0;
    }

    public readonly bool IsCounting => StartedAt != 0;

    /// <summary>Seconds played: since the restart plus the earlier seconds.</summary>
    public readonly int TotalSeconds => GmUtil.Now32() - StartedAt + EarlierSeconds;
}

/// <summary>How a user's address is treated (IP type of the login answer).</summary>
public enum AddressKind : byte
{
    None = 0,
    /// <summary>A franchise (PC bang) address of SK_gamebang_ip.</summary>
    Franchise = 3,
    Other = 4,
}

/// <summary>A user logged in to the division through an AgentServer.</summary>
public sealed class ContentUser
{
    public uint IP { get; init; }               // client address, network order
    public uint JID { get; init; }
    public string ID { get; init; } = string.Empty;     // account name
    public byte ContentId { get; init; }
    public ushort ShardId { get; init; }
    public ushort AgentBodyId { get; init; }    // the AgentServer the user came through
    public string MAC { get; init; } = string.Empty;    // "XX-XX-XX-XX-XX-XX"
    public DateTime LoginTime { get; set; }     // local time of the registration
    public AddressKind AddressKind { get; set; }
    public PlayTimeCounter PlayTime;

    // The AgentServer session and relay of the user's last 0x6201 / 0x6900, answered later by
    // the billing server.
    public uint RequestSessionId { get; set; }
    public uint RequestRelayId { get; set; }

    // Billing data of the standard billing server (the names follow their use; the billing
    // protocol is not documented).
    public byte BillingKind { get; set; }
    public byte BillingState { get; set; }      // 1 login accepted, 2 billing info received
    public uint BillingValue { get; set; }
    public uint BillingExtra { get; set; }
    public uint BillingSinceTick { get; set; }  // Environment.TickCount of the billing info
}
