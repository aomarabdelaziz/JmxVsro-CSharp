using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Guilds;

namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The opcodes of the guild code (Guild.h, CrestUploader.h, Vote.cpp).</summary>
public static class GuildOpcodes
{
    /// <summary>GUILD_MSG_REQUEST: game server -&gt; shard {BYTE subtype, ...}.</summary>
    public const ushort Request = 0x78F7;
    /// <summary>GUILD_MSG_ACK: shard -&gt; game server {DWORD request ID, BYTE result, ...}.</summary>
    public const ushort Ack = 0xB8F7;
    /// <summary>GUILD_MSG_GS_NOTIFY: game server -&gt; shard {BYTE subtype, ...}.</summary>
    public const ushort GsNotify = 0x78FE;
    /// <summary>GUILD_MSG_NOTIFY: shard -&gt; game servers {BYTE subtype, ...}.</summary>
    public const ushort Notify = 0x38F5;
    /// <summary>The guild master vote notification (CGuildManager::SendVoteStarted: subtype 1).</summary>
    public const ushort VoteNotify = 0x3908;
    /// <summary>CREST_MSG_UPLOAD: the crest uploader's request and answer.</summary>
    public const ushort CrestUpload = 0x380E;
}

/// <summary>The subtypes of a guild request 0x78F7 (s_aGuildRequestHandler).</summary>
public static class GuildRequestTypes
{
    public const byte CreateGuild = 0;
    public const byte DisbandGuild = 1;
    public const byte JoinGuild = 2;
    public const byte LeaveGuild = 3;
    public const byte DonateSP = 8;
    public const byte LevelUp = 9;
    public const byte UpdateNotice = 10;
    public const byte UnionInvite = 11;
    public const byte UnionLeave = 16;
    public const byte UnionKick = 17;
    public const byte DelegateMaster = 19;
    public const byte UpdatePermissions = 20;
    public const byte MasterVoteStart = 21;
    public const byte GuildWarRecordUpdate = 30;
    public const byte MemberOnlineState = 36;
    public const byte MemberInfoUpdate = 37;
    public const byte GuildCrestUpload = 38;
    public const byte GuildCrestRemove = 39;
    public const byte UnionCrestUpload = 40;
    public const byte UnionCrestRemove = 41;
    public const byte DonateSPWithAck = 42;
    public const byte GiveMercenaryAbility = 43;
    public const byte UpdateGuildSP = 44;
    public const byte OffsetGP = 45;
    public const byte SetSiegeAuthority = 46;
    public const byte GuildWarBegin = 50;
    public const byte OffsetGPAndLevel = 53;
}

/// <summary>The subtypes of a guild notification of a game server 0x78FE (CGuildManager::OnGuildNotify).</summary>
public static class GuildGsNotifyTypes
{
    public const byte RefreshMemberStatus = 6;
    public const byte MemberRelay = 7;
    public const byte GuildWarCombatResult = 29;
}

/// <summary>The subtypes of the guild notification 0x38F5 to the game servers.</summary>
public static class GuildNotifyTypes
{
    public const byte Created = 0;
    public const byte Disbanded = 1;
    public const byte Joined = 2;
    public const byte Left = 3;
    public const byte MemberStatus = 6;
    public const byte MemberRelay = 7;
    public const byte DonatedSP = 8;
    public const byte LevelUp = 9;
    public const byte Notice = 10;
    public const byte UnionCreated = 11;
    public const byte UnionGuildAdded = 13;
    public const byte UnionGuildRemoved = 18;
    public const byte MasterDelegated = 19;
    public const byte Permissions = 20;
    public const byte GuildWarBegun = 25;
    public const byte Hostile = 26;
    public const byte GuildWarEnded = 28;
    public const byte GuildWarCombatResult = 29;
    public const byte GuildWarRecord = 30;
    public const byte GuildWarState = 31;
    public const byte Reloaded = 32;
    public const byte Renamed = 33;
    public const byte MemberRenamed = 34;
    public const byte MemberOnlineState = 36;
    public const byte MemberInfo = 37;
    public const byte GuildCrest = 38;
    public const byte UnionCrest = 40;
    public const byte MercenaryAbility = 43;
    public const byte GPUpdated = 44;
    public const byte SiegeAuthority = 46;
    public const byte SiegeAuthorityReset = 47;
    public const byte GPHistory = 53;
    public const byte GPHistoryPopped = 54;
}

