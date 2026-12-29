using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// CMessenger (MessengerMgr.h; vftable 0xAFED64, 0x28 bytes): the friends and memos of a player
/// in the game. The friends come from the shard manager (0x3B07 kinds 2 / 3 / 4 / 7), the memos
/// from the database (AQ_CharDataLoader target 3, <see cref="MemoLoadJob"/>) and the shard manager
/// (kind 8).
/// </summary>
/// <remarks>The original takes the messengers from a pool ("CMessenger", 500 per block); the port makes them with new.</remarks>
public sealed class Messenger
{
    /// <summary>MESSENGER_MAX_FRIENDS: the most friends a list carries.</summary>
    public const int MaxFriends = 20;
    /// <summary>MESSENGER_MAX_MEMOS: the most memos a messenger keeps.</summary>
    public const int MaxMemos = 20;

    // +0x0C m_mapFriend: FriendCharID -> friend (std::map: the order reaches the friend list).
    private readonly SortedDictionary<uint, MessengerFriend> _friends = [];
    // +0x18 m_vecMemo.
    private readonly List<MessengerMemo> _memos = [];

    /// <summary>+0x08 m_pPC: the player, null before <see cref="Load"/> and after <see cref="Clear"/>.</summary>
    public PlayerCharacter? Player { get; private set; }
    /// <summary>The friends by CharID.</summary>
    public IReadOnlyDictionary<uint, MessengerFriend> Friends => _friends;
    /// <summary>The memos in their order.</summary>
    public IReadOnlyList<MessengerMemo> Memos => _memos;

    /// <summary>
    /// CMessenger::Load (sub_5D6380): binds the player and posts an AQ_CharDataLoader of the memos
    /// (target 3) on the first overlap task; 1, or 0 (asserted) when it cannot be posted.
    /// </summary>
    public byte Load(Game game, PlayerCharacter pc)
    {
        Player = pc;
        MemoLoadJob job = new(game);
        job.Init(pc.JID, pc.CharID);
        if (game.Messengers.PostJob(job, MessengerManager.MemoLoadTask))
            return 1;
        Diagnostics.AssertFail("CMessenger::Load: not posted");
        return 0;
    }

    /// <summary>
    /// CMessenger::Clear (sub_5D6400): every friend and memo releases its record, the containers
    /// are emptied, the player is cleared.
    /// </summary>
    public void Clear()
    {
        foreach (MessengerFriend friend in _friends.Values)
            friend.ReleaseRecord();
        _friends.Clear();
        foreach (MessengerMemo memo in _memos)
            memo.ReleaseRecord();
        _memos.Clear();
        Player = null;
    }

    /// <summary>
    /// CMessenger::ReadFriendList (sub_5D6550): the friend count (at most 20) and per friend a new
    /// record of the friend table read from the packet (state from the packet), inserted by
    /// FriendCharID (a CharID that is there already keeps its friend); then <see cref="SendFriendList"/>.
    /// </summary>
    public void ReadFriendList(Game game, Msg msg)
    {
        byte byCount = msg.ReadByte();
        if (byCount >= MaxFriends)
            byCount = MaxFriends;
        for (int i = byCount; i != 0; --i)
        {
            MessengerFriend friend = new(NewFriendRecord(game), MessengerFriend.StateOffline);
            friend.ReadFromMsg(msg);
            _friends.TryAdd(friend.CharID, friend);
        }
        SendFriendList();
    }

