namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// The guild rules of the player side (GObjPC_MsgHandler.cpp's guild constants).
/// </summary>
public static class PlayerGuild
{
    /// <summary>NPC_INTERACTION_GUILD: the guild interaction of an NPC.</summary>
    public const byte NpcInteraction = 15;
    /// <summary>TARGET_FILTER_PLAYER: the target filter of an invitation.</summary>
    public const uint TargetFilterPlayer = 38;
    /// <summary>TARGET_FILTER_NPC: the target filter of the leave request's NPC.</summary>
    public const uint TargetFilterNpc = 0x146;
    /// <summary>GUILD_MIN_LEVEL: the lowest level of a founder.</summary>
    public const byte MinLevel = 20;
    /// <summary>GUILD_CREATE_GOLD: the founding fee.</summary>
    public const long CreateGold = 500000;
    /// <summary>TIMED_JOB_PENALTY: the timed job category of the penalties.</summary>
    public const byte TimedJobPenalty = 2;
    /// <summary>TIMED_JOB_GUILD_PENALTY: the job ID of the guild penalty (the leave penalty).</summary>
    public const int TimedJobGuildPenalty = 1;
    /// <summary>GUILD_LEAVE_JOB_SECONDS: the guild penalty after a leave, three days.</summary>
    public const int LeaveJobSeconds = 259200;
    /// <summary>JOB_STATE_NONE: the job state without a job suit.</summary>
    public const byte JobStateNone = 4;
    /// <summary>The member permissions: 1 invite, 2 kick, 4 lockable, 8 the guild storage, 16 the notice.</summary>
    public const uint PermissionInvite = 1, PermissionKick = 2, PermissionLockable = 4, PermissionStorage = 8, PermissionNotice = 16;
    /// <summary>GUILD_REMOVE_MODE_LEAVE / KICK.</summary>
    public const byte RemoveLeave = 1, RemoveKick = 2;
    /// <summary>GUILD_SP_GATHER: the skill points a member gathers before they go to the guild.</summary>
    public const int SPGather = 10;
    /// <summary>GUILD_MASTER_CLASS / GUILD_MEMBER_CLASS_DEFAULT.</summary>
    public const byte MasterClass = 0, DefaultClass = 10;
    /// <summary>GUILD_MAX_LOCKABLE_MEMBERS: the members that may hold the permission 4.</summary>
    public const int MaxLockableMembers = 12;
    /// <summary>GUILD_CHAT_ALLIANCE: the chat type of the alliance.</summary>
    public const byte ChatAlliance = 11;
    /// <summary>The chat type of the guild.</summary>
    public const byte ChatGuild = 5;
    /// <summary>The errors of the guild / alliance chats (0xB025): no alliance, no permission.</summary>
    public const ushort ChatNoGuild = 0x200B, ChatNoAlliance = 0x200C, ChatNoPermission = 0x200E;
}
