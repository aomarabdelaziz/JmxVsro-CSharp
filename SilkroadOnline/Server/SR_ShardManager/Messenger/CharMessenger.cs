using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Messenger;

/// <summary>
/// The messenger of one character (CMessenger, Messenger.cpp; 40 bytes, pool "CMessenger"): its
/// friends (by FriendCharID, ordered: the friend list follows that order) and memos. The
/// statements run on the main thread, as the original does (<see cref="MessengerSql"/>).
/// </summary>
public sealed class CharMessenger(MessengerManager manager) : PooledObject
{
    /// <summary>The most friends of a messenger.</summary>
    public const int MaxFriends = 20;

    private ShardServices Services => manager.Services;
    private MessengerSql Sql => manager.Sql;

    /// <summary>+0x08 m_pOwner.</summary>
    public User? Owner { get; private set; }
    /// <summary>+0x0C m_mapFriend: the friends by FriendCharID.</summary>
    public SortedDictionary<uint, Friend> Friends { get; } = [];
    /// <summary>+0x18 m_vecMemo.</summary>
    public List<Memo> Memos { get; } = [];

    /// <inheritdoc/>
    protected override string PoolName => "CMessenger";

    /// <summary>CMessenger_ClearField8 (0x4460f0): the owner unbound.</summary>
    protected override void ResetForPool() => Owner = null;

    /// <summary>CMessenger_GetOwnerField7C (0x446480): the owner's CharID.</summary>
    public uint OwnerCharID => Owner!.CharID;

    /// <summary>
    /// CMessenger::Load (0x446100): binds the owner (a bound messenger asserts) and reads its
    /// _Friend rows ("WHERE CharID = %d", template 1). False when the table is missing or the
    /// select fails.
    /// </summary>
    public bool Load(User owner)
    {
        if (Owner != null)
            Diagnostics.AssertFail("CMessenger::Load: bound");
        Owner = owner;

        DBTable? table = Sql.FriendTable;
        if (table == null)
        {
            Diagnostics.AssertFail("CMessenger::Load: no _Friend table");
            return false;
        }
        List<InstanceFriend> rows = [];
        if (Sql.SelectFriends(table, MessengerSql.WhereCharID(OwnerCharID), 1, rows) == 0)
        {
            table.FreeRecords(rows);
            Diagnostics.AssertFail("CMessenger::Load: select");
            return false;
        }
        foreach (InstanceFriend row in rows)
            AddFriendEntry(row, true);
        return true;
    }

    /// <summary>
    /// CMessenger::Unload (0x446300): the online friends learn that the owner is offline, the
    /// friends and memos are freed and the owner unbound. False, as the original (0x446463).
    /// </summary>
    public bool Unload()
    {
        manager.NotifyFriendsStatus(this, Friend.StateOffline);

        foreach (Friend value in Friends.Values)
        {
            Friend? friend = value;
            friend.ReleaseRecord();
            FreePtr(ref friend);
        }
        Friends.Clear();

        foreach (Memo value in Memos)
        {
            Memo? memo = value;
            memo.ReleaseRecord();
            FreePtr(ref memo);
        }
        Memos.Clear();

        Owner = null;
        return false;
    }

    /// <summary>
    /// CMessenger::WriteFriendList (0x446490): BYTE count and the friends; a friend whose user is
    /// entering or in the game (state kind 1 or 2) is marked online first.
    /// </summary>
    public void WriteFriendList(Msg msg)
    {
        msg.WriteByte((byte)Friends.Count);
        foreach (Friend friend in Friends.Values)
        {
            User? user = Services.Users.FindUserByCharName(friend.Record!.FriendCharName);
            if (user != null)
            {
                ushort wState = user.StateKind;
                if (wState == UserStates.StateInGame || wState == UserStates.StateEntering)
                    friend.State = Friend.StateOnline;
            }
            friend.WriteToMsg(msg);
        }
    }

    /// <summary>
    /// CMessenger::CheckFriendHasMe (0x446560): the friend entry of <paramref name="dwMyCharID"/>
    /// gets my user and state; a missing entry asserts and is logged.
    /// </summary>
    public void CheckFriendHasMe(User? me, uint dwMyCharID, int nState)
    {
        if (!Friends.TryGetValue(dwMyCharID, out Friend? friend))
        {
            Diagnostics.AssertFail("CMessenger::CheckFriendHasMe: no entry");
            Log.Printf(LogFlags.FatalToFile,
                $"Friend messenger doesn't have my list! MyName[{me?.CharName}] FriendName[{Owner?.CharName}]");
            return;
        }
        friend.User = me;
        friend.State = nState;
    }

    /// <summary>
    /// CMessenger::CollectOnlineFriends (0x446610): the online friends into <paramref name="online"/>;
    /// their number. More than 20 friends assert and give 0.
    /// </summary>
    public int CollectOnlineFriends(Span<Friend?> online)
    {
        if (Friends.Count > MaxFriends)
        {
            Diagnostics.AssertFail("CMessenger::CollectOnlineFriends: too many friends");
            return 0;
        }
        int nOnline = 0;
        foreach (Friend friend in Friends.Values)
        {
            if (friend.State == Friend.StateOnline)
                online[nOnline++] = friend;
        }
        return nOnline;
    }