/// <summary>
/// The guild messages of the shard manager: the answer 0xB8F7 and the notifications 0x38F5 of
/// Guild.cpp (CGuildManager::Send*) and GuildSiegeAuthority.cpp, the crest data and the guild war
/// record on the wire.
/// </summary>
public static class GuildMessages
{
    /// <summary>The size of a crest (CREST_SIZE).</summary>
    public const int CrestSize = 0x100;

    /// <summary>The union leave reason of a disbanded union (SendUnionDisbanded).</summary>
    public const byte UnionDisbandedReason = 3;

    /// <summary>CGuildManager::SendErrorB8F7 (0x438010, AllocAck): a new 0xB8F7 {DWORD request ID}.</summary>
    public static Msg Ack(uint dwRequestID) => new Msg(GuildOpcodes.Ack).WriteUInt32(dwRequestID);

    /// <summary>SendAckResult (Guild.cpp): 0xB8F7 {request, BYTE 1} for success (1), else {request, BYTE 2, WORD result}.</summary>
    public static Msg AckResult(uint dwRequestID, ushort wResult)
    {
        Msg ack = Ack(dwRequestID);
        if (wResult == GuildResults.Ok)
            ack.WriteByte(1);
        else
            ack.WriteByte(2).WriteUInt16(wResult);
        return ack;
    }

    /// <summary>AllocNotify (Guild.cpp): a new 0x38F5 {BYTE subtype}.</summary>
    public static Msg Notify(byte bySubType) => new Msg(GuildOpcodes.Notify).WriteByte(bySubType);

    /// <summary>Subtypes 0 / 1 (SendCreateResult / SendDisbandResult): {guild}.</summary>
    public static Msg GuildOnly(byte bySubType, uint dwGuildID) => Notify(bySubType).WriteUInt32(dwGuildID);

    /// <summary>Subtype 2 (SendJoinResult): {guild, member record}.</summary>
    public static Msg Joined(uint dwGuildID, InstanceGuildMember record)
    {
        Msg msg = Notify(GuildNotifyTypes.Joined).WriteUInt32(dwGuildID);
        record.WriteToMsg(msg);
        return msg;
    }

    /// <summary>Subtype 3 (SendLeaveResult): {guild, CharID, BYTE reason}.</summary>
    public static Msg Left(uint dwGuildID, uint dwCharID, byte byReason) =>
        Notify(GuildNotifyTypes.Left).WriteUInt32(dwGuildID).WriteUInt32(dwCharID).WriteByte(byReason);

    /// <summary>Subtype 6 (CGuild::RefreshMemberStatus): {guild, CharID, BYTE type, DWORD value}.</summary>
    public static Msg MemberStatus(uint dwGuildID, uint dwCharID, byte byType, uint dwValue) =>
        Notify(GuildNotifyTypes.MemberStatus).WriteUInt32(dwGuildID).WriteUInt32(dwCharID).WriteByte(byType).WriteUInt32(dwValue);

    /// <summary>Subtype 7 (CGuild::OnMemberMsgRelay): {guild, BYTE type, from, text}.</summary>
    public static Msg MemberRelay(uint dwGuildID, byte byType, string from, string text) =>
        Notify(GuildNotifyTypes.MemberRelay).WriteUInt32(dwGuildID).WriteByte(byType).WriteString(from).WriteString(text);

    /// <summary>Subtype 8 (SendDonateSPResult): {guild, CharID, amount}.</summary>
    public static Msg DonatedSP(uint dwGuildID, uint dwCharID, int nAmount) =>
        Notify(GuildNotifyTypes.DonatedSP).WriteUInt32(dwGuildID).WriteUInt32(dwCharID).WriteInt32(nAmount);

    /// <summary>Subtype 9 (SendLevelUpResult): {guild, BYTE 0x0C, BYTE level, gathered SP}.</summary>
    public static Msg LevelUp(uint dwGuildID, byte byLevel, int nGatheredSP) =>
        Notify(GuildNotifyTypes.LevelUp).WriteUInt32(dwGuildID).WriteByte(0x0C).WriteByte(byLevel).WriteInt32(nGatheredSP);

