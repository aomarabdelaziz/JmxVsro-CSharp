namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The opcodes of the messenger (Messenger.h).</summary>
public static class MessengerOpcodes
{
    /// <summary>MSG_MESSENGER_NOTIFY: shard -&gt; game server {BYTE subtype, ...}.</summary>
    public const ushort Notify = 0x3B07;
    /// <summary>MSG_MESSENGER_ACK: the answer of a 0x7B06 request {DWORD request ID, BYTE result, ...}.</summary>
    public const ushort Ack = 0xBB06;
    /// <summary>The messenger request of a game server {BYTE subtype, ...}.</summary>
    public const ushort Request = 0x7B06;
    /// <summary>MSG_FRIEND_ADD_REQ: the 0x7C00 transaction of a friend request.</summary>
    public const ushort FriendAddReq = 0x7302;
}

/// <summary>The subtypes of a messenger request 0x7B06 (CMessengerMgr::OnMessengerRequest).</summary>
public static class MessengerRequestTypes
{
    public const byte RemoveFriend = 2;
    public const byte SendMemo = 3;
    public const byte FriendList = 6;
    public const byte MemoToMany = 7;
}

/// <summary>The subtypes of a messenger notification 0x3B07.</summary>
public static class MessengerNotifyTypes
{
    /// <summary>{JID}: the user entered the game (OnMsg_B003).</summary>
    public const byte LoggedIn = 1;
    /// <summary>{JID, friend CharID, name, RefObjID}: a friend was added.</summary>
    public const byte FriendAdded = 2;
    /// <summary>{JID, friend CharID}: a friend removed the user.</summary>
    public const byte FriendRemoved = 3;
    /// <summary>{JID, friend CharID, BYTE state}: a friend went online (0) or offline (1).</summary>
    public const byte FriendStatus = 4;
    /// <summary>{JID, name, BYTE answer}: a friend request was refused or timed out.</summary>
    public const byte FriendRefused = 5;
    /// <summary>{JID, the friend list}.</summary>
    public const byte FriendList = 7;
    /// <summary>{JID, QWORD memo, sender, RefObjID, text, DWORD packed date}: a new memo.</summary>
    public const byte NewMemo = 8;
    /// <summary>{}: a memo to the user failed.</summary>
    public const byte MemoFailed = 16;
}

/// <summary>The result codes of the messenger (MESSENGER_ERR_*).</summary>
public static class MessengerResults
{
    public const ushort Ok = 1;
    public const ushort Failed = 2;
    public const ushort NoMessenger = 0x6407;
    public const ushort FullSelf = 0x6408;
    public const ushort Already = 0x6409;
    public const ushort NotFound = 0x640D;
    public const ushort FullTarget = 0x640F;
    public const ushort MemoFull = 0x6414;
}

/// <summary>The message builders of the messenger.</summary>
public static class MessengerMessages
{
    /// <summary>A notification 0x3B07 {BYTE subtype}.</summary>
    public static Msg Notify(byte bySubType) => new Msg(MessengerOpcodes.Notify).WriteByte(bySubType);

    /// <summary>CMessengerMgr::MakeReplyBB06 (0x448a90): 0xBB06 {DWORD request ID}.</summary>
    public static Msg Reply(uint dwRequestID) => new Msg(MessengerOpcodes.Ack).WriteUInt32(dwRequestID);

    /// <summary>The error answer {request, 2, WORD code}.</summary>
    public static Msg ReplyError(uint dwRequestID, ushort wCode) => Reply(dwRequestID).WriteByte(2).WriteUInt16(wCode);

    /// <summary>CMessengerMgr::SendFriendLoggedOut (0x4472a0): {1, JID}.</summary>
    public static Msg LoggedIn(uint dwJID) => Notify(MessengerNotifyTypes.LoggedIn).WriteUInt32(dwJID);

    /// <summary>CMessengerMgr::SendFriendAdded (0x448ad0): {2, JID, friend CharID, friend name, friend RefObjID}.</summary>
    public static Msg FriendAdded(uint dwJID, uint dwFriendCharID, string friendName, uint dwFriendRefObjID) =>
        Notify(MessengerNotifyTypes.FriendAdded).WriteUInt32(dwJID).WriteUInt32(dwFriendCharID).WriteString(friendName)
            .WriteUInt32(dwFriendRefObjID);

    /// <summary>CMessengerMgr::SendFriendRemoved (0x448d10): {3, JID, friend CharID}.</summary>
    public static Msg FriendRemoved(uint dwJID, uint dwFriendCharID) =>
        Notify(MessengerNotifyTypes.FriendRemoved).WriteUInt32(dwJID).WriteUInt32(dwFriendCharID);

    /// <summary>CMessengerMgr::SendFriendStatus (0x448c80): {4, JID, friend CharID, BYTE state}.</summary>
    public static Msg FriendStatus(uint dwJID, uint dwFriendCharID, byte byState) =>
        Notify(MessengerNotifyTypes.FriendStatus).WriteUInt32(dwJID).WriteUInt32(dwFriendCharID).WriteByte(byState);

    /// <summary>CMessengerMgr::OnFriendAddAnswer: {5, JID, the target's name, BYTE answer}.</summary>
    public static Msg FriendRefused(uint dwJID, string targetName, byte byAnswer) =>
        Notify(MessengerNotifyTypes.FriendRefused).WriteUInt32(dwJID).WriteString(targetName).WriteByte(byAnswer);

    /// <summary>CMessengerMgr::OnSendMemo / OnMemoRequest: {8, JID, QWORD memo, sender, RefObjID, text, DWORD packed date}.</summary>
    public static Msg NewMemo(uint dwJID, long llMemoID, string sender, uint dwRefObjID, string text, uint dwDate) =>
        Notify(MessengerNotifyTypes.NewMemo).WriteUInt32(dwJID).WriteUInt64((ulong)llMemoID).WriteString(sender).WriteUInt32(dwRefObjID)
            .WriteString(text).WriteUInt32(dwDate);

    /// <summary>The failed-memo notice {16}.</summary>
    public static Msg MemoFailed() => Notify(MessengerNotifyTypes.MemoFailed);
}
