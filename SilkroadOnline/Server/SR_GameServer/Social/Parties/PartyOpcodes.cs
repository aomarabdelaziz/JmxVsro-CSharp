namespace JmxVsro.GameServer.Social.Parties;

/// <summary>The messages of the parties (Party.cpp, GObjPC_MsgHandler.cpp, Transaction.cpp).</summary>
public static class PartyOpcodes
{
    /// <summary>MSG_PARTY_UPDATE 0x3864: the party notice of the shard manager, and of the game server to it and to the clients.</summary>
    public const ushort ShardNotice = 0x3864;
    /// <summary>MSG_PARTY_INFO 0x3065: the whole party to a player (CParty::SendInfoTo).</summary>
    public const ushort Info = 0x3065;
    /// <summary>The picked item notice 0x3068 of a party that shares the items (CParty::NotifyPickedItem).</summary>
    public const ushort PickedItem = 0x3068;
    /// <summary>MSG_PARTY_CHAT 0x3026: the party chat to the members {4, name, text}.</summary>
    public const ushort Chat = 0x3026;

    /// <summary>The party job to the shard manager (trs_sm_partyjob::Request).</summary>
    public const ushort JobRequest = 0x7866;
    /// <summary>The shard manager's answer of a party job.</summary>
    public const ushort JobAnswer = 0xB866;

    /// <summary>The requests of a player (GObjPC_MsgHandler.cpp's table).</summary>
    public const ushort CreateReq = 0x7060, LeaveReq = 0x7061, InviteReq = 0x7062, KickReq = 0x7063;
    /// <summary>The party matching requests.</summary>
    public const ushort MatchingRegisterReq = 0x7069, MatchingChangeReq = 0x706A, MatchingDeleteReq = 0x706B,
        MatchingListReq = 0x706C, MatchingJoinReq = 0x706D, MatchingRelayReq = 0x706E, MatchingCancelReq = 0x706F;

    /// <summary>MSG_PARTY_CREATE_ACK 0xB060: the answer of the invitation to a new party, and {1, JID} to its master.</summary>
    public const ushort CreateAck = 0xB060;
    /// <summary>MSG_PARTY_INVITE_ACK 0xB062: the answer of an invitation into a party.</summary>
    public const ushort InviteAck = 0xB062;
    /// <summary>MSG_PARTY_JOIN_ACK 0xB067: {1, JID} to the other members of a party that exists now, or the error of the invited player.</summary>
    public const ushort JoinAck = 0xB067;
    /// <summary>The answers of the party matching: register, change, delete, list, join.</summary>
    public const ushort MatchingRegisterAck = 0xB069, MatchingChangeAck = 0xB06A, MatchingDeleteAck = 0xB06B,
        MatchingListAck = 0xB06C, MatchingJoinAck = 0xB06D;
}

/// <summary>The kinds of the notice 0x3864.</summary>
public static class PartyNotice
{
    /// <summary>1 the party is dismissed {party, reason} (to the clients {1, WORD reason}).</summary>
    public const byte Dismiss = 1;
    /// <summary>2 a member joined {party, member} (to the clients {2, member}).</summary>
    public const byte Join = 2;
    /// <summary>3 a member left {party, JID, reason}; the game server sends it for a leave or a failed creation.</summary>
    public const byte Leave = 3;
    /// <summary>6 the info of a member changed {party, JID, member parts}.</summary>
    public const byte MemberInfo = 6;
    /// <summary>7 the party chat {party, name, text}.</summary>
    public const byte Chat = 7;
    /// <summary>8 a party was made on another game server {party, master, type, members}.</summary>
    public const byte Created = 8;
    /// <summary>9 to the clients: the master changed {JID}.</summary>
    public const byte Master = 9;
    /// <summary>12 the game server gives a matching entry back whose requester is gone {entry}.</summary>
    public const byte MatchingAbort = 12;
    /// <summary>15 a party was made by the party matching.</summary>
    public const byte MatchingCreated = 15;
    /// <summary>16 a member joined by the party matching.</summary>
    public const byte MatchingJoined = 16;
    /// <summary>17 the answer of a matching join {JID, kind, WORD result}.</summary>
    public const byte MatchingJoinAnswer = 17;
    /// <summary>18 the matching ID of the party changed {party, JID, matching ID}.</summary>
    public const byte MatchingID = 18;
}

/// <summary>The errors of the party requests (GObjPC_MsgHandler.cpp, Party.cpp).</summary>
public static class PartyError
{
    /// <summary>The target is no player (3).</summary>
    public const ushort Invalid = 3;
    /// <summary>The player is busy.</summary>
    public const ushort Busy = 0x2C06;
    /// <summary>The state of the player does not allow it.</summary>
    public const ushort State = 0x2C09;
    /// <summary>The player is below <see cref="PlayerParty.MinLevel"/>.</summary>
    public const ushort Level = 0x2C0A;
    /// <summary>The party of the rejoin is gone (0x3864 {1, 0x2C0B}).</summary>
    public const ushort Gone = 0x2C0B;
    /// <summary>The invitation to a new party was refused.</summary>
    public const ushort CreateRefused = 0x2C0C;
    /// <summary>The inviter is gone.</summary>
    public const ushort InviterGone = 0x2C0E;
    /// <summary>A question or a party job timed out.</summary>
    public const ushort TimedOut = 0x2C10;
    /// <summary>The target is in the party already.</summary>
    public const ushort InParty = 0x2C12;
    /// <summary>The party of 8 members is full.</summary>
    public const ushort FullExp = 0x2C13;
    /// <summary>The party of 4 members is full.</summary>
    public const ushort Full = 0x2C14;
    /// <summary>The invitation into a party was refused.</summary>
    public const ushort JoinRefused = 0x2C17;
    /// <summary>The target is in another party.</summary>
    public const ushort OtherParty = 0x2C18;
    /// <summary>The party requests of the player are blocked (QB 0x1000).</summary>
    public const ushort Blocked = 0x2C19;
    /// <summary>The player has no matching entry.</summary>
    public const ushort NoMatching = 0x2C1C;
    /// <summary>The player is not the master.</summary>
    public const ushort NotMaster = 0x2C1D;
    /// <summary>The target is trading.</summary>
    public const ushort Trade = 0x2C1F;
    /// <summary>The member's party type does not go with the party's.</summary>
    public const ushort Type = 0x2C23;
    /// <summary>The player's trade state does not allow a matching entry.</summary>
    public const ushort Job = 0x2C24;
    /// <summary>The target has a stall or a matching entry.</summary>
    public const ushort Stall = 0x2C25;
    /// <summary>State byte 0x13 of the player is set.</summary>
    public const ushort State13 = 0x2C26;
    /// <summary>The target is on another team of the battle arena.</summary>
    public const ushort ArenaTeam = 0x2C28;
    /// <summary>The world refuses parties.</summary>
    public const ushort World = 0x2C29;
}