    /// <summary>Subtype 10 (SendNoticeUpdated): {guild, BYTE 0x10, title, notice}.</summary>
    public static Msg Notice(uint dwGuildID, string title, string notice) =>
        Notify(GuildNotifyTypes.Notice).WriteUInt32(dwGuildID).WriteByte(0x10).WriteString(title).WriteString(notice);

    /// <summary>Subtype 11 (SendUnionCreated): {alliance, master guild, member guild}.</summary>
    public static Msg UnionCreated(uint dwAllianceID, uint dwMasterGuildID, uint dwMemberGuildID) =>
        Notify(GuildNotifyTypes.UnionCreated).WriteUInt32(dwAllianceID).WriteUInt32(dwMasterGuildID).WriteUInt32(dwMemberGuildID);

    /// <summary>Subtype 13 (SendUnionGuildAdded): {alliance, guild, BYTE slot}.</summary>
    public static Msg UnionGuildAdded(uint dwAllianceID, uint dwGuildID, byte bySlot) =>
        Notify(GuildNotifyTypes.UnionGuildAdded).WriteUInt32(dwAllianceID).WriteUInt32(dwGuildID).WriteByte(bySlot);

    /// <summary>Subtype 18 (SendUnionGuildRemoved): {BYTE reason, alliance, guild}; reason 3 asserts (it is the disbanding).</summary>
    public static Msg UnionGuildRemoved(uint dwAllianceID, uint dwGuildID, byte byReason)
    {
        if (byReason == UnionDisbandedReason)
            Diagnostics.AssertFail("CGuildManager::SendUnionGuildRemoved: reason 3");
        return Notify(GuildNotifyTypes.UnionGuildRemoved).WriteByte(byReason).WriteUInt32(dwAllianceID).WriteUInt32(dwGuildID);
    }

    /// <summary>Subtype 18 with reason 3 (SendUnionDisbanded): {BYTE 3, alliance}.</summary>
    public static Msg UnionDisbanded(uint dwAllianceID) =>
        Notify(GuildNotifyTypes.UnionGuildRemoved).WriteByte(UnionDisbandedReason).WriteUInt32(dwAllianceID);

    /// <summary>Subtype 19 (SendMasterDelegated): {guild, new master, old master}.</summary>
    public static Msg MasterDelegated(uint dwGuildID, uint dwNewMasterCharID, uint dwOldMasterCharID) =>
        Notify(GuildNotifyTypes.MasterDelegated).WriteUInt32(dwGuildID).WriteUInt32(dwNewMasterCharID).WriteUInt32(dwOldMasterCharID);

    /// <summary>Subtype 20 (SendPermissionsUpdated): {guild, BYTE count, {CharID, permission} per entry}.</summary>
    public static Msg Permissions(IReadOnlyList<(uint CharID, uint Permission)> permissions, uint dwGuildID)
    {
        Msg msg = Notify(GuildNotifyTypes.Permissions).WriteUInt32(dwGuildID).WriteByte((byte)permissions.Count);
        for (int i = 0; i < permissions.Count; ++i)
            msg.WriteUInt32(permissions[i].CharID).WriteUInt32(permissions[i].Permission);
        return msg;
    }

    /// <summary>Subtype 25 (SendGuildWarBegun): {war record (<see cref="WriteGuildWar"/>), DWORD packed now}.</summary>
    public static Msg GuildWarBegun(InstanceGuildWar war, uint dwNow)
    {
        Msg msg = Notify(GuildNotifyTypes.GuildWarBegun);
        WriteGuildWar(msg, war);
        return msg.WriteUInt32(dwNow);
    }

    /// <summary>Subtype 26 (SendHostileResult): {war, guild}.</summary>
    public static Msg Hostile(uint dwWarID, uint dwGuildID) =>
        Notify(GuildNotifyTypes.Hostile).WriteUInt32(dwWarID).WriteUInt32(dwGuildID);

