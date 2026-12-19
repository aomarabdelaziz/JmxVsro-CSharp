namespace OpenVSRO.ShardManager.Protocol;

/// <summary>
/// The opcodes of the shard manager's main process (MainProcess.h, the handler table
/// g_aMainProcessHandler and the messages it sends).
/// </summary>
public static class ShardOpcodes
{
    // ---- agent server ------------------------------------------------------------------------
    /// <summary>Relayed from the agent: the login data of a user.</summary>
    public const ushort PrepareUserReq = 0x6204;
    /// <summary>{1} (after 0xA318) or {2, BYTE error}.</summary>
    public const ushort PrepareUserAck = 0xA204;
    /// <summary>{DWORD JID}: the user left the agent.</summary>
    public const ushort UserLogoutReq = 0x6205;
    public const ushort UserLogoutAck = 0xA205;
    /// <summary>To the agent: {DWORD client session, DWORD JID, WORD game server body}.</summary>
    public const ushort SwitchSessionReq = 0x6207;
    public const ushort SwitchSessionAck = 0xA207;
    /// <summary>To the agent: {WORD count, DWORD client sessions} closes the clients.</summary>
    public const ushort AgentKick = 0x2206;
    /// <summary>To the agent: {DWORD client session, WORD opcode, data} for the client.</summary>
    public const ushort RelayToClient = 0x2209;

    // ---- GlobalManager -----------------------------------------------------------------------
    public const ushort CheckCharNameAck = 0xA20B;
    /// <summary>Massive to the GlobalManager: the users of the shard after its restart.</summary>
    public const ushort ShardUsersReq = 0x620C;
    public const ushort ShardUsersAck = 0xA20C;
    /// <summary>{WORD shard, DWORD JID, string name}.</summary>
    public const ushort CharCreateReq = 0x620E;
    public const ushort CharCreateAck = 0xA20E;
    /// <summary>{WORD shard, DWORD JID, string name}.</summary>
    public const ushort CharDeleteReq = 0x620F;
    public const ushort CharDeleteAck = 0xA20F;
    /// <summary>{WORD shard, DWORD JID, string new name, string old name}.</summary>
    public const ushort CharRenameReq = 0x6210;
    public const ushort CharRenameAck = 0xA210;
    /// <summary>The GM command log (0x7808 / 0x302C) for the GlobalManager.</summary>
    public const ushort GMCommandLogReq = 0x6313;
    public const ushort GMCommandLogAck = 0xA313;
    /// <summary>Of the GlobalManager: {BYTE type, DWORD JID, BYTE slot, [16 bytes]}.</summary>
    public const ushort PunishmentNotify = 0x6317;
    public const ushort PunishmentNotifyAck = 0xA317;
    /// <summary>{DWORD JID}: the punishments of a user that logs in.</summary>
    public const ushort UserInfoReq = 0x6318;
    public const ushort UserInfoAck = 0xA318;
    /// <summary>Silk history request of the one-by-one processor.</summary>
    public const ushort SilkHistoryReq = 0x631A;
    public const ushort SilkHistoryAck = 0xA31A;
    /// <summary>Of the GlobalManager: {WORD seconds since midnight}.</summary>
    public const ushort PlayTimeReset = 0x231F;
    /// <summary>To the GlobalManager: {DWORD JID}.</summary>
    public const ushort StartPlayTimeNotify = 0x2320;
    /// <summary>To the GlobalManager: {WORD opcode, data} for every shard.</summary>
    public const ushort RelayToGlobal = 0x2327;
    /// <summary>Billing start {DWORD JID}.</summary>
    public const ushort BillingStartReq = 0x6900;
    public const ushort BillingStartAck = 0xA900;
    public const ushort BillingNotify = 0x6903;
    public const ushort BillingNotifyAck = 0xA903;
    public const ushort BillingUserDataReq = 0x6904;
    public const ushort BillingUserDataAck = 0xA904;
    public const ushort BillingEventNotify = 0x6A00;
    public const ushort BillingEventAck = 0xAA00;

