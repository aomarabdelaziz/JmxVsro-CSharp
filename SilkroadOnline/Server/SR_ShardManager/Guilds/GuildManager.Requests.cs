using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Votes;

namespace OpenVSRO.ShardManager.Guilds;

// The guild requests 0x78F7 and notifications 0x78FE of the game servers (Guild.cpp).
public sealed partial class GuildManager
{
    /// <summary>
    /// CGuildManager::OnGuildRequest (0x438260): 0x78F7 by its subtype
    /// (s_aGuildRequestHandler); an unknown subtype asserts.
    /// </summary>
    public void OnGuildRequest(Msg msg)
    {
        byte bySubType = msg.ReadByte();
        switch (bySubType)
        {
            case GuildRequestTypes.CreateGuild: OnCreateGuild(msg); break;
            case GuildRequestTypes.DisbandGuild: OnDisbandGuild(msg); break;
            case GuildRequestTypes.JoinGuild: OnJoinGuild(msg); break;
            case GuildRequestTypes.LeaveGuild: OnLeaveGuild(msg); break;
            case GuildRequestTypes.DonateSP: OnDonateSP(msg); break;
            case GuildRequestTypes.LevelUp: OnLevelUpGuild(msg); break;
            case GuildRequestTypes.UpdateNotice: OnUpdateNotice(msg); break;
            case GuildRequestTypes.UnionInvite: OnUnionInvite(msg); break;
            case GuildRequestTypes.UnionLeave: OnUnionLeave(msg); break;
            case GuildRequestTypes.UnionKick: OnUnionKick(msg); break;
            case GuildRequestTypes.DelegateMaster: OnDelegateMaster(msg); break;
            case GuildRequestTypes.UpdatePermissions: OnUpdatePermissions(msg); break;
            case GuildRequestTypes.MasterVoteStart: OnMasterVoteStart(msg); break;
            case GuildRequestTypes.GuildWarRecordUpdate: OnGuildWarRecordUpdate(msg); break;
            case GuildRequestTypes.MemberOnlineState: OnMemberOnlineState(msg); break;
            case GuildRequestTypes.MemberInfoUpdate: OnMemberInfoUpdate(msg); break;
            case GuildRequestTypes.GuildCrestUpload: OnGuildCrestRequest38(msg); break;
            case GuildRequestTypes.GuildCrestRemove: OnGuildCrestUpdate(msg); break;
            case GuildRequestTypes.UnionCrestUpload: OnUnionCrestRequest40(msg); break;
            case GuildRequestTypes.UnionCrestRemove: OnUnionCrestUpdate(msg); break;
            case GuildRequestTypes.DonateSPWithAck: OnDonateSP42(msg); break;
            case GuildRequestTypes.GiveMercenaryAbility: OnGiveMercenaryAbility(msg); break;
            case GuildRequestTypes.UpdateGuildSP: OnUpdateGuildSP(msg); break;
            case GuildRequestTypes.OffsetGP: OnOffsetGP(msg); break;
            case GuildRequestTypes.SetSiegeAuthority: OnSetSiegeAuthority(msg); break;
            case GuildRequestTypes.GuildWarBegin: OnGuildWarBegin(msg); break;
            case GuildRequestTypes.OffsetGPAndLevel: OnOffsetGPAndLevel(msg); break;
            default:
                Diagnostics.AssertFail($"CGuildManager::OnGuildRequest: subtype {bySubType}");
                break;
        }
    }

    /// <summary>CGuildManager::OnGuildNotify (0x438660): 0x78FE subtypes 6, 7 and 29; any other asserts.</summary>
    public void OnGuildNotify(Msg msg)
    {
        byte bySubType = msg.ReadByte();
        if (bySubType == GuildGsNotifyTypes.RefreshMemberStatus)
            OnRefreshMemberStatus(msg);
        else if (bySubType == GuildGsNotifyTypes.MemberRelay)
            OnMemberRelay(msg);
        else if (bySubType == GuildGsNotifyTypes.GuildWarCombatResult)
            OnGuildWarCombatResult(msg);
        else
            Diagnostics.AssertFail($"CGuildManager::OnGuildNotify: subtype {bySubType}");
    }

    /// <summary>CGuildManager::OnRefreshMemberStatus (0x4386c0): {guild, CharID, BYTE type, DWORD value}; the rest is left for an unknown guild.</summary>
    private void OnRefreshMemberStatus(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
            return;
        uint dwCharID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        uint dwValue = msg.ReadUInt32();
        guild.RefreshMemberStatus(dwCharID, byType, dwValue, null);
    }

