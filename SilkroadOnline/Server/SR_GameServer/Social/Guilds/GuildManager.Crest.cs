using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Social.Guilds;

// CGuildManager (Guild.cpp:3199, 3322 .. 3390): the crest registration of a guild / alliance. The
// crest items (CGItemExpendable, GItemExpendable.cpp:1047) call these and turn the answer into the
// item's error with ToItemResult.
public sealed partial class GuildManager
{
    /// <summary>
    /// CGuildManager::RegisterGuildCrest (sub_5C7600): no player 2; the master of a guild of level 4
    /// (0x4C4A); a crest already there 0x4C4E; the job 38 with the 0x100 crest bytes.
    /// </summary>
    public ushort RegisterGuildCrest(PlayerCharacter? pc, byte[]? crest)
    {
        if (pc == null)
            return 2;
        Guild? guild = MasterGuild(pc, 4, GuildError.GuildLevel, out ushort wError);
        if (guild == null)
            return wError;
        if (guild.Record!.CurCrestRev != 0)
            return GuildError.CrestExists;
        return Result(SendGuildJobReq(0, crest, pc, 38, 0));
    }

    /// <summary>
    /// CGuildManager::UnregisterGuildCrest (sub_5C7690): no player 2; the master of a guild of level
    /// 4 (0x4C4A); no crest 0x4C4F; the job 39.
    /// </summary>
    public ushort UnregisterGuildCrest(PlayerCharacter? pc)
    {
        if (pc == null)
            return 2;
        Guild? guild = MasterGuild(pc, 4, GuildError.GuildLevel, out ushort wError);
        if (guild == null)
            return wError;
        if (guild.Record!.CurCrestRev == 0)
            return GuildError.NoCrest;
        return Result(SendGuildJobReq(0, null, pc, 39, 0));
    }

    /// <summary>
    /// CGuildManager::RegisterAllianceCrest (sub_5C7710): no player 2; the master of a guild of level
    /// 5 (0x4C4A); no alliance 0x4C2F; not the alliance's master guild 0x4C1E; a crest already there
    /// 0x4C4E; the job 40 with the crest bytes.
    /// </summary>
    public ushort RegisterAllianceCrest(PlayerCharacter? pc, byte[]? crest)
    {
        if (pc == null)
            return 2;
        Guild? guild = MasterGuild(pc, 5, GuildError.GuildLevel, out ushort wError);
        if (guild == null)
            return wError;
        GuildAlliance? alliance = FindGuildAlliance(guild.AllianceIDChecked);
        if (alliance == null)
            return GuildError.NoAlliance;
        if (alliance.GetMasterGuildID() != pc.GuildID)
            return GuildError.NotMaster;
        if (alliance.GetCurCrestRevChecked() != 0)
            return GuildError.CrestExists;
        return Result(SendGuildJobReq(0, crest, pc, 40, 0));
    }

    /// <summary>
    /// CGuildManager::UnregisterAllianceCrest (sub_5C77D0): as <see cref="RegisterAllianceCrest"/>
    /// with no crest 0x4C4F; the job 41.
    /// </summary>
    public ushort UnregisterAllianceCrest(PlayerCharacter? pc)
    {
        if (pc == null)
            return 2;
        Guild? guild = MasterGuild(pc, 5, GuildError.GuildLevel, out ushort wError);
        if (guild == null)
            return wError;
        GuildAlliance? alliance = FindGuildAlliance(guild.AllianceIDChecked);
        if (alliance == null)
            return GuildError.NoAlliance;
        if (alliance.GetMasterGuildID() != pc.GuildID)
            return GuildError.NotMaster;
        if (alliance.GetCurCrestRevChecked() == 0)
            return GuildError.NoCrest;
        return Result(SendGuildJobReq(0, null, pc, 41, 0));
    }

    /// <summary>
    /// CGuildManager::ToItemResult (sub_5C7CC0, Guild.cpp:3199): the answer of a crest request as
    /// the item's error: 1 stays, 0x4C0D 0x18BA, 0x4C1E 0x18BC, 0x4C2F 0x18BD, 0x4C4A 0x18BB, else 2.
    /// </summary>
    public static ushort ToItemResult(ushort wResult) => wResult switch
    {
        1 => 1,
        0x4C0D => 0x18BA,
        0x4C1E => 0x18BC,
        0x4C2F => 0x18BD,
        0x4C4A => 0x18BB,
        _ => 2,
    };
}