    /// <summary>
    /// CMessenger::AddFriendEntry (0x4466a0): a friend for the row, inserted by FriendCharID; online
    /// when not loading and the friend's user is entering or in the game. A duplicate gives null
    /// and its row goes back to the table (the existing friend keeps its row).
    /// </summary>
    public Friend? AddFriendEntry(InstanceFriend record, bool bLoading)
    {
        Friend? friend = new(Sql.FriendTable);
        int nState = Friend.StateOffline;
        User? user = Services.Users.FindUserByCharName(record.FriendCharName);
        if (!bLoading && user != null)
        {
            ushort wState = user.StateKind;
            if (wState == UserStates.StateInGame || wState == UserStates.StateEntering)
                nState = Friend.StateOnline;
        }
        friend.Record = record;
        friend.User = user;
        friend.State = nState;
        if (!Friends.TryAdd((uint)record.FriendCharID, friend))
        {
            FreePtr(ref friend);
            return null;
        }
        return friend;
    }

    /// <summary>CMessenger::FindFriend (0x4468d0).</summary>
    public Friend? FindFriend(uint dwFriendCharID) => Friends.GetValueOrDefault(dwFriendCharID);

    /// <summary>
    /// CMessenger::RemoveFriend (0x446930): _Friend_Remove (a failed statement asserts and logs
    /// "Execute Procedure failed!! _Friend_Remove"; a result of 0 or less gives 2); the friend's
    /// messenger loses me when he is online, then the friend is freed. 1 or an error code.
    /// </summary>
    public ushort RemoveFriend(uint dwFriendCharID)
    {
        if (!Friends.TryGetValue(dwFriendCharID, out Friend? friend))
            return MessengerResults.NotFound;

        string sql = MessengerSql.FriendRemove(OwnerCharID, (uint)friend.Record!.FriendCharID);
        // The int return value fills only the low half; the error codes are matched on that int
        // (the original switches over the whole __int64 and never matches them).
        if ((Sql.ExecDirectWithReturnValue(sql, out long llRet) & ~1) != 0)
        {
            Diagnostics.AssertFail("CMessenger::RemoveFriend: exec");
            Log.Printf(LogFlags.Fatal, "Execute Procedure failed!! _Friend_Remove");
            return MessengerResults.Failed;
        }
        int nRet = (int)llRet;
        if (nRet <= 0)
        {
            switch (nRet)
            {
                case -1001:
                case -1000:
                case -2:
                case -1:
                    Diagnostics.AssertFail($"CMessenger::RemoveFriend: {nRet}");
                    break;
            }
            return MessengerResults.Failed;
        }

        User? friendUser = Services.Users.FindUserByCharName(friend.Record.FriendCharName);
        if (friendUser != null)
        {
            CharMessenger? other = manager.FindMessenger(friendUser.JID);
            if (other != null)
                other.OnRemovedByFriend(OwnerCharID);
            else
                Diagnostics.AssertFail("CMessenger::RemoveFriend: no messenger of the friend");
        }
        friend.ReleaseRecord();
        Friend? freed = friend;
        FreePtr(ref freed);
        Friends.Remove(dwFriendCharID);
        return MessengerResults.Ok;
    }

    /// <summary>
    /// CMessenger::OnRemovedByFriend (0x446b10): the friend removed me: 0x3B07 {3, JID, friend} to
    /// the owner when he is in the game (the full state 2), then the entry is freed. An unknown
    /// friend is logged.
    /// </summary>
    public void OnRemovedByFriend(uint dwFriendCharID)
    {
        if (!Friends.TryGetValue(dwFriendCharID, out Friend? friend))
        {
            Log.Printf(LogFlags.Fatal,
                $"Someone erase me from friend that I have no idea!!! CHAR[{(int)OwnerCharID}] FriendCharID[{(int)dwFriendCharID}]");
            return;
        }
        // Unlike the friend list, this notification tests the full state including the step.
        if (Owner != null && Owner.State == UserStates.InGame)
            manager.Send(Owner.SessionID, MessengerMessages.FriendRemoved(Owner.JID, dwFriendCharID));
        friend.ReleaseRecord();
        Friend? freed = friend;
        FreePtr(ref freed);
        Friends.Remove(dwFriendCharID);
    }

    /// <summary>
    /// CMessenger::SendMemo (0x446c00): _Memo_Add from the owner to <paramref name="to"/>. 1 with the
    /// memo ID; 0x6414 (-2: the receiver's memos are full), 0x640D (-1: no such character), 2 for
    /// another result (logged "Query Error with errorcode(%d)"); a failed statement is logged
    /// "DB Query Error(%d): %s" and gives 0.
    /// </summary>
    public ushort SendMemo(out long llMemoID, string text, string to)
    {
        llMemoID = 0;
        string sql = MessengerSql.MemoAdd;
        List<DBParam> parameters = MessengerSql.MemoAddParams(to, Owner!.CharName, text);
        int nRet = Sql.ExecDirectWithParams(sql, parameters);
        if ((nRet & ~1) != 0)
        {
            Log.Printf(LogFlags.Fatal, $"DB Query Error({nRet}): {sql}");
            return 0;
        }

        int nValue = (int)parameters[0].Value;
        if (nValue > 0)
        {
            llMemoID = nValue;
            return MessengerResults.Ok;
        }
        if (nValue == -2)
            return MessengerResults.MemoFull;
        if (nValue == -1)
            return MessengerResults.NotFound;
        Log.Printf(LogFlags.FatalToFile, $"Query Error with errorcode({nValue})");
        return MessengerResults.Failed;
    }
}
