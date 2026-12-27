using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

// CGObjPC (GObjPC.cpp:7131 .. 7331, GObjPC.cpp:2490 / 2760 / 5134 / 5372): the guild of the player.
public sealed partial class PlayerCharacter
{
    /// <summary>+m_pGuildMember: the guild of the player while he is attached to it.</summary>
    public Guild? Guild { get; private set; }

    /// <summary>+0x2184 m_dw2184: the skill points gathered for the guild since the last report.</summary>
    public int GatheredSkillPoints { get; internal set; }

    /// <summary>CGObjPC::GetGuildID (sub_4EA580): the ID of the guild, 0 without one.</summary>
    public uint GuildID => Guild?.GetID() ?? 0;

    /// <summary>CGObjPC::GetAllianceID (sub_4EA630): the alliance of the guild, 0 without one.</summary>
    public uint AllianceID => Guild?.AllianceIDChecked ?? 0;

    /// <summary>CGObjPC::GetGuildName (vf94, 0x4EA640): the name of the player's guild, empty without one.</summary>
    public string GuildName => Guild?.Name ?? string.Empty;

    /// <summary>CGObjPC::GetGuildByte44 (sub_4EB3D0): the low byte of the guild's hostile count.</summary>
    public byte GuildHostileCount => Guild?.HostileCount ?? 0;

    /// <summary>
    /// CGObjPC::SetGuild (sub_4EA290): the guild; a changed ID goes to the record's GuildID and
    /// the relations hear of it (0x10).
    /// </summary>
    public void SetGuild(Guild? guild)
    {
        Guild = guild;
        int nGuildID = guild != null ? unchecked((int)guild.GetID()) : 0;
        if (nGuildID == Record.GuildID)
            return;
        Record.GuildID = nGuildID;
        NotifyRelations(0x10);
    }

    /// <summary>
    /// CGObjPC::IsHostileGuild (sub_4EB390): the guild of <paramref name="other"/> is at war with
    /// the guild of <paramref name="chr"/> (a player).
    /// </summary>
    public static bool IsHostileGuild(CharacterObject chr, PlayerCharacter other) =>
        chr is PlayerCharacter pc && other.Guild is { } otherGuild && pc.Guild is { } guild && otherGuild.IsHostileGuild(guild.GetID());

    // The guild part of SendGuildInfo / WriteStateToStream: nickname, crests, alliance, authority, flag.
    private (string Nickname, int GuildCrest, uint AllianceID, uint AllianceCrest, byte Authority, byte Flag) GuildStateFields()
    {
        if (Guild is not { } guild)
            return (string.Empty, 0, 0, 0, 0, 0);
        GuildMember? member = guild.FindMember(CharID);
        if (member == null)
            Diagnostics.AssertFail("CGObjPC::SendGuildInfo: no member");
        uint dwAllianceID = guild.AllianceIDChecked;
        uint dwAllianceCrest = 0;
        if (dwAllianceID != 0 && guild.AllianceLookup?.Invoke(dwAllianceID) is { } alliance)
            dwAllianceCrest = unchecked((uint)alliance.GetCurCrestRevChecked());
        return (member?.Nickname ?? string.Empty, guild.Record!.CurCrestRev, dwAllianceID, dwAllianceCrest,
                member?.GetSiegeAuthority() ?? 0, guild.HostileCount == 0 ? (byte)1 : (byte)0);
    }

    /// <summary>
    /// The guild block of CGObjPC::WriteStateToStream (mode 2): the guild name; in job state 4 the
    /// guild ID, nickname, guild crest, alliance, alliance crest, the flag (no hostile guild) and
    /// the siege authority (all 0 / empty without a guild).
    /// </summary>
    private void WriteGuildState(ByteStream stream)
    {
        stream.WriteString(GuildName);
        if (JobState != 4)
            return;
        var fields = GuildStateFields();
        stream.WriteDword(GuildID);
        stream.WriteString(fields.Nickname);
        stream.WriteDword(unchecked((uint)fields.GuildCrest)).WriteDword(fields.AllianceID).WriteDword(fields.AllianceCrest);
        stream.WriteByte(fields.Flag).WriteByte(fields.Authority);
    }

