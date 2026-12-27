using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Social.TrainingCamps;

/// <summary>
/// CTrainingCamp (TrainingCamp.cpp; vftable 0xAFF298, 0x18 bytes): the game server's copy of a
/// training camp (academy) with its members. The online player of a member is its
/// <see cref="TrainingCampMember.User"/> (the original's +0x38 holds the CGObjPC), and the player
/// keeps the camp (CGObjPC +0x1CCC, <see cref="PlayerCharacter.TrainingCamp"/>).
/// </summary>
/// <remarks>
/// The camp keeps its manager (<see cref="Manager"/>), as a party keeps its game: the player's
/// slots that reach the camp (NotifyRelations, the level and price changes) have no game of their
/// own. The records come from <see cref="ITrainingCampStore"/> (the selects of the original on
/// connection 6) and go back to the shard DB of the store (none in the tests: dropped).
/// </remarks>
public sealed class TrainingCamp : TrainingCampCommon
{
    /// <summary>
    /// g_astrTrainingCampHonorBuffSkill (0xC67418, initializer sub_ACC430): the honor buff skills
    /// by honor rank (1 .. 4), then the empty entry.
    /// </summary>
    public static readonly IReadOnlyList<string> HonorBuffSkills =
        ["SKILL_TC_CROWN_BUFF_01", "SKILL_TC_GOLD_BUFF_01", "SKILL_TC_SILVER_BUFF_01", "SKILL_TC_COPPER_BUFF_01", ""];

    /// <summary>The job state of a player whose character name is shown (else the nick name).</summary>
    public const byte JobStateCharName = 4;

    private static int s_nHonorBuffNoted, s_nGuildNameNoted, s_nTimedJobNoted;

    /// <summary>A camp of the manager (CTrainingCampManager::AddCamp's new CTrainingCamp).</summary>
    public TrainingCamp(TrainingCampManager manager) : base(manager.Store.Db)
    {
        Manager = manager;
    }

    /// <summary>The manager of the camp.</summary>
    public TrainingCampManager Manager { get; }

    private Game Game => Manager.Game;

    // -- the loads (CTrainingCampCommon::Load through the store) ---------------------------------

    /// <summary>
    /// CTrainingCampCommon::Load (0x45e0d0) through the store: binds the camp record (a bound camp
    /// or ID 0 asserts) and loads its members ("WHERE CampID = %d") with their buffs (not for
    /// mentors), each added with status 1; the leader record becomes <see cref="TrainingCampCommon.Leader"/>
    /// (a second one asserts). False when the select fails (the rows are freed).
    /// </summary>
    public override bool Load(InstanceTrainingCamp camp)
    {
        if (Camp != null)
            Diagnostics.AssertFail("CTrainingCampCommon::Load: camp bound");
        if (camp.ID == 0)
            Diagnostics.AssertFail("CTrainingCampCommon::Load: camp ID 0");
        Camp = camp;
        List<InstanceTrainingCampMember> rows = [];
        if (!Manager.Store.SelectWhere(ShardTableSlot.TrainingCampMember, $"WHERE CampID = {Camp.ID}", rows))
        {
            Manager.Store.FreeRecords(ShardTableSlot.TrainingCampMember, rows);
            return false;
        }
        foreach (InstanceTrainingCampMember member in rows)
        {
            List<InstanceTrainingCampBuffStatus> buffs = [];
            if (member.MemberClass != TrainingCampClass.Mentor)
                Manager.LoadMemberBuffs((uint)Camp.ID, buffs, (uint)member.CharID);
            AddMember(1, member, null, buffs);
            if (member.MemberClass == TrainingCampClass.Leader)
            {
                if (Leader != null)
                    Diagnostics.AssertFail("CTrainingCampCommon::Load: second leader");
                Leader = member;
            }
        }
        return true;
    }

    // -- the messages -----------------------------------------------------------------------------

    /// <summary>
    /// CTrainingCamp::vf05 (0x5DD010): the member count (BYTE), then per member its data and the
    /// online player's name (the character name in job state 4, else the nick name; empty when
    /// offline).
    /// </summary>
    public override void WriteMembersToMsg(Msg msg)
    {
        msg.WriteByte((byte)Members.Count);
        foreach (TrainingCampMember member in Members.Values)
        {
            member.WriteToMsg(msg);
            msg.WriteString(ShownName(member));
        }
    }

