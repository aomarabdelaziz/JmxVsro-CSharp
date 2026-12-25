using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 3 item core slice (a): the inventory moves of the storage request 0x7034 (move, merge,
// split, swap), their database jobs and answers, and the refusals.
internal static partial class GameServerTests
{
    private const int StoragePotionRef = 7001, StorageSwordRef = 7002;

    public static void PlayerStorage()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, LocalMapRefData());
        services.RefData.AddRefObj(new RefObjItem { ID = StoragePotionRef, CodeName128 = "ITEM_ETC_HP_POTION_01", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50 });
        services.RefData.AddRefObj(new RefObjItem { ID = StorageSwordRef, CodeName128 = "ITEM_CH_SWORD_01_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 2), MaxStack = 1 });
        FakeShardQueries db = new();
        db.ParamsResult = (_, parameters) =>
        {
            parameters[0].Value = 9001;
            parameters[1].Value = 777;
            return 0;
        };
        services.Queries = db;
        // The jobs run at once, as the overlap task and the main task would run them.
        services.StorageJobPoster = job =>
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };
        Game game = new(services, () => 1000) { SelfServerIndex = 1 };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        game.Map.UseAgentLink(new RecordingLink());

        var (player, source, client) = EnterLocalPlayer(game, 900, "Packer", 1000f);
        game.IndexPlayerJID(player);
        InstanceItem Item(long nID64, int nRef, int nData) => new() { ID64 = nID64, RefItemID = nRef, Data = nData };
        List<InstanceItem> items = [Item(101, StoragePotionRef, 30), Item(102, StoragePotionRef, 40), Item(103, StorageSwordRef, 0), Item(104, StoragePotionRef, 5)];
        Check(player.Inventory.Load(45, 45, items, [13, 14, 15, 16], null, null, services.RefData,
                                    new StorageOwner("Packer", 900, true, player.TypeID)), "inventory");
        player.Inventory.UpdateLogger = services.Log.LogStorageUpdate;
        client.Sent.Clear();

        byte[] Request(byte bySrc, byte byDst, ushort wCount)
        {
            Msg msg = new(0x7034);
            msg.WriteBytes(Bytes((byte)0, bySrc, byDst, wCount));
            msg.ReadPos = Msg.HeaderSize;
            source.Push(msg);
            game.PumpCommands(player);
            var answers = client.Sent.Select(s => ClientMsg(s.Msg)).Where(m => m.Opcode == 0xB034).ToList();
            client.Sent.Clear();
            Check(answers.Count == 1, $"one 0xB034 for {bySrc} -> {byDst}");
            return answers[0].Payload;
        }
        byte[] Ok(byte bySrc, byte byDst, ushort wCount) => Bytes((byte)1, (byte)0, bySrc, byDst, wCount, (byte)0);
        byte[] Error(ushort wError) => Bytes((byte)2, wError);
        string? LastStatement()
        {
            string? last = db.Statements.LastOrDefault();
            db.Statements.Clear();
            return last;
        }

        // A move to an empty slot: _STRG_MOVE_ITEM with the target's Data.
        Check(Request(15, 20, 1).SequenceEqual(Ok(15, 20, 1)), "move: answer");
        Check(LastStatement() == "STRG {?=CALL _STRG_MOVE_ITEM (0,900,900,0,15,20,0,0)}", "move: statement");
        Check(player.Inventory[20]?.ID64 == 103 && player.Inventory[15] == null && !player.AsyncQueryPending, "move: slots, flag cleared");

        // A merge that keeps its source: 10 move over, AQ_SlotUpdater without a statement; the full
        // target stack is logged.
        int nLogged = services.Log.StorageUpdatesLogged;
        Check(Request(13, 14, 30).SequenceEqual(Ok(13, 14, 10)), "partial merge: answer with the merged count");
        Check(LastStatement() == null, "partial merge: no statement");
        Check(player.Inventory[13]?.StockCount == 20 && player.Inventory[14]?.StockCount == 50, "partial merge: stacks");
        Check(services.Log.StorageUpdatesLogged == nLogged + 1, "partial merge: full stack logged");

        // A merge that empties its source: _STRG_MERGE_ITEM (source Data 0), the source removed and logged.
        Check(Request(16, 13, 5).SequenceEqual(Ok(16, 13, 5)), "full merge: answer");
        Check(LastStatement() == "STRG {?=CALL _STRG_MERGE_ITEM (0, 900,900,0, 16,13, 0,25)}", "full merge: statement");
        Check(player.Inventory[16] == null && player.Inventory[13]?.StockCount == 25, "full merge: source removed");
        Check(services.Log.StorageUpdatesLogged == nLogged + 2, "full merge: removal logged");

        // A split: _STRG_SPLIT_ITEM with the in/out parameters; the new item gets the ID64 and serial.
        Check(Request(13, 21, 5).SequenceEqual(Ok(13, 21, 5)), "split: answer");
        Check(LastStatement() == "PARAMS {CALL _STRG_SPLIT_ITEM (?, ?, 0, 900,900, 13,21, 20,5)}", "split: statement");
        Check(player.Inventory[21] is { ID64: 9001, StockCount: 5 } split && split.Record.Serial64 == 777 && player.Inventory[13]?.StockCount == 20,
              "split: new item with ID64 and serial");

        // Items that do not merge swap: _STRG_SWAP_ITEM, the target slot first.
        Check(Request(14, 20, 50).SequenceEqual(Ok(14, 20, 50)), "swap: answer");
        Check(LastStatement() == "STRG {?=CALL _STRG_SWAP_ITEM (0, 900,900,0, 20,14, 0,50)}", "swap: statement");
        Check(player.Inventory[14]?.ID64 == 103 && player.Inventory[20]?.ID64 == 102, "swap: slots");

        // The refusals of MoveItemInside and StorageOperation.
        Check(Request(13, 13, 1).SequenceEqual(Error(StorageError.BadSlot)), "same slot: 0x1806");
        Check(Request(30, 31, 1).SequenceEqual(Error(StorageError.NoItem)), "empty source: 0x1809");
        Check(Request(13, 31, 0).SequenceEqual(Error(StorageError.BadCount)), "count 0: 0x1829");
        Check(Request(13, 31, 60).SequenceEqual(Error(StorageError.CountTooBig)), "split of more than the stack: 0x1814");
        Check(Request(2, 5, 1).SequenceEqual(Error(StorageError.InvalidOp)), "equipment to equipment: 5");
        player.SetStateByte(PlayerStateByte.Stall, 4);
        Check(Request(13, 31, 1).SequenceEqual(Error(StorageError.Busy)), "stall owner: 0x1834");
        player.SetStateByte(PlayerStateByte.Stall, 0);
        Check(LastStatement() == null, "refusals: no statement");

        // A statement that returns 0 fails the job: logged, and the player is disconnected.
        db.StorageResult = _ => (0, 0);
        Msg failing = new(0x7034);
        failing.WriteBytes(Bytes((byte)0, (byte)13, (byte)31, (ushort)20));
        failing.ReadPos = Msg.HeaderSize;
        source.Push(failing);
        game.PumpCommands(player);
        Check(diag.Logs.Any(l => l.Contains("Stroage Query is failed!!: [rvalue: 0]")) &&
              diag.Logs.Any(l => l.Contains("Storage Operation Failed!!! [OperationType: 0, ErrorCode: 0]")) &&
              diag.Logs.Any(l => l.Contains("AQ Failed! Log out!! [AQType: 1]")), "failed job: logged");
        Check(client.Sent.Select(s => ClientMsg(s.Msg)).All(m => m.Opcode != 0xB034), "failed job: no answer");

        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));
    }
}
