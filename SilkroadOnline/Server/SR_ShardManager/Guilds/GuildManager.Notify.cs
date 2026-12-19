using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Util;
using OpenVSRO.ShardManager.Votes;

namespace OpenVSRO.ShardManager.Guilds;

// The notifications 0x38F5 to the game servers (CGuildManager::Send*, Guild.cpp); the message
// layouts are in GuildMessages.
public sealed partial class GuildManager
{
    /// <summary>CGuildManager::SendCreateResult: subtype 0.</summary>
    public void SendCreateResult(uint dwGuildID) => Broadcast(GuildMessages.GuildOnly(GuildNotifyTypes.Created, dwGuildID));

    /// <summary>CGuildManager::SendDisbandResult: subtype 1.</summary>
    public void SendDisbandResult(uint dwGuildID) => Broadcast(GuildMessages.GuildOnly(GuildNotifyTypes.Disbanded, dwGuildID));

    /// <summary>CGuildManager::SendJoinResult: subtype 2.</summary>
    public void SendJoinResult(uint dwGuildID, InstanceGuildMember record) => Broadcast(GuildMessages.Joined(dwGuildID, record));

    /// <summary>CGuildManager::SendLeaveResult: subtype 3.</summary>
    public void SendLeaveResult(uint dwGuildID, uint dwCharID, byte byReason) =>
        Broadcast(GuildMessages.Left(dwGuildID, dwCharID, byReason));

    /// <summary>CGuildManager::SendDonateSPResult: subtype 8.</summary>
    public void SendDonateSPResult(uint dwGuildID, uint dwCharID, int nAmount) =>
        Broadcast(GuildMessages.DonatedSP(dwGuildID, dwCharID, nAmount));

    /// <summary>CGuildManager::SendLevelUpResult: subtype 9.</summary>
    public void SendLevelUpResult(uint dwGuildID, byte byLevel, int nGatheredSP) =>
        Broadcast(GuildMessages.LevelUp(dwGuildID, byLevel, nGatheredSP));

    /// <summary>CGuildManager::SendNoticeUpdated: subtype 10.</summary>
    public void SendNoticeUpdated(uint dwGuildID, string title, string notice) =>
        Broadcast(GuildMessages.Notice(dwGuildID, title, notice));

    /// <summary>CGuildManager::SendUnionCreated: subtype 11.</summary>
    public void SendUnionCreated(uint dwAllianceID, uint dwMasterGuildID, uint dwMemberGuildID) =>
        Broadcast(GuildMessages.UnionCreated(dwAllianceID, dwMasterGuildID, dwMemberGuildID));

    /// <summary>CGuildManager::SendUnionGuildAdded: subtype 13.</summary>
    public void SendUnionGuildAdded(uint dwAllianceID, uint dwGuildID, byte bySlot) =>
        Broadcast(GuildMessages.UnionGuildAdded(dwAllianceID, dwGuildID, bySlot));

    /// <summary>CGuildManager::SendUnionGuildRemoved: subtype 18 (reason 1 left, 2 kicked).</summary>
    public void SendUnionGuildRemoved(uint dwAllianceID, uint dwGuildID, byte byReason) =>
        Broadcast(GuildMessages.UnionGuildRemoved(dwAllianceID, dwGuildID, byReason));

    /// <summary>CGuildManager::SendUnionDisbanded: subtype 18 reason 3.</summary>
    public void SendUnionDisbanded(uint dwAllianceID) => Broadcast(GuildMessages.UnionDisbanded(dwAllianceID));

    /// <summary>CGuildManager::SendMasterDelegated: subtype 19.</summary>
    public void SendMasterDelegated(uint dwGuildID, uint dwNewMasterCharID, uint dwOldMasterCharID) =>
        Broadcast(GuildMessages.MasterDelegated(dwGuildID, dwNewMasterCharID, dwOldMasterCharID));

    /// <summary>CGuildManager::SendPermissionsUpdated: subtype 20.</summary>
    public void SendPermissionsUpdated(IReadOnlyList<(uint CharID, uint Permission)> permissions, uint dwGuildID) =>
        Broadcast(GuildMessages.Permissions(permissions, dwGuildID));