    // ---- client (through the agent, trailing DWORD JID) --------------------------------------
    /// <summary>{string name}.</summary>
    public const ushort SelectCharReq = 0x7001;
    /// <summary>{2, WORD error}.</summary>
    public const ushort SelectCharAck = 0xB001;
    /// <summary>{BYTE action (1 create .. 5 restore), ...}.</summary>
    public const ushort CharLobbyReq = 0x7007;
    /// <summary>{BYTE action, 1 | 2 WORD error}.</summary>
    public const ushort CharLobbyAck = 0xB007;
    /// <summary>The shard integration renames {BYTE type, ...}.</summary>
    public const ushort RenameReq = 0x7450;
    public const ushort RenameAck = 0xB450;
    /// <summary>{2} to the mentor when the partner is not online.</summary>
    public const ushort MentorExpBuffAck = 0xB483;

    // ---- game server -------------------------------------------------------------------------
    /// <summary>To the game server: {BYTE mode, login info, extra, [party, match entry]}.</summary>
    public const ushort EnterGameReq = 0x7802;
    /// <summary>{DWORD JID, BYTE result, [BYTE error]}.</summary>
    public const ushort PrepareUserGsAck = 0xB002;
    /// <summary>{DWORD JID, BYTE result, [BYTE error] | BYTE play time}.</summary>
    public const ushort EnterGameAck = 0xB003;
    /// <summary>{DWORD JID, BYTE migration type, [context]}.</summary>
    public const ushort LogoutGsReq = 0x7005;
    public const ushort LogoutGsAck = 0xB004;
    /// <summary>To the game server: {DWORD JID, WORD play time}.</summary>
    public const ushort SwitchSessionGs = 0x7803;
    /// <summary>To the game server: {DWORD JID}.</summary>
    public const ushort LogoutUserGs = 0x7804;
    /// <summary>{WORD inner opcode, data} of a game server for the others or a user.</summary>
    public const ushort GameServerRelay = 0x7808;
    /// <summary>To the game server: {DWORD session, DWORD GM, WORD command, ...}.</summary>
    public const ushort GMCommandReq = 0x780B;
    public const ushort GMCommandAck = 0xB80B;
    /// <summary>{WORD inner opcode, data} to the game servers for their clients.</summary>
    public const ushort RelayToClients = 0xB808;
    /// <summary>To the game servers: the weather {BYTE count, (DWORD ID, BYTE weather, BYTE amount)}.</summary>
    public const ushort Weather = 0x3809;
    /// <summary>To the shard maintainer: {WORD type, ...}; its answers too.</summary>
    public const ushort DeletedChar = 0x380E;
    /// <summary>To the game servers: the local time {six WORDs}.</summary>
    public const ushort ShardTime = 0x3C03;
    /// <summary>To the game server: {DWORD JID, BYTE 1 set | 2 lift, BYTE slot, [16 bytes]}.</summary>
    public const ushort Punishment = 0x3C04;
    /// <summary>The shard information (ShardInfo) to every game server.</summary>
    public const ushort ShardInfo = 0x3C06;
    /// <summary>To the game servers: {DWORD JID, WORD play time}.</summary>
    public const ushort PlayTime = 0x3122;
    /// <summary>{DWORD JID, WORD opcode, ...}: a request that needs other users (transaction).</summary>
    public const ushort AuthorizeReq = 0x7C00;
    /// <summary>{DWORD job ID, DWORD JID, WORD opcode, ...}: the answer of a user to a transaction.</summary>
    public const ushort AuthorizeAck = 0xBC00;
    /// <summary>{DWORD JID, WORD opcode, WORD error}.</summary>
    public const ushort AuthorizeFailed = 0x3C01;
    public const ushort MentorExpBuffReq = 0x7C84;
    public const ushort MentorExpBuff = 0x7C85;
    public const ushort MentorExpBuffIgnored = 0xBC85;
    /// <summary>To the game servers: {DWORD 0, DWORD command, DWORD count, JIDs}.</summary>
    public const ushort SuspectedUser = 0x3CC3;
    /// <summary>To the game servers: {string code name, WORD region, three floats}.</summary>
    public const ushort UniqueSpawn = 0x34BB;
    public const ushort SiegeIntroduction = 0x3542;
    public const ushort CallUserResult = 0x3833;
    public const ushort CallUserResultAlt = 0x7832;
    public const ushort RelayGameServers = 0x3167;
    public const ushort SilkHistoryGsReq = 0x711B;
    public const ushort SilkHistoryGsAck = 0xB11B;
    public const ushort SilkHistoryGsResult = 0xB11C;
    public const ushort RelaySmToGs = 0x3D02;
    public const ushort OpenMarketSoldNotice = 0x3510;
    public const ushort TempleScheduleReq = 0x7CDC;
    public const ushort TempleScheduleAck = 0xBCDC;
    public const ushort TempleWorldReq = 0x7CE6;
    public const ushort TempleWorldAck = 0xBCE6;
    public const ushort TempleCount = 0x74DB;
    /// <summary>To the game servers (MSG_SHARD_SERVER_EVENT): {BYTE subtype (ServerEventMessageTypes), ...}.</summary>
    public const ushort ServerEvent = 0x34F2;
    /// <summary>To the game servers (MSG_SHARD_SCHEDULE_NOTIFY): the schedule head (ScheduleMessages.WriteHead), then the job's fields.</summary>
    public const ushort ScheduleNotify = 0x34FE;

