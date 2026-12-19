namespace OpenVSRO.ShardManager.Guilds;

/// <summary>
/// The results of the guild operations (Guild.h, GuildSiegeAuthority.h): WORD values, 1 is
/// success, the others are the error codes the game server shows.
/// </summary>
public static class GuildResults
{
    public const ushort Ok = 1;
    public const ushort Failed = 2;
    public const ushort NoRecord = 3;
    public const ushort Argument = 5;
    /// <summary>GUILD_ERR_* 0x4C08: the GP history row could not be written.</summary>
    public const ushort GPHistoryFailed = 0x4C08;
    /// <summary>0x4C0B: a GP history reason of 9 or above.</summary>
    public const ushort GPHistoryReason = 0x4C0B;
    /// <summary>0x4C0C: _GuildWar_Begin -2 / -3.</summary>
    public const ushort GuildWarBeginRefused = 0x4C0C;
    public const ushort GuildNotFound = 0x4C0D;
    /// <summary>0x4C0E: the creator is not online.</summary>
    public const ushort CreatorNotFound = 0x4C0E;
    /// <summary>0x4C12: _Guild_Create / _Guild_AddMember -2.</summary>
    public const ushort AlreadyInGuild = 0x4C12;
    /// <summary>0x4C13: the member limit of the guild level is reached.</summary>
    public const ushort GuildFull = 0x4C13;
    /// <summary>0x4C18: the name is shorter than 2 or longer than 12 bytes.</summary>
    public const ushort NameLength = 0x4C18;
    /// <summary>0x4C19: the name filter refuses the name.</summary>
    public const ushort NameInvalid = 0x4C19;
    /// <summary>0x4C1A: the name is in use.</summary>
    public const ushort NameInUse = 0x4C1A;
    /// <summary>0x4C1B: _Guild_Create failed (-5 or the statement).</summary>
    public const ushort CreateFailed = 0x4C1B;
    /// <summary>0x4C1C: the statement failed / -3.</summary>
    public const ushort DbFailed = 0x4C1C;
    public const ushort MemberNotFound = 0x4C1D;
    public const ushort NotMaster = 0x4C1E;
    public const ushort MasterCannotLeave = 0x4C1F;
    public const ushort MaxLevel = 0x4C21;
    public const ushort NoticeTitle = 0x4C22;
    public const ushort NoticeBody = 0x4C23;
    public const ushort TargetNotMaster = 0x4C24;
    public const ushort TargetNotFound = 0x4C25;
    public const ushort AlreadyInUnion = 0x4C28;
    public const ushort UnionFull = 0x4C29;
    public const ushort UnionNotFound = 0x4C2C;
    /// <summary>0x4C2D: OnDonateSP does not log it.</summary>
    public const ushort DonateSilent = 0x4C2D;
    public const ushort NotInUnion = 0x4C2F;
    public const ushort KickUnionNotFound = 0x4C30;
    public const ushort NotEnoughGP = 0x4C32;
    /// <summary>0x4C34: no vote could be created.</summary>
    public const ushort VoteCreateFailed = 0x4C34;
    public const ushort VoteRunning = 0x4C37;
    /// <summary>0x4C3A: the guilds are already at war.</summary>
    public const ushort AlreadyAtWar = 0x4C3A;
    public const ushort LockHeldBySelf = 0x4C47;
    public const ushort LockHeldByOther = 0x4C48;
    public const ushort LockNotHeld = 0x4C49;
    public const ushort LevelTooLow = 0x4C4A;
    /// <summary>0x4C4F: there is no crest to remove.</summary>
    public const ushort NoCrest = 0x4C4F;
    /// <summary>0x4C50: the crest could not be stored (SendCrestError).</summary>
    public const ushort CrestError = 0x4C50;
    public const ushort AbilitySet = 0x4C54;
    /// <summary>GUILD_ERR_SIEGE_AUTH_NOT_MEMBER (3).</summary>
    public const ushort SiegeAuthNotMember = 3;
    public const ushort SiegeAuthCommander = 0x4C58;
    public const ushort SiegeAuthFull = 0x4C59;
    public const ushort SiegeAuthHasOne = 0x4C5A;
    public const ushort SiegeAuthHasNone = 0x4C5C;
}

/// <summary>The siege authorities of the guild members (InstanceGuildMember.SiegeAuthority, GUILD_SIEGE_AUTH_*).</summary>
public static class GuildSiegeAuthorities
{
    public const byte None = 0;
    /// <summary>One member.</summary>
    public const byte Commander = 1;
    /// <summary>Up to 4 members.</summary>
    public const byte Deputy = 2;
    /// <summary>Up to 10 members.</summary>
    public const byte Soldier = 0x20;

    /// <summary>The update group of the siege authority column.</summary>
    public const int UpdateGroup = 10;

    /// <summary>The number of members that may hold the authority (CGuild::SetMemberSiegeAuthority).</summary>
    public static uint Limit(byte byAuthority) => byAuthority switch
    {
        Deputy => 4,
        Soldier => 10,
        _ => 1,
    };
}