    /// <summary>CGuildManager::SendGuildWarBegun: subtype 25 with the packed local time.</summary>
    public void SendGuildWarBegun(InstanceGuildWar war) => Broadcast(GuildMessages.GuildWarBegun(war, PackedDateTime.GetLocal()));

    /// <summary>CGuildManager::SendHostileResult: subtype 26.</summary>
    public void SendHostileResult(uint dwWarID, uint dwGuildID) => Broadcast(GuildMessages.Hostile(dwWarID, dwGuildID));

    /// <summary>CGuildManager::SendGuildWarEnded: subtype 28.</summary>
    public void SendGuildWarEnded(uint dwWarID, uint dwWinnerGuildID) => Broadcast(GuildMessages.GuildWarEnded(dwWarID, dwWinnerGuildID));

    /// <summary>CGuildManager::SendGuildWarCombatResult: subtype 29.</summary>
    public void SendGuildWarCombatResult(string victimName, GuildMember killer, uint dwWarID, int nPoint, GuildMember victim,
                                         string killerName) =>
        Broadcast(GuildMessages.GuildWarCombatResult(dwWarID, nPoint, killer.Record!.GuildID, killer.CharID, killerName,
                                                     victim.Record!.GuildID, victim.CharID, victimName));

    /// <summary>CGuildManager::SendGuildWarRecordUpdated: subtype 30.</summary>
    public void SendGuildWarRecordUpdated(uint dwGuildID, int nBooty) => Broadcast(GuildMessages.GuildWarRecord(dwGuildID, nBooty));

    /// <summary>CGuildManager::SendGuildRenamed: subtype 33.</summary>
    public void SendGuildRenamed(string name, uint dwGuildID) => Broadcast(GuildMessages.Renamed(name, dwGuildID));

    /// <summary>CGuildManager::SendMemberRenamed: subtype 34.</summary>
    public void SendMemberRenamed(string name, uint dwGuildID, uint dwCharID) =>
        Broadcast(GuildMessages.MemberRenamed(name, dwGuildID, dwCharID));

    /// <summary>CGuildManager::SendMemberOnlineState: subtype 36.</summary>
    public void SendMemberOnlineState(uint dwGuildID, uint dwCharID, byte byState) =>
        Broadcast(GuildMessages.MemberOnlineState(dwGuildID, dwCharID, byState));

    /// <summary>CGuildManager::SendMemberInfoUpdated: subtype 37.</summary>
    public void SendMemberInfoUpdated(string nickname, uint dwGuildID, uint dwCharID) =>
        Broadcast(GuildMessages.MemberInfo(nickname, dwGuildID, dwCharID));

    /// <summary>CGuildManager::SendGuildCrestResult: subtype 38, 39 for revision 0.</summary>
    public void SendGuildCrestResult(uint dwGuildID, int nCrestRev) => Broadcast(GuildMessages.GuildCrest(dwGuildID, nCrestRev));

    /// <summary>CGuildManager::SendUnionCrestResult: subtype 40, 41 for revision 0.</summary>
    public void SendUnionCrestResult(uint dwAllianceID, int nCrestRev) => Broadcast(GuildMessages.UnionCrest(dwAllianceID, nCrestRev));

    /// <summary>CGuildManager::SendMercenaryAbilityResult: subtype 43.</summary>
    public void SendMercenaryAbilityResult(uint dwGuildID, byte byAttr, int nGatheredSP) =>
        Broadcast(GuildMessages.MercenaryAbility(dwGuildID, byAttr, nGatheredSP));

    /// <summary>CGuildManager::SendGPUpdated: subtype 44.</summary>
    public void SendGPUpdated(uint dwGuildID, int nGatheredSP) => Broadcast(GuildMessages.GPUpdated(dwGuildID, nGatheredSP));

    /// <summary>CVoteManager::SendVoteStarted (0x43d4a0, misnamed): 0x3908 {1, vote}.</summary>
    public void SendVoteStarted(Vote vote)
    {
        Msg msg = new Msg(GuildOpcodes.VoteNotify).WriteByte(1);
        vote.WriteToMsg(msg);
        Broadcast(msg);
    }
}
