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
        services.RefData.AddRefObj(NoReqLevels(new RefObjItem { ID = StorageSwordRef, CodeName128 = "ITEM_CH_SWORD_01_A", ObjName128 = "SN_ITEM_CH_SWORD_01_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 2), MaxStack = 1, ReqGender = 2, Dur = EquipDur }));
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

    // The durability range of the test equipment: the stats (CGItemEquip::UpdateStats) cut a
    // durability above the maximum when the item is made.
    private static readonly RefObjItemRange EquipDur = new(100, 100, 0);

    // The item log rows the game posts (to the fourth overlap task), kept in order.
    private static List<GameServer.Logging.ItemLogEntry> CaptureItemRows(GameServices services)
    {
        List<GameServer.Logging.ItemLogEntry> rows = [];
        services.Log.ItemPoster = job =>
        {
            rows.Add((GameServer.Logging.ItemLogEntry)job.Entry!);
            return true;
        };
        return rows;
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

        var rows = CaptureItemRows(services);

        // A move to an empty slot: _STRG_MOVE_ITEM with the target's Data.
        Check(Request(15, 20, 1).SequenceEqual(Ok(15, 20, 1)), "move: answer");
        Check(LastStatement() == "STRG {?=CALL _STRG_MOVE_ITEM (0,900,900,0,15,20,0,0)}", "move: statement");
        Check(player.Inventory[20]?.ID64 == 103 && player.Inventory[15] == null && !player.AsyncQueryPending, "move: slots, flag cleared");
        Check(rows.Count == 0, "move inside the bag: no item log row (FillItemLog case 10)");

        // A merge that keeps its source: 10 move over, AQ_SlotUpdater without a statement; the full
        // target stack is logged.
        Check(Request(13, 14, 30).SequenceEqual(Ok(13, 14, 10)), "partial merge: answer with the merged count");
        Check(LastStatement() == null, "partial merge: no statement");
        Check(player.Inventory[13]?.StockCount == 20 && player.Inventory[14]?.StockCount == 50, "partial merge: stacks");
        Check(rows.Count == 1 && rows[0].MakeQuery() ==
              $"{{CALL _ADDLOGITEM ({player.CharID},{StoragePotionRef},0,{(50 << 16) | 20}, 0,11,13,14, '','10 : Serial Change 0 -> 0', 0)}}",
              "partial merge: the full stack logged (operation 11): " + (rows.Count > 0 ? rows[0].MakeQuery() : "none"));

        // A merge that empties its source: _STRG_MERGE_ITEM (source Data 0), the source removed and logged.
        Check(Request(16, 13, 5).SequenceEqual(Ok(16, 13, 5)), "full merge: answer");
        Check(LastStatement() == "STRG {?=CALL _STRG_MERGE_ITEM (0, 900,900,0, 16,13, 0,25)}", "full merge: statement");
        Check(player.Inventory[16] == null && player.Inventory[13]?.StockCount == 25, "full merge: source removed");
        Check(rows.Count == 2 && rows[1] is { Operation: 11, Storage: 0, From: 16, To: 13 }, "full merge: the removal logged");

        // A split: _STRG_SPLIT_ITEM with the in/out parameters; the new item gets the ID64 and serial.
        Check(Request(13, 21, 5).SequenceEqual(Ok(13, 21, 5)), "split: answer");
        Check(LastStatement() == "PARAMS {CALL _STRG_SPLIT_ITEM (?, ?, 0, 900,900, 13,21, 20,5)}", "split: statement");
        Check(player.Inventory[21] is { ID64: 9001, StockCount: 5 } split && split.Record.Serial64 == 777 && player.Inventory[13]?.StockCount == 20,
              "split: new item with ID64 and serial");
        Check(rows.Count == 3 && rows[2].MakeQuery() ==
              $"{{CALL _ADDLOGITEM ({player.CharID},{StoragePotionRef},777,{(5 << 16) | 20}, 0,13,13,21, '','', 0)}}",
              "split: logged (operation 13, the new item's serial, the counts of both stacks): " + (rows.Count > 2 ? rows[2].MakeQuery() : "none"));

        // Items that do not merge swap: _STRG_SWAP_ITEM, the target slot first.
        Check(Request(14, 20, 50).SequenceEqual(Ok(14, 20, 50)), "swap: answer");
        Check(LastStatement() == "STRG {?=CALL _STRG_SWAP_ITEM (0, 900,900,0, 20,14, 0,50)}", "swap: statement");
        Check(player.Inventory[14]?.ID64 == 103 && player.Inventory[20]?.ID64 == 102, "swap: slots");
        Check(rows.Count == 3, "swap inside the bag: no item log row (FillItemLog case 14)");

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
            NoReqLevels(new RefObjItem { ID = nID, CodeName128 = codeName, TypeID = RefTypeID.Pack(0, 0, 3, t2, t3, t4), MaxStack = nMaxStack, ReqGender = 2, TwoHanded = byTwoHanded, Dur = EquipDur });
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
            NoReqLevels(new RefObjItem { ID = EquipBladeRef, CodeName128 = "ITEM_CH_BLADE_05_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 3), MaxStack = 1, ReqGender = 2, Dur = EquipDur },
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

        var rows = CaptureItemRows(services);

        // A one-handed sword into slot 6: a move, 0x3038 to the region.
        Check(Request(13, 6).SequenceEqual(Bytes((byte)1, (byte)0, (byte)13, (byte)6, (ushort)1, (byte)0)), "sword on: answer");
        Check(Statements().SequenceEqual(["STRG {?=CALL _STRG_MOVE_ITEM (0,910,910,0,13,6,30,0)}"]), "sword on: statement");
        Check(Region() is [var swordOn] && IsEquipNotice(swordOn, 6), "sword on: 0x3038");
        // Equipping is an operation-0 move: CGStorage::CheckType keeps it out of the item log.
        Check(rows.Count == 0, "sword on: no item log row");
        // FillItemLog case 10 itself (as the guild chest's moves reach it): the maximum durability
        // over the durability and the detail text.
        InventoryItem sword = player.Inventory[6]!;
        services.Log.LogStorageUpdate(new StorageUpdate { Operation = 0, Move = 0, SrcSlot = 13, Slot = 6, PC = player, PC2 = player });
        Check(rows.Count == 1 && rows[0].MakeQuery() ==
              $"{{CALL _ADDLOGITEM ({player.CharID},{StorageSwordRef},0,{(100 << 16) | 30}, 0,10,13,6, '','', 0)}}",
              "case 10: the maximum durability and Data: " + (rows.Count > 0 ? rows[0].MakeQuery() : "none"));
        rows.Clear();
        // CGItem::GetText: the name, IDs and durability; the plus after UpdateStats.
        Check(sword.GetText(services.RefData, InventoryItem.TextParts.Name | InventoryItem.TextParts.IDs | InventoryItem.TextParts.Count) ==
              $"[SN_ITEM_CH_SWORD_01_A][DBID: 201, RefID: {StorageSwordRef}] [Dur: 30/100]", "item text: name, IDs, durability");
        sword.Record.OptLevel = 3;
        sword.UpdateStats(services.RefData, 0);
        Check(sword.GetText(services.RefData, InventoryItem.TextParts.Detail) == "[Opt: +3] ", "item text: the plus");
        sword.Record.OptLevel = 0;
        sword.UpdateStats(services.RefData, 0);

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
    // Core slice (c): CGItemEquip::UpdateStats: L + (U - L) * variance / 31 + Inc * plus, the
    // durability truncated and the record's durability cut to the maximum.
    public static void ItemStats()
    {
        using DiagScope diag = new();
        ReferenceData refData = new();
        refData.AddRefObj(NoReqLevels(new RefObjItem
        {
            ID = 7100, CodeName128 = "ITEM_CH_M_HEAVY_01_BA_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 2, 1), MaxStack = 1, ReqGender = 1,
            Dur = new(50, 81, 2), PD = new(10, 41, 1.5f), MD = new(5, 5, 0),
        }));
        // Variance: index 0 (durability) 31, index 3 (PD) 15; plus 2.
        InstanceItem record = new() { ID64 = 1, RefItemID = 7100, Data = 200, OptLevel = 2, Variance = 31 | (15L << 15) };
        InventoryItem armor = InventoryItem.Create(record, refData)!;
        Check(armor.Stats is { MaxDurability: 85 } stats && Math.Abs(stats.PD - 28f) < 1e-4 && Math.Abs(stats.MD - 5f) < 1e-4,
              $"armour stats: {armor.Stats?.MaxDurability} {armor.Stats?.PD} {armor.Stats?.MD}");
        Check(record.Data == 85 && armor.MaxDurability == 85, "durability cut to the maximum");
        Check(armor.GetText(refData, InventoryItem.TextParts.Detail) == $"[M] [Opt: +2] [Var: {31 | (15L << 15)}] ", "detail text: " + armor.GetText(refData, InventoryItem.TextParts.Detail));
        Check(InventoryItem.Create(new InstanceItem { ID64 = 2, RefItemID = StoragePotionRef }, refData) is null or { Stats: null }, "no stats for other items");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join("; ", diag.Asserts));
    }
    // Core slice (c): BuildAddItem / BuildDeleteItem of AQ_StorageUpdater (the operations that add
    // or remove items come with their features; the jobs are made directly here), the new item's
    // ID64 and serial, and the rent statement of a rented item.
    public static void StorageAddDelete()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db, player, _, _, _) = StorageFixture(920, "Adder", []);
        player.Record.RemainGold = 1234;
        string? rentSql = null;
        db.ParamsResult = (sql, parameters) =>
        {
            if (sql.Contains("_Rent_Info_Manager"))
            {
                rentSql = sql;
                parameters[0].Value = 1;
                return 0;
            }
            parameters[0].Value = 9101;
            parameters[1].Value = 888;
            return 0;
        };

        // A new stack (no ID64 yet) in slot 25, as a pick would leave it: _STRG_ADD_EXPENDABLE.
        InstanceItem potionRecord = new() { RefItemID = StoragePotionRef, Data = 30, Serial64 = 0 };
        potionRecord.AttachRentInfo(new InstanceRentItemInfo
        {
            nRentType = 1, nCanDelete = 1,
            PeriodBeginTime = new DBTimestamp(2026, 12, 1, 8, 0, 0, 0), PeriodEndTime = new DBTimestamp(2026, 12, 31, 23, 59, 0, 0),
        });
        InventoryItem potion = InventoryItem.Create(potionRecord, services.RefData)!;
        Check(player.Inventory.SetItem(25, potion), "new stack in slot 25");
        StorageUpdate pick = new() { Operation = StorageOp.Pick, Slot = 25, PC = player, PC2 = player };
        StorageUpdateJob? job = StorageUpdateJob.Create(null, db, player, pick);
        Check(job != null && job.Queries.SequenceEqual([$"{{CALL _STRG_ADD_EXPENDABLE (?, ?, 6,{player.CharID}, 25,{StoragePotionRef},30)}}"]),
              "add: statement " + string.Join(" | ", job?.Queries ?? []));
        Check(job!.HasItemResult && job.Execute() && job.Result == 9101 && pick.ItemSerial == 888, "add: the ID64 and serial returned");
        Check(rentSql == $"{{?=CALL _Rent_Info_Manager (0, 9101, 1, 1, 0, '2026-12-1 8:0:0', '2026-12-31 23:59:0', '0-0-0 0:0:0', 0, 0 )}}",
              "add: the rent info with the new ID64: " + rentSql);
        Check(job.ItemResultStorage(player) is { } storage && job.SetItemDBID(storage, player) && potion.ID64 == 9101 && potion.Record.Serial64 == 888,
              "add: the item gets its ID64 and serial");

        // Equipment with magic parameters: _STRG_ADD_ITEM_MAGIC with the twelve parameters.
        InstanceItem swordRecord = new() { RefItemID = StorageSwordRef, Data = 100, OptLevel = 1, MagParamNum = 2 };
        swordRecord.SetMagParam(0, 0x1_0000_0005L);
        swordRecord.SetMagParam(1, 7);
        Check(player.Inventory.SetItem(26, InventoryItem.Create(swordRecord, services.RefData)!), "new sword in slot 26");
        StorageUpdateJob? magic = StorageUpdateJob.Create(null, db, player, new StorageUpdate { Operation = StorageOp.Pick, Slot = 26, PC = player, PC2 = player });
        Check(magic != null && magic.Queries.SequenceEqual([$"{{CALL _STRG_ADD_ITEM_MAGIC (?, ?, 6, {player.CharID},26, {StorageSwordRef},1,0,100, 2,{0x1_0000_0005L},7,0,0,0,0,0,0,0,0,0,0)}}"]),
              "add magic: statement " + string.Join(" | ", magic?.Queries ?? []));

        // An item already in the database is refused (logged with its name).
        StorageUpdateJob? again = StorageUpdateJob.Create(null, db, player, new StorageUpdate { Operation = StorageOp.Pick, Slot = 25, PC = player, PC2 = player });
        Check(again == null && diag.Logs.Any(l => l.Contains("AQ_StorageUpdater::Init() Failed - Line: 602")) &&
              diag.Logs.Any(l => l.Contains("BuildQuery_AddItem():: TargetSlot: 25, ItemName: ITEM_ETC_HP_POTION_01, stock_count: 30")),
              "add of an item with an ID64: refused");
        diag.Asserts.Clear();

        // A drop: the slot is already empty; _STRG_DEL_ITEM with the owner, slot and gold.
        player.Inventory.RemoveItem(25);
        StorageUpdateJob? drop = StorageUpdateJob.Create(null, db, player, new StorageUpdate { Operation = StorageOp.Drop, SrcSlot = 25, ItemSerial = 888, PC = player, PC2 = player });
        Check(drop != null && drop.Queries.SequenceEqual([$"{{?=CALL _STRG_DEL_ITEM (7, {player.CharID},25, 1234)}}"]),
              "delete: statement " + string.Join(" | ", drop?.Queries ?? []));
        // A slot that still holds an item is refused.
        Check(StorageUpdateJob.Create(null, db, player, new StorageUpdate { Operation = StorageOp.Drop, SrcSlot = 26, PC = player, PC2 = player }) == null &&
              diag.Logs.Any(l => l.Contains("AQ_StorageUpdater::Init() Failed - Line: 427")), "delete of an occupied slot: refused");
        Check(diag.Asserts.All(a => a.Contains("BuildDeleteItem") || a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "asserts: " + string.Join("; ", diag.Asserts));
        _ = game;
    }
}