    /// <summary>The name the members see of a member's online player ("" offline).</summary>
    internal static string ShownName(TrainingCampMember member) => member.User is PlayerCharacter pc
        ? (pc.JobState == JobStateCharName ? pc.Name : pc.NickName)
        : string.Empty;

    /// <summary>
    /// CTrainingCamp::BroadcastToLocalMember (0x5DE1E0): the packet to the client of every online
    /// member except the CharID (0: nobody); a member without a client is logged
    /// ("CTrainingCamp::BroadcastToLocalMember() - Cant get client context from PC!!!"). The
    /// packet is sent when there is at least one client, then marked read.
    /// </summary>
    public bool BroadcastToLocalMember(Msg msg, uint dwExceptCharID)
    {
        Net.AgentMulticast? multicast = Game.Map?.Multicast;
        multicast?.Reset();
        int nCount = 0;
        foreach (TrainingCampMember member in Members.Values)
        {
            if (member.User is not PlayerCharacter pc)
                continue;
            if (dwExceptCharID != 0 && member.CharID == dwExceptCharID)
                continue;
            if (pc.Client is { } client)
            {
                multicast?.AddTarget(client);
                ++nCount;
            }
            else
            {
                Diagnostics.Log(LogFlags.FatalToFile, "CTrainingCamp::BroadcastToLocalMember() - Cant get client context from PC!!!");
            }
        }
        if (nCount > 0)
            multicast?.Send(msg);
        msg.SkipRemaining();
        return true;
    }

    /// <summary>A new camp notice 0x3C80 {kind} to the clients.</summary>
    internal static Msg NewNotice(byte byKind)
    {
        Msg msg = new(TrainingCampOpcodes.Notice);
        msg.WriteByte(byKind);
        return msg;
    }

    /// <summary>
    /// sub_5DD1C0: the rank (DWORD), the BYTE, the leader's name, his CharCurLevel and
    /// CharMaxLevel, the camp's GraduateCount and the name of the leader's guild. Names above 12
    /// characters and a camp without a record assert.
    /// </summary>
    /// <remarks>Not ported yet: the guild name of the leader (CGuildManager::FindGuildByMember, the guilds of Phase 5); it is empty.</remarks>
    public void WriteRankingEntry(Msg msg, uint dwRank, byte byValue)
    {
        if (Camp == null)
            Diagnostics.AssertFail("CTrainingCamp::WriteRankingEntry: no camp record");
        InstanceTrainingCampMember leader = Leader!;
        PlayerTrainingCamp.NoteOnce(ref s_nGuildNameNoted, "the guild name of a camp leader in the ranking (CGuildManager::FindGuildByMember, the guilds of Phase 5)");
        string guildName = string.Empty;
        if (leader.CharName.Length > 12)
            Diagnostics.AssertFail("CTrainingCamp::WriteRankingEntry: leader name");
        if (guildName.Length > 12)
            Diagnostics.AssertFail("CTrainingCamp::WriteRankingEntry: guild name");
        msg.WriteUInt32(dwRank);
        msg.WriteByte(byValue);
        msg.WriteString(leader.CharName);
        msg.WriteByte(leader.CharCurLevel);
        msg.WriteByte(leader.CharMaxLevel);
        msg.WriteInt32(Camp!.GraduateCount);
        msg.WriteString(guildName);
    }

    // -- the members' players ---------------------------------------------------------------------

    /// <summary>
    /// sub_5DCDE0 (CGObjPC::vf391): the member of the player's CharID gets the player and the
    /// player the camp; the member keeps the player's world / layer, region and truncated
    /// position. Nothing for no player or no member.
    /// </summary>
    public void AttachPC(PlayerCharacter? pc)
    {
        if (pc == null)
            return;
        if (FindMember(pc.CharID) is not { } member)
            return;
        member.User = pc;
        pc.TrainingCamp = this;
        StoreMemberPosition(member, pc);
    }

