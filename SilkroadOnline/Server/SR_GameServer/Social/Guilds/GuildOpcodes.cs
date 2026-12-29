namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>The messages of the guilds (Guild.cpp, GObjPC.cpp, GObjPC_MsgHandler.cpp, Transaction.cpp).</summary>
public static class GuildOpcodes
{
    /// <summary>MSG_GUILD_NOTIFY 0x38F5: the shard manager's guild notice, and the game server's to the members.</summary>
    public const ushort Notify = 0x38F5;
    /// <summary>MSG_VOTE_NOTIFY 0x3908: the shard manager's vote notice, and the game server's to the members.</summary>
    public const ushort VoteNotify = 0x3908;
    /// <summary>MSG_GUILD_WAR_STATE_REGION 0x30EF: {0 at war / 1 no longer, guild ID} to the regions of the members.</summary>
    public const ushort WarStateRegion = 0x30EF;
    /// <summary>MSG_CREST_CHANGED_REGION 0x3257: {1 guild / 2 alliance, ID, name(s), crest revision}.</summary>
    public const ushort CrestChangedRegion = 0x3257;
    /// <summary>MSG_GUILD_ALLIANCE_INFO 0x3102: the alliance (CAlliance::WriteToMsg).</summary>
    public const ushort AllianceInfo = 0x3102;
    /// <summary>MSG_GUILD_CHAT_LOCAL 0x3026: {type, name, text} to the members.</summary>
    public const ushort ChatLocal = 0x3026;
    /// <summary>MSG_SM_GUILD 0x78FE: the guild notices of the game server to the shard manager.</summary>
    public const ushort ShardGuild = 0x78FE;
    /// <summary>The guild job to the shard manager (trs_sm_guildjob::Request; also kinds 8, 45, 53 without a job).</summary>
    public const ushort JobRequest = 0x78F7;
    /// <summary>The shard manager's answer of a guild job.</summary>
    public const ushort JobAnswer = 0xB8F7;
    /// <summary>MSG_GUILD_LEFT_REGION 0x3100: {game ID} to the region of a player who left his guild.</summary>
    public const ushort LeftRegion = 0x3100;
    /// <summary>MSG_GUILD_SIEGE_AUTH_REGION 0x3103: {guild ID, member name, authority}.</summary>
    public const ushort SiegeAuthorityRegion = 0x3103;
    /// <summary>The nickname notice 0x3256 {guild ID, name, nickname}.</summary>
    public const ushort NicknameNotify = 0x3256;
    /// <summary>MSG_GUILD_INFO 0x30FF: the guild of a player to its region (CGObjPC::SendGuildInfo).</summary>
    public const ushort InfoRegion = 0x30FF;
    /// <summary>The start / end of the guild data to a member (0x34B3 / 0x34B4), the data itself in parts (0x3101).</summary>
    public const ushort DataBegin = 0x34B3, Data = 0x3101, DataEnd = 0x34B4;
    /// <summary>The hostile wars of the guild to a member (CGuild::WriteHostileWars).</summary>
    public const ushort HostileWars = 0x3109;
    /// <summary>The shard manager's vote request (CVote::SendBallot).</summary>
    public const ushort ShardVote = 0x7908;
    /// <summary>The relay of a request to the shard manager (Transaction_NewMsg7C00).</summary>
    public const ushort ShardRelay = 0x7C00;

    /// <summary>The requests of a player (GObjPC_MsgHandler.cpp's table).</summary>
    public const ushort CreateReq = 0x70F0, DisbandReq = 0x70F1, LeaveReq = 0x70F2, InviteReq = 0x70F3, KickReq = 0x70F4,
        NoticeReq = 0x70F9, LevelUpReq = 0x70FA, AllianceInviteReq = 0x70FB, LeaveAllianceReq = 0x70FC,
        KickAllianceGuildReq = 0x70FD, SiegeAuthorityReq = 0x70FF, TransferMasterReq = 0x7103, PermissionsReq = 0x7104,
        ElectionReq = 0x7105, VoteCandidatesReq = 0x7106, VoteReq = 0x7107, WarReq = 0x7110, WarHostileReq = 0x7112,
        BootyReq = 0x7113, BootyInfoReq = 0x7114, Req7250 = 0x7250, Req7251 = 0x7251, StorageReq = 0x7252,
        NicknameReq = 0x7256, DonateSPReq = 0x7258, MercenaryAttrReq = 0x7259, InfoReq = 0x7501;