    /// <summary>CGuildManager::OnMemberRelay (0x438770): {guild, ...} to <see cref="Guild.OnMemberMsgRelay"/>.</summary>
    private void OnMemberRelay(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        FindGuildT(dwGuildID)?.OnMemberMsgRelay(msg);
    }

    /// <summary>
    /// Subtype 0, CGuildManager::OnCreateGuild (0x43b530): {request, JID, name, CharID}: the
    /// name check, _Guild_Create, the new guild loaded; the user gets the guild, the game servers
    /// 0x38F5 subtype 0, the requester {1, guild ID}, then the creator's online state.
    /// </summary>
    private void OnCreateGuild(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        string name = msg.ReadString();
        uint dwCharID = msg.ReadUInt32();
        ushort wResult;
        User? user = _services.Users.FindUserByJID(dwJID);
        uint dwGuildID = 0;
        Guild? guild = null;
        if (user == null)
        {
            wResult = GuildResults.CreatorNotFound;
        }
        else if ((wResult = IsValidGuildName(name)) == GuildResults.Ok &&
                 (wResult = DBCreateGuild(dwCharID, out dwGuildID, name)) == GuildResults.Ok)
        {
            InstanceGuild? record = null;
            if (dwGuildID == 0 || (record = LoadGuildById(dwGuildID)) == null || (guild = CreateGuild(record) as Guild) == null)
            {
                Diagnostics.AssertFail("CGuildManager::OnCreateGuild: load");
                wResult = GuildResults.Failed;
            }
        }
        if (wResult != GuildResults.Ok)
        {
            msg.SkipRemaining();
            SendAckResult(dwSessionID, dwRequestID, wResult);
            return;
        }
        if (guild!.FindMember(dwCharID) == null)
            Diagnostics.AssertFail("CGuildManager::OnCreateGuild: no member");
        user!.GuildID = dwGuildID;
        SendCreateResult(dwGuildID);
        SendAck(dwSessionID, GuildMessages.Ack(dwRequestID).WriteByte(1).WriteUInt32(dwGuildID));
        guild.RefreshMemberStatus(dwCharID, 2, 0, user);
    }