    /// <summary>
    /// sub_5DCE80 (CGObjPC::NotifyRelations with flag 1, the joins): the member keeps the
    /// player's position, the members get it (<see cref="BroadcastMemberPosition"/>) and the
    /// shard manager gets 0x7C81 {13, camp ID, CharID, world / layer, region, x, y, z}. Nothing
    /// without the player or its member.
    /// </summary>
    public void OnMemberMoved(PlayerCharacter? pc)
    {
        if (pc == null)
            return;
        if (FindMember(pc.CharID) is not { } member)
            return;
        StoreMemberPosition(member, pc);
        BroadcastMemberPosition(member);
        Msg msg = new(TrainingCampOpcodes.MemberChange);
        msg.WriteByte(TrainingCampNotice.MemberPosition).WriteUInt32(GetID()).WriteUInt32(member.CharID);
        WriteMemberPosition(msg, member);
        Game.ShardManagerSender(msg);
    }

    /// <summary>
    /// sub_5DE340: 0x3C80 {13, CharID, the online player's name ("" offline), world / layer,
    /// region, x, y, z} to the online members except the member itself. Asserts for no member.
    /// </summary>
    public void BroadcastMemberPosition(TrainingCampMember? member)
    {
        if (member == null)
        {
            Diagnostics.AssertFail("CTrainingCamp::BroadcastMemberPosition: no member");
            return;
        }
        string name = ShownName(member);
        Msg msg = NewNotice(TrainingCampNotice.MemberPosition);
        msg.WriteUInt32(member.CharID);
        msg.WriteString(name);
        WriteMemberPosition(msg, member);
        BroadcastToLocalMember(msg, member.CharID);
    }

    /// <summary>
    /// sub_5DD4A0 (the shard manager's kind 13): CharID, world / layer, region and the three WORD
    /// coordinates into the member, then <see cref="BroadcastMemberPosition"/>. Nothing for an
    /// unknown member (the rest stays unread).
    /// </summary>
    public void OnMemberPosition(Msg msg)
    {
        if (FindMember(msg.ReadUInt32()) is not { } member)
            return;
        member.Dw08 = msg.ReadUInt32();
        for (int i = 0; i < 4; ++i)
            member.Aw0C[i] = msg.ReadUInt16();
        BroadcastMemberPosition(member);
    }

    // The member keeps the player's world / layer, region and truncated position.
    private static void StoreMemberPosition(TrainingCampMember member, PlayerCharacter pc)
    {
        member.Dw08 = PlayerTrainingCamp.WorldKey(pc);
        member.Aw0C[0] = pc.Place.Region.Value;
        member.Aw0C[1] = unchecked((ushort)(int)pc.Place.Position.X);
        member.Aw0C[2] = unchecked((ushort)(int)pc.Place.Position.Y);
        member.Aw0C[3] = unchecked((ushort)(int)pc.Place.Position.Z);
    }

    private static void WriteMemberPosition(Msg msg, TrainingCampMember member)
    {
        msg.WriteUInt32(member.Dw08);
        for (int i = 0; i < 4; ++i)
            msg.WriteUInt16(member.Aw0C[i]);
    }

    /// <summary>
    /// sub_5DDAF0 (the shard manager's kind 1): 0x3C80 {1} to the local members; every member is
    /// logged (102: leader flag) and its online player loses the camp (a leader also the honor
    /// buffs).
    /// </summary>
    public void NotifyDisbanded()
    {
        BroadcastToLocalMember(NewNotice(TrainingCampNotice.Disbanded), 0);
        foreach (TrainingCampMember member in Members.Values)
        {
            Game.Services.Log.LogCharByID(null, member.CharID, 102, member.IsLeader ? 1u : 0u, 0);
            if (member.User is PlayerCharacter pc)
            {
                pc.TrainingCamp = null;
                if (member.IsLeader)
                    CancelHonorBuffs(Game, pc);
            }
        }
    }

    /// <summary>
    /// sub_5DE820 (CGObjPC::vf391): the buff records of a member that is not a mentor are loaded
    /// again (asserted) and taken by the member (LoadBuffs). 1, or 0 for an unknown CharID.
    /// </summary>
    public int ReloadMemberBuffs(uint dwCharID)
    {
        List<InstanceTrainingCampBuffStatus> buffs = [];
        if (FindMember(dwCharID) is not { } member)
            return 0;
        if (!member.IsMentor && !Manager.LoadMemberBuffs(GetID(), buffs, dwCharID))
            Diagnostics.AssertFail("CTrainingCamp::ReloadMemberBuffs: no buffs");
        member.LoadBuffs(buffs);
        return 1;
    }

