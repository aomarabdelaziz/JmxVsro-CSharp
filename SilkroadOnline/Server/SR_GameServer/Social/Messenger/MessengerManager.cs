using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// CMessengerMgr (MessengerMgr.cpp; the object 0xD6A998, vftable 0xAFED70): the messengers of the
/// logged-in players by JID, the shard manager's notice 0x3B07 (<see cref="OnShardMsg"/>), the
/// messenger requests of the players and the answers of their jobs (<see cref="MessengerJob"/>).
/// </summary>
/// <remarks>
/// The messenger uses no wait-response query type of its own: its only transaction is the shard
/// job trs_sm_messengerjob. Its database jobs (the memo load, the whisper block list, the memo
/// statements) go through <see cref="PostJob"/>.
/// </remarks>
public sealed class MessengerManager
{
    /// <summary>The overlap task of the memo load (CMessenger::Load: m_apOverlapTask[0]).</summary>
    public const int MemoLoadTask = 0;
    /// <summary>The overlap task of the whisper block jobs and AQ_BrutalQuery::Post (m_apOverlapTask[1]).</summary>
    public const int SecondTask = 1;
    /// <summary>The longest text of a memo (MESSENGER_MAX_TEXT).</summary>
    public const int MaxText = 1000;
    /// <summary>The longest name of a friend request.</summary>
    public const int MaxName = 0x20;

    private readonly Game _game;
    // +0x04 m_mapMessenger: JID -> messenger (the order is never visible).
    private readonly Dictionary<uint, Messenger> _messengers = [];

    /// <summary>The manager of the game.</summary>
    public MessengerManager(Game game)
    {
        _game = game;
    }

    /// <summary>The messengers of the server.</summary>
    public int Count => _messengers.Count;

    /// <summary>
    /// CMainProcess::PostJobToTask (job, m_apOverlapTask[task]) of the messenger's database jobs;
    /// tests replace it and run the job by hand. Null: the main process's task (nothing is posted
    /// before the main process is made).
    /// </summary>
    public Func<OverlapJobLocal, int, bool>? JobPoster { get; set; }

    /// <summary>The job to the overlap task (see <see cref="JobPoster"/>); false when it is not posted.</summary>
    public bool PostJob(OverlapJobLocal job, int nTask)
    {
        if (JobPoster != null)
            return JobPoster(job, nTask);
        if (!_game.Services.HasMain)
            return false;
        GameMainProcess main = _game.Services.Main;
        return main.PostJobToTask(job, main.OverlapTasks[nTask]);
    }

    /// <summary>
    /// AQ_BrutalQuery::Post (AsyncQuery.cpp:1038): false for an empty statement; the job to the
    /// second overlap task (a job that is not posted is not returned, as in the original).
    /// </summary>
    public bool PostBrutalQuery(string sql)
    {
        if (sql.Length == 0)
            return false;
        ProcessTask? owner = _game.Services.HasMain ? _game.Services.Main.MainTask : null;
        BrutalQueryJob job = BrutalQueryJob.Create(owner, _game.Services.Queries, sql, _game.CountQuery);
        return PostJob(job, SecondTask);
    }

    /// <summary>
    /// CMessengerMgr::FindMessenger (sub_5D74F0): the messenger of the JID, null without one; with
    /// <paramref name="bRemove"/> it also leaves the map.
    /// </summary>
    public Messenger? FindMessenger(uint dwJID, bool bRemove)
    {
        if (!_messengers.TryGetValue(dwJID, out Messenger? messenger))
            return null;
        if (bRemove)
            _messengers.Remove(dwJID);
        return messenger;
    }

