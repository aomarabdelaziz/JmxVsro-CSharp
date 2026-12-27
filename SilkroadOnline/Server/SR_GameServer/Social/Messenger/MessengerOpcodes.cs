namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// The messages of the messenger and the whisper block list (MessengerMgr.cpp, GObjPC_MsgHandler.cpp,
/// GObjPC.cpp, Transaction.cpp).
/// </summary>
public static class MessengerOpcodes
{
    /// <summary>MSG_MESSENGER_NOTIFY 0x3B07: the shard manager's messenger notice, and the game server's notice to the client.</summary>
    public const ushort Notify = 0x3B07;
    /// <summary>MSG_MESSENGER_FRIEND_LIST 0x3305: the friend list to the client (CMessenger::SendFriendList).</summary>
    public const ushort FriendList = 0x3305;
    /// <summary>MSG_SM_MESSENGER 0x7B06: the messenger request / job to the shard manager.</summary>
    public const ushort ShardRequest = 0x7B06;
    /// <summary>The shard manager's answer of a messenger job (trs_sm_messengerjob).</summary>
    public const ushort JobAnswer = 0xBB06;
    /// <summary>0x7C00: the head of a request the shard manager relays (Transaction_NewMsg7C00).</summary>
    public const ushort ShardRelay = 0x7C00;

    /// <summary>The requests of a player (GObjPC_MsgHandler.cpp's table).</summary>
    public const ushort AddFriendReq = 0x7302, FriendAnswerReq = 0x7303, RemoveFriendReq = 0x7304, ReadMemoReq = 0x7308,
        SendMemoReq = 0x7309, DeleteMemoReq = 0x730A, MemoListReq = 0x730B, GuildMailReq = 0x730C, WhisperBlockReq = 0x730D;

    /// <summary>MSG_MESSENGER_B302_ACK 0xB302: the answer of the friend request (also the opcode of the 0x7303 relay, BUG GS-878).</summary>
    public const ushort AddFriendAck = 0xB302;
    /// <summary>MSG_MESSENGER_B304_ACK / MSG_MESSENGER_ADD_FRIEND_ACK 0xB304: the answer of the friend removal.</summary>
    public const ushort RemoveFriendAck = 0xB304;
    /// <summary>MSG_MESSENGER_READ_MEMO_ACK 0xB308.</summary>
    public const ushort ReadMemoAck = 0xB308;
    /// <summary>MSG_MESSENGER_SEND_MEMO_ACK 0xB309.</summary>
    public const ushort SendMemoAck = 0xB309;
    /// <summary>MSG_MESSENGER_DELETE_MEMO_ACK 0xB30A.</summary>
    public const ushort DeleteMemoAck = 0xB30A;
    /// <summary>MSG_MEMO_LIST_ACK 0xB30B.</summary>
    public const ushort MemoListAck = 0xB30B;
    /// <summary>MSG_MESSENGER_MAIL_ACK / MSG_MESSENGER_GROUP_MEMO_ACK 0xB30C: the answer of a guild mail (job type 7).</summary>
    public const ushort GroupMemoAck = 0xB30C;
    /// <summary>0xB30D: the answer of the whisper block list {kind, result[, name]}.</summary>
    public const ushort WhisperBlockAck = 0xB30D;
}

/// <summary>The kinds of the notice 0x3B07 (from the shard manager and to the client).</summary>
public static class MessengerNotice
{
    /// <summary>1 the shard manager has the player's messenger {JID}.</summary>
    public const byte Login = 1;
    /// <summary>2 a friend was added {JID, CharID, name, RefObjID}; to the client {2, CharID, name, RefObjID}.</summary>
    public const byte FriendAdded = 2;
    /// <summary>3 a friend was removed {JID, CharID}; to the client {3, CharID}.</summary>
    public const byte FriendRemoved = 3;
    /// <summary>4 a friend's state {JID, CharID, state}; to the client {4, CharID, state}.</summary>
    public const byte FriendState = 4;
    /// <summary>5 the friend request was refused {JID, name, BYTE}: 0xB302 {2, 0x640B, BYTE, name} to the client.</summary>
    public const byte FriendRefused = 5;
    /// <summary>6 {JID, DWORD, name}: to the client {6, DWORD, name}.</summary>
    public const byte Kind6 = 6;
    /// <summary>7 the friend list {JID, count, friends}.</summary>
    public const byte FriendList = 7;
    /// <summary>8 a new memo {JID, ID64, sender, RefObjID, text, number}; to the client {8, sender, RefObjID, number}.</summary>
    public const byte MemoReceived = 8;
    /// <summary>9 to the client: the count of the unread memos.</summary>
    public const byte UnreadMemos = 9;
}

/// <summary>The results of the messenger (the MESSENGER_ERROR_* constants of MessengerMgr.cpp / GObjPC_MsgHandler.cpp).</summary>
public static class MessengerError
{
    /// <summary>2: no player, a failed job or a refused name.</summary>
    public const ushort Failed = 2;
    /// <summary>3: an unknown friend, the player's own name, an empty receiver or a refused name.</summary>
    public const ushort Invalid = 3;
    /// <summary>0x6407 MESSENGER_ERROR_NO_MESSENGER: the player has no messenger.</summary>
    public const ushort NoMessenger = 0x6407;
    /// <summary>0x6408: the player has 20 friends.</summary>
    public const ushort FriendsFull = 0x6408;
    /// <summary>0x6409: the name is a friend already.</summary>
    public const ushort AlreadyFriend = 0x6409;
    /// <summary>0x640A: the messenger job timed out (trs_sm_messengerjob::OnTimeout).</summary>
    public const ushort TimedOut = 0x640A;
    /// <summary>0x640B MESSENGER_ERROR_B302: the friend request was refused (0x3B07 kind 5).</summary>
    public const ushort Refused = 0x640B;
    /// <summary>0x640E: the friend request could not be sent.</summary>
    public const ushort RequestFailed = 0x640E;
    /// <summary>0x6410 MESSENGER_ERROR_TEXT_LENGTH / MESSENGER_ERROR_NAME: the text is empty or too long, or refused.</summary>
    public const ushort TextLength = 0x6410;
    /// <summary>0x6411: a memo index from 20.</summary>
    public const ushort BadIndex = 0x6411;
    /// <summary>0x6412: no memo at the index.</summary>
    public const ushort NoMemo = 0x6412;
    /// <summary>0x6415 MESSENGER_ERROR_LEVEL: the guild level is too low for the guild mail.</summary>
    public const ushort GuildLevel = 0x6415;
    /// <summary>0x6416 MESSENGER_ERROR_NO_GUILD: the player has no guild.</summary>
    public const ushort NoGuild = 0x6416;
    /// <summary>0x6417: the player's JID has a messenger already (CMessengerMgr::Login).</summary>
    public const ushort Duplicated = 0x6417;
}