    /// <summary>The answers of the requests (MSG_GUILD_*_ACK).</summary>
    public const ushort CreateAck = 0xB0F0, DisbandAck = 0xB0F1, LeaveAck = 0xB0F2, InviteAck = 0xB0F3, KickAck = 0xB0F4,
        InviteeAck = 0xB0F8, NoticeAck = 0xB0F9, LevelUpAck = 0xB0FA, AllianceInviteAck = 0xB0FB, LeaveAllianceAck = 0xB0FC,
        KickAllianceGuildAck = 0xB0FD, SiegeAuthorityAck = 0xB0FF, TransferMasterAck = 0xB103, PermissionsAck = 0xB104,
        ElectionAck = 0xB105, VoteCandidatesAck = 0xB106, VoteAck = 0xB107, WarAck = 0xB110, WarHostileAck = 0xB112,
        BootyAck = 0xB113, BootyInfoAck = 0xB114, NameAck = 0xB115, Ack7250 = 0xB250, Ack7251 = 0xB251, StorageAck = 0xB252,
        NicknameAck = 0xB256, DonateSPAck = 0xB258, MercenaryAttrAck = 0xB259, InfoAck = 0xB501;
}

/// <summary>The kinds of the notice 0x38F5 (the shard manager's, CGuildManager::OnShardMsg, and the game server's to the members).</summary>
public static class GuildNotify
{
    /// <summary>The kinds the game server writes to the members.</summary>
    public const byte Disbanded = 1, MemberJoined = 2, MemberLeft = 3, GuildInfo = 5, MemberInfo = 6, AllyJoined = 13,
        AllyInfo = 14, AllianceLeft = 18, Permissions = 20, MemberList = 22, WarBegun = 25, WarSurrendered = 26,
        WarWon = 27, WarWonResult = 28, WarKill = 29, WarTimeLeft = 31, HostileRenamed = 35;

    /// <summary>The member fields of the member info / list (the guild info uses the record masks).</summary>
    public const byte MemberClass = 0x04, MemberDonation = 0x08, MemberPermission = 0x10, MemberName = 0x20,
        MemberSiegeAuthority = 0x40;

    /// <summary>GUILD_INFO_GATHERED_SP: the gathered SP field of the guild info.</summary>
    public const byte InfoGatheredSP = 0x08;
}

/// <summary>The error codes of the guild answers (Guild.cpp, GObjPC_MsgHandler.cpp).</summary>
public static class GuildError
{
    /// <summary>GUILD_ERROR_FAILED / GUILD_ERROR_INVALID.</summary>
    public const ushort Failed = 2, Invalid = 3;
    /// <summary>The errors of the requests.</summary>
    public const ushort Busy = 0x4C06, Dead = 0x4C07, State = 0x4C09, Level = 0x4C0A, InvalidAttr = 0x4C0B, Gold = 0x4C0C,
        NoGuild = 0x4C0D, RequesterGone = 0x4C0E, TimedOut = 0x4C10, NotEnoughSP = 0x4C11, SameGuild = 0x4C12, Full = 0x4C13,
        Refused = 0x4C16, InGuild = 0x4C17, NameLength = 0x4C18, NotMember = 0x4C1D, NotMaster = 0x4C1E, IsMaster = 0x4C1F,
        MaxLevel = 0x4C21, TitleLength = 0x4C22, TextLength = 0x4C23, TargetNotMaster = 0x4C24, UnknownGuild = 0x4C25,
        AllianceSelf = 0x4C26, TargetInAlliance = 0x4C28, AllianceLevel = 0x4C2A, TargetAllianceLevel = 0x4C2B,
        AllianceRefused = 0x4C2E, NoAlliance = 0x4C2F, NotAllied = 0x4C30, NotEnoughGold = 0x4C31, NotEnoughGP = 0x4C32,
        Election = 0x4C33, KickSelf = 0x4C36, ElectionRunning = 0x4C37, LeaveCandidate = 0x4C38, KickCandidate = 0x4C39,
        AlreadyHostile = 0x4C3A, Penalty = 0x4C3C, JoinPenalty = 0x4C3D, HostileFull = 0x4C3E, TargetHostileFull = 0x4C3F,
        NotHostile = 0x4C40, SameAlliance = 0x4C41, TargetHostile = 0x4C42, WarGold = 0x4C43, NoBooty = 0x4C45,
        AtWar = 0x4C46, Locked = 0x4C48, NotLocker = 0x4C49, GuildLevel = 0x4C4A, TooManyLockable = 0x4C4B,
        LockerPermission = 0x4C4C, InvalidNickname = 0x4C4D, CrestExists = 0x4C4E, NoCrest = 0x4C4F, NicknameLevel = 0x4C51,
        MercenaryLevel = 0x4C52, MercenaryOverlap = 0x4C54, PenaltyEntry = 0x4C55, TargetJob = 0x4C56, Job = 0x4C57,
        Commander = 0x4C58, AuthorityLimit = 0x4C59, HasAuthority = 0x4C5A, NeedsFortress = 0x4C5B, NoAuthority = 0x4C5C,
        InSiege = 0x4C5D, WarGoldLimit = 0x4C5E, MasterAway = 0x4C60, DisbandFortress = 0x4C70, SiegeInvite = 0x4C71,
        SiegeLeave = 0x4C72, SiegeKick = 0x4C73, SiegeDisband = 0x4C74, SiegeAllianceInvite = 0x4C75,
        SiegeLeaveAlliance = 0x4C76, SiegeKickAllianceGuild = 0x4C77, FlagWorld = 0x4C79, GameWorld = 0x4C7A;
}