    /// <summary>
    /// CGObjPC::SendGuildInfo (sub_4EA2F0): 0x30FF {game ID, guild ID, guild name, nickname, guild
    /// crest, alliance, alliance crest, BYTE siege authority, BYTE no hostile guild} to the region;
    /// nothing without a guild.
    /// </summary>
    public void SendGuildInfo(Game game)
    {
        if (Guild == null)
            return;
        var fields = GuildStateFields();
        Msg msg = new(GuildOpcodes.InfoRegion);
        msg.WriteUInt32(GameID);
        msg.WriteUInt32(GuildID);
        msg.WriteString(GuildName);
        msg.WriteString(fields.Nickname);
        msg.WriteInt32(fields.GuildCrest);
        msg.WriteUInt32(fields.AllianceID);
        msg.WriteUInt32(fields.AllianceCrest);
        msg.WriteByte(fields.Authority);
        msg.WriteByte(fields.Flag);
        SendToBlock(msg);
    }

    /// <summary>
    /// The guild step of the world entry (GObjPC.cpp:2760): the guild of the record's GuildID
    /// takes the player, who gets the guild data (0x34B3, 0x3101, 0x34B4, 0x3102, 0x3109) and
    /// sends the guild info.
    /// </summary>
    public void EnterGuild(Game game)
    {
        if (Record.GuildID == 0)
            return;
        if (game.Guilds.FindGuild(unchecked((uint)Record.GuildID)) is not { } guild)
            return;
        guild.AttachPC(this);
        game.Guilds.SendGuildData(guild, this);
    }

    /// <summary>
    /// The guild step of CGObjPC::LeaveWorldMembers (sub_4DEF90): the skill points gathered go to
    /// the guild; the member entry lets go of the player (GuildSub5C6080) and the guild is dropped.
    /// </summary>
    public void LeaveGuild(Game game)
    {
        if (GatheredSkillPoints > 0 && Guild != null)
        {
            Social.Guilds.Guild.GatherSkillPoints(game, this, GatheredSkillPoints);
            GatheredSkillPoints = 0;
        }
        if (Guild?.FindMember(CharID) is { } member)
            member.User = null;
        Guild = null;
    }

    /// <summary>
    /// CGObjPC::CheckGuildCreate (GObjPC_MsgHandler.cpp:4631): the player may found a guild: a
    /// pending query 0x4C09, not alive 0x4C07, below level 20 0x4C0A, less than 500000 gold
    /// 0x4C0C, a job suit 0x4C57; a guild leave penalty (timed job 2 / 1) 0x4C3C with the seconds
    /// left in <paramref name="dwPenalty"/>; in a guild 0x4C17. Else 1.
    /// </summary>
    public ushort CheckGuildCreate(out uint dwPenalty)
    {
        dwPenalty = 0;
        if (AsyncQueryPending)
            return GuildError.State;
        if (LifeState != 1)
            return GuildError.Dead;
        if (Level < PlayerGuild.MinLevel)
            return GuildError.Level;
        if (Record.RemainGold < PlayerGuild.CreateGold)
            return GuildError.Gold;
        if (JobState != PlayerGuild.JobStateNone)
            return GuildError.Job;
        InstanceTimedJob? entry = TimedJobs.Find(job =>
            job.Category == PlayerGuild.TimedJobPenalty && job.JobID == PlayerGuild.TimedJobGuildPenalty);
        if (entry == null)
            return Guild != null ? GuildError.InGuild : (ushort)1;
        // CDateTime(TimeToKeep) - CDateTime::GetCurrent(): the seconds to the end, at least 0.
        long nSpan = (long)entry.TimeToKeep - InstanceRecordUtil.Now32();
        dwPenalty = nSpan < 0 ? 0 : unchecked((uint)nSpan);
        return GuildError.Penalty;
    }

    /// <summary>
    /// CGObjPC::CheckGuildInvitee (GObjPC_MsgHandler.cpp:4656): the player may be invited by
    /// <paramref name="inviter"/>: a pending query or a stall state 0x4C06; not alive 3; a guild
    /// leave penalty 0x4C3D; in another guild 0x4C17, in the inviter's 0x4C12; a job suit 0x4C56.
    /// Else 1.
    /// </summary>
    public ushort CheckGuildInvitee(PlayerCharacter inviter)
    {
        if (AsyncQueryPending || StallState != 0)
            return GuildError.Busy;
        if (LifeState != 1)
            return GuildError.Invalid;
        if (TimedJobs.Exists(job => job.Category == PlayerGuild.TimedJobPenalty && job.JobID == PlayerGuild.TimedJobGuildPenalty))
            return GuildError.JoinPenalty;
        if (Guild != null)
            return GuildID != inviter.GuildID ? GuildError.InGuild : GuildError.SameGuild;
        return JobState != PlayerGuild.JobStateNone ? GuildError.TargetJob : (ushort)1;
    }
}