    // -- the honor buffs --------------------------------------------------------------------------

    /// <summary>
    /// sub_5DD8F0: every honor buff skill ends on the player (CGCharSkillBlock::EndBuff);
    /// "[CancelHonorBuffSkill] pOfferingSkill is NULL!! (%s)" for a named skill that is not found.
    /// </summary>
    /// <remarks>Not ported yet: the end of the buff of a skill ID (CGCharSkillBlock::EndBuff, the skill block of Phase 4).</remarks>
    public static void CancelHonorBuffs(Game game, PlayerCharacter pc)
    {
        foreach (string code in HonorBuffSkills)
        {
            RefSkill? skill = game.Services.RefData.FindSkillByCodeName(code);
            if (skill != null)
                NoteHonorBuffs();
            else if (code.Length != 0)
                Diagnostics.Log(LogFlags.FatalToFile, $"[CancelHonorBuffSkill] pOfferingSkill is NULL!! ({code})");
        }
    }

    /// <summary>
    /// sub_5DD9B0: the honor buff skills of the camp's rank, from the last (empty) entry down to
    /// the rank's own (rank 0 or 1: all of them), each used on the player ("EngageBuffSkill
    /// Failed (%s)"; "[EngageHonorBuffSkill] pOfferingSkill is NULL!! (%s)" for a named skill that
    /// is not found). "m_pTrainingCampData is NULL!!" without a record. The rank when the loop
    /// stops at it, else 0x18 (the low byte of the table address).
    /// </summary>
    /// <remarks>Not ported yet: the use of the skill on the player (CGCharSkillBlock::UseSkill, the skill block of Phase 4).</remarks>
    public byte EngageHonorBuffs(PlayerCharacter pc)
    {
        if (Camp == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, "m_pTrainingCampData is NULL!!");
            return 0;
        }
        byte byRank = Camp.Rank;
        for (int i = HonorBuffSkills.Count - 1; i >= 0; --i)
        {
            string code = HonorBuffSkills[i];
            RefSkill? skill = Game.Services.RefData.FindSkillByCodeName(code);
            if (skill != null)
                NoteHonorBuffs();
            else if (code.Length != 0)
                Diagnostics.Log(LogFlags.FatalToFile, $"[EngageHonorBuffSkill] pOfferingSkill is NULL!! ({code})");
            if (byRank == i + 1)
                return byRank;
        }
        return 0x18;
    }

    private static void NoteHonorBuffs() =>
        PlayerTrainingCamp.NoteOnce(ref s_nHonorBuffNoted, "the honor buff skills of a camp leader (CGCharSkillBlock::UseSkill / EndBuff of a skill, the skill block of Phase 4)");

    /// <summary>
    /// sub_5DD8B0: the online leader loses the honor buffs and gets those of the camp's rank;
    /// nothing without a record, a leader record, its member or its player.
    /// </summary>
    public void RefreshLeaderHonorBuffs()
    {
        if (Camp == null || Leader == null)
            return;
        if (FindMember((uint)Leader.CharID) is not { User: PlayerCharacter pc })
            return;
        CancelHonorBuffs(Game, pc);
        EngageHonorBuffs(pc);
    }

    /// <summary>
    /// sub_5DD830 (UpdateHonorRanks): a new honor rank into the record (dirty group 2), the
    /// leader's honor buffs follow it, 0x3C80 {12, rank} to the local members. Nothing for the
    /// same rank.
    /// </summary>
    public void SetHonorRank(byte byRank)
    {
        InstanceTrainingCamp record = Camp!;
        if (byRank == record.Rank)
            return;
        record.Rank = byRank;
        RefreshLeaderHonorBuffs();
        Msg msg = NewNotice(TrainingCampNotice.HonorRank);
        msg.WriteByte(byRank);
        BroadcastToLocalMember(msg, 0);
    }

    // -- the shard manager's member notices ------------------------------------------------------

    /// <summary>
    /// sub_5DE080: AddMember (status 1, no player), then 0x3C80 {2, the member, the player's name
    /// ("" offline)} to the local members except the new one.
    /// </summary>
    public void AddMemberAndNotify(InstanceTrainingCampMember record, List<InstanceTrainingCampBuffStatus> buffs)
    {
        AddMember(1, record, null, buffs);
        TrainingCampMember member = FindMember((uint)record.CharID)!;
        Msg msg = NewNotice(TrainingCampNotice.MemberAdded);
        member.WriteToMsg(msg);
        msg.WriteString(ShownName(member));
        BroadcastToLocalMember(msg, (uint)record.CharID);
    }

    /// <summary>sub_5DE2D0: 0x3026 {type, name, text} to the local members.</summary>
    public bool SendChatToLocal(string text, string name, byte byType)
    {
        Msg msg = new(TrainingCampOpcodes.Chat);
        msg.WriteByte(byType);
        msg.WriteString(name);
        msg.WriteString(text);
        return BroadcastToLocalMember(msg, 0);
    }

    /// <summary>sub_5DD660: comment title and comment into the record, 0x3C80 {7, title, comment} to the local members.</summary>
    public void OnCommentChanged(Msg msg)
    {
        string title = msg.ReadString();
        string comment = msg.ReadString();
        Camp!.CommentTitle = title;
        Camp.Comment = comment;
        Msg notice = NewNotice(TrainingCampNotice.Comment);
        notice.WriteString(title);
        notice.WriteString(comment);
        BroadcastToLocalMember(notice, 0);
    }

    /// <summary>
    /// sub_5DD4F0: CharID, kind; 0x3C80 {5, CharID, kind, value} to the local members: kind 1 the
    /// member's status (BYTE), 2 CharMaxLevel, 3 HonorPoint (DWORD), 6 CharCurLevel, 7 RefObjID
    /// (DWORD). Nothing for an unknown member; another kind asserts.
    /// </summary>
    public void OnMemberValueChanged(Msg msg)
    {
        uint dwCharID = msg.ReadUInt32();
        if (FindMember(dwCharID) is not { } member)
            return;
        byte byKind = msg.ReadByte();
        Msg notice = NewNotice(TrainingCampNotice.MemberValue);
        notice.WriteUInt32(dwCharID).WriteByte(byKind);
        switch (byKind)
        {
            case TrainingCampNotice.ValueStatus:
            {
                byte byValue = msg.ReadByte();
                member.Status = byValue;
                notice.WriteByte(byValue);
                break;
            }
            case TrainingCampNotice.ValueMaxLevel:
            {
                byte byValue = msg.ReadByte();
                member.Record!.CharMaxLevel = byValue;
                notice.WriteByte(byValue);
                break;
            }
            case TrainingCampNotice.ValueHonorPoint:
            {
                int nValue = msg.ReadInt32();
                member.Record!.HonorPoint = nValue;
                notice.WriteInt32(nValue);
                break;
            }
            case TrainingCampNotice.ValueCurLevel:
            {
                byte byValue = msg.ReadByte();
                member.Record!.CharCurLevel = byValue;
                notice.WriteByte(byValue);
                break;
            }
            case TrainingCampNotice.ValueRefObjID:
            {
                int nValue = msg.ReadInt32();
                member.Record!.RefObjID = nValue;
                notice.WriteInt32(nValue);
                break;
            }
            default:
                Diagnostics.AssertFail("CTrainingCamp::OnMemberValueChanged: kind " + byKind);
                return;
        }
        BroadcastToLocalMember(notice, 0);
    }

    /// <summary>
    /// sub_5DE510: the member record's CharName (the dirty bits cleared), then 0x3C80 {5, CharID,
    /// 5, name} to the local members. An unknown member asserts.
    /// </summary>
    public void SetMemberName(uint dwCharID, string name)
    {
        if (!Members.TryGetValue(dwCharID, out TrainingCampMember? member))
        {
            Diagnostics.AssertFail("CTrainingCamp::SetMemberName: no member");
            return;
        }
        InstanceTrainingCampMember record = member.Record!;
        record.CharName = name;
        record.ClearAllDirty();
        Msg msg = NewNotice(TrainingCampNotice.MemberValue);
        msg.WriteUInt32(dwCharID).WriteByte(TrainingCampNotice.ValueName);
        msg.WriteString(name);
        BroadcastToLocalMember(msg, 0);
    }

    /// <summary>
    /// sub_5DDBE0: nothing for an unknown member. The online player loses the camp, 0x3C80 {3,
    /// CharID, reason} goes to the local members, the leader's exp buff from the member ends
    /// (UpdateExpBuff kind 9; "CTrainingCamp::MemberDeleted Mentor's ExpBuff Deactivate
    /// Failed!! (%d / %d)" when it fails), an online player with reason 1 gets a timed job
    /// (category 2, ID 9 for a trainee, else 10), then the member is freed and leaves the map.
    /// </summary>
    /// <remarks>Not ported yet: the timed job of the penalty (CTimedJobManager, the timed jobs of Phase 4).</remarks>
    public void OnMemberDeleted(uint dwCharID, byte byReason)
    {
        if (!Members.TryGetValue(dwCharID, out TrainingCampMember? member))
            return;
        PlayerCharacter? pc = member.User as PlayerCharacter;
        if (pc != null)
            pc.TrainingCamp = null;
        Msg msg = NewNotice(TrainingCampNotice.MemberDeleted);
        msg.WriteUInt32(dwCharID).WriteByte(byReason);
        BroadcastToLocalMember(msg, 0);
        uint dwLeaderCharID = (uint)Leader!.CharID;
        if (Manager.UpdateExpBuff(null, dwLeaderCharID, TrainingCampBuffKind.Deleted, 0, dwCharID, out _) == 0)
            Diagnostics.Log(LogFlags.FatalToFile, $"CTrainingCamp::MemberDeleted Mentor's ExpBuff Deactivate Failed!! ({(int)dwLeaderCharID} / {(int)dwCharID})");
        if (pc != null && byReason == 1)
            NoteTimedJobs();
        TrainingCampMember? toFree = member;
        PooledObject.FreePtr(ref toFree);
        Members.Remove(dwCharID);
    }

    internal static void NoteTimedJobs() =>
        PlayerTrainingCamp.NoteOnce(ref s_nTimedJobNoted, "the training camp penalties and waits (CTimedJobManager jobs of category 2, IDs 7 .. 10, the timed jobs of Phase 4)");

    /// <summary>
    /// sub_5DDD50: nothing for an unknown member. 0x3C80 {4, CharID, flag} to the local members,
    /// the leader's exp buff from the member ends (kind 8, logged as in
    /// <see cref="OnMemberDeleted"/>). A mentor's player loses the camp and the member goes. A
    /// trainee raises the camp's GraduateCount; one that joined at level 30 or below gives the
    /// leader his graduate honor and every mentor a tenth (float 0.1, truncated) after he left:
    /// each HonorPoint change goes out as 0x3C80 {5, CharID, 3, HonorPoint}.
    /// </summary>
    public void OnMemberGraduated(uint dwCharID, byte byFlag)
    {
        if (!Members.TryGetValue(dwCharID, out TrainingCampMember? member))
            return;
        Msg msg = NewNotice(TrainingCampNotice.MemberGraduated);
        msg.WriteUInt32(dwCharID).WriteByte(byFlag);
        BroadcastToLocalMember(msg, 0);
        uint dwLeaderCharID = (uint)Leader!.CharID;
        if (Manager.UpdateExpBuff(null, dwLeaderCharID, TrainingCampBuffKind.Graduated, 0, dwCharID, out _) == 0)
            Diagnostics.Log(LogFlags.FatalToFile, $"CTrainingCamp::MemberGraduated Mentor's ExpBuff Deactivate Failed!! ({(int)dwLeaderCharID} / {(int)dwCharID})");
        TrainingCampMember? toFree = member;
        if (!member.IsTrainee)
        {
            if (member.User is PlayerCharacter mentor)
                mentor.TrainingCamp = null;
            PooledObject.FreePtr(ref toFree);
            Members.Remove(dwCharID);
            return;
        }

        Camp!.GraduateCount = Camp.GraduateCount + 1;
        int nHonor = 0;
        int nMentorHonor = 0;
        byte byJoinedLevel = member.Record!.CharJoinedLevel;
        if (byJoinedLevel <= 30)
        {
            nHonor = member.GetGraduateHonor();
            nMentorHonor = (int)(long)(nHonor * (double)0.1f);
        }
        if (member.User is PlayerCharacter trainee)
            trainee.TrainingCamp = null;
        PooledObject.FreePtr(ref toFree);
        Members.Remove(dwCharID);
        if (byJoinedLevel > 30 || nHonor == 0)
            return;
        foreach (TrainingCampMember other in Members.Values)
        {
            int nGain;
            if (other.IsLeader)
                nGain = nHonor;
            else if (other.IsMentor)
                nGain = nMentorHonor;
            else
                continue;
            if (nGain == 0)
                continue;
            other.Record!.HonorPoint = nGain + other.Record.HonorPoint;
            Msg notice = NewNotice(TrainingCampNotice.MemberValue);
            notice.WriteUInt32(other.CharID).WriteByte(TrainingCampNotice.ValueHonorPoint).WriteInt32(other.Record.HonorPoint);
            BroadcastToLocalMember(notice, 0);
        }
    }

    // -- the requests to the shard manager --------------------------------------------------------

    /// <summary>
    /// sub_5DE6C0 (the level, honor and model changes of a member): 0x7C81 {5, camp ID, CharID,
    /// kind BYTE, value} to the shard manager (kinds 2 / 6 the level, 3 the honor points, 7 the
    /// RefObjID).
    /// </summary>
    public static void SendMemberChanged(Game game, TrainingCampCommon camp, uint dwCharID, int nKind, uint dwValue)
    {
        Msg msg = new(TrainingCampOpcodes.MemberChange);
        msg.WriteByte(TrainingCampNotice.MemberValue).WriteUInt32(camp.GetID()).WriteUInt32(dwCharID);
        msg.WriteByte((byte)nKind).WriteUInt32(dwValue);
        game.ShardManagerSender(msg);
    }

    /// <summary>sub_5DE760 (the camp chat of CGObjChar::vf382): 0x7C81 {6, camp ID, 16, name, text} to the shard manager.</summary>
    public static void SendChat(Game game, string text, string name, TrainingCampCommon camp)
    {
        Msg msg = new(TrainingCampOpcodes.MemberChange);
        msg.WriteByte(TrainingCampNotice.Chat).WriteUInt32(camp.GetID()).WriteByte(16);
        msg.WriteString(name);
        msg.WriteString(text);
        game.ShardManagerSender(msg);
    }

    /// <summary>
    /// sub_5E42C0: the member whose name equals the name (case insensitive), null for a name
    /// shorter than two characters or no such member.
    /// </summary>
    /// <remarks>CompareStringA (LOCALE_USER_DEFAULT, NORM_IGNORECASE | NORM_IGNOREKANATYPE) is an ordinal case-insensitive compare here.</remarks>
    public static TrainingCampMember? FindMemberByName(TrainingCampCommon camp, string? name)
    {
        if (name == null || name.Length < 2)
            return null;
        foreach (TrainingCampMember member in camp.Members.Values)
        {
            if (string.Equals(member.Record!.CharName, name, StringComparison.OrdinalIgnoreCase))
                return member;
        }
        return null;
    }

    // -- the game server's members of CTrainingCampCommon ------------------------------------------

    /// <summary>
    /// sub_5DD350: the creation date plus seven days minus now, in seconds; a negative span gives
    /// 0 (and 0 without a record).
    /// </summary>
    public uint GetFirstWeekSecondsLeft(DateTime now)
    {
        if (Camp == null)
            return 0;
        long nSeconds = PlayerTrainingCamp.SecondsBetween(now, Camp.CreationDate, 604800);
        return nSeconds <= 0 ? 0 : (uint)nSeconds;
    }

    /// <summary>sub_5E44E0: the record's GraduateCount (no record asserts).</summary>
    public int GetGraduateCount()
    {
        if (Camp == null)
            Diagnostics.AssertFail("CTrainingCampCommon::GetGraduateCount: no record");
        return Camp?.GraduateCount ?? 0;
    }

    /// <summary>sub_5E43A0: the record's rank, 5 without one.</summary>
    public byte GetRank() => Camp != null ? Camp.Rank : (byte)5;
}