    /// <summary>Subtype 28 (SendGuildWarEnded): {war, winner guild}.</summary>
    public static Msg GuildWarEnded(uint dwWarID, uint dwWinnerGuildID) =>
        Notify(GuildNotifyTypes.GuildWarEnded).WriteUInt32(dwWarID).WriteUInt32(dwWinnerGuildID);

    /// <summary>
    /// Subtype 29 (SendGuildWarCombatResult): {war, points, killer guild, killer CharID, killer
    /// name, victim guild, victim CharID, victim name}.
    /// </summary>
    public static Msg GuildWarCombatResult(uint dwWarID, int nPoint, int nKillerGuildID, uint dwKillerCharID, string killerName,
                                           int nVictimGuildID, uint dwVictimCharID, string victimName) =>
        Notify(GuildNotifyTypes.GuildWarCombatResult).WriteUInt32(dwWarID).WriteInt32(nPoint)
            .WriteInt32(nKillerGuildID).WriteUInt32(dwKillerCharID).WriteString(killerName)
            .WriteInt32(nVictimGuildID).WriteUInt32(dwVictimCharID).WriteString(victimName);

    /// <summary>Subtype 30 (SendGuildWarRecordUpdated): {guild, booty}.</summary>
    public static Msg GuildWarRecord(uint dwGuildID, int nBooty) =>
        Notify(GuildNotifyTypes.GuildWarRecord).WriteUInt32(dwGuildID).WriteInt32(nBooty);

    /// <summary>Subtype 31 (BroadcastGuildWarState): {DWORD packed now}.</summary>
    public static Msg GuildWarState(uint dwNow) => Notify(GuildNotifyTypes.GuildWarState).WriteUInt32(dwNow);

    /// <summary>Subtype 33 (SendGuildRenamed): {guild, name}.</summary>
    public static Msg Renamed(string name, uint dwGuildID) =>
        Notify(GuildNotifyTypes.Renamed).WriteUInt32(dwGuildID).WriteString(name);

    /// <summary>Subtype 34 (SendMemberRenamed): {guild, CharID, name}.</summary>
    public static Msg MemberRenamed(string name, uint dwGuildID, uint dwCharID) =>
        Notify(GuildNotifyTypes.MemberRenamed).WriteUInt32(dwGuildID).WriteUInt32(dwCharID).WriteString(name);

    /// <summary>Subtype 36 (SendMemberOnlineState): {guild, CharID, BYTE state}.</summary>
    public static Msg MemberOnlineState(uint dwGuildID, uint dwCharID, byte byState) =>
        Notify(GuildNotifyTypes.MemberOnlineState).WriteUInt32(dwGuildID).WriteUInt32(dwCharID).WriteByte(byState);

    /// <summary>Subtype 37 (SendMemberInfoUpdated): {guild, CharID, nickname}.</summary>
    public static Msg MemberInfo(string nickname, uint dwGuildID, uint dwCharID) =>
        Notify(GuildNotifyTypes.MemberInfo).WriteUInt32(dwGuildID).WriteUInt32(dwCharID).WriteString(nickname);

    /// <summary>Subtype 38, or 39 for revision 0 (SendGuildCrestResult): {guild, revision}.</summary>
    public static Msg GuildCrest(uint dwGuildID, int nCrestRev) =>
        Notify((byte)((nCrestRev == 0 ? 1 : 0) + GuildNotifyTypes.GuildCrest)).WriteUInt32(dwGuildID).WriteInt32(nCrestRev);

    /// <summary>Subtype 40, or 41 for revision 0 (SendUnionCrestResult): {alliance, revision}.</summary>
    public static Msg UnionCrest(uint dwAllianceID, int nCrestRev) =>
        Notify((byte)((nCrestRev == 0 ? 1 : 0) + GuildNotifyTypes.UnionCrest)).WriteUInt32(dwAllianceID).WriteInt32(nCrestRev);

    /// <summary>Subtype 43 (SendMercenaryAbilityResult): {guild, BYTE abilities, gathered SP}.</summary>
    public static Msg MercenaryAbility(uint dwGuildID, byte byAttr, int nGatheredSP) =>
        Notify(GuildNotifyTypes.MercenaryAbility).WriteUInt32(dwGuildID).WriteByte(byAttr).WriteInt32(nGatheredSP);

