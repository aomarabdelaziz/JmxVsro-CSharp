using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager.Messenger;

/// <summary>The messenger requests of the game servers (0x7B06).</summary>
public sealed partial class MessengerManager
{
    /// <summary>
    /// The local time of a new memo (PackedDateTime_GetLocal). Not in the original: settable for
    /// the tests.
    /// </summary>
    internal Func<uint> PackedNow { get; set; } = PackedDateTime.GetLocal;

    /// <summary>
    /// CMessengerMgr::OnMessengerRequest (OnMsg_7B06, 0x447a10): {BYTE subtype, ...}: 2 remove a
    /// friend, 3 a memo, 6 the friend list, 7 a memo to several characters; another subtype asserts.
    /// </summary>
    public void OnMessengerRequest(Msg msg)
    {
        byte bySubType = msg.ReadByte();
        switch (bySubType)
        {
            case MessengerRequestTypes.RemoveFriend:
                OnRemoveFriend(msg);
                break;
            case MessengerRequestTypes.SendMemo:
                OnSendMemo(msg);
                break;
            case MessengerRequestTypes.FriendList:
                OnFriendListRequest(msg);
                break;
            case MessengerRequestTypes.MemoToMany:
                OnMemoRequest(msg);
                break;
            default:
                Diagnostics.AssertFail($"CMessengerMgr::OnMessengerRequest: subtype {bySubType}");
                break;
        }
    }

    /// <summary>
    /// CMessengerMgr::OnFriendListRequest (0x447a70): {JID}: 0x3B07 {7, JID, the friend list} to a
    /// user in the game with a messenger; on his first game server (no previous session) his
    /// friends learn that he is online.
    /// </summary>
    private void OnFriendListRequest(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null || user.StateKind != UserStates.StateInGame)
            return;
        CharMessenger? messenger = FindMessenger(user.JID);
        if (messenger == null)
            return;
        uint dwSessionID = user.SessionID;
        uint dwPrevSessionID = user.PrevSessionID;
        Msg reply = MessengerMessages.Notify(MessengerNotifyTypes.FriendList).WriteUInt32(user.JID);
        messenger.WriteFriendList(reply);
        Send(dwSessionID, reply);
        if (dwPrevSessionID == 0)
            NotifyFriendsStatus(messenger, Friend.StateOnline);
    }

    /// <summary>
    /// CMessengerMgr::OnRemoveFriend (0x447b80): {request, JID, friend CharID}: {request, 1} or
    /// {request, 2, WORD code}.
    /// </summary>
    private void OnRemoveFriend(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        uint dwFriendCharID = msg.ReadUInt32();

        ushort wResult = MessengerResults.Failed;
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user != null)
        {
            CharMessenger? messenger = FindMessenger(user.JID);
            if (messenger != null)
            {
                wResult = messenger.RemoveFriend(dwFriendCharID);
                if (wResult == MessengerResults.Ok)
                {
                    Send(dwSessionID, MessengerMessages.Reply(dwRequestID).WriteByte(1));
                    return;
                }
            }
            else
            {
                wResult = MessengerResults.NoMessenger;
            }
        }
        msg.SkipRemaining();
        Send(dwSessionID, MessengerMessages.ReplyError(dwRequestID, wResult));
    }

    /// <summary>
    /// The memo of the sender to one receiver (part of OnSendMemo / OnMemoRequest): on success the
    /// receiver, when in the game, gets 0x3B07 {8, ...}; on failure {16}. The result of
    /// <see cref="CharMessenger.SendMemo"/>.
    /// </summary>
    private ushort SendMemoTo(CharMessenger messenger, User sender, string to, uint dwRefObjID, string text)
    {
        ushort wResult = messenger.SendMemo(out long llMemoID, text, to);
        User? target = _services.Users.FindUserByCharName(to);
        if (target == null || target.StateKind != UserStates.StateInGame)
            return wResult;
        if (wResult == MessengerResults.Ok)
            Send(target.SessionID, MessengerMessages.NewMemo(target.JID, llMemoID, sender.CharName, dwRefObjID, text, PackedNow()));
        else
            Send(target.SessionID, MessengerMessages.MemoFailed());
        return wResult;
    }

    /// <summary>
    /// CMessengerMgr::OnSendMemo (0x447d00): {request, JID, RefObjID, receiver, text}: _Memo_Add;
    /// {request, 1} or {request, 2, WORD code}.
    /// </summary>
    private void OnSendMemo(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        uint dwRefObjID = msg.ReadUInt32();
        string to = msg.ReadString();
        string text = msg.ReadString();

        ushort wResult = MessengerResults.Failed;
        User? user = _services.Users.FindUserByJID(dwJID);
        CharMessenger? messenger = user != null ? FindMessenger(dwJID) : null;
        if (user != null && messenger != null)
        {
            wResult = SendMemoTo(messenger, user, to, dwRefObjID, text);
            if (wResult == MessengerResults.Ok)
            {
                Send(dwSessionID, MessengerMessages.Reply(dwRequestID).WriteByte(1));
                return;
            }
        }
        msg.SkipRemaining();
        Send(dwSessionID, MessengerMessages.ReplyError(dwRequestID, wResult));
    }

    /// <summary>
    /// CMessengerMgr::OnMemoRequest (0x448180): {request, JID, RefObjID, BYTE count, the receivers,
    /// text}: a memo to each receiver; {request, 1, BYTE failed count, the failed receivers (name,
    /// WORD code) in name order, a name only once}, or {request, 2, 2} without messenger.
    /// </summary>
    private void OnMemoRequest(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        uint dwRefObjID = msg.ReadUInt32();
        byte byCount = msg.ReadByte();
        List<string> names = new(byCount);
        for (int i = byCount; i > 0; --i)
            names.Add(msg.ReadString());
        string text = msg.ReadString();

        User? user = _services.Users.FindUserByJID(dwJID);
        CharMessenger? messenger = user != null ? FindMessenger(dwJID) : null;
        if (user == null || messenger == null)
        {
            msg.SkipRemaining();
            Send(dwSessionID, MessengerMessages.ReplyError(dwRequestID, MessengerResults.Failed));
            return;
        }

        // The failed receivers with their result (std::map: byte order, the first result of a name).
        SortedDictionary<string, ushort> failed = new(StringComparer.Ordinal);
        foreach (string name in names)
        {
            ushort wSend = SendMemoTo(messenger, user, name, dwRefObjID, text);
            if (wSend != MessengerResults.Ok)
                failed.TryAdd(name, wSend);
        }

        Msg reply = MessengerMessages.Reply(dwRequestID).WriteByte(1).WriteByte((byte)failed.Count);
        foreach ((string name, ushort wCode) in failed)
            reply.WriteString(name).WriteUInt16(wCode);
        Send(dwSessionID, reply);
    }
}
