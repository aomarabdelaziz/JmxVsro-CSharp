using OpenVSRO.ServerCommon.Parties;

namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The opcodes of the party manager (PartyManager.h).</summary>
public static class PartyOpcodes
{
    /// <summary>MSG_PARTY_NOTIFY: shard -&gt; game servers {BYTE subtype, ...}; game server -&gt; shard subtypes 3, 6, 7.</summary>
    public const ushort Notify = 0x3864;
    /// <summary>MSG_PARTY_ACK: the answer of a 0x7866 request {DWORD request ID, BYTE result, ...}.</summary>
    public const ushort Ack = 0xB866;
    /// <summary>The party request of a game server {BYTE subtype, ...}.</summary>
    public const ushort Request = 0x7866;
    /// <summary>MSG_PARTY_MATCH_JOIN_REQ: the 0x7C00 transaction of a party matching join.</summary>
    public const ushort MatchJoinReq = 0x706D;
    /// <summary>MSG_PARTY_MATCH_INVITE_REQ: the 0x7C00 transaction of a party member summon.</summary>
    public const ushort MatchInviteReq = 0x7D1B;
    /// <summary>MSG_PARTY_MATCH_EXPIRED: {DWORD JID} to the master of an expired matching entry.</summary>
    public const ushort MatchExpired = 0x386F;
}

/// <summary>The subtypes of a party request 0x7866 (CPartyManager::OnPartyRequest).</summary>
public static class PartyRequestTypes
{
    public const byte Create = 0;
    public const byte Join = 2;
    public const byte RegisterMatch = 10;
    public const byte ModifyMatch = 11;
    public const byte DeleteMatch = 12;
    public const byte MatchList = 13;
}

/// <summary>The subtypes of a party notification 0x3864.</summary>
public static class PartyNotifyTypes
{
    /// <summary>Shard: the party was disbanded {party, WORD reason}.</summary>
    public const byte Disbanded = 1;
    /// <summary>Shard: a member joined {party, member (0xFF)}.</summary>
    public const byte MemberJoined = 2;
    /// <summary>Game server: a member leaves {party, JID, reason}; shard: the same to every game server.</summary>
    public const byte MemberLeft = 3;
    /// <summary>Game server: the member info changed {party, JID, member}; shard: {party, JID, member (the read mask)}.</summary>
    public const byte MemberInfo = 6;
    /// <summary>Game server: a relay {party, string, string}; shard: the same to every game server.</summary>
    public const byte Relay = 7;
    /// <summary>Shard: a party was created {party}.</summary>
    public const byte Created = 8;
    /// <summary>Shard: a party was created by a matching join {party}.</summary>
    public const byte MatchCreated = 15;
    /// <summary>Shard: a member joined by a matching join {party, member (0xFF)}.</summary>
    public const byte MatchMemberJoined = 16;
    /// <summary>Shard: the result of a matching join {JID, BYTE kind, WORD code}.</summary>
    public const byte MatchJoinResult = 17;
    /// <summary>Shard: the matching entry moved to the new master {party, master JID, entry}.</summary>
    public const byte MatchMasterChanged = 18;
}

/// <summary>The result codes of the party manager (PARTY_ERR_*).</summary>
public static class PartyResults
{
    public const ushort Ok = 1;
    public const ushort Failed = 2;
    public const ushort MatchPartyFull = 0x2C08;
    public const ushort AlreadyInParty = 0x2C09;
    public const ushort Disbanded = 0x2C0B;
    public const ushort NoParty = 0x2C0D;
    public const ushort NoMaster = 0x2C0E;
    public const ushort NoUser = 0x2C0F;
    public const ushort AlreadyMember = 0x2C12;
    public const ushort Full8 = 0x2C13;
    public const ushort Full4 = 0x2C14;
    public const ushort TargetInParty = 0x2C18;
    public const ushort EntryExists = 0x2C1B;
    public const ushort NoMatchEntry = 0x2C1C;
    public const ushort NotEntryMaster = 0x2C1D;
    public const ushort Level = 0x2C1E;
    public const ushort JoinPending = 0x2C1F;
    public const ushort MatchType = 0x2C20;
    public const ushort Type = 0x2C23;
    public const ushort HasMatchEntry = 0x2C25;
    /// <summary>CPartyManager::ModifyMatchEntry: another party type (the original's bare 5).</summary>
    public const ushort ModifyTypeMismatch = 5;
}