    /// <summary>
    /// Subtype 1, CGuildManager::OnDisbandGuild (0x4387a0): {request, guild, CharID}: only the
    /// master; a guild in a union leaves it first (0x38F5 subtype 18, and the disbanding when the
    /// union ends), then the guild is deleted (subtype 1).
    /// </summary>
    private void OnDisbandGuild(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else if (guild.FindMember(dwCharID) == null)
        {
            wResult = GuildResults.MemberNotFound;
        }
        else if (!guild.FindMember(dwCharID)!.IsMaster)
        {
            wResult = GuildResults.NotMaster;
        }
        else
        {
            wResult = GuildResults.Ok;
            if (guild.GetAllianceID() != 0)
            {
                uint dwAllianceID = guild.GetAllianceID();
                if (FindAlliance(dwAllianceID) == null)
                {
                    wResult = GuildResults.NotInUnion;
                }
                else
                {
                    byte byLeave = 1;
                    wResult = guild.LeaveUnion(ref byLeave);
                    if (wResult == GuildResults.Ok)
                    {
                        SendUnionGuildRemoved(dwAllianceID, dwGuildID, 1);
                        if (byLeave == 3)
                            SendUnionDisbanded(dwAllianceID);
                    }
                }
            }
            if (wResult == GuildResults.Ok)
            {
                wResult = DeleteGuild(dwGuildID, dwCharID);
                if (wResult == GuildResults.Ok)
                    SendDisbandResult(dwGuildID);
            }
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 2, CGuildManager::OnJoinGuild (0x43b320): {request, guild, JID}: the member limit,
    /// _Guild_AddMember and the new member record; the user gets the guild, the game servers
    /// 0x38F5 subtype 2, the requester {1}, then the member's online state.
    /// </summary>
    private void OnJoinGuild(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        ushort wResult;
        User? user = _services.Users.FindUserByJID(dwJID);
        Guild? guild = null;
        uint dwCharID = 0;
        InstanceGuildMember? record = null;
        if (user == null)
        {
            wResult = GuildResults.MemberNotFound;
        }
        else if ((guild = FindGuildT(dwGuildID)) == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else if (guild.IsMemberCountFull())
        {
            wResult = GuildResults.GuildFull;
        }
        else if ((dwCharID = user.CharID) == 0)
        {
            Diagnostics.AssertFail("CGuildManager::OnJoinGuild: no CharID");
            wResult = GuildResults.Failed;
        }
        else if ((wResult = DBAddMember(dwGuildID, dwCharID)) == GuildResults.Ok &&
                 (record = LoadMemberRecord(dwCharID, dwGuildID)) == null)
        {
            Diagnostics.AssertFail("CGuildManager::OnJoinGuild: member record");
            wResult = GuildResults.Failed;
        }
        if (wResult != GuildResults.Ok)
        {
            msg.SkipRemaining();
            SendAckResult(dwSessionID, dwRequestID, wResult);
            return;
        }
        user!.GuildID = dwGuildID;
        guild!.AddMember(1, record!, user);
        SendJoinResult(dwGuildID, record!);
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
        guild.RefreshMemberStatus(dwCharID, 2, 0, user);
    }

    /// <summary>Subtype 3, CGuildManager::OnLeaveGuild (0x438980): {request, guild, CharID, BYTE reason}: <see cref="RemoveMember"/>.</summary>
    private void OnLeaveGuild(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        SendAckResult(dwSessionID, dwRequestID, RemoveMember(dwGuildID, dwCharID, byReason));
    }

    /// <summary>
    /// Subtype 8, CGuildManager::OnDonateSP (0x438ad0): {guild, CharID, amount}, no answer:
    /// 0x38F5 subtype 8 on success, otherwise "SP DONATION FAILED!!" (not for 0x4C2D).
    /// </summary>
    private void OnDonateSP(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        int nAmount = msg.ReadInt32();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            wResult = guild.DonateGP(nAmount, dwCharID);
            if (wResult == GuildResults.Ok)
            {
                SendDonateSPResult(dwGuildID, dwCharID, nAmount);
                return;
            }
            if (wResult == GuildResults.DonateSilent)
                return;
        }
        Log.Printf(LogFlags.FatalToFile,
            $"SP DONATION FAILED!! GUILDID[{(int)dwGuildID}] CHAR[{(int)dwCharID}] STUFF[{nAmount}] ERROR[{wResult}]");
    }

    /// <summary>
    /// Subtype 9, CGuildManager::OnLevelUpGuild (0x438bb0): {request, guild}: the level-up
    /// (0x38F5 subtype 9), the GP history row of the master (subtype 53; a failure is logged),
    /// the history trimmed above 100 rows (subtype 54), then the answer {1}.
    /// </summary>
    private void OnLevelUpGuild(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.GuildNotFound);
            return;
        }
        if (guild.Record == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.NoRecord);
            return;
        }
        byte byOldLevel = guild.GetLevel();
        ushort wResult = guild.LevelUp();
        if (wResult != GuildResults.Ok)
        {
            SendAckResult(dwSessionID, dwRequestID, wResult);
            return;
        }
        SendLevelUpResult(dwGuildID, guild.GetLevel(), guild.Record.GatheredSP);
        // SM-200: the stored master character ID also works when the master is offline.
        // The level change has committed, so a missing history row cannot undo its result.
        if (guild.MasterRecord != null &&
            AddGPHistoryForCharacter(guild, (uint)guild.MasterRecord.CharID, Guild.LevelUpGP[byOldLevel], 5) == GuildResults.Ok)
        {
            SendGuildInfo53(dwGuildID);
        }
        else
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to record level-up GP history for guild {(int)dwGuildID}");
        }
        TrimGPHistory(guild, dwGuildID);
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
    }

    /// <summary>Subtype 10, CGuildManager::OnUpdateNotice (0x438d80): {request, guild, title, notice}; 0x38F5 subtype 10 on success.</summary>
    private void OnUpdateNotice(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        string title = msg.ReadString();
        string notice = msg.ReadString();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            wResult = guild.UpdateNotice(title, notice);
            if (wResult == GuildResults.Ok)
                SendNoticeUpdated(dwGuildID, title, notice);
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 19, CGuildManager::OnDelegateMaster (0x439550): {request, guild, CharID}: the
    /// member becomes master (0x38F5 subtype 19). A guild without master record answers 2.
    /// </summary>
    private void OnDelegateMaster(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        ushort wResult = GuildResults.Failed;
        Guild? guild = FindGuildT(dwGuildID);
        InstanceGuildMember? oldMaster;
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else if ((oldMaster = guild.MasterRecord) != null)
        {
            GuildMember? member = guild.FindMember(dwCharID);
            if (member == null || member.Record == oldMaster)
            {
                wResult = GuildResults.NoRecord;
            }
            else
            {
                wResult = guild.DelegateMaster(member.Record, oldMaster);
                if (wResult == GuildResults.Ok)
                    SendMasterDelegated(dwGuildID, dwCharID, (uint)oldMaster.CharID);
            }
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// The permission list of subtype 20: {BYTE count, {CharID, permission} per entry}
    /// (CGuildManager::OnUpdatePermissions).
    /// </summary>
    public static List<(uint CharID, uint Permission)> ReadPermissions(Msg msg)
    {
        byte byCount = msg.ReadByte();
        List<(uint CharID, uint Permission)> permissions = new(byCount);
        for (int i = 0; i < byCount; ++i)
        {
            uint dwCharID = msg.ReadUInt32();
            uint dwPermission = msg.ReadUInt32();
            permissions.Add((dwCharID, dwPermission));
        }
        return permissions;
    }

    /// <summary>
    /// Subtype 20, CGuildManager::OnUpdatePermissions (0x4396f0): {request, guild, BYTE count,
    /// {CharID, permission}...}; 0x38F5 subtype 20 on success. The list is not read for an
    /// unknown guild.
    /// </summary>
    private void OnUpdatePermissions(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.GuildNotFound);
            return;
        }
        List<(uint CharID, uint Permission)> permissions = ReadPermissions(msg);
        ushort wResult = guild.UpdateMemberPermissions(permissions);
        if (wResult != GuildResults.Ok)
        {
            SendAckResult(dwSessionID, dwRequestID, wResult);
            return;
        }
        SendPermissionsUpdated(permissions, dwGuildID);
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
    }

    /// <summary>
    /// Subtype 21, CGuildManager::OnMasterVoteStart (0x4399b0): {request, guild}: a new vote
    /// (0x4C34 when none can be created) with the master candidates; 0x3908 {1, vote} and {1} on
    /// success, otherwise the vote is removed again.
    /// </summary>
    private void OnMasterVoteStart(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            Vote? vote = _services.Votes.CreateVote(dwGuildID);
            if (vote == null)
            {
                wResult = GuildResults.VoteCreateFailed;
            }
            else
            {
                wResult = guild.DBIsMasterCandidates(vote);
                if (wResult == GuildResults.Ok)
                {
                    SendVoteStarted(vote);
                    SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
                    return;
                }
                _services.Votes.RemoveVote(vote);
            }
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>Subtype 36, CGuildManager::OnMemberOnlineState (0x439ff0): {request, guild, CharID, BYTE type}: the guild lock (0x38F5 subtype 36).</summary>
    private void OnMemberOnlineState(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            wResult = guild.SetMemberOnline(dwCharID, byType);
            if (wResult == GuildResults.Ok)
                SendMemberOnlineState(dwGuildID, dwCharID, byType);
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>Subtype 37, CGuildManager::OnMemberInfoUpdate (0x43a160): {request, guild, CharID, nickname} (0x38F5 subtype 37).</summary>
    private void OnMemberInfoUpdate(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        string nickname = msg.ReadString();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            wResult = guild.DBUpdateMember(dwCharID, nickname);
            if (wResult == GuildResults.Ok)
                SendMemberInfoUpdated(nickname, dwGuildID, dwCharID);
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 42, CGuildManager::OnDonateSP42 (0x43a930): {request, guild, CharID, amount}:
    /// 0x38F5 subtype 8 and {1} on success; otherwise "SP DONATION FAILED!!" and the error.
    /// </summary>
    private void OnDonateSP42(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        int nAmount = msg.ReadInt32();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            wResult = guild.DonateGP(nAmount, dwCharID);
            if (wResult == GuildResults.Ok)
            {
                SendDonateSPResult(dwGuildID, dwCharID, nAmount);
                SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
                return;
            }
        }
        Log.Printf(LogFlags.FatalToFile,
            $"SP DONATION FAILED!! GUILDID[{(int)dwGuildID}] CHAR[{(int)dwCharID}] STUFF[{nAmount}] ERROR[{wResult}]");
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 43, CGuildManager::OnGiveMercenaryAbility (0x43aac0): {request, guild, CharID,
    /// BYTE ability}: 0x38F5 subtype 43 and {1, DWORD gold cost} on success; otherwise "GIVE
    /// MERCENARY ABILITY FAILED!!" and the error.
    /// </summary>
    private void OnGiveMercenaryAbility(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byAbility = msg.ReadByte();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            wResult = guild.SetMercenaryAttr(byAbility, out uint dwGold, out _);
            if (wResult == GuildResults.Ok)
            {
                SendMercenaryAbilityResult(dwGuildID, guild.Record!.MercenaryAttr, guild.Record.GatheredSP);
                SendAck(dwSessionID, GuildMessages.Ack(dwRequestID).WriteByte(1).WriteUInt32(dwGold));
                return;
            }
        }
        Log.Printf(LogFlags.FatalToFile,
            $"GIVE MERCENARY ABILITY FAILED!! GUILDID[{(int)dwGuildID}] CHAR[{(int)dwCharID}] ABILITY[{byAbility}] ERROR[{wResult}]");
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }
}
