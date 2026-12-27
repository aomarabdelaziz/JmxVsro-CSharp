using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// The guild rules of the player side (GObjPC_MsgHandler.cpp's guild constants) and the notes of
/// the guild parts that belong to later phases.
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

    private static int s_nSiegeNoted, s_nTimedJobNoted, s_nMercenaryNoted, s_nWorldNoted, s_nElectionNoted, s_nStorageNoted,
        s_nCrestNoted, s_nWarKillNoted;

    /// <summary>
    /// The siege tests of the guild requests (CSiegeFortressMgr::IsSiegeRunning, Sub635470,
    /// CGuild::IsInSiege / HasFortress): without the siege fortresses (Phase 7) no siege runs, no
    /// guild holds a fortress and every guild passes.
    /// </summary>
    internal static void NoteSiege() =>
        NoteOnce(ref s_nSiegeNoted, "the siege tests of the guild requests (CSiegeFortressMgr: IsSiegeRunning, Sub635470, FindFortressOfGuild, FindRequestOfGuild, Phase 7)");
    internal static void NoteTimedJob() =>
        NoteOnce(ref s_nTimedJobNoted, "the guild penalty timed job of a member who left (CTimedJobMgr::AddJob 2, 1, 259200 / AddGuildLeaveJob, Phase 4)");
    internal static void NoteMercenary() =>
        NoteOnce(ref s_nMercenaryNoted, "the mercenary guild bonus and the release of the mercenaries (CGObjPC::ApplyMercenaryGuildBonus, CCOSManager::ReleaseMercenaries, Phase 6)");
    internal static void NoteWorlds() =>
        NoteOnce(ref s_nWorldNoted, "the flag world and game world tests of a guild war request (0x4C79 / 0x4C7A, Phase 7)");
    internal static void NoteElection() =>
        NoteOnce(ref s_nElectionNoted, "the guild master election check (AQ_GuildQuery, GameDBJob_Post)");
    internal static void NoteStorage() =>
        NoteOnce(ref s_nStorageNoted, "the guild storage (CGObjNPCNPC::OnAvatarStorageRequest of the guild chest and the storage operations 0x1D .. 0x21)");
    internal static void NoteCrest() =>
        NoteOnce(ref s_nCrestNoted, "the crest registration of a guild / alliance (the crest items, query types 38 .. 41)");
    internal static void NoteWarKill() =>
        NoteOnce(ref s_nWarKillNoted, "the guild war kill of a COS attacker's level (CGObjChar::IsCOS, Phase 6)");

    private static void NoteOnce(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
