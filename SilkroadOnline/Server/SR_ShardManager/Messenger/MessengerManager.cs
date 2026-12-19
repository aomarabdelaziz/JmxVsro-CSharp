using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Messenger;

/// <summary>
/// The messengers of the logged-in characters (CMessengerMgr, Messenger.cpp; g_pMessengerMgr
/// 0x8a8928): friends and memos, relayed to the game servers with 0x3B07 and answered with 0xBB06.
/// The statements run on the main thread, as the original does (<see cref="MessengerSql"/>).
/// </summary>
/// <remarks>
/// Split by topic: this file has the messengers of the users and the friend requests;
/// <c>MessengerManager.Requests.cs</c> the 0x7B06 requests (friend list, remove, memos).
/// </remarks>
public sealed partial class MessengerManager
{
    /// <summary>The seconds the target of a friend request has to answer.</summary>
    public const float FriendAddTimeout = 30.0f;

    private readonly ShardServices _services;
    /// <summary>+0x04 m_mapMessenger: the messengers by JID.</summary>
    private readonly Dictionary<uint, CharMessenger> _messengers = [];

    /// <summary>The messenger manager of the shard.</summary>
    public MessengerManager(ShardServices services)
    {
        _services = services;
        Sql = new MessengerSql(services);
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => _services;

    /// <summary>The messenger statements (a test may replace it).</summary>
    public MessengerSql Sql { get; set; }

    /// <summary>The messengers by JID.</summary>
    public IReadOnlyDictionary<uint, CharMessenger> Messengers => _messengers;

    /// <summary>
    /// Every message the messenger sends, with the session it goes to. Not in the original: an
    /// observer for the tests.
    /// </summary>
    internal Action<uint, Msg>? SentMessages { get; set; }

    /// <summary>SendAndRelease (Messenger.cpp): the message to one session.</summary>
    internal void Send(uint dwSessionID, Msg msg)
    {
        SentMessages?.Invoke(dwSessionID, msg);
        if (_services.HasMain)
            _services.Main.SendToSession(dwSessionID, msg);
    }

    /// <summary>
    /// CMessengerMgr::OnCharLogin (OnMsg_7001, 0x447130): a new messenger with the character's
    /// friends. False when the user has one (asserted) or the friends could not be read.
    /// </summary>
    public bool OnCharLogin(User user)
    {
        if (FindMessenger(user.JID) != null)
        {
            Diagnostics.AssertFail("CMessengerMgr::OnCharLogin: messenger exists");
            return false;
        }
        CharMessenger? messenger = new(this);
        if (!messenger.Load(user))
        {
            PooledObject.FreePtr(ref messenger);
            return false;
        }
        _messengers.Add(user.JID, messenger);
        return true;
    }

    /// <summary>CMessengerMgr::FindMessenger (0x4471b0): null for JID 0 or no messenger.</summary>
    public CharMessenger? FindMessenger(uint dwJID)
    {
        if (dwJID == 0)
            return null;
        return _messengers.GetValueOrDefault(dwJID);
    }

    /// <summary>
    /// CMessengerMgr::OnCharLogout (CUser::Reset, 0x447210): the messenger is unloaded (its online
    /// friends learn that the user is offline) and dropped. False, also for no messenger.
    /// </summary>
    public bool OnCharLogout(uint dwJID)
    {
        if (dwJID == 0)
            Diagnostics.AssertFail("CMessengerMgr::OnCharLogout: JID 0");
        if (!_messengers.Remove(dwJID, out CharMessenger? messenger))
            return false;
        bool bResult = messenger.Unload();
        PooledObject.FreePtr(ref messenger);
        return bResult;
    }

    /// <summary>CMessengerMgr::SendFriendLoggedOut (OnMsg_B003, 0x4472a0): 0x3B07 {1, JID} to the user's game server.</summary>
    public void SendFriendLoggedOut(User user) => Send(user.SessionID, MessengerMessages.LoggedIn(user.JID));

    /// <summary>
    /// CMessengerMgr::AddFriend (0x447320): _Friend_Add for both users (both need a messenger,
    /// neither may have the other, both need room: only the low byte of the friend count is
    /// compared), then both rows are read and added. 1 or an error code.
    /// </summary>
    public ushort AddFriend(User? requester, User? target)
    {
        if (requester == null || target == null)
            return MessengerResults.Failed;
        CharMessenger? mine = FindMessenger(requester.JID);
        CharMessenger? other = FindMessenger(target.JID);
        if (mine == null || other == null)
            return MessengerResults.Failed;

        uint dwMyCharID = mine.OwnerCharID;
        uint dwOtherCharID = other.OwnerCharID;
        if (mine.FindFriend(dwOtherCharID) != null || other.FindFriend(dwMyCharID) != null)
            return MessengerResults.Already;
        if ((byte)mine.Friends.Count >= CharMessenger.MaxFriends)
            return MessengerResults.FullSelf;
        if ((byte)other.Friends.Count >= CharMessenger.MaxFriends)
            return MessengerResults.FullTarget;

        string sql = MessengerSql.FriendAdd(dwMyCharID, requester.CharName, dwOtherCharID, target.CharName);
        if ((Sql.ExecDirectWithReturnValue(sql, out long llRet) & ~1) != 0)
        {
            Log.Printf(LogFlags.Fatal, $"Execute Procedure failed _Friend_Add[{sql}]");
            Diagnostics.AssertFail("CMessengerMgr::AddFriend: exec");
            return 0;
        }
        int nRet = (int)llRet;
        if (nRet <= 0)
        {
            switch (nRet)
            {
                case -1003:
                case -1001:
                    Diagnostics.AssertFail($"CMessengerMgr::AddFriend: {nRet}");
                    return MessengerResults.Already;
                case -1002:
                case -1000:
                    return MessengerResults.FullSelf;
                default:
                    Diagnostics.AssertFail($"CMessengerMgr::AddFriend: {nRet}");
                    Log.Printf(LogFlags.FatalToFile, $"_Friend_Add FAILED: errcode: {nRet}");
                    return MessengerResults.Failed;
            }
        }

        InstanceFriend? myRow = DBLoadFriendRow(dwMyCharID, dwOtherCharID);
        InstanceFriend? otherRow = DBLoadFriendRow(dwOtherCharID, dwMyCharID);
        if (myRow != null && otherRow != null)
        {
            Friend? myEntry = mine.AddFriendEntry(myRow, false);
            Friend? otherEntry = other.AddFriendEntry(otherRow, false);
            if (myEntry != null && otherEntry != null)
                return MessengerResults.Ok;
        }
        else
        {
            // Neither row has been transferred to a Friend yet.
            if (myRow != null)
                Sql.FriendTable?.FreeRecord(myRow);
            if (otherRow != null)
                Sql.FriendTable?.FreeRecord(otherRow);
            Log.Printf(LogFlags.Fatal,
                $"DB Insert is completed but has no Instance!!! CharID[{(int)dwMyCharID}], FriendChar[{(int)dwOtherCharID}]");
        }
        Diagnostics.AssertFail("CMessengerMgr::AddFriend: rows");
        return MessengerResults.Failed;
    }

    /// <summary>
    /// CMessenger::DBLoadFriendRow (0x446730): the _Friend row (CharID, FriendCharID), template 0;
    /// null (asserted) when the table is missing, the select fails or not exactly one row comes.
    /// </summary>
    public InstanceFriend? DBLoadFriendRow(uint dwCharID, uint dwFriendCharID)
    {
        var table = Sql.FriendTable;
        if (table == null)
        {
            Diagnostics.AssertFail("CMessenger::DBLoadFriendRow: no _Friend table");
            return null;
        }
        List<InstanceFriend> rows = [];
        if (Sql.SelectFriends(table, MessengerSql.WhereCharAndFriend(dwCharID, dwFriendCharID), 0, rows) == 0)
        {
            table.FreeRecords(rows);
            Diagnostics.AssertFail("CMessenger::DBLoadFriendRow: select");
            return null;
        }
        if (rows.Count != 1)
        {
            table.FreeRecords(rows);
            Diagnostics.AssertFail("CMessenger::DBLoadFriendRow: row count");
            return null;
        }
        return rows[0];
    }

    /// <summary>
    /// CMessengerMgr::NotifyFriendsStatus (0x447560): every online friend of the messenger's owner
    /// with a messenger gets my state in his entry of me and 0x3B07 {4, JID, my CharID, state}.
    /// </summary>
    public void NotifyFriendsStatus(CharMessenger? messenger, int nState)
    {
        if (messenger == null)
        {
            Diagnostics.AssertFail("CMessengerMgr::NotifyFriendsStatus: no messenger");
            return;
        }
        User? me = messenger.Owner;
        uint dwMyCharID = messenger.OwnerCharID;
        Span<Friend?> online = new Friend?[CharMessenger.MaxFriends];
        int nCount = messenger.CollectOnlineFriends(online);
        for (int i = 0; i < nCount; ++i)
        {
            Friend? friend = online[i];
            if (friend?.Record == null)
            {
                Diagnostics.AssertFail("CMessengerMgr::NotifyFriendsStatus: no record");
                continue;
            }
            User? user = _services.Users.FindUserByCharName(friend.Record.FriendCharName);
            if (user == null)
                continue;
            CharMessenger? other = FindMessenger(user.JID);
            if (other == null)
                continue;
            other.CheckFriendHasMe(me, dwMyCharID, nState);
            Send(user.SessionID, MessengerMessages.FriendStatus(user.JID, dwMyCharID, (byte)nState));
        }
    }

    /// <summary>
    /// CMessengerMgr::OnFriendAddRequest (OnMsg_7C00 opcode 0x7302, 0x447650): {target name}: the
    /// target (in the game, with a messenger and room, not yet my friend) is asked with a
    /// <see cref="MessengerJob"/> of 30 s. 1 when the job started, otherwise the error of the
    /// 0x3C01 answer (2 for a requester without messenger or a job that did not start).
    /// </summary>
    public ushort OnFriendAddRequest(uint dwRequesterJID, ushort wOpcode, Msg msg)
    {
        User? requester = _services.Users.FindUserByJID(dwRequesterJID);
        if (requester == null || FindMessenger(dwRequesterJID) == null)
            return MessengerResults.Failed;

        MessengerJob job = new(_services);
        if (wOpcode != MessengerOpcodes.FriendAddReq)
        {
            Diagnostics.AssertFail($"CMessengerMgr::OnFriendAddRequest: 0x{wOpcode:X4}");
            job.Release();
            return MessengerResults.Failed;
        }
        string name = msg.ReadString();
        User? target = _services.Users.FindUserByCharName(name);
        ushort wResult;
        if (target == null || target.StateKind != UserStates.StateInGame)
        {
            wResult = MessengerResults.NotFound;
        }
        else
        {
            uint dwTargetJID = target.JID;
            CharMessenger? other = FindMessenger(dwTargetJID);
            if (other == null)
            {
                wResult = MessengerResults.NoMessenger;
            }
            else if (other.Friends.Count >= CharMessenger.MaxFriends)
            {
                wResult = MessengerResults.FullTarget;
            }
            else if (other.FindFriend(requester.CharID) != null)
            {
                wResult = MessengerResults.Already;
            }
            else
            {
                job.Init(dwRequesterJID, wOpcode, dwTargetJID, FriendAddTimeout, 0, 0);
                job.TargetSessionID = target.SessionID;
                if (_services.Transactions.StartJob(job, requester, msg))
                    return MessengerResults.Ok;
                job.Release();
                return MessengerResults.Failed;
            }
        }
        job.Release();
        return wResult;
    }

    /// <summary>
    /// CMessengerMgr::OnFriendAddAnswer (trs_messenger_job, 0x447850): the target's answer (2:
    /// timeout). With both users online: an acceptance adds the friends (0x3B07 {2, ...} to both);
    /// otherwise both get {5, JID, the target's name, answer}.
    /// </summary>
    public void OnFriendAddAnswer(uint dwRequesterJID, uint dwTargetJID, byte byAnswer)
    {
        User? requester = _services.Users.FindUserByJID(dwRequesterJID);
        User? target = _services.Users.FindUserByJID(dwTargetJID);
        if (requester == null || target == null)
            return;
        if (byAnswer == 1)
        {
            if (AddFriend(requester, target) == MessengerResults.Ok)
                SendFriendAdded(target, requester);
            return;
        }
        // Both refusal notices carry the target's name.
        Send(requester.SessionID, MessengerMessages.FriendRefused(dwRequesterJID, target.CharName, byAnswer));
        Send(target.SessionID, MessengerMessages.FriendRefused(dwTargetJID, target.CharName, byAnswer));
    }

    /// <summary>
    /// CMessengerMgr::SendFriendAdded (0x448ad0): 0x3B07 {2, JID, friend CharID, name, RefObjID}
    /// to the requester (about the target), then to the target (about the requester).
    /// </summary>
    public void SendFriendAdded(User? target, User? requester)
    {
        if (requester == null || target == null)
        {
            Diagnostics.AssertFail("CMessengerMgr::SendFriendAdded: no user");
            return;
        }
        Send(requester.SessionID, MessengerMessages.FriendAdded(requester.JID, target.CharID, target.CharName, target.RefObjID));
        Send(target.SessionID, MessengerMessages.FriendAdded(target.JID, requester.CharID, requester.CharName, requester.RefObjID));
    }
}