/// <summary>The kinds of the exp buffs (the byKind of UpdateExpBuff / OnSaveUpBuffChanged).</summary>
public static class TrainingCampBuffKind
{
    /// <summary>0 on (the donor's buff), 1 / 7 stay on, 5 / 8 / 9 off (8 graduated, 9 deleted), 10 a save of the state.</summary>
    public const byte On = 0, StayOn = 1, Expired = 5, StayOnExpired = 7, Graduated = 8, Deleted = 9, Save = 10;

    /// <summary>TrainingCamp_IsBuffWithoutDonor (sub_5E1E90): the kinds 5, 8 and 9.</summary>
    public static bool IsWithoutDonor(byte byKind) => byKind is 8 or 5 or 9;
}

/// <summary>The game server's members of TrainingCampMember (TrainingCamp.cpp).</summary>
public static class TrainingCampMembers
{
    /// <summary>sub_5DD3F0: the join date plus one day is not after now (false without a member or record).</summary>
    public static bool IsPastFirstDay(this TrainingCampMember? member, DateTime now)
    {
        if (member?.Record == null)
            return false;
        return PlayerTrainingCamp.SecondsBetween(now, member.Record.JoinDate, 86400) <= 0;
    }

    /// <summary>
    /// sub_5E3A20: the buffs of type 4 with a donor in the slots 1 ..; -1 for a slot without
    /// record ("Invalid CInstanceTrainingCampBuffStatus Ptr").
    /// </summary>
    public static int CountDonorBuffs(this TrainingCampMember member)
    {
        int nCount = 0;
        for (int i = 1; i < member.Buffs.Count; ++i)
        {
            InstanceTrainingCampBuffStatus? record = member.Buffs[i].Record;
            if (record == null)
            {
                Diagnostics.Log(LogFlags.Fatal, "Invalid CInstanceTrainingCampBuffStatus Ptr");
                return -1;
            }
            if (record.BuffType == 4 && record.DonorCharID != 0)
                ++nCount;
        }
        return nCount;
    }

