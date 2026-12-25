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

    // A game on the local map with a storage player: the shard queries answer from memory (a split
    // gets ID64 9001 and serial 777), the storage jobs run at once; the inventory holds the items
    // (ID64, RefItemID, Data, slot) and the avatar inventory is empty.
    private static (Game Game, GameServices Services, FakeShardQueries Db, PlayerCharacter Player, CommandSource Source,
                    RecordingLink Client, RecordingLink Blocks) StorageFixture(uint dwJID, string name,
                    (long ID64, int Ref, int Data, byte Slot)[] items, params RefObjItem[] refs)
    {
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, LocalMapRefData());
        services.RefData.AddRefObj(new RefObjItem { ID = StoragePotionRef, CodeName128 = "ITEM_ETC_HP_POTION_01", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50 });
        services.RefData.AddRefObj(NoReqLevels(new RefObjItem { ID = StorageSwordRef, CodeName128 = "ITEM_CH_SWORD_01_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 2), MaxStack = 1, ReqGender = 2 }));
        foreach (RefObjItem refItem in refs)
            services.RefData.AddRefObj(refItem);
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
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);

        var (player, source, client) = EnterLocalPlayer(game, dwJID, name, 1000f);
        game.IndexPlayerJID(player);
        player.Record.CurLevel = 1;
        List<InstanceItem> records = [.. items.Select(i => new InstanceItem { ID64 = i.ID64, RefItemID = i.Ref, Data = i.Data })];
        StorageOwner owner = new(name, dwJID, true, player.TypeID);
        Check(player.Inventory.Load(45, 45, records, [.. items.Select(i => i.Slot)], null, null, services.RefData, owner), "inventory");
        Check(player.AvatarInventory.Load(PlayerCharacter.AvatarSlots, PlayerCharacter.AvatarSlots, [], null, null, null, services.RefData, owner), "avatar inventory");
        player.Inventory.UpdateLogger = services.Log.LogStorageUpdate;
        client.Sent.Clear();
        blocks.Sent.Clear();
        return (game, services, db, player, source, client, blocks);
    }

    // The four requirements of a reference item unused (type -1), or the given ones first.
    private static RefObjItem NoReqLevels(RefObjItem refItem, params RefObjReqLevel[] reqs)
    {
        for (int i = 0; i < 4; ++i)
            refItem.SetReqLevel(i, i < reqs.Length ? reqs[i] : new RefObjReqLevel(-1, 0));
        return refItem;
    }

    // A storage request of operation 0 from the player; the answers 0xB034 it got.
    private static List<byte[]> StorageRequest(Game game, PlayerCharacter player, CommandSource source, RecordingLink client,
                                               byte bySrc, byte byDst, ushort wCount)
    {
        Msg msg = new(0x7034);
        msg.WriteBytes(Bytes((byte)0, bySrc, byDst, wCount));
        msg.ReadPos = Msg.HeaderSize;
        source.Push(msg);
        game.PumpCommands(player);
        var answers = client.Sent.Select(s => ClientMsg(s.Msg)).Where(m => m.Opcode == 0xB034).Select(m => m.Payload).ToList();
        client.Sent.Clear();
        return answers;
    }

    public static void PlayerStorage()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db, player, source, client, _) = StorageFixture(
            900, "Packer", [(101, StoragePotionRef, 30, 13), (102, StoragePotionRef, 40, 14), (103, StorageSwordRef, 0, 15), (104, StoragePotionRef, 5, 16)]);

        byte[] Request(byte bySrc, byte byDst, ushort wCount)
        {
            var answers = StorageRequest(game, player, source, client, bySrc, byDst, wCount);
            Check(answers.Count == 1, $"one 0xB034 for {bySrc} -> {byDst}");
            return answers[0];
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

    private const int EquipShieldRef = 7010, EquipBowRef = 7011, EquipArrowRef = 7012, EquipChestRef = 7013,
        EquipRobeRef = 7014, EquipRingRef = 7015, EquipBladeRef = 7016, EquipAvatarRef = 7017;

    // Core slice (b): putting items on and taking them off with operation 0, the sub-updates of the
    // other hand and the ammunition, the notices to the region, the refusals and the set checks.
    public static void PlayerEquipment()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        static RefObjItem Item(int nID, string codeName, byte t2, byte t3, byte t4, int nMaxStack = 1, byte byTwoHanded = 0) =>
            NoReqLevels(new RefObjItem { ID = nID, CodeName128 = codeName, TypeID = RefTypeID.Pack(0, 0, 3, t2, t3, t4), MaxStack = nMaxStack, ReqGender = 2, TwoHanded = byTwoHanded });
        var (game, services, db, player, source, client, blocks) = StorageFixture(
            910, "Fighter",
            [(201, StorageSwordRef, 30, 13), (202, EquipShieldRef, 50, 14), (203, EquipBowRef, 40, 15), (204, EquipArrowRef, 100, 16),
             (205, EquipChestRef, 60, 17), (206, EquipRobeRef, 60, 18), (207, EquipRingRef, 0, 19), (208, EquipBladeRef, 30, 20)],
            Item(EquipShieldRef, "ITEM_CH_SHIELD_01_A", 1, 4, 1),
            Item(EquipBowRef, "ITEM_CH_BOW_01_A", 1, 6, 6, byTwoHanded: 1),
            Item(EquipArrowRef, "ITEM_ETC_AMMO_ARROW_01", 3, 4, 1, 250),
            Item(EquipChestRef, "ITEM_CH_M_HEAVY_01_BA_A", 1, 2, 1),
            Item(EquipRobeRef, "ITEM_CH_M_CLOTHES_01_LA_A", 1, 1, 3),
            Item(EquipRingRef, "ITEM_CH_RING_01_A", 1, 5, 3),
            NoReqLevels(new RefObjItem { ID = EquipBladeRef, CodeName128 = "ITEM_CH_BLADE_05_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 3), MaxStack = 1, ReqGender = 2 },
                        new RefObjReqLevel(1, 5)),
            Item(EquipAvatarRef, "ITEM_MALL_AVATAR_M_HAT", 1, 13, 1));

        List<string> Statements()
        {
            List<string> list = [.. db.Statements];
            db.Statements.Clear();
            return list;
        }
        List<(ushort Opcode, byte[] Payload)> Region()
        {
            var list = blocks.Sent.Select(m => Multi(m.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            blocks.Sent.Clear();
            return list;
        }
        byte[] Request(byte bySrc, byte byDst)
        {
            var answers = StorageRequest(game, player, source, client, bySrc, byDst, 1);
            Check(answers.Count == 1, $"one 0xB034 for {bySrc} -> {byDst}");
            return answers[0];
        }
        byte[] Id() => BitConverter.GetBytes(player.GameID);
        byte[] Error(ushort wError) => Bytes((byte)2, wError);
        bool IsEquipNotice((ushort Opcode, byte[] Payload) m, byte bySlot) =>
            m.Opcode == PlayerCharacter.MsgEquipNotice && m.Payload.AsSpan(0, 5).SequenceEqual(Concat(Id(), Bytes(bySlot)));
        bool IsUnequipNotice((ushort Opcode, byte[] Payload) m, byte bySlot, int nRef) =>
            m.Opcode == PlayerCharacter.MsgUnequipNotice && m.Payload.SequenceEqual(Concat(Id(), Bytes(bySlot, (uint)nRef)));

        // A one-handed sword into slot 6: a move, 0x3038 to the region.
        Check(Request(13, 6).SequenceEqual(Bytes((byte)1, (byte)0, (byte)13, (byte)6, (ushort)1, (byte)0)), "sword on: answer");
        Check(Statements().SequenceEqual(["STRG {?=CALL _STRG_MOVE_ITEM (0,910,910,0,13,6,30,0)}"]), "sword on: statement");
        Check(Region() is [var swordOn] && IsEquipNotice(swordOn, 6), "sword on: 0x3038");

        // A shield beside it.
        Check(Request(14, 7).SequenceEqual(Bytes((byte)1, (byte)0, (byte)14, (byte)7, (ushort)1, (byte)0)), "shield on: answer");
        Statements();
        Region();

        // The bow (two-handed) swaps with the sword; the shield swaps with the arrows (a sub-update).
        Check(Request(15, 6).SequenceEqual(Bytes((byte)1, (byte)0, (byte)15, (byte)6, (ushort)1, (byte)1, (byte)0, (byte)7, (byte)16, (ushort)0)),
              "bow on: answer with the ammunition sub-update");
        Check(Statements().SequenceEqual(["STRG {?=CALL _STRG_SWAP_ITEM (0, 910,910,0, 6,15, 30,40)}", "STRG {?=CALL _STRG_SWAP_ITEM (0, 910,910,0, 16,7, 100,50)}"]),
              "bow on: both swaps");
        Check(player.Inventory[6]?.ID64 == 203 && player.Inventory[7]?.ID64 == 204 && player.Inventory[15]?.ID64 == 201 && player.Inventory[16]?.ID64 == 202, "bow on: slots");
        var bowOn = Region();
        // The arrows are no equipment: the sub-update only tells that the shield came off.
        Check(bowOn.Count == 2 && IsEquipNotice(bowOn[0], 6) && IsUnequipNotice(bowOn[1], 7, EquipShieldRef),
              "bow on: 0x3038 bow, 0x3039 shield");

        // The bow off: to the first free slot, the arrows to the next (the requested target is not used).
        Check(Request(6, 30).SequenceEqual(Bytes((byte)1, (byte)0, (byte)6, (byte)13, (ushort)1, (byte)1, (byte)0, (byte)7, (byte)14, (ushort)0)),
              "bow off: answer");
        Check(Statements().SequenceEqual(["STRG {?=CALL _STRG_MOVE_ITEM (0,910,910,0,6,13,40,0)}", "STRG {?=CALL _STRG_MOVE_ITEM (0,910,910,0,7,14,100,0)}"]),
              "bow off: statements");
        var bowOff = Region();
        Check(bowOff.Count == 1 && IsUnequipNotice(bowOff[0], 6, EquipBowRef), "bow off: 0x3039 (the arrows are not visible equipment)");

        // Armour: the chest piece on; a robe piece does not match it (0x1832).
        Check(Request(17, 0)[0] == 1 && player.Inventory[0]?.ID64 == 205, "chest on");
        Statements();
        Region();
        Check(Request(18, 1).SequenceEqual(Error(0x1832)), "robe with heavy armour: 0x1832");

        // A ring belongs in slot 11 / 12 (0x180E elsewhere); a level 5 blade is refused at level 1 (0x186C).
        Check(Request(19, 5).SequenceEqual(Error(StorageError.Denied)), "ring in slot 5: 0x180E");
        Check(Request(19, 12)[0] == 1 && player.Inventory[12]?.ID64 == 207, "ring in slot 12");
        Statements();
        Check(Request(20, 6).SequenceEqual(Error(0x186C)), "blade above the level: 0x186C");
        Check(Statements().Count == 0, "refusals: no statement");

        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));

        // A broken set (an avatar item in an equipment slot) disconnects without an answer.
        InventoryItem hat = InventoryItem.Create(new InstanceItem { ID64 = 209, RefItemID = EquipAvatarRef }, services.RefData)!;
        Check(player.Inventory.SetItem(2, hat), "hat into slot 2");
        Check(StorageRequest(game, player, source, client, 15, 22, 1).Count == 0, "broken set: no answer");
        Check(diag.Logs.Any(l => l.Contains("What ther hell!! Equiped Avatar Item!! [Char: Fighter, Slot: 2, Item: ITEM_MALL_AVATAR_M_HAT]")), "broken set: logged");
    }
}