    /// <summary>Subtype 44 (SendGPUpdated): {guild, gathered SP}.</summary>
    public static Msg GPUpdated(uint dwGuildID, int nGatheredSP) =>
        Notify(GuildNotifyTypes.GPUpdated).WriteUInt32(dwGuildID).WriteInt32(nGatheredSP);

    /// <summary>Subtype 46 (SendSiegeAuthorityResult): {guild, CharID, BYTE authority}.</summary>
    public static Msg SiegeAuthority(uint dwGuildID, uint dwCharID, byte byAuthority) =>
        Notify(GuildNotifyTypes.SiegeAuthority).WriteUInt32(dwGuildID).WriteUInt32(dwCharID).WriteByte(byAuthority);

    /// <summary>Subtype 47 (SendSiegeAuthorityReset): {guild}.</summary>
    public static Msg SiegeAuthorityReset(uint dwGuildID) =>
        Notify(GuildNotifyTypes.SiegeAuthorityReset).WriteUInt32(dwGuildID);

    /// <summary>Subtype 54 (SendGPHistory54): {guild, BYTE count}.</summary>
    public static Msg GPHistoryPopped(uint dwGuildID, byte byCount) =>
        Notify(GuildNotifyTypes.GPHistoryPopped).WriteUInt32(dwGuildID).WriteByte(byCount);

    /// <summary>
    /// CInstanceGuildWar::WriteToMsg (SR_ShardManager 0x435c10): ID, WarEndTime packed
    /// (RefObj_PackTypeID; 0 for an all-zero time), BYTE victory point index, lodged gold, both
    /// guilds and both point gains.
    /// </summary>
    public static void WriteGuildWar(Msg msg, InstanceGuildWar war)
    {
        msg.WriteInt32(war.ID);
        msg.WriteUInt32(GuildWarRecords.PackEndTime(war));
        msg.WriteByte(war.VictoryPointIndex);
        msg.WriteInt32(war.LodgedGold);
        msg.WriteInt32(war.GetGuild(0));
        msg.WriteInt32(war.GetGuild(1));
        msg.WriteInt32(war.GetPointGain(0));
        msg.WriteInt32(war.GetPointGain(1));
    }

    /// <summary>The crest data of a crest request (CREST_DATA, 256 bytes).</summary>
    public static byte[] ReadCrest(Msg msg)
    {
        byte[] crest = new byte[CrestSize];
        msg.ReadBytes(crest);
        return crest;
    }

    /// <summary>
    /// CCrestUploader_PostUploadRequest (0x412050): 0x380E {WORD type (5 guild for kind 1, else 6
    /// alliance), request, session, ID, revision, crest}.
    /// </summary>
    public static Msg CrestUploadRequest(uint dwRequestID, uint dwSessionID, byte byKind, uint dwID, uint dwCrestRev,
                                         ReadOnlySpan<byte> crest)
    {
        ushort wType = (ushort)((byKind != 1 ? 1 : 0) + CrestTypes.Guild);
        Msg msg = new Msg(GuildOpcodes.CrestUpload).WriteUInt16(wType).WriteUInt32(dwRequestID).WriteUInt32(dwSessionID)
            .WriteUInt32(dwID).WriteUInt32(dwCrestRev);
        msg.WriteBytes(crest[..CrestSize]);
        return msg;
    }

    /// <summary>The answer of the crest uploader (CCrestUploader::OnMsg_380E): 0x380E {WORD type, d1, d2, d3, d4, BYTE result}.</summary>
    public static Msg CrestUploadAnswer(ushort wType, uint dw1, uint dw2, uint dw3, uint dw4, byte byResult) =>
        new Msg(GuildOpcodes.CrestUpload).WriteUInt16(wType).WriteUInt32(dw1).WriteUInt32(dw2).WriteUInt32(dw3).WriteUInt32(dw4)
            .WriteByte(byResult);
}

/// <summary>The types of a crest upload (CREST_TYPE_*).</summary>
public static class CrestTypes
{
    /// <summary>A guild crest.</summary>
    public const ushort Guild = 5;
    /// <summary>An alliance crest.</summary>
    public const ushort Alliance = 6;
}