    /// <summary>
    /// CMessenger::AddFriend (sub_5D6650): a new record of the friend table (the player's CharID,
    /// the friend's CharID, name and RefObjID), <see cref="AddFriendEntry"/> and 0x3B07 {2, CharID,
    /// name, RefObjID} to the player; 1, or 2 (asserted) without the friend table.
    /// </summary>
    public byte AddFriend(Game game, uint dwFriendCharID, string name, int nRefObjID)
    {
        if (game.Services.Db.GetTable(ShardTableSlot.Friend) is not { } table)
        {
            Diagnostics.AssertFail("CMessenger::AddFriend: no friend table");
            return 2;
        }
        InstanceFriend record = table.CreateRecord<InstanceFriend>();
        record.CharID = Player is { } pc ? unchecked((int)pc.CharID) : 0;
        record.FriendCharID = unchecked((int)dwFriendCharID);
        record.FriendCharName = name;
        record.RefObjID = nRefObjID;
        byte byResult = AddFriendEntry(record);
        if (byResult != 1)
            return byResult;
        if (Alloc(MessengerOpcodes.Notify) is { } msg)
        {
            msg.WriteByte(MessengerNotice.FriendAdded).WriteUInt32(dwFriendCharID).WriteString(name).WriteInt32(record.RefObjID);
            Player!.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>CMessenger::FindFriend (sub_5D6830): null when unknown.</summary>
    public MessengerFriend? FindFriend(uint dwFriendCharID) => _friends.GetValueOrDefault(dwFriendCharID);

    /// <summary>
    /// CMessenger::FindFriendByName (sub_5D6890): the friend whose record name equals the name
    /// (case sensitive), null when there is none.
    /// </summary>
    public MessengerFriend? FindFriendByName(string name)
    {
        foreach (MessengerFriend friend in _friends.Values)
        {
            if (string.Equals(friend.Record?.FriendCharName, name, StringComparison.Ordinal))
                return friend;
        }
        return null;
    }

    /// <summary>
    /// CMessenger::AddFriendEntry (sub_5D6970): an online friend (state 0) for the record, inserted
    /// by FriendCharID (nothing when the CharID is known). Returns 1.
    /// </summary>
    public byte AddFriendEntry(InstanceFriend record)
    {
        MessengerFriend friend = new(record, MessengerFriend.StateOnline);
        _friends.TryAdd(friend.CharID, friend);
        return 1;
    }

    /// <summary>
    /// CMessenger::SetFriendState (sub_5D69B0): the friend's state and 0x3B07 {4, CharID, state} to
    /// the player; nothing for an unknown friend.
    /// </summary>
    public void SetFriendState(uint dwFriendCharID, byte byState)
    {
        if (FindFriend(dwFriendCharID) is not { } friend)
            return;
        friend.State = byState;
        if (Alloc(MessengerOpcodes.Notify) is { } msg)
        {
            msg.WriteByte(MessengerNotice.FriendState).WriteUInt32(dwFriendCharID).WriteByte(byState);
            Player!.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// CMessenger::RemoveFriend (sub_5D6A30): an unknown friend is asserted; else 0x3B07 {3,
    /// CharID} to the player, the friend releases its record and leaves the map.
    /// </summary>
    public void RemoveFriend(uint dwFriendCharID)
    {
        if (!_friends.TryGetValue(dwFriendCharID, out MessengerFriend? friend))
        {
            Diagnostics.AssertFail("CMessenger::RemoveFriend: unknown friend");
            return;
        }
        if (Alloc(MessengerOpcodes.Notify) is { } msg)
        {
            msg.WriteByte(MessengerNotice.FriendRemoved).WriteUInt32(dwFriendCharID);
            Player!.SendClientMsg(msg);
        }
        friend.ReleaseRecord();
        _friends.Remove(dwFriendCharID);
    }

    /// <summary>
    /// CMessenger::SendFriendList (sub_5D6B10): with a player and at most 20 friends, 0x3305
    /// {count, the friends} to the player.
    /// </summary>
    public void SendFriendList()
    {
        if (Player is not { } pc)
            return;
        byte byCount = unchecked((byte)_friends.Count);
        if (byCount > MaxFriends)
            return;
        if (pc.AllocClientMsg(MessengerOpcodes.FriendList) is not { } msg)
            return;
        msg.WriteByte(byCount);
        foreach (MessengerFriend friend in _friends.Values)
            friend.WriteToMsg(msg);
        pc.SendClientMsg(msg);
    }

    /// <summary>CMessenger::AddMemo (sub_5D6ED0): a memo bound to the record and the number goes to the back of the list. 1.</summary>
    public byte AddMemo(InstanceMemo record, uint dwNo)
    {
        _memos.Add(new MessengerMemo(record, dwNo));
        return 1;
    }

    /// <summary>
    /// CMessenger::TakeMemos (sub_5D6F00): every record of the list (front first) becomes a memo
    /// numbered by its packed Date (RefObj_PackTypeID) and leaves the list. True when the list is
    /// empty at the end; false at a null record (the rest stays in the list).
    /// </summary>
    public bool TakeMemos(List<InstanceMemo?> records)
    {
        uint dwNo = 0;
        while (records.Count != 0)
        {
            if (records[0] is not { } record)
                return false;
            dwNo = GameWorldContext.PackTime(dwNo, record.Date);
            if (AddMemo(record, dwNo) == 0)
                return false;
            records.RemoveAt(0);
        }
        return true;
    }

    /// <summary>
    /// CMessenger::GetMemo (sub_5D71C0): the memo at the index (a count above 20 asserts), with
    /// <paramref name="bRemove"/> also erased from the list. Null without one.
    /// </summary>
    public MessengerMemo? GetMemo(byte byIndex, bool bRemove)
    {
        if (_memos.Count == 0)
            return null;
        byte byCount = unchecked((byte)_memos.Count);
        if (byCount > MaxMemos)
            Diagnostics.AssertFail("CMessenger::GetMemo: more than 20 memos");
        if (byIndex >= byCount)
            return null;
        MessengerMemo memo = _memos[byIndex];
        if (bRemove)
            _memos.RemoveAt(byIndex);
        return memo;
    }

    /// <summary>CMessenger::CountUnreadMemos (sub_5D7270): the number of memos whose Status is 0.</summary>
    public byte CountUnreadMemos()
    {
        byte byCount = 0;
        foreach (MessengerMemo memo in _memos)
        {
            if (memo.Record is { Status: 0 })
                ++byCount;
        }
        return byCount;
    }

    /// <summary>CMessenger::NotifyUnreadMemos (sub_5D6C50): with unread memos, 0x3B07 {9, the count} to the player.</summary>
    public void NotifyUnreadMemos()
    {
        byte byCount = CountUnreadMemos();
        if (byCount == 0)
            return;
        if (Alloc(MessengerOpcodes.Notify) is not { } msg)
            return;
        msg.WriteByte(MessengerNotice.UnreadMemos).WriteByte(byCount);
        Player!.SendClientMsg(msg);
    }

    /// <summary>
    /// CMessenger::MarkMemoRead (sub_5D6F80): asserts a messenger without player. 1 for a memo read
    /// already; else Status becomes 1 (dirty group 2) and its update statement (group 2) is posted
    /// (AQ_BrutalQuery): 1, or 2 when no statement was built.
    /// </summary>
    public ushort MarkMemoRead(Game game, MessengerMemo memo)
    {
        if (Player == null)
            Diagnostics.AssertFail("CMessenger::MarkMemoRead: no player");
        InstanceMemo record = memo.Record!;
        if (record.Status != 0)
            return 1;
        record.Status = 1;
        if (record.BuildUpdate(out string sql, 2) == 1)
        {
            game.Messengers.PostBrutalQuery(sql);
            return 1;
        }
        return 2;
    }

    /// <summary>
    /// CMessenger::DeleteMemo (sub_5D70A0): the memo at the index leaves the list (0x6412 without
    /// one); "{CALL _Memo_Delete (%I64d)}" with its ID64 is posted (AQ_BrutalQuery) and the record
    /// released. 1.
    /// </summary>
    /// <remarks>The original's 2 for a statement over 0xC00 bytes cannot happen: the text is short.</remarks>
    public ushort DeleteMemo(Game game, byte byIndex)
    {
        if (GetMemo(byIndex, false) is not { } memo)
            return MessengerError.NoMemo;
        string sql = string.Create(CultureInfo.InvariantCulture, $"{{CALL _Memo_Delete ({memo.Record!.ID64})}}");
        GetMemo(byIndex, true);
        game.Messengers.PostBrutalQuery(sql);
        memo.ReleaseRecord();
        return 1;
    }

    /// <summary>
    /// CMessenger::ReceiveMemo (sub_5D6CC0): a new record of the memo table (asserted without it)
    /// gets ID64, FromCharName, Message, Status 0 and RefObjID; <see cref="AddMemo"/>; then 0x3B07
    /// {8, sender name, RefObjID, number} to the player.
    /// </summary>
    public void ReceiveMemo(Game game, long nID64, string fromCharName, int nRefObjID, string message, uint dwNo)
    {
        if (game.Services.Db.GetTable(ShardTableSlot.Memo) is not { } table)
        {
            Diagnostics.AssertFail("CMessenger::ReceiveMemo: no memo table");
            return;
        }
        InstanceMemo record = table.CreateRecord<InstanceMemo>();
        record.ID64 = nID64;
        record.FromCharName = fromCharName;
        record.Message = message;
        record.Status = 0;
        record.RefObjID = nRefObjID;
        AddMemo(record, dwNo);
        if (Alloc(MessengerOpcodes.Notify) is not { } msg)
            return;
        msg.WriteByte(MessengerNotice.MemoReceived).WriteString(fromCharName).WriteInt32(nRefObjID).WriteUInt32(dwNo);
        Player!.SendClientMsg(msg);
    }

    /// <summary>CMessenger::WriteMemoList (sub_5D6BC0): the memo count (BYTE), then every memo.</summary>
    public void WriteMemoList(Msg msg)
    {
        msg.WriteByte(unchecked((byte)_memos.Count));
        foreach (MessengerMemo memo in _memos)
            memo.WriteToMsg(msg);
    }

    // A client message of the player (the original does not check the player here).
    private Msg? Alloc(ushort wOpcode) => Player?.AllocClientMsg(wOpcode);

    // CDBTable::CreateRecord of the friend table (the original does not check the table here).
    private static InstanceFriend NewFriendRecord(Game game)
    {
        if (game.Services.Db.GetTable(ShardTableSlot.Friend) is { } table)
            return table.CreateRecord<InstanceFriend>();
        Diagnostics.AssertFail("CMessenger::ReadFriendList: no friend table");
        return new InstanceFriend();
    }
}
