using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Social.Messenger;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// Phase 5: the messenger (the shard notices 0x3B07, the requests 0x7302 .. 0x730C, the messenger
// job 0x7B06 / 0xBB06, the memo load) and the whisper block list (0x730D, AQ_WhisperBlockingJob).
internal static partial class GameServerTests
{
    // A game on the local map whose shard DB has the instance tables (described from the
    // declarations); the shard queries answer from memory.
    private static (Game Game, GameServices Services, FakeShardQueries Db) MessengerGame(Func<uint> tick)
    {
        ShardDb shardDb = new(bDescribeFromDeclaration: true) { Mode = ShardDb.GameServerMode };
        Check(shardDb.RegisterInstanceTables(), "instance tables");
        GameServices services = new(shardDb, LocalMapRefData());
        FakeShardQueries db = new();
        services.Queries = db;
        Game game = new(services, tick) { SelfServerIndex = 1 };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        game.Map.UseAgentLink(new RecordingLink());
        return (game, services, db);
    }

    // The queued database jobs run on the main task, as their overlap task would.
    private static void RunJobs(List<OverlapJobLocal> jobs)
    {
        OverlapJobLocal[] queued = [.. jobs];
        jobs.Clear();
        foreach (OverlapJobLocal job in queued)
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
        }
    }

    public static void PlayerMessengerFlow()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        var (game, services, db) = MessengerGame(() => dwTick);
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        List<(OverlapJobLocal Job, int Task)> posted = [];
        List<OverlapJobLocal> jobs = [];
        game.Messengers.JobPoster = (job, nTask) => { posted.Add((job, nTask)); jobs.Add(job); return true; };
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 1000);
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1005f, 1000);
        diag.Asserts.Clear();
        uint dwRefObj = unchecked((uint)a.Pc.Ref!.ID);

        // Without a messenger: 0xB302 {2, 0x6407}.
        TradeSend(game, a, MessengerOpcodes.AddFriendReq, Str("Bob"));
        Check(Only(TradeClient(a), 0xB302, "no messenger").SequenceEqual(Bytes((byte)2, (ushort)0x6407)), "0xB302 {2, 0x6407}");

        // The memos of the load: one unread, one read.
        DBTable memoTable = services.Db.GetTable(ShardTableSlot.Memo)!;
        DBTimestamp date = DBTimestamp.FromDateTime(new DateTime(2026, 12, 25, 9, 5, 7));
        InstanceMemo Memo(long nID64, string from, string text, byte byStatus)
        {
            InstanceMemo memo = memoTable.CreateRecord<InstanceMemo>();
            memo.ID64 = nID64;
            memo.FromCharName = from;
            memo.Message = text;
            memo.Date = date;
            memo.Status = byStatus;
            memo.RefObjID = 1907;
            memo.ClearAllDirty();
            return memo;
        }
        db.Rows = (slot, _) => slot == ShardTableSlot.Memo ? [Memo(5001, "Carl", "first", 0), Memo(5002, "Dora", "second", 1)] : [];

        // The shard manager's login {1, JID}: the messenger, 0x7B06 {6, JID}, the memo load (task 0).
        PartyShard(game, MessengerOpcodes.Notify, Bytes((byte)1, 900u));
        Check(a.Pc.Messenger != null && game.Messengers.Count == 1, "messenger logged in");
        Check(relayed.Count == 1 && relayed[0].Opcode == 0x7B06 && Payload(relayed[0]).SequenceEqual(Bytes((byte)6, 900u)), "0x7B06 {6, 900}");
        Check(posted.Count == 1 && posted[0].Job is MemoLoadJob && posted[0].Task == 0, "memo load on task 0");
        relayed.Clear();
        RunJobs(jobs);
        Check(db.Statements.Contains("Memo WHERE CharID = 900"), "memo select: " + string.Join(" | ", db.Statements));
        Check(Only(TradeClient(a), 0x3B07, "unread").SequenceEqual(Bytes((byte)9, (byte)1)), "0x3B07 {9, 1}");
        Check(a.Pc.Messenger!.Memos.Count == 2, "two memos");

        // A second login of the JID is refused and logged.
        PartyShard(game, MessengerOpcodes.Notify, Bytes((byte)1, 900u));
        Check(diag.Logs.Any(l => l == "Messenger LOGIN USER DUPLICATED!!! CharName[Alice]")
              && diag.Logs.Any(l => l == "Alice Failed to Create Messenger!! error_code[25623]. JID : 900, CharID : 900"), "duplicated login logged");
        Check(diag.Asserts.SequenceEqual(["CMessengerMgr::Login: the player has a messenger"]), "the duplicated login asserts: " + string.Join(" | ", diag.Asserts));
        diag.Asserts.Clear();

        // The friend list {7, JID, count, (CharID, name, RefObjID, state)}: 0x3305 to the player.
        byte[] carl = Concat(Bytes(77u), Str("Carl"), Bytes(1907u, (byte)0));
        PartyShard(game, MessengerOpcodes.Notify, Concat(Bytes((byte)7, 900u, (byte)1), carl));
        Check(Only(TradeClient(a), 0x3305, "friend list").SequenceEqual(Concat(Bytes((byte)1), carl)), "0x3305 {1, Carl}");

        // A friend added {2, JID, CharID, name, RefObjID} and its state {4, JID, CharID, state}.
        PartyShard(game, MessengerOpcodes.Notify, Concat(Bytes((byte)2, 900u, 78u), Str("Dora"), Bytes(1908u)));
        Check(Only(TradeClient(a), 0x3B07, "added").SequenceEqual(Concat(Bytes((byte)2, 78u), Str("Dora"), Bytes(1908u))), "0x3B07 {2, Dora}");
        PartyShard(game, MessengerOpcodes.Notify, Bytes((byte)4, 900u, 78u, (byte)1));
        Check(Only(TradeClient(a), 0x3B07, "state").SequenceEqual(Bytes((byte)4, 78u, (byte)1)), "0x3B07 {4, 78, 1}");
        Check(a.Pc.Messenger.FindFriend(78) is { State: 1 } && a.Pc.Messenger.Friends.Count == 2, "two friends");

        // The friend request: the own name 3, a friend 0x6409, else 0x7C00 {JID, 0x7302, name, own name}.
        TradeSend(game, a, MessengerOpcodes.AddFriendReq, Str("Alice"));
        Check(Only(TradeClient(a), 0xB302, "own name").SequenceEqual(Bytes((byte)2, (ushort)3)), "0xB302 {2, 3}");
        TradeSend(game, a, MessengerOpcodes.AddFriendReq, Str("Carl"));
        Check(Only(TradeClient(a), 0xB302, "friend").SequenceEqual(Bytes((byte)2, (ushort)0x6409)), "0xB302 {2, 0x6409}");
        TradeSend(game, a, MessengerOpcodes.AddFriendReq, Str("Bob"));
        Check(TradeClient(a).Count == 0 && relayed.Count == 1 && relayed[0].Opcode == 0x7C00
              && Payload(relayed[0]).SequenceEqual(Concat(Bytes(900u, (ushort)0x7302), Str("Bob"), Str("Alice"))), "0x7C00 {900, 0x7302, Bob, Alice}");
        relayed.Clear();

        // The answer relay 0x7303 goes to the shard manager as 0xBC00 with 0xB302 (BUG GS-878).
        TradeSend(game, b, MessengerOpcodes.FriendAnswerReq, Concat(Bytes(1u, 2u, (byte)1)));
        Check(relayed.Count == 1 && relayed[0].Opcode == 0xBC00 && Payload(relayed[0]).SequenceEqual(Bytes(1u, 2u, (ushort)0xB302, (byte)1)), "0xBC00 {1, 2, 0xB302, 1}");
        relayed.Clear();

        // The refusal {5, JID, name, BYTE}: 0xB302 {2, 0x640B, BYTE, name}; kind 6 {6, JID, DWORD, name}.
        PartyShard(game, MessengerOpcodes.Notify, Concat(Bytes((byte)5, 900u), Str("Bob"), Bytes((byte)3)));
        Check(Only(TradeClient(a), 0xB302, "refused").SequenceEqual(Concat(Bytes((byte)2, (ushort)0x640B, (byte)3), Str("Bob"))), "0xB302 {2, 0x640B, 3, Bob}");
        PartyShard(game, MessengerOpcodes.Notify, Concat(Bytes((byte)6, 900u, 55u), Str("Bob")));
        Check(Only(TradeClient(a), 0x3B07, "kind 6").SequenceEqual(Concat(Bytes((byte)6, 55u), Str("Bob"))), "0x3B07 {6, 55, Bob}");

        // The removal of an unknown friend is refused 3; of Carl: 0x7B06 {2, owner, JID, CharID},
        // then the answer removes him: 0x3B07 {3, 77}, 0xB304 {1, 77}.
        TradeSend(game, a, MessengerOpcodes.RemoveFriendReq, Bytes(99u));
        Check(Only(TradeClient(a), 0xB304, "unknown friend").SequenceEqual(Bytes((byte)2, (ushort)3)), "0xB304 {2, 3}");
        TradeSend(game, a, MessengerOpcodes.RemoveFriendReq, Bytes(77u));
        Check(relayed.Count == 1 && relayed[0].Opcode == 0x7B06
              && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)2), Id(a.Pc), Bytes(900u, 77u))), "0x7B06 {2, owner, 900, 77}");
        relayed.Clear();
        PartyShard(game, MessengerOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
        var removed = TradeClient(a);
        Check(removed.Count == 2 && removed[0].Opcode == 0x3B07 && removed[0].Payload.SequenceEqual(Bytes((byte)3, 77u))
              && removed[1].Opcode == 0xB304 && removed[1].Payload.SequenceEqual(Bytes((byte)1, 77u)), "0x3B07 {3, 77} then 0xB304 {1, 77}");
        Check(a.Pc.Messenger.FindFriend(77) == null, "Carl removed");

        // A memo: 0x7B06 {3, owner, JID, RefObjID, to, text}; the answer {1}: 0xB309 {1}; a refused
        // one {2, 0x6414}: 0xB309 {2, 0x6414}.
        TradeSend(game, a, MessengerOpcodes.SendMemoReq, Concat(Str("Bob"), Str("hello")));
        Check(relayed.Count == 1 && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)3), Id(a.Pc), Bytes(900u, dwRefObj), Str("Bob"), Str("hello"))), "0x7B06 {3, ...}");
        relayed.Clear();
        PartyShard(game, MessengerOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
        Check(Only(TradeClient(a), 0xB309, "memo sent").SequenceEqual(Bytes((byte)1)), "0xB309 {1}");
        TradeSend(game, a, MessengerOpcodes.SendMemoReq, Concat(Str("Bob"), Str("hello")));
        relayed.Clear();
        PartyShard(game, MessengerOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)2, (ushort)0x6414)));
        Check(Only(TradeClient(a), 0xB309, "memo refused").SequenceEqual(Bytes((byte)2, (ushort)0x6414)), "0xB309 {2, 0x6414}");
        TradeSend(game, a, MessengerOpcodes.SendMemoReq, Concat(Str("Bob"), Str("")));
        Check(Only(TradeClient(a), 0xB309, "empty text").SequenceEqual(Bytes((byte)2, (ushort)0x6410)) && relayed.Count == 0, "0xB309 {2, 0x6410}");
        TradeSend(game, a, MessengerOpcodes.SendMemoReq, Concat(Str("Bob'"), Str("x")));
        Check(Only(TradeClient(a), 0xB309, "refused name").SequenceEqual(Bytes((byte)2, (ushort)2)), "0xB309 {2, 2}");

        // A timed out job: 0xB304 {2, 0x640A}.
        TradeSend(game, a, MessengerOpcodes.RemoveFriendReq, Bytes(78u));
        relayed.Clear();
        game.Transactions.Update();
        dwTick += 31000;
        game.Transactions.Update();
        Check(Only(TradeClient(a), 0xB304, "timeout").SequenceEqual(Bytes((byte)2, (ushort)0x640A)), "0xB304 {2, 0x640A}");

        // The memo list 0xB30B {1, count, (sender, RefObjID, number, status)}.
        uint dwNo = GameWorldContext.PackTime(0, date);
        TradeSend(game, a, MessengerOpcodes.MemoListReq);
        Check(Only(TradeClient(a), 0xB30B, "memo list").SequenceEqual(Concat(Bytes((byte)1, (byte)2), Str("Carl"), Bytes(1907u, dwNo, (byte)0), Str("Dora"), Bytes(1907u, dwNo, (byte)1))), "0xB30B {1, 2, ...}");

        // Reading the first memo: its Status update goes to the second task, 0xB308 {1, 0, text}.
        TradeSend(game, a, MessengerOpcodes.ReadMemoReq, 0);
        Check(Only(TradeClient(a), 0xB308, "read").SequenceEqual(Concat(Bytes((byte)1, (byte)0), Str("first"))), "0xB308 {1, 0, first}");
        Check(posted[^1].Job is GameServer.Items.BrutalQueryJob { Query: var update } && posted[^1].Task == 1
              && update.StartsWith("UPDATE _Memo SET Status", StringComparison.Ordinal) && update.Contains("5001", StringComparison.Ordinal), "status update posted");
        TradeSend(game, a, MessengerOpcodes.ReadMemoReq, 25);
        Check(Only(TradeClient(a), 0xB308, "bad index").SequenceEqual(Bytes((byte)2, (ushort)0x6411)), "0xB308 {2, 0x6411}");
        TradeSend(game, a, MessengerOpcodes.ReadMemoReq, 5);
        Check(Only(TradeClient(a), 0xB308, "no memo").SequenceEqual(Bytes((byte)2, (ushort)0x6412)), "0xB308 {2, 0x6412}");

        // Deleting the second memo: "{CALL _Memo_Delete (5002)}", 0xB30A {1, 1}.
        TradeSend(game, a, MessengerOpcodes.DeleteMemoReq, 1);
        Check(Only(TradeClient(a), 0xB30A, "deleted").SequenceEqual(Bytes((byte)1, (byte)1)), "0xB30A {1, 1}");
        RunJobs(jobs);
        Check(db.Statements.Contains("EXEC {CALL _Memo_Delete (5002)}") && a.Pc.Messenger.Memos.Count == 1, "memo deleted");

        // A new memo {8, JID, ID64, sender, RefObjID, text, number}: 0x3B07 {8, sender, RefObjID, number}.
        Msg memo = new(MessengerOpcodes.Notify);
        memo.WriteByte(8).WriteUInt32(900).WriteUInt64(6000).WriteString("Bob").WriteUInt32(1908).WriteString("yo").WriteUInt32(0x1234);
        memo.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(memo);
        Check(Only(TradeClient(a), 0x3B07, "new memo").SequenceEqual(Concat(Bytes((byte)8), Str("Bob"), Bytes(1908u, 0x1234u))), "0x3B07 {8, Bob}");
        Check(a.Pc.Messenger.Memos.Count == 2 && a.Pc.Messenger.Memos[1].Record is { ID64: 6000, Message: "yo", Status: 0 }, "memo kept");

        // The guild mail: without a guild 0xB30C {2, 0x6416}; a member's mail of kind 1 keeps the
        // members: 0x7B06 {7, owner, JID, RefObjID, count, names, text}; the answer {1, count,
        // (name, WORD)} goes to the player.
        TradeSend(game, a, MessengerOpcodes.GuildMailReq, Concat(Bytes((byte)1, (byte)1), Str("Bob"), Str("hi")));
        Check(Only(TradeClient(a), 0xB30C, "no guild").SequenceEqual(Bytes((byte)2, (ushort)0x6416)), "0xB30C {2, 0x6416}");
        Msg mail = new(MessengerOpcodes.GuildMailReq);
        mail.WriteBytes(Concat(Bytes((byte)1, (byte)2), Str("Bob"), Str("Eve"), Str("hi")));
        mail.ReadPos = Msg.HeaderSize;
        MessengerCommands.RequestGuildMail(game, a.Pc, mail, 3, name => name == "Bob");
        Check(relayed.Count == 1 && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)7), Id(a.Pc), Bytes(900u, dwRefObj, (byte)1), Str("Bob"), Str("hi"))), "0x7B06 {7, ...}");
        relayed.Clear();
        PartyShard(game, MessengerOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1, (byte)1), Str("Bob"), Bytes((ushort)0x640D)));
        Check(Only(TradeClient(a), 0xB30C, "mail answer").SequenceEqual(Concat(Bytes((byte)1, (byte)1), Str("Bob"), Bytes((ushort)0x640D))), "0xB30C {1, 1, Bob, 0x640D}");
        mail = new(MessengerOpcodes.GuildMailReq);
        mail.WriteBytes(Concat(Bytes((byte)2, (byte)1), Str("Bob"), Str("hi")));
        mail.ReadPos = Msg.HeaderSize;
        MessengerCommands.RequestGuildMail(game, a.Pc, mail, 3, _ => true);
        Check(Only(TradeClient(a), 0xB30C, "guild level").SequenceEqual(Bytes((byte)2, (ushort)0x6415)) && relayed.Count == 0, "0xB30C {2, 0x6415}");

        // The logout: the messenger is gone.
        game.DisconnectPlayer(a.Pc, 4);
        Check(game.Messengers.Count == 0 && a.Pc.Messenger == null, "messenger logged out");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void PlayerWhisperBlock()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db) = MessengerGame(() => 1000);
        game.ShardManagerSender = _ => true;
        List<OverlapJobLocal> jobs = [];
        game.Messengers.JobPoster = (job, nTask) => { Check(nTask == 1, "second task"); jobs.Add(job); return true; };
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 1000);
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1005f, 1000);
        diag.Asserts.Clear();
        int nProc = 100;
        db.StorageResult = _ => (0, nProc);

        // Adding Bob: the job "{?=CALL _BlockedWhisperer_Add (900, 'Bob')}"; its 100 adds the name:
        // 0xB30D {1, 0, Bob}.
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)1), Str("Bob")));
        Check(TradeClient(a).Count == 0 && jobs.Count == 1, "add job posted");
        RunJobs(jobs);
        Check(db.Statements.Contains("STRG {?=CALL _BlockedWhisperer_Add (900, 'Bob')}"), "add statement: " + string.Join(" | ", db.Statements));
        Check(Only(TradeClient(a), 0xB30D, "added").SequenceEqual(Concat(Bytes((byte)1, (byte)0), Str("Bob"))), "0xB30D {1, 0, Bob}");
        Check(a.Pc.BlockedWhisperers.Contains("Bob") && WhisperManager.Find(a.Pc, "Bob") == WhisperManager.Blocked, "Bob blocked");

        // Bob's whisper to Alice is swallowed (Bob is told it went through).
        TradeSend(game, b, 0x7025, Concat(Bytes((byte)2, (byte)1), Str("Alice"), Str("psst")));
        Check(TradeClient(a).Count == 0 && Only(TradeClient(b), 0xB025, "whisper answer")[0] == 1, "blocked whisper");

        // Again: 0xB30D {1, 1}; the own name {1, 2}; a refused name {1, 4}.
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)1), Str("Bob")));
        Check(Only(TradeClient(a), 0xB30D, "again").SequenceEqual(Bytes((byte)1, (byte)1)), "0xB30D {1, 1}");
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)1), Str("Alice")));
        Check(Only(TradeClient(a), 0xB30D, "own name").SequenceEqual(Bytes((byte)1, (byte)2)), "0xB30D {1, 2}");
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)1), Str("x'y")));
        Check(Only(TradeClient(a), 0xB30D, "refused").SequenceEqual(Bytes((byte)1, (byte)4)), "0xB30D {1, 4}");

        // The procedure's 2 (full): 0xB30D {1, 1}, nothing added.
        nProc = 2;
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)1), Str("Carl")));
        RunJobs(jobs);
        Check(Only(TradeClient(a), 0xB30D, "full").SequenceEqual(Bytes((byte)1, (byte)1)) && !a.Pc.BlockedWhisperers.Contains("Carl"), "0xB30D {1, 1} from the database");

        // Removing a name not in the list: {2, 2}; removing Bob: "_BlockedWhisperer_Remove", {2, 0, Bob}.
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)2), Str("Nobody")));
        Check(Only(TradeClient(a), 0xB30D, "not blocked").SequenceEqual(Bytes((byte)2, (byte)2)), "0xB30D {2, 2}");
        nProc = 100;
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)2), Str("Bob")));
        RunJobs(jobs);
        Check(db.Statements.Contains("STRG {?=CALL _BlockedWhisperer_Remove (900, 'Bob')}"), "remove statement");
        Check(Only(TradeClient(a), 0xB30D, "removed").SequenceEqual(Concat(Bytes((byte)2, (byte)0), Str("Bob"))) && a.Pc.BlockedWhisperers.Count == 0, "0xB30D {2, 0, Bob}");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));

        // A return value of 0 fails the job: "AQ Failed! Log out!! [AQType: 25]" and the logout.
        nProc = 0;
        TradeSend(game, a, MessengerOpcodes.WhisperBlockReq, Concat(Bytes((byte)1), Str("Dora")));
        RunJobs(jobs);
        Check(diag.Logs.Contains("AQ Failed! Log out!! [AQType: 25]") && a.Pc.WorldState != GameServer.Objects.PlayerWorldState.InWorld, "failed job logs out");
    }
}