    /// <summary>sub_5E38A0: the first slot after 0 (of the class's slot count) without a donor; null for none.</summary>
    /// <remarks>The original reads the record of the slot without a test; a slot without record is skipped here.</remarks>
    public static TrainingCampMemberBuffData? FindFreeBuff(this TrainingCampMember member)
    {
        int nSlots = member.GetBuffSlotCount();
        for (int i = 1; i < nSlots; ++i)
        {
            TrainingCampMemberBuffData buff = member.Buffs[i];
            if (buff.Record is { DonorCharID: 0 })
                return buff;
        }
        return null;
    }

    /// <summary>sub_5E3900: the first slot after 0 with a buff of type 4.</summary>
    public static TrainingCampMemberBuffData? FindDonorBuff(this TrainingCampMember member)
    {
        for (int i = 1; i < member.Buffs.Count; ++i)
        {
            if (member.Buffs[i].Record is { BuffType: 4 })
                return member.Buffs[i];
        }
        return null;
    }

    /// <summary>sub_5E3980: the first slot after 0 whose donor is the CharID.</summary>
    public static TrainingCampMemberBuffData? FindBuffByDonor(this TrainingCampMember member, uint dwDonorCharID)
    {
        for (int i = 1; i < member.Buffs.Count; ++i)
        {
            if (member.Buffs[i].Record is { } record && (uint)record.DonorCharID == dwDonorCharID)
                return member.Buffs[i];
        }
        return null;
    }

    /// <summary>
    /// sub_5E3760: the honor points change by the offset (dirty group 3); a negative sum asserts
    /// and leaves them. The points after it (0 without a record, asserted).
    /// </summary>
    public static int AddHonorPoint(this TrainingCampMember member, int nOffset)
    {
        if (member.Record == null)
        {
            Diagnostics.AssertFail("TrainingCampMember::AddHonorPoint: no record");
            return 0;
        }
        if (member.Record.HonorPoint + nOffset < 0)
            Diagnostics.AssertFail("TrainingCampMember::AddHonorPoint: negative");
        else
            member.Record.HonorPoint += nOffset;
        return member.Record.HonorPoint;
    }
}