    // ---- forwarded to the subsystems --------------------------------------------------------
    public const ushort PartyRequest = 0x7866;
    public const ushort PartyNotify = 0x3864;
    public const ushort GuildRequest = 0x78F7;
    public const ushort GuildNotify = 0x78FE;
    public const ushort MessengerRequest = 0x7B06;
    public const ushort VoteBallot = 0x7908;
    public const ushort GameWorldList = 0x7C10;
    public const ushort GameWorldOpen = 0x7C14;
    public const ushort GameWorldClose = 0x7C16;
    public const ushort TrainingCampReq = 0x7C80;
    public const ushort TrainingCampReq2 = 0x7C81;
    public const ushort SiegeNotify = 0x385F;
    public const ushort FlagWorldReq = 0x74B0;
    public const ushort FlagWorldLevels = 0xB4B7;
    public const ushort BattleArenaReq = 0x74D0;
    public const ushort BattleArenaCheckAck = 0xB4D1;
    public const ushort ServerEventDetecting = 0x3CF1;

    // ---- game worlds -------------------------------------------------------------------------
    public const ushort GameWorldState = 0x3C15;
    public const ushort GameWorldRemainTime = 0x3CE8;
    public const ushort GameWorldListAck = 0xBC10;
    public const ushort GameWorldOpenAck = 0xBC14;

    // ---- SMC (admin queries, relayed by the GlobalManager) -----------------------------------
    public const ushort AqLogSelector = 0x4001;
    public const ushort AqCharDataSelector = 0x4002;
    public const ushort AqNotice = 0x4004;
    public const ushort AqNoticeAck = 0x8004;
    public const ushort AqStatistics = 0x4005;
    public const ushort AqCharDataEditor = 0x4007;
    public const ushort AqUserDataSelector = 0x4008;
    public const ushort AqCharOnlineStatus = 0x4009;
    public const ushort AqCharOnlineStatusAck = 0x8009;
    public const ushort AqOnlineCharJid = 0x400A;
    public const ushort AqOnlineCharJidAck = 0x800A;
    public const ushort AqTrijobRanking = 0x400C;
    public const ushort AqSiegeLogSelector = 0x400E;
    public const ushort AqSiegeDataSelector = 0x4010;
    public const ushort AqSuspectUser = 0x4014;
    public const ushort AqSuspectUserAck = 0x8014;
    public const ushort AqServerEventLog = 0x4018;
    public const ushort AqServerEventLogAck = 0x8018;
    public const ushort AqScheduleInit = 0x4019;
    public const ushort AqScheduleInitAck = 0x8019;
    public const ushort AqScheduleDefine = 0x401A;
    public const ushort AqScheduleDefineAck = 0x801A;
    public const ushort AqScheduleChange = 0x401B;
    public const ushort AqScheduleChangeAck = 0x801B;
    public const ushort AqSiegeDataUpdater = 0x401F;
    public const ushort AqScheduleLog = 0x4020;
    public const ushort AqScheduleLogAck = 0x8020;
    public const ushort AqOsTimeChange = 0x4021;
    public const ushort AqOsTimeChangeAck = 0x8021;
    public const ushort AqStandardShardScheduleInfo = 0x4022;
    public const ushort AqStandardShardScheduleInfoAck = 0x8022;
    public const ushort AqScheduleChangeStandardShard = 0x4023;
    public const ushort AqScheduleChangeStandardShardAck = 0x8023;

    // ---- inner opcodes -----------------------------------------------------------------------
    public const ushort ChatInner = 0x7025;
    public const ushort ChatAckInner = 0xB025;
    public const ushort GMCommandInner = 0x7010;
    public const ushort GMCommandAckInner = 0xB010;
}
