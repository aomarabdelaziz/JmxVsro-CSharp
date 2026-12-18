namespace OpenVSRO.GlobalManager;

/// <summary>Opcodes the GlobalManager core handles or sends (the SMC opcodes are in the service manager).</summary>
public static class GlobalOpcodes
{
    // Logins of the AgentServers and GatewayServers
    public const ushort UserCheckReq = 0x6200;          // {IP, JID, BYTE}: may the user log in?
    public const ushort UserCheckAck = 0xA200;
    public const ushort UserLoginReq = 0x6201;          // the user logged in
    public const ushort UserLoginAck = 0xA201;
    public const ushort UserLogoutReq = 0x6202;         // massive {WORD count, JIDs}
    public const ushort UserLogoutAck = 0xA202;
    public const ushort ShardUserCounts = 0x6105;       // to the GatewayServers, every second
    public const ushort ValidationFailedReq = 0x6111;   // {account, BYTE check}
    public const ushort ValidationFailedAck = 0xA111;
    public const ushort ValidationPassedReq = 0x6112;   // {account}
    public const ushort ValidationPassedAck = 0xA112;
    public const ushort PlayTimeRestart = 0x2320;       // {JID}

    // Shards
    public const ushort CheckCharNameReq = 0x620B;
    public const ushort CheckCharNameAck = 0xA20B;
    public const ushort ShardUsersReq = 0x620C;         // massive: the users of a shard after a restart
    public const ushort ShardUsersAck = 0xA20C;
    public const ushort CharCreateReq = 0x620E;
    public const ushort CharCreateAck = 0xA20E;
    public const ushort CharDeleteReq = 0x620F;
    public const ushort CharDeleteAck = 0xA20F;
    public const ushort CharRenameReq = 0x6210;
    public const ushort CharRenameAck = 0xA210;
    public const ushort PunishmentReq = 0x6318;         // {JID}: the active punishments
    public const ushort PunishmentAck = 0xA318;
    public const ushort PlayTimeReset = 0x231F;         // to every shard manager at midnight
    public const ushort BroadcastToShards = 0x2327;     // {WORD opcode, data}

    // Module versions and the division
    public const ushort ModuleVersionReq = 0x6306;
    public const ushort DivisionNotify = 0x631C;        // {division} to the parent at start

    // Billing
    public const ushort BillingInfoReq = 0x6900;        // {JID}
    public const ushort BillingInfoAck = 0xA900;
    public const ushort BillingEventReq = 0x6904;       // {DWORD, DWORD, DWORD}
    public const ushort BillingEventAck = 0xA904;
    public const ushort BillingEndedAck = 0xA905;       // {BYTE result, JID}

    // Silk history (worked off by the slave task)
    public const ushort SlaveJob = 0x6319;
    public const ushort SlaveJobAck = 0xA319;
    public const ushort SilkHistoryReq = 0x631A;        // {DWORD, WORD body, 14 bytes}
    public const ushort SilkHistoryAck = 0xA31A;
    public const ushort SilkHistoryParam = 0xA31C;      // {string}
    public const ushort SilkSummary = 0x231B;           // to the parent every 5 minutes

    // Answers that need no handling
    public static readonly ushort[] Ignored = [0xAA00, 0x6901];
    public static readonly ushort[] Skipped = [0xA902, 0xA903, 0xA317];
}