/// <summary>The message builders and readers of the party manager.</summary>
public static class PartyMessages
{
    /// <summary>CPartyManager::MakeNotify3864 (0x44e7c0): 0x3864 {BYTE subtype}.</summary>
    public static Msg Notify(byte bySubType) => new Msg(PartyOpcodes.Notify).WriteByte(bySubType);

    /// <summary>CPartyManager::MakeReplyB866 (0x44e800): 0xB866 {DWORD request ID}.</summary>
    public static Msg Reply(uint dwRequestID) => new Msg(PartyOpcodes.Ack).WriteUInt32(dwRequestID);

    /// <summary>SendMatchJoinResult (PartyManager.cpp): 0x3864 {17, JID, BYTE kind, WORD code}.</summary>
    public static Msg MatchJoinResult(uint dwJID, byte byKind, ushort wCode) =>
        Notify(PartyNotifyTypes.MatchJoinResult).WriteUInt32(dwJID).WriteByte(byKind).WriteUInt16(wCode);

    /// <summary>CPartyManager::ExpireMatchEntries: 0x386F {DWORD JID}.</summary>
    public static Msg MatchExpired(uint dwJID) => new Msg(PartyOpcodes.MatchExpired).WriteUInt32(dwJID);

    /// <summary>CPartyManager::DisbandParty: 0x3864 {1, party, WORD reason}.</summary>
    public static Msg Disbanded(uint dwPartyID, ushort wReason) =>
        Notify(PartyNotifyTypes.Disbanded).WriteUInt32(dwPartyID).WriteUInt16(wReason);

    /// <summary>CPartyManager::RemoveMember: 0x3864 {3, party, JID, BYTE reason}.</summary>
    public static Msg MemberLeft(uint dwPartyID, uint dwJID, byte byReason) =>
        Notify(PartyNotifyTypes.MemberLeft).WriteUInt32(dwPartyID).WriteUInt32(dwJID).WriteByte(byReason);

    /// <summary>CPartyManager::OnPartyNotifyRelay: 0x3864 {7, party, string, string}.</summary>
    public static Msg Relay(uint dwPartyID, string first, string second) =>
        Notify(PartyNotifyTypes.Relay).WriteUInt32(dwPartyID).WriteString(first).WriteString(second);

    /// <summary>CParty::RemoveMemberAndNotify: 0x3864 {18, party, master JID, entry}.</summary>
    public static Msg MatchMasterChanged(uint dwPartyID, uint dwMasterJID, uint dwEntryID) =>
        Notify(PartyNotifyTypes.MatchMasterChanged).WriteUInt32(dwPartyID).WriteUInt32(dwMasterJID).WriteUInt32(dwEntryID);

    /// <summary>A member notification {subtype, party, member with mask 0xFF} (subtypes 2 and 16).</summary>
    public static Msg MemberJoined(byte bySubType, uint dwPartyID, PartyMemberInfo member)
    {
        Msg msg = Notify(bySubType).WriteUInt32(dwPartyID);
        member.Write(msg, PartyMemberFields.All);
        return msg;
    }

    /// <summary>The error answer of a request: {request, 2, WORD code}.</summary>
    public static Msg ReplyError(uint dwRequestID, ushort wCode) => Reply(dwRequestID).WriteByte(2).WriteUInt16(wCode);

    /// <summary>SendMatchOk (PartyManager.cpp): {request, 1, DWORD entry or party}.</summary>
    public static Msg ReplyOk(uint dwRequestID, uint dwValue) => Reply(dwRequestID).WriteByte(1).WriteUInt32(dwValue);

    /// <summary>
    /// PartyMatchJoinRequest_ReadFromMsg (0x4558e0): entry ID, two DWORDs, the party type (the
    /// setting byte) and the member info; returns the member mask.
    /// </summary>
    public static PartyMemberFields ReadMatchJoinRequest(Msg msg, PartyInfo info)
    {
        info.PartyID = msg.ReadUInt32();
        info.Dw04 = msg.ReadUInt32();
        info.Dw08 = msg.ReadUInt32();
        info.Setting = msg.ReadByte();
        return info.Member.Read(msg);
    }
}
