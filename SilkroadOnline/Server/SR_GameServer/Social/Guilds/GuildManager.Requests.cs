using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Guilds;

// CGuildManager (Guild.cpp chunks 53 / 66 / 93): the guild requests of the players. Each gives 1
// when the job (or question) started, else the error of the answer.
public sealed partial class GuildManager
{
    // GuildReq_Result: 1 when the job started, else 2.
    private static ushort Result(int nStarted) => nStarted != 0 ? (ushort)1 : GuildError.Failed;

    // GuildReq_GetMasterGuild: the guild of the player with the level (0 none) of which he is the master, or the error.
    private static Guild? MasterGuild(PlayerCharacter pc, byte byMinLevel, ushort wLevelError, out ushort wError)
    {
        wError = 0;
        Guild? guild = pc.Guild;
        if (guild == null)
        {
            wError = GuildError.NoGuild;
            return null;
        }
        if (byMinLevel != 0 && guild.LevelChecked < byMinLevel)
        {
            wError = wLevelError;
            return null;
        }
        if (!guild.IsMemberMaster(pc.CharID))
        {
            wError = GuildError.NotMaster;
            return null;
        }
        return guild;
    }

    /// <summary>
    /// CGuildManager::CheckAllianceInvite (sub_5C6550): the alliance question (6) of a living guild
    /// master (of the alliance's master guild, guild level 2) to a living player who masters a guild
    /// of level 2 without an alliance that is not hostile; 3 when it does not start.
    /// </summary>
    public ushort CheckAllianceInvite(PlayerCharacter? pc, uint dwTargetID)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.LifeState != 1)
            return GuildError.Dead;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        if (FindAlliance(guild.AllianceIDChecked) is { } alliance && alliance.GetMasterGuildID() != guild.GetID())
            return GuildError.NotMaster;
        if (guild.LevelChecked < 2)
            return GuildError.AllianceLevel;
        if (_game.FindObject(dwTargetID) is not CharacterObject { LifeState: 1 } targetObj)
            return GuildError.Invalid;
        if (targetObj is not PlayerCharacter target)
            return GuildError.Invalid;
        if (target.Guild is not { } targetGuild)
            return GuildError.UnknownGuild;
        if (guild.IsHostileGuild(targetGuild.GetID()))
            return GuildError.TargetHostile;
        if (guild == targetGuild)
            return GuildError.AllianceSelf;
        if (targetGuild.LevelChecked < 2)
            return GuildError.TargetAllianceLevel;
        if (targetGuild.AllianceIDChecked != 0)
            return GuildError.TargetInAlliance;
        if (!targetGuild.IsMemberMaster(target.CharID))
            return GuildError.TargetNotMaster;
        return WaitResponse.Post(_game, QueryAllianceInvite, 0, target, pc.GameID, pc.GuildID) ? (ushort)1 : GuildError.Invalid;
    }

    /// <summary>
    /// CGuildManager::CreateGuild (sub_5C5F90): an empty name 0x4C18; the log 60 "Name: %s
    /// (CurGold: %I64d)"; the job 0.
    /// </summary>
    public ushort RequestCreate(PlayerCharacter pc, string name)
    {
        if (name.Length == 0)
            return GuildError.NameLength;
        _game.Services.Log.LogChar($"Name: {name} (CurGold: {pc.Record.RemainGold})", pc, 60, 0, 0);
        return SendGuildJobReq(0, null, pc, 0, 0, text: name) == 1 ? (ushort)1 : GuildError.Failed;
    }

    /// <summary>
    /// CGuildManager::RemoveMember (sub_5C60B0): the lock member 0x4C48; leave (1): a master vote
    /// candidate 0x4C38, another member 5, the master 0x4C1F, the log 70; kick (2): a candidate
    /// 0x4C39, oneself 0x4C36, the master 0x4C1F, the logs 71 (the name, 1) and 71 of the member.
    /// Then the job 3.
    /// </summary>
    public ushort RequestRemoveMember(PlayerCharacter? pc, GuildMember member, byte byMode)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        uint dwCharID = member.CharID;
        if (guild.LockMember is { } locker && locker.CharID == dwCharID)
            return GuildError.Locked;
        if (byMode == PlayerGuild.RemoveLeave)
        {
            if (guild.IsCandidateOfMasterVote(dwCharID))
                return GuildError.LeaveCandidate;
            if (pc.CharID != dwCharID)
                return 5;
            if (member.IsMaster)
                return GuildError.IsMaster;
            _game.Services.Log.LogChar(null, pc, 70, 0, 0);
        }
        else if (byMode == PlayerGuild.RemoveKick)
        {
            if (guild.IsCandidateOfMasterVote(dwCharID))
                return GuildError.KickCandidate;
            if (pc.CharID == dwCharID)
                return GuildError.KickSelf;
            if (member.IsMaster)
                return GuildError.IsMaster;
            _game.Services.Log.LogChar(member.CharName, pc, 71, 1, 0);
            _game.Services.Log.LogCharByID(null, dwCharID, 71, 0, 0);
        }
        else
        {
            Diagnostics.AssertFail("CGuildManager::RemoveMember: mode " + byMode);
            return GuildError.Failed;
        }
        return SendGuildJobReq(dwCharID, member, pc, 3, byMode) == 1 ? (ushort)1 : GuildError.Failed;
    }

    /// <summary>CGuildManager::Invite (sub_5C84B0): the log 67 (the target's name) and the question 5.</summary>
    public ushort RequestInvite(PlayerCharacter pc, PlayerCharacter target, GuildCommon guild)
    {
        _game.Services.Log.LogChar(target.Name, pc, 67, 0, 0);
        return WaitResponse.Post(_game, QueryGuildInvite, 0, target, pc.GameID, guild.GetID()) ? (ushort)1 : GuildError.Failed;
    }

    /// <summary>
    /// CGuildManager::RequestWarHostile (sub_5C7390): the master of a guild of the war whose other
    /// guild is loaded relays 0x7C00 {JID, 0x7112, war} to the shard manager (sub_5C8050).
    /// </summary>
    public ushort RequestWarHostile(PlayerCharacter pc, uint dwWarID)
    {
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (FindGuildWar(dwWarID) is not { } war)
            return GuildError.Failed;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        uint dwOtherID = unchecked((uint)war.GetGuild(0));
        if (dwOtherID == guild.GetID())
            dwOtherID = unchecked((uint)war.GetGuild(1));
        if (FindGuild(dwOtherID) == null)
            return GuildError.UnknownGuild;
        Msg msg = PartyManager.NewMsg7C00(pc.JID, GuildOpcodes.WarHostileReq);
        msg.WriteUInt32(dwWarID);
        _game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>CGuildManager::Sub5C72A0: 0xB114 {1, booty} of the player's guild; 0x4C0D without one, 0x4C45 without booty.</summary>
    public ushort RequestBootyInfo(PlayerCharacter? pc)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        uint dwBooty = unchecked((uint)guild.Record!.Booty);
        if (dwBooty == 0)
            return GuildError.NoBooty;
        if (pc.AllocClientMsg(GuildOpcodes.BootyInfoAck) is { } msg)
        {
            msg.WriteByte(1);
            msg.WriteUInt32(dwBooty);
            pc.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>CGuildManager::RequestB113 (sub_5C7330): the master takes the booty (job 30); 0x4C45 without booty.</summary>
    public ushort RequestBooty(PlayerCharacter? pc)
    {
        if (pc == null)
            return GuildError.Failed;
        if (MasterGuild(pc, 0, 0, out ushort wError) is not { } guild)
            return wError;
        uint dwBooty = unchecked((uint)guild.Record!.Booty);
        if (dwBooty == 0)
            return GuildError.NoBooty;
        return Result(SendGuildJobReq(dwBooty, null, pc, 30, 0));
    }

    /// <summary>
    /// GuildReq_Job36 (sub_5C7440 value 1 / sub_5C74D0 value 2): a guild of level 2 (0x4C4A), the
    /// master or a member with permission 8 (0x4C1E); the job 36.
    /// </summary>
    public ushort RequestJob36(PlayerCharacter? pc, uint dwValue)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (guild.LevelChecked < 2)
            return GuildError.GuildLevel;
        if (!guild.IsMemberMaster(pc.CharID) && !Guild.HasPermission(pc.CharID, guild, PlayerGuild.PermissionStorage))
            return GuildError.NotMaster;
        return Result(SendGuildJobReq(dwValue, null, pc, 36, 0));
    }

    /// <summary>
    /// CGuildManager::RequestB256 (sub_5C7560): the master of a guild of level 4 (0x4C51) gives the
    /// member the nickname (at most 12, a valid name, else 0x4C4D); the job 37.
    /// </summary>
    public ushort RequestNickname(string name, PlayerCharacter? pc, uint dwCharID)
    {
        if (pc == null)
            return GuildError.Failed;
        if (MasterGuild(pc, 4, GuildError.NicknameLevel, out ushort wError) == null)
            return wError;
        if (name.Length > 12 || !_game.IsValidCharName(name))
            return GuildError.InvalidNickname;
        return Result(SendGuildJobReq(dwCharID, null, pc, 37, 0, text: name));
    }

    /// <summary>
    /// CGuildManager::RequestLevelUp (sub_5C63D0): a living master of a guild below level 5
    /// (0x4C21) who can pay (<see cref="Guild.CheckLevelUpCost"/>); the job 9.
    /// </summary>
    public ushort RequestLevelUp(PlayerCharacter? pc)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.LifeState != 1)
            return GuildError.Dead;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        byte byLevel = guild.LevelChecked;
        if (byLevel >= 5)
            return GuildError.MaxLevel;
        ushort wResult = Guild.CheckLevelUpCost(pc, guild, byLevel);
        if (wResult != 1)
            return wResult;
        return Result(SendGuildJobReq(0, null, pc, 9, 0));
    }

    /// <summary>
    /// CGuildManager::RequestNotice (sub_5C6480): a living member with permission 16 (0x4C1E); the
    /// title 1 .. 0x80 (0x4C22), the text 1 .. 0x800 (0x4C23); the job 10.
    /// </summary>
    public ushort RequestNotice(PlayerCharacter? pc, string title, string text)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.LifeState != 1)
            return GuildError.Dead;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!Guild.HasPermission(pc.CharID, guild, PlayerGuild.PermissionNotice))
            return GuildError.NotMaster;
        if (title.Length == 0 || title.Length > 0x80)
            return GuildError.TitleLength;
        if (text.Length == 0 || text.Length > 0x800)
            return GuildError.TextLength;
        return Result(SendGuildJobReq(0, null, pc, 10, 0, text: title, text2: text));
    }

    /// <summary>CGuildManager::RequestLeaveAlliance (sub_5C6710): the master of a guild of an alliance (0x4C2F); the job 16.</summary>
    public ushort RequestLeaveAlliance(PlayerCharacter pc)
    {
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        uint dwAllianceID = guild.AllianceIDChecked;
        if (dwAllianceID == 0 || FindAlliance(dwAllianceID) == null)
            return GuildError.NoAlliance;
        return Result(SendGuildJobReq(pc.CharID, null, pc, 16, 0));
    }

    /// <summary>
    /// CGuildManager::RequestKickAllianceGuild (sub_5C67A0): the master of the alliance's master
    /// guild removes a guild of the alliance (0x4C30); the job 17.
    /// </summary>
    public ushort RequestKickAllianceGuild(PlayerCharacter pc, uint dwGuildID)
    {
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        uint dwAllianceID = guild.AllianceIDChecked;
        if (dwAllianceID == 0 || FindAlliance(dwAllianceID) is not { } alliance)
            return GuildError.NoAlliance;
        if (guild.GetID() != alliance.GetMasterGuildID())
            return GuildError.NotMaster;
        if (!alliance.HasGuild(dwGuildID))
            return GuildError.NotAllied;
        return Result(SendGuildJobReq(pc.CharID, null, pc, 17, dwGuildID));
    }

    /// <summary>CGuildManager::RequestDisband (sub_5C6870): the master of a guild without hostile guilds (0x4C46) and lock (0x4C48); the job 1.</summary>
    public ushort RequestDisband(PlayerCharacter? pc)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        if (guild.HostileCount != 0)
            return GuildError.AtWar;
        if (guild.LockMember != null)
            return GuildError.Locked;
        return Result(SendGuildJobReq(guild.GetID(), null, pc, 1, pc.CharID));
    }

    /// <summary>
    /// CGuildManager::RequestPermissions (sub_5C69F0): the master; at most 12 lockable members
    /// (0x4C4B); the lock member keeps permission 8 (0x4C4C); the job 20.
    /// </summary>
    public ushort RequestPermissions(IReadOnlyList<(uint CharID, uint Permission)> pairs, PlayerCharacter pc)
    {
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        if (!guild.CanApplyPermissions(pairs))
            return GuildError.TooManyLockable;
        if (guild.LockMember != null)
        {
            foreach ((uint dwCharID, uint dwPermission) in pairs)
            {
                if (dwCharID == guild.LockCharID && (dwPermission & PlayerGuild.PermissionStorage) == 0)
                    return GuildError.LockerPermission;
            }
        }
        return Result(SendGuildJobReq(0, null, pc, 20, 0, pairs: [.. pairs]));
    }

    /// <summary>
    /// CGuildManager::RequestMasterElection (sub_5C6AC0): a running master vote 0x4C37, a master
    /// whose state is 0 0x4C33; then the election check AQ_GuildQuery (a game DB job) whose result
    /// starts the job 21.
    /// </summary>
    /// <remarks>A job that is not posted goes back to its pool and the request answers 2.</remarks>
    public ushort RequestMasterElection(PlayerCharacter pc)
    {
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (guild.HasMasterCandidate(0))
            return GuildError.ElectionRunning;
        if (guild.FindMember(unchecked((uint)guild.MasterRecord!.CharID)) is not { } master)
        {
            Diagnostics.AssertFail("CGuildManager::RequestMasterElection: master");
            return GuildError.Election;
        }
        if (master.State == 0)
            return GuildError.Election;
        GuildQueryJob job = NewQueryJob();
        job.InitElectionCheck(guild, pc.JID);
        if (PostQuery(job))
            return 1;
        job.ReturnToPool();
        return GuildError.Failed;
    }

    /// <summary>
    /// CGuildManager::RequestWar (sub_5C6B60): the war question (10) to the online master of the
    /// named guild within 300 of the player: a valid request (victory index below 8, a duration
    /// whose packed day / hour / minute are in range), not the own guild (3), the master (0x4C1E),
    /// the lodged gold the player has (0x4C43) up to 500000000 (0x4C5E), fewer than 50 hostile
    /// guilds each (0x4C3E / 0x4C3F), not hostile yet (0x4C3A), not the same alliance (0x4C41).
    /// </summary>
    /// <remarks>
    /// Both the player and the master in a flag world match answer 0x4C79; either of them in a
    /// world of CGameWorldMgr::Sub5F6C90 (a battle arena world, <see cref="Game.IsNoScrollWorld"/>)
    /// answers 0x4C7A (Guild.cpp:4038).
    /// </remarks>
    public ushort RequestWar(string guildName, PlayerCharacter pc, GuildWarRequest request)
    {
        if (FindGuildByName(guildName) is not { } target)
            return GuildError.UnknownGuild;
        if (target.MasterRecord == null)
        {
            Diagnostics.AssertFail("CGuildManager::RequestWar: master record");
            return GuildError.MasterAway;
        }
        GuildMember? masterMember = target.FindMember(unchecked((uint)target.MasterRecord.CharID));
        if (masterMember == null)
            Diagnostics.AssertFail("CGuildManager::RequestWar: master member");
        if (MemberPC(masterMember) is not { } master)
            return GuildError.MasterAway;
        System.Numerics.Vector3 offset = RegionId.Offset(pc.Place.Position, pc.Place.Region, master.Place.Position, master.Place.Region);
        if (MathF.Sqrt((float)((double)offset.Y * offset.Y + (double)offset.X * offset.X + (double)offset.Z * offset.Z)) > 300.0f)
            return GuildError.MasterAway;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (request.VictoryPointIndex >= 8)
            return GuildError.Failed;
        uint dwDuration = request.Duration;
        if (dwDuration < 0x7FFFFFFF &&
            ((dwDuration & 0x7C00) > 0x7800 || (dwDuration & 0xF8000) > 0xB8000 || (dwDuration & 0x3F00000) > 0x3200000))
            return GuildError.Failed;
        if (guildName == guild.Name)
            return GuildError.Invalid;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        uint dwLodgedGold = request.LodgedGold;
        if (pc.Record.RemainGold < dwLodgedGold)
            return GuildError.WarGold;
        if (dwLodgedGold > 500000000)
            return GuildError.WarGoldLimit;
        if (guild.HostileCount >= 50)
            return GuildError.HostileFull;
        if (target.HostileCount >= 50)
            return GuildError.TargetHostileFull;
        if (guild.IsHostileGuild(target.GetID()))
            return GuildError.AlreadyHostile;
        if (guild.AllianceIDChecked != 0 && guild.AllianceIDChecked == target.AllianceIDChecked)
            return GuildError.SameAlliance;
        World.FlagEvent.FlagWorldManager flags = _game.Worlds.FlagWorlds;
        if (flags.HasWorld(World.FlagEvent.FlagWorldManager.WorldKeyOf(pc)) && flags.HasWorld(World.FlagEvent.FlagWorldManager.WorldKeyOf(master)))
            return GuildError.FlagWorld;
        if (_game.IsNoScrollWorld(pc.WorldID) || _game.IsNoScrollWorld(master.WorldID))
            return GuildError.GameWorld;
        GuildJobData data = new() { B00 = request.B00, B01 = request.VictoryPointIndex, Dw04 = request.Duration, Dw08 = request.LodgedGold };
        if (!WaitResponse.Post(_game, QueryGuildWar, 0, master, pc.GameID, pc.GuildID, data))
            return GuildError.Invalid;
        return 1;
    }

    /// <summary>
    /// CGuildManager::OnWarKill (sub_5C6FB0): a kill between two guilds at war reports the kill
    /// (SendWarKill sub_5C7000) to the shard manager: 0x78FE {29, war, victim guild, victim
    /// CharID, victim nickname ("" in job state 4), killer guild, killer CharID, killer nickname,
    /// points}; the points by the level difference (the attacker's when it is a COS): 15 * diff +
    /// 100 up to a difference of 10, 251 above, 1 at -6 and below. 0x4C40 when not at war.
    /// </summary>
    /// <remarks>
    /// The parameters keep the original's names; CGObjPC::OnKill passes (hit, the killing
    /// player, the dead player), so <paramref name="victim"/> is the player who killed and
    /// <paramref name="killer"/> the one who died (the points grow with the dead player's level).
    /// </remarks>
    public ushort OnWarKill(CharacterObject? attacker, PlayerCharacter? victim, PlayerCharacter? killer)
    {
        if (killer == null || victim == null || attacker == null)
            return GuildError.Failed;
        if (killer.Guild is not { } killerGuild || victim.Guild is not { } victimGuild)
            return GuildError.Failed;
        if (victimGuild.FindHostileEntry(killerGuild.GetID()) is not { } entry)
            return GuildError.NotHostile;
        Msg msg = new(GuildOpcodes.ShardGuild);
        msg.WriteByte(29);
        string victimName = victim.JobState == PlayerGuild.JobStateNone ? string.Empty : victim.NickName;
        string killerName = killer.JobState == PlayerGuild.JobStateNone ? string.Empty : killer.NickName;
        msg.WriteInt32(entry.War.ID);
        msg.WriteUInt32(victim.GuildID).WriteUInt32(victim.CharID);
        msg.WriteString(victimName);
        msg.WriteUInt32(killer.GuildID).WriteUInt32(killer.CharID);
        msg.WriteString(killerName);
        CharacterObject levelSource = attacker.IsCos ? attacker : killer;
        int nDiff = levelSource.Level - victim.Level;
        int nPoints = 1;
        if (nDiff > -6)
            nPoints = nDiff <= 10 ? 15 * nDiff + 100 : 251;
        msg.WriteInt32(nPoints);
        _game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>
    /// CGuildManager::RequestB103 (sub_5C6900): the master transfer (job 19): oneself 3, a master
    /// vote running or not the master 0x4C1E, a siege 0x4C5D, the penalty entry (2, 4) 0x4C55, no
    /// member 0x4C1D.
    /// </summary>
    public ushort RequestTransferMaster(PlayerCharacter? pc, uint dwCharID)
    {
        if (pc == null)
            return GuildError.Failed;
        if (pc.CharID == dwCharID)
            return GuildError.Invalid;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (guild.HasMasterCandidate(0))
            return GuildError.NotMaster;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        if (Guild.IsInSiege(_game, guild))
            return GuildError.InSiege;
        if (pc.TimedJobMgr.HasJobWithID(PlayerGuild.TimedJobPenalty, 4))
            return GuildError.PenaltyEntry;
        if (guild.FindMember(dwCharID) == null)
            return GuildError.NotMember;
        return Result(SendGuildJobReq(dwCharID, null, pc, 19, 0));
    }

    /// <summary>
    /// CGuildManager::RequestB258 (sub_5C7880): the skill points for the guild (job 42): no
    /// amount 2, not alive 0x4C07, a guild above level 5 2, more than the player has 0x4C32.
    /// </summary>
    public ushort RequestDonateSP(uint dwAmount, PlayerCharacter? pc)
    {
        if (dwAmount == 0 || pc == null)
            return GuildError.Failed;
        if (pc.LifeState != 1)
            return GuildError.Dead;
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (guild.LevelChecked > 5)
            return GuildError.Failed;
        if (dwAmount > unchecked((uint)pc.Record.RemainSkillPoint))
            return GuildError.NotEnoughGP;
        return Result(SendGuildJobReq(pc.CharID, null, pc, 42, dwAmount));
    }

    /// <summary>
    /// CGuildManager::RequestB259 (sub_5C7900): the mercenary attribute (job 43): the master of a
    /// guild of level 4 (0x4C52) who pays the cost (gold 0x4C0C, GP 0x4C32); the same attribute 2;
    /// a new bit overlapping 0x4C54, a third attribute 2.
    /// </summary>
    public ushort RequestMercenaryAttr(byte byAttr, PlayerCharacter pc)
    {
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (guild.LevelChecked < 4)
            return GuildError.MercenaryLevel;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        Guild.GetMercenaryAttrCost(byAttr, out uint dwGP, out uint dwGold);
        if (pc.Record.RemainGold < dwGold)
            return GuildError.Gold;
        if (unchecked((uint)guild.Record!.GatheredSP) < dwGP)
            return GuildError.NotEnoughGP;
        byte byCur = guild.Record.MercenaryAttr;
        if (byCur == byAttr)
            return GuildError.Failed;
        if (byAttr != 0)
        {
            if ((byCur & byAttr) != 0)
                return GuildError.MercenaryOverlap;
            if (guild.HasTwoMercenaryAttrs() || byCur == (byte)(byAttr | byCur))
                return GuildError.Failed;
        }
        return Result(SendGuildJobReq(pc.CharID, (uint)guild.Record.MercenaryAttr, pc, 43, byAttr));
    }

    /// <summary>
    /// CGuildManager::RequestB0FF (sub_5C7BB0): the siege authority of a member (job 46); see the
    /// original's checks (0x4C5A, 0x4C58, 0x4C5B, 0x4C59, 0x4C5C; 3 for no member).
    /// </summary>
    public ushort RequestSiegeAuthority(byte byAuthority, PlayerCharacter pc, uint dwCharID)
    {
        if (pc.Guild is not { } guild)
            return GuildError.NoGuild;
        if (!guild.IsMemberMaster(pc.CharID))
            return GuildError.NotMaster;
        if (Guild.IsInSiege(_game, guild))
            return GuildError.InSiege;
        byte byCur = guild.GetMemberSiegeAuthority(dwCharID);
        if (byCur == 0xFF)
            return GuildError.Invalid;
        if (byAuthority != 0)
        {
            if (byCur != 0)
                return GuildError.HasAuthority;
            if (byAuthority == 1)
                return GuildError.Commander;
            if (byAuthority != 2 && byAuthority != 32 && !Guild.HasFortress(_game, guild))
                return GuildError.NeedsFortress;
            uint dwLimit = byAuthority == 2 ? 4u : byAuthority == 32 ? 10u : 1u;
            if (guild.CountMembersWithSiegeAuthority(byAuthority) >= dwLimit)
                return GuildError.AuthorityLimit;
        }
        else
        {
            if (byCur == 1)
                return GuildError.Commander;
            if (byCur == 0)
                return GuildError.NoAuthority;
        }
        return Result(SendGuildJobReq(dwCharID, null, pc, 46, byAuthority));
    }
}