    /// <summary>
    /// CMessengerMgr::Login (sub_5D7410): a player that has a messenger already is asserted. A JID
    /// in the map: "Messenger LOGIN USER DUPLICATED!!! CharName[%s]", 0x6417 and null. Else a new
    /// messenger loads for the player (<see cref="Messenger.Load"/>): 1 and the messenger, now in
    /// the map; else asserted and cleared, 2 and null.
    /// </summary>
    public Messenger? Login(PlayerCharacter pc, out ushort wResult)
    {
        if (pc.Messenger != null)
            Diagnostics.AssertFail("CMessengerMgr::Login: the player has a messenger");
        if (FindMessenger(pc.JID, false) != null)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Messenger LOGIN USER DUPLICATED!!! CharName[{pc.Name}]");
            wResult = MessengerError.Duplicated;
            return null;
        }
        Messenger messenger = new();
        if (messenger.Load(_game, pc) != 0)
        {
            wResult = 1;
            _messengers.TryAdd(pc.JID, messenger);
            return messenger;
        }
        Diagnostics.AssertFail("CMessengerMgr::Login: not loaded");
        messenger.Clear();
        wResult = 2;
        return null;
    }

    /// <summary>
    /// CMessengerMgr::Logout (sub_5D7580; the end of CGObjPC::Disconnect): the messenger of the
    /// player's JID leaves the map and is cleared.
    /// </summary>
    /// <remarks>
    /// The original leaves the player's pointer to the freed messenger; the port clears it (the
    /// pool could give the messenger to another player).
    /// </remarks>
    public void Logout(PlayerCharacter pc)
    {
        if (FindMessenger(pc.JID, true) is not { } messenger)
            return;
        messenger.Clear();
        if (pc.Messenger == messenger)
            pc.Messenger = null;
    }

    /// <summary>CMessenger::SendShardRequest6 (sub_5D75C0): 0x7B06 {6, the player's JID} to the shard manager.</summary>
    public void SendShardRequest6(PlayerCharacter pc)
    {
        Msg msg = new(MessengerOpcodes.ShardRequest);
        msg.WriteByte(6).WriteUInt32(pc.JID);
        _game.ShardManagerSender(msg);
    }

    // The player's messenger, asserted to be the manager's (the checks of OnJobResult / OnShardMsg).
    private Messenger? CheckedMessenger(PlayerCharacter pc, uint dwJID, string where)
    {
        Messenger? messenger = pc.Messenger;
        if (messenger == null || messenger != FindMessenger(dwJID, false))
            Diagnostics.AssertFail(where + ": messenger");
        return messenger;
    }

    // ---------------------------------------------------------------------------------------------
    // The shard manager's notice 0x3B07

    /// <summary>
    /// CMessengerMgr::OnShardMsg (sub_5D7D20; CGame's 0x3B07): the kind BYTE: 1 the login of the
    /// player of the JID (the player keeps the messenger and 0x7B06 {6, JID} goes to the shard
    /// manager; else "%s Failed to Create Messenger!! error_code[%d]. JID : %d, CharID : %d"), 2
    /// AddFriend, 3 RemoveFriend, 4 SetFriendState, 5 0xB302 {2, 0x640B, BYTE, name} to the player,
    /// 6 0x3B07 {6, DWORD, name} to the player, 7 ReadFriendList, 8 ReceiveMemo. The rest of the
    /// packet is skipped after a handled kind and for an unknown one; a missing player or messenger
    /// returns at once.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case MessengerNotice.Login:
            {
                uint dwJID = msg.ReadUInt32();
                if (_game.FindPlayerByJID(dwJID) is not { } pc)
                    return;
                Messenger? messenger = Login(pc, out ushort wResult);
                if (messenger != null && wResult == 1)
                {
                    if (pc.Messenger != null)
                        Diagnostics.AssertFail("CMessengerMgr::OnShardMsg: the player has a messenger");
                    pc.Messenger = messenger;
                    SendShardRequest6(pc);
                    break;
                }
                // The 64-bit ID goes to the last %d (only its low half is printed).
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"{pc.Name} Failed to Create Messenger!! error_code[{wResult}]. JID : {unchecked((int)dwJID)}, CharID : {unchecked((int)pc.CharID)}");
                return;
            }
            case MessengerNotice.FriendAdded:
            {
                uint dwJID = msg.ReadUInt32();
                uint dwFriendCharID = msg.ReadUInt32();
                string name = msg.ReadString();
                uint dwRefObjID = msg.ReadUInt32();
                if (_game.FindPlayerByJID(dwJID) is not { } pc)
                    return;
                if (CheckedMessenger(pc, dwJID, "CMessengerMgr::OnShardMsg 2") is not { } messenger)
                {
                    Diagnostics.AssertFail("CMessengerMgr::OnShardMsg 2: no messenger");
                    return;
                }
                messenger.AddFriend(_game, dwFriendCharID, name, unchecked((int)dwRefObjID));
                break;
            }
            case MessengerNotice.FriendRemoved:
            {
                uint dwJID = msg.ReadUInt32();
                uint dwFriendCharID = msg.ReadUInt32();
                if (_game.FindPlayerByJID(dwJID) == null)
                    Diagnostics.AssertFail("CMessengerMgr::OnShardMsg 3: no player");
                if (FindMessenger(dwJID, false) is not { } messenger)
                {
                    Diagnostics.AssertFail("CMessengerMgr::OnShardMsg 3: no messenger");
                    return;
                }
                messenger.RemoveFriend(dwFriendCharID);
                break;
            }
            case MessengerNotice.FriendState:
            {
                uint dwJID = msg.ReadUInt32();
                uint dwFriendCharID = msg.ReadUInt32();
                byte byState = msg.ReadByte();
                if (FindMessenger(dwJID, false) is not { } messenger)
                    return;
                messenger.SetFriendState(dwFriendCharID, byState);
                break;
            }
            case MessengerNotice.FriendRefused:
            {
                uint dwJID = msg.ReadUInt32();
                string name = msg.ReadString();
                byte byValue = msg.ReadByte();
                if (_game.FindPlayerByJID(dwJID) is not { } pc)
                    return;
                if (pc.AllocClientMsg(MessengerOpcodes.AddFriendAck) is { } answer)
                {
                    answer.WriteByte(2).WriteUInt16(MessengerError.Refused).WriteByte(byValue).WriteString(name);
                    pc.SendClientMsg(answer);
                }
                break;
            }
            case MessengerNotice.Kind6:
            {
                uint dwJID = msg.ReadUInt32();
                uint dwValue = msg.ReadUInt32();
                string name = msg.ReadString();
                if (_game.FindPlayerByJID(dwJID) is not { } pc)
                    return;
                if (pc.AllocClientMsg(MessengerOpcodes.Notify) is { } notice)
                {
                    notice.WriteByte(MessengerNotice.Kind6).WriteUInt32(dwValue).WriteString(name);
                    pc.SendClientMsg(notice);
                }
                break;
            }
            case MessengerNotice.FriendList:
            {
                uint dwJID = msg.ReadUInt32();
                if (_game.FindPlayerByJID(dwJID) is not { } pc)
                    return;
                if (pc.Messenger is not { } messenger)
                {
                    Diagnostics.AssertFail("CMessengerMgr::OnShardMsg 7: no messenger");
                    return;
                }
                messenger.ReadFriendList(_game, msg);
                break;
            }
            case MessengerNotice.MemoReceived:
            {
                uint dwJID = msg.ReadUInt32();
                long nID64 = unchecked((long)msg.ReadUInt64());
                string from = msg.ReadString();
                int nRefObjID = msg.ReadInt32();
                string text = msg.ReadString();
                uint dwNo = msg.ReadUInt32();
                if (_game.FindPlayerByJID(dwJID) is not { } pc)
                    return;
                if (pc.Messenger is not { } messenger)
                {
                    Diagnostics.AssertFail("CMessengerMgr::OnShardMsg 8: no messenger");
                    return;
                }
                messenger.ReceiveMemo(_game, nID64, from, nRefObjID, text, dwNo);
                break;
            }
        }
        msg.SkipRemaining();
    }

    // ---------------------------------------------------------------------------------------------
    // The requests of a player

    /// <summary>
    /// CMessenger::RequestAddFriend (sub_5D7620; 0x7302): 2 for a name of 0 or more than 32
    /// characters, 0x6407 without a messenger, 3 for the player's own name (CompareStringA, locale
    /// 0x400: case sensitive) or a name CheckSqlInjection refuses, 0x6409 for a friend's name,
    /// 0x6408 with 20 friends, else 1 after <see cref="SendFriendRequest"/>.
    /// </summary>
    public ushort RequestAddFriend(PlayerCharacter pc, string name)
    {
        if (name.Length == 0 || name.Length > MaxName)
            return MessengerError.Failed;
        if (pc.Messenger is not { } messenger)
            return MessengerError.NoMessenger;
        if (string.Equals(pc.Name, name, StringComparison.Ordinal))
            return MessengerError.Invalid;
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
            return MessengerError.Invalid;
        if (messenger.FindFriendByName(name) != null)
            return MessengerError.AlreadyFriend;
        if (messenger.Friends.Count >= Messenger.MaxFriends)
            return MessengerError.FriendsFull;
        if (SendFriendRequest(pc, name) == 0)
            return MessengerError.RequestFailed;
        return 1;
    }

    /// <summary>
    /// CMessenger::SendFriendRequest (sub_5D7CC0): 0x7C00 {the player's JID, 0x7302, the name, the
    /// player's name} to the shard manager. 1.
    /// </summary>
    public byte SendFriendRequest(PlayerCharacter pc, string name)
    {
        Msg msg = PartyManager.NewMsg7C00(pc.JID, MessengerOpcodes.AddFriendReq);
        msg.WriteString(name).WriteString(pc.Name);
        _game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>
    /// CMessengerMgr::RequestRemoveFriend (sub_5D77D0; 0x7304): 2 without a CharID, 0x6407 without
    /// a messenger, 3 for an unknown friend, else the job of type 2: 1, or 2 when it did not start.
    /// </summary>
    public ushort RequestRemoveFriend(PlayerCharacter pc, uint dwFriendCharID)
    {
        if (dwFriendCharID == 0)
            return MessengerError.Failed;
        if (pc.Messenger is not { } messenger)
            return MessengerError.NoMessenger;
        if (messenger.FindFriend(dwFriendCharID) == null)
            return MessengerError.Invalid;
        return SendJob(new MessengerJob(_game, pc.GameID)
        {
            QueryType = MessengerJob.KindRemoveFriend,
            Requester = pc.JID,
            Param1 = dwFriendCharID,
        }) ? (ushort)1 : MessengerError.Failed;
    }

    /// <summary>
    /// CMessengerMgr::RequestSendMemo (sub_5D7890; 0x7309): 3 for an empty receiver, 0x6410 for a
    /// text of 0 or more than 1000 characters, else the job of type 3: 1 or 2.
    /// </summary>
    public ushort RequestSendMemo(PlayerCharacter pc, string to, string text)
    {
        if (to.Length == 0)
            return MessengerError.Invalid;
        if (text.Length == 0 || text.Length > MaxText)
            return MessengerError.TextLength;
        return SendJob(new MessengerJob(_game, pc.GameID)
        {
            QueryType = MessengerJob.KindMemo,
            Requester = pc.JID,
            To = to,
            Text = text,
            Param1 = RefObjIDOf(pc),
        }) ? (ushort)1 : MessengerError.Failed;
    }

    /// <summary>
    /// CMessengerMgr::SendGuildMail (sub_5D7900; 0x730C): 3 without names or with an empty name,
    /// 0x6410 for a text of 0 or more than 1000 characters, else the job of type 7: 1 or 2.
    /// </summary>
    public ushort SendGuildMail(IReadOnlyList<string> names, PlayerCharacter pc, string text)
    {
        if (names.Count == 0)
            return MessengerError.Invalid;
        foreach (string name in names)
        {
            if (name.Length == 0)
                return MessengerError.Invalid;
        }
        if (text.Length == 0 || text.Length > MaxText)
            return MessengerError.TextLength;
        return SendJob(new MessengerJob(_game, pc.GameID)
        {
            QueryType = MessengerJob.KindGroupMemo,
            Requester = pc.JID,
            Text = text,
            Names = [.. names],
            Param1 = RefObjIDOf(pc),
        }) ? (ushort)1 : MessengerError.Failed;
    }

    /// <summary>
    /// CMessengerMgr::SendJob (sub_5D7B30): the job is started in the transactions; when it does
    /// not start its OnFailure (2) answers the player (<see cref="Transaction.Start"/>) and false.
    /// </summary>
    private static bool SendJob(MessengerJob job) => job.Start();

    /// <summary>
    /// CMessengerMgr::ReadMemo (sub_5D79C0; 0x7308): 0x6411 for an index from 20, 0x6407 without a
    /// messenger, 0x6412 without the memo, else <see cref="Messenger.MarkMemoRead"/>; when that
    /// gives 1, 0xB308 {1, index, the text} to the player and 1.
    /// </summary>
    public ushort ReadMemo(PlayerCharacter pc, byte byIndex)
    {
        if (byIndex >= Messenger.MaxMemos)
            return MessengerError.BadIndex;
        if (pc.Messenger is not { } messenger)
            return MessengerError.NoMessenger;
        if (messenger.GetMemo(byIndex, false) is not { } memo)
            return MessengerError.NoMemo;
        ushort wResult = messenger.MarkMemoRead(_game, memo);
        if (wResult != 1)
            return wResult;
        if (pc.AllocClientMsg(MessengerOpcodes.ReadMemoAck) is { } msg)
        {
            msg.WriteByte(1).WriteByte(byIndex).WriteString(memo.Record!.Message);
            pc.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>
    /// CMessengerMgr::DeleteMemo (sub_5D7A90; 0x730A): the checks of <see cref="ReadMemo"/>,
    /// <see cref="Messenger.DeleteMemo"/>; when that gives 1, 0xB30A {1, index} to the player and 1.
    /// </summary>
    public ushort DeleteMemo(PlayerCharacter pc, byte byIndex)
    {
        if (byIndex >= Messenger.MaxMemos)
            return MessengerError.BadIndex;
        if (pc.Messenger is not { } messenger)
            return MessengerError.NoMessenger;
        ushort wResult = messenger.DeleteMemo(_game, byIndex);
        if (wResult != 1)
            return wResult;
        if (pc.AllocClientMsg(MessengerOpcodes.DeleteMemoAck) is { } msg)
        {
            msg.WriteByte(1).WriteByte(byIndex);
            pc.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>
    /// CMessengerMgr::SendMemoList (sub_5D7820; 0x730B): 0x6407 without a messenger; else 0xB30B
    /// {1, the memo list} and 1.
    /// </summary>
    public static ushort SendMemoList(PlayerCharacter pc)
    {
        if (pc.Messenger is not { } messenger)
            return MessengerError.NoMessenger;
        if (pc.AllocClientMsg(MessengerOpcodes.MemoListAck) is { } msg)
        {
            msg.WriteByte(1);
            messenger.WriteMemoList(msg);
            pc.SendClientMsg(msg);
        }
        return 1;
    }

    // ---------------------------------------------------------------------------------------------
    // The answers of trs_sm_messengerjob

    /// <summary>
    /// CMessengerMgr::OnJobResult (sub_5D82F0): type 2: the requester (asserted online, his
    /// messenger asserted to be the manager's) loses the friend and gets 0xB304 {1, CharID}; 3:
    /// 0xB309 {1}; 7: <see cref="OnGroupMemoResult"/>. Another type asserts.
    /// </summary>
    public void OnJobResult(MessengerJob job, Msg msg)
    {
        switch (job.QueryType)
        {
            case MessengerJob.KindRemoveFriend:
            {
                if (_game.FindPlayerByJID(job.Requester) is { } pc
                    && CheckedMessenger(pc, pc.JID, "CMessengerMgr::OnJobResult 2") is { } messenger)
                {
                    messenger.RemoveFriend(job.Param1);
                    if (pc.AllocClientMsg(MessengerOpcodes.RemoveFriendAck) is { } ack)
                    {
                        ack.WriteByte(1).WriteUInt32(job.Param1);
                        pc.SendClientMsg(ack);
                    }
                    return;
                }
                Diagnostics.AssertFail("CMessengerMgr::OnJobResult 2: no player or messenger");
                return;
            }
            case MessengerJob.KindMemo:
            {
                if (_game.FindPlayerByJID(job.Requester) is not { } pc)
                {
                    Diagnostics.AssertFail("CMessengerMgr::OnJobResult 3: no player");
                    return;
                }
                if (CheckedMessenger(pc, pc.JID, "CMessengerMgr::OnJobResult 3") == null)
                {
                    Diagnostics.AssertFail("CMessengerMgr::OnJobResult 3: no messenger");
                    return;
                }
                if (pc.AllocClientMsg(MessengerOpcodes.SendMemoAck) is { } ack)
                {
                    ack.WriteByte(1);
                    pc.SendClientMsg(ack);
                }
                return;
            }
            case MessengerJob.KindGroupMemo:
                OnGroupMemoResult(msg, job);
                return;
            default:
                Diagnostics.AssertFail("CMessengerMgr::OnJobResult: query type " + job.QueryType);
                return;
        }
    }

    /// <summary>
    /// CMessengerMgr::OnGroupMemoResult (sub_5D8470): the requester (asserted online; his messenger
    /// asserted to be the manager's) gets 0xB30C {1, count, (name, WORD) per entry} copied from the
    /// answer {count, (name, WORD)...}.
    /// </summary>
    public void OnGroupMemoResult(Msg msg, MessengerJob job)
    {
        if (_game.FindPlayerByJID(job.Requester) is not { } pc)
        {
            Diagnostics.AssertFail("CMessengerMgr::OnGroupMemoResult: no player");
            return;
        }
        if (CheckedMessenger(pc, pc.JID, "CMessengerMgr::OnGroupMemoResult") == null)
        {
            Diagnostics.AssertFail("CMessengerMgr::OnGroupMemoResult: no messenger");
            return;
        }
        byte byCount = msg.ReadByte();
        if (pc.AllocClientMsg(MessengerOpcodes.GroupMemoAck) is not { } ack)
            return;
        ack.WriteByte(1).WriteByte(byCount);
        for (int i = byCount; i != 0; --i)
        {
            string name = msg.ReadString();
            ushort wValue = msg.ReadUInt16();
            ack.WriteString(name).WriteUInt16(wValue);
        }
        pc.SendClientMsg(ack);
    }

    /// <summary>
    /// CMessengerMgr::OnTrsFailed (sub_5D82B0): asserts that the job answers 0xBB06; query type 2 /
    /// 3 / 7 sends the error to the requester (0xB304, asserted when he is offline; 0xB309;
    /// 0xB30C); another type asserts.
    /// </summary>
    public void OnTrsFailed(MessengerJob job, ushort wError)
    {
        if (job.Opcode != MessengerOpcodes.JobAnswer)
            Diagnostics.AssertFail("CMessengerMgr::OnTrsFailed: opcode");
        PlayerCharacter? pc = _game.FindPlayerByJID(job.Requester);
        switch (job.QueryType)
        {
            case MessengerJob.KindRemoveFriend:
                if (pc == null)
                    Diagnostics.AssertFail("CMessengerMgr::SendFailB304: no player");
                pc?.SendError(MessengerOpcodes.RemoveFriendAck, wError);
                break;
            case MessengerJob.KindMemo:
                pc?.SendError(MessengerOpcodes.SendMemoAck, wError);
                break;
            case MessengerJob.KindGroupMemo:
                pc?.SendError(MessengerOpcodes.GroupMemoAck, wError);
                break;
            default:
                Diagnostics.AssertFail("CMessengerMgr::OnTrsFailed: query type " + job.QueryType);
                break;
        }
    }

    // CGObjChar::GetRefObjID: the ID of the player's reference object.
    private static uint RefObjIDOf(PlayerCharacter pc) => pc.Ref is { } refObj ? unchecked((uint)refObj.ID) : 0;
}
