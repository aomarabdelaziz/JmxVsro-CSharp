using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Trade;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 3: the exchange between two players (0x7081 .. 0x7084, the storage operations 4 / 5 /
// 0x0D, the wait-response answer 0x7080) and the stalls (0x70B1 .. 0x70B5, 0x70BA).
internal static partial class GameServerTests
{
    private const int TradePotionRef = 7101, TradeSwordRef = 7102;

    // One player of a trade test: the player, its command source and client link.
    private sealed record TradePlayer(PlayerCharacter Pc, CommandSource Source, RecordingLink Client);

    // A game on the local map with two tradable reference items; the shard queries answer from
    // memory, the exchange jobs run at once, the item log rows are kept.
    private static (Game Game, GameServices Services, FakeShardQueries Db, RecordingLink Blocks, List<GameServer.Logging.ItemLogEntry> Rows)
        TradeGame(Func<uint> tick)
    {
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, LocalMapRefData());
        RefObjItem potion = new() { ID = TradePotionRef, CodeName128 = "ITEM_ETC_HP_POTION_01", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50 };
        potion.Flags = RefObjFlags.CanTrade;
        RefObjItem sword = NoReqLevels(new RefObjItem { ID = TradeSwordRef, CodeName128 = "ITEM_CH_SWORD_01_A", ObjName128 = "SN_ITEM_CH_SWORD_01_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 2), MaxStack = 1, ReqGender = 2, Dur = EquipDur });
        sword.Flags = RefObjFlags.CanTrade;
        services.RefData.AddRefObj(potion);
        services.RefData.AddRefObj(sword);
        FakeShardQueries db = new();
        services.Queries = db;
        Game game = new(services, tick) { SelfServerIndex = 1 };
        game.ExchangeJobPoster = job =>
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        return (game, services, db, blocks, CaptureItemRows(services));
    }

    // A player in the trade game with its gold and inventory items (ID64, RefItemID, Data, slot).
    private static TradePlayer TradeEnter(Game game, GameServices services, uint dwJID, string name, float fX, long nGold,
                                          params (long ID64, int Ref, int Data, byte Slot)[] items)
    {
        var (player, source, client) = EnterLocalPlayer(game, dwJID, name, fX);
        game.IndexPlayerJID(player);
        game.IndexObject(player);
        player.Record.CurLevel = 1;
        player.Record.RemainGold = nGold;
        List<InstanceItem> records = [.. items.Select(i => new InstanceItem { ID64 = i.ID64, RefItemID = i.Ref, Data = i.Data })];
        StorageOwner owner = new(name, dwJID, true, player.TypeID);
        Check(player.Inventory.Load(45, 45, records, [.. items.Select(i => i.Slot)], null, null, services.RefData, owner), "inventory " + name);
        Check(player.AvatarInventory.Load(PlayerCharacter.AvatarSlots, PlayerCharacter.AvatarSlots, [], null, null, null, services.RefData, owner), "avatar inventory " + name);
        player.Record.ClearDirty(3);
        client.Sent.Clear();
        return new TradePlayer(player, source, client);
    }

    // A request of the player, pumped at once.
    private static void TradeSend(Game game, TradePlayer who, ushort wOpcode, params byte[] payload)
    {
        Msg msg = new(wOpcode);
        msg.WriteBytes(payload);
        msg.ReadPos = Msg.HeaderSize;
        who.Source.Push(msg);
        game.PumpCommands(who.Pc);
    }

    // The client messages of the player since the last call.
    private static List<(ushort Opcode, byte[] Payload)> TradeClient(TradePlayer who)
    {
        var list = who.Client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
        who.Client.Sent.Clear();
        return list;
    }

    // The multicasts (0x220A) of the map since the last call.
    private static List<(ushort Opcode, byte[] Payload, uint[] Clients)> TradeBlocks(RecordingLink blocks)
    {
        var list = blocks.Sent.Select(s => Multi(s.Msg)).ToList();
        blocks.Sent.Clear();
        return list;
    }

    // The payload of the only message of the opcode in the list.
    private static byte[] Only(List<(ushort Opcode, byte[] Payload)> list, ushort wOpcode, string what)
    {
        var found = list.Where(m => m.Opcode == wOpcode).ToList();
        Check(found.Count == 1, $"{what}: one 0x{wOpcode:X4} (got {string.Join(",", list.Select(m => m.Opcode.ToString("X4")))})");
        return found[0].Payload;
    }

    // The item (mode 1) as the server writes it.
    private static byte[] ItemBytes(InventoryItem item)
    {
        JmxVsro.ServerCommon.Util.ByteStream stream = new(0x1000);
        item.Write(stream, 1);
        return stream.Data.ToArray();
    }

    private static byte[] Id(PlayerCharacter pc) => BitConverter.GetBytes(pc.GameID);

    // The invitation of a to b and b's yes: an established trade.
    private static void OpenTrade(Game game, TradePlayer a, TradePlayer b)
    {
        TradeSend(game, a, 0x7081, Id(b.Pc));
        TradeSend(game, b, 0x7080, 1, 1);
        Check(a.Pc.StallState == 2 && b.Pc.StallState == 2 && a.Pc.TradeID != 0 && a.Pc.TradeID == b.Pc.TradeID, "trade established");
        TradeClient(a);
        TradeClient(b);
    }

    public static void PlayerExchange()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db, _, rows) = TradeGame(() => 1000);
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 1000, (101, TradePotionRef, 30, 13), (102, TradeSwordRef, 0, 14));
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1005f, 5000, (201, TradePotionRef, 5, 13));

        // The invitation: the target gets the question 0x3080 {1, requester}; both are in state 1.
        TradeSend(game, a, 0x7081, Id(b.Pc));
        Check(Only(TradeClient(b), 0x3080, "invitation").SequenceEqual(Concat(Bytes((byte)1), Id(a.Pc))), "0x3080 {1, Alice}");
        Check(TradeClient(a).Count == 0, "no answer to the requester yet");
        Check(a.Pc.StallState == 1 && b.Pc.StallState == 1 && a.Pc.TradeID == 1 && b.Pc.TradeID == 1, "state 1, trade 1");
        Check(game.Transactions.Count == 1 && game.Trades.Count == 1, "one transaction, one trade");
        Check(rows.Select(r => r.Operation).SequenceEqual(new byte[] { 50, 51 }) && rows[0].Description == "Bob" && rows[1].Description == "Alice", "rows 50 / 51 with the partner's name");
        Check(a.Pc.Inventory[13]!.ItemLock == 1, "SetTradeID protects the inventory");
        rows.Clear();

        // The yes (0x7080 {1, 1}): 0xB081 {1, Bob} to Alice, 0x3085 {Alice} to Bob, state 2.
        TradeSend(game, b, 0x7080, 1, 1);
        Check(Only(TradeClient(a), 0xB081, "established").SequenceEqual(Concat(Bytes((byte)1), Id(b.Pc))), "0xB081 {1, Bob}");
        Check(Only(TradeClient(b), 0x3085, "established").SequenceEqual(Id(a.Pc)), "0x3085 {Alice}");
        Check(a.Pc.StallState == 2 && b.Pc.StallState == 2 && game.Transactions.Count == 0, "state 2, transaction done");
        Check(rows.Count == 2 && rows.All(r => r.Operation == 52), "rows 52");
        rows.Clear();

        // Operation 4: the potion (slot 13) as index 0: 0x308C to Alice only, then 0xB034 {1, 4, 13, 0}.
        TradeSend(game, a, 0x7034, 4, 13);
        var aMsgs = TradeClient(a);
        Check(Only(aMsgs, 0x308C, "add").SequenceEqual(Concat(Id(a.Pc), Bytes((byte)1, (byte)13, (byte)0), ItemBytes(a.Pc.Inventory[13]!))), "0x308C {Alice, 1, slot 13, index 0, item}");
        Check(Only(aMsgs, 0xB034, "add").SequenceEqual(Bytes((byte)1, (byte)4, (byte)13, (byte)0)), "0xB034 {1, 4, 13, 0}");
        Check(TradeClient(b).Count == 0, "mode 1 goes to the side's own player");
        Check(rows.Single() is { Operation: 54, From: 13, To: 0, RefItemID: (uint)TradePotionRef, Data: 30 }, "row 54");
        rows.Clear();

        // The sword as index 1, then out again (operation 5 {index 1}).
        TradeSend(game, a, 0x7034, 4, 14);
        Check(Only(TradeClient(a), 0xB034, "add sword").SequenceEqual(Bytes((byte)1, (byte)4, (byte)14, (byte)1)), "sword: index 1");
        TradeSend(game, a, 0x7034, 5, 1);
        Check(Only(TradeClient(a), 0xB034, "remove").SequenceEqual(Bytes((byte)1, (byte)5, (byte)1)), "0xB034 {1, 5, 1}");
        Check(rows.Last() is { Operation: 55, From: 14, To: 1, RefItemID: (uint)TradeSwordRef }, "row 55");
        // The same item twice: 0x182D (the trade stays).
        TradeSend(game, a, 0x7034, 4, 13);
        Check(Only(TradeClient(a), 0xB034, "twice").SequenceEqual(Bytes((byte)2, (ushort)0x182D)), "the same item again: 0x182D");
        rows.Clear();

        // Operation 0x0D: Bob offers 300 gold (row 56); more than he has is 0x180F.
        TradeSend(game, b, 0x7034, Concat(Bytes((byte)0x0D), BitConverter.GetBytes(300L)));
        Check(Only(TradeClient(b), 0xB034, "gold").SequenceEqual(Concat(Bytes((byte)1, (byte)0x0D), BitConverter.GetBytes(300L))), "0xB034 {1, 0x0D, 300}");
        Check(rows.Single() is { Operation: 56, Gold: 300, Description: "5000" }, "row 56 with the remaining gold");
        rows.Clear();
        TradeSend(game, b, 0x7034, Concat(Bytes((byte)0x0D), BitConverter.GetBytes(6000L)));
        Check(Only(TradeClient(b), 0xB034, "too much gold").SequenceEqual(Bytes((byte)2, (ushort)0x180F)), "more gold than he has: 0x180F");

        // Alice confirms: both get her items (0x308C mode 0, the slot only for her), Bob 0x3089 {2,
        // 0} and 0x3086; Alice 0xB082 {1}. Exchange before both confirmed is the wrong step.
        TradeSend(game, a, 0x7082);
        aMsgs = TradeClient(a);
        var bMsgs = TradeClient(b);
        byte[] potionBytes = ItemBytes(a.Pc.Inventory[13]!);
        Check(Only(aMsgs, 0x308C, "confirm").SequenceEqual(Concat(Id(a.Pc), Bytes((byte)1, (byte)13, (byte)0), potionBytes)), "0x308C to Alice with the slot");
        Check(Only(bMsgs, 0x308C, "confirm").SequenceEqual(Concat(Id(a.Pc), Bytes((byte)1, (byte)0), potionBytes)), "0x308C to Bob without the slot");
        Check(Only(bMsgs, 0x3089, "confirm").SequenceEqual(Concat(Bytes((byte)2), BitConverter.GetBytes(0L))), "0x3089 {2, 0}");
        Check(bMsgs.Any(m => m.Opcode == 0x3086) && Only(aMsgs, 0xB082, "confirm").SequenceEqual(Bytes((byte)1)), "0x3086 to Bob, 0xB082 {1}");
        TradeSend(game, b, 0x7082);
        Check(Only(TradeClient(a), 0x3089, "bob confirms").SequenceEqual(Concat(Bytes((byte)2), BitConverter.GetBytes(300L))), "0x3089 {2, 300} to Alice");
        Check(game.Trades.Get(1)!.Step == 3, "both confirmed: step 3");
        TradeClient(b);

        // The exchange: Alice agrees ({1}, nothing runs), Bob agrees: the job moves the potion to
        // Bob's first empty slot (14) and writes both golds; both get 0x3087, Bob 0xB083 {1}.
        db.Statements.Clear();
        TradeSend(game, a, 0x7083);
        Check(Only(TradeClient(a), 0xB083, "alice agrees").SequenceEqual(Bytes((byte)1)) && db.Statements.Count == 0, "first agree: {1}");
        TradeSend(game, b, 0x7083);
        Check(db.Statements.SequenceEqual([
            "STRG {?=CALL _STRG_MOVEITEM_NEW (38, 0, 900, 901, 13, 14, 0, 30, 0)}",
            "EXEC UPDATE _Char SET RemainGold = 1300 WHERE CharID = 900",
            "EXEC UPDATE _Char SET RemainGold = 4700 WHERE CharID = 901",
        ]), "exchange statements: " + string.Join(" | ", db.Statements));
        aMsgs = TradeClient(a);
        bMsgs = TradeClient(b);
        Check(aMsgs.Any(m => m.Opcode == 0x3087) && bMsgs.Any(m => m.Opcode == 0x3087), "0x3087 to both");
        Check(Only(bMsgs, 0xB083, "bob agrees").SequenceEqual(Bytes((byte)1)), "0xB083 {1} to Bob");
        Check(Only(aMsgs, 0x304E, "gold").SequenceEqual(Concat(Bytes((byte)1), BitConverter.GetBytes(1300L), Bytes((byte)0))), "0x304E {1, 1300, 0}");
        Check(b.Pc.Inventory[14]?.ID64 == 101 && a.Pc.Inventory[13] == null && b.Pc.Inventory[14]!.ItemLock == 0, "the potion moved, unlocked");
        Check(a.Pc.Record.RemainGold == 1300 && b.Pc.Record.RemainGold == 4700, "the gold moved");
        Check(a.Pc.StallState == 0 && b.Pc.StallState == 0 && a.Pc.TradeID == 0 && b.Pc.TradeID == 0 && game.Trades.Count == 0, "trade gone");
        Check(!a.Pc.AsyncQueryPending && !b.Pc.AsyncQueryPending, "the job let both go");
        byte[] ops = [.. rows.Select(r => r.Operation)];
        Check(ops.SequenceEqual(new byte[] { 57, 58, 59, 60, 53, 53 }), "rows 57, 58, 59, 60, 53, 53: " + string.Join(",", ops));
        Check(rows[0] is { From: 13, To: 14, RefItemID: (uint)TradePotionRef, Data: 30 } && rows[2] is { Gold: -300 } && rows[4] is { Data: 1 }, "row values");
        Check(!diag.Asserts.Any(t => !t.StartsWith("PC_TRIJOB_BLOCK", StringComparison.Ordinal)), "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void ExchangeCancelPaths()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        var (game, services, _, _, rows) = TradeGame(() => dwTick);
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 1000);
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1005f, 1000);
        TradePlayer far = TradeEnter(game, services, 902, "Far", 1500f, 1000);

        // Refusals of the request: the player itself (3), too far (4), the quest block (0x185F).
        TradeSend(game, a, 0x7081, Id(a.Pc));
        Check(Only(TradeClient(a), 0xB081, "self").SequenceEqual(Bytes((byte)2, (ushort)3)), "self: {2, 3}");
        TradeSend(game, a, 0x7081, Id(far.Pc));
        Check(Only(TradeClient(a), 0xB081, "far").SequenceEqual(Bytes((byte)2, (ushort)4)), "500 away: {2, 4}");
        a.Pc.QuestBlocks = PlayerCharacter.QuestBlockTrade;
        TradeSend(game, a, 0x7081, Id(b.Pc));
        Check(Only(TradeClient(a), 0xB081, "blocked").SequenceEqual(Bytes((byte)2, (ushort)0x185F)), "quest block: 0x185F");
        a.Pc.QuestBlocks = 0;

        // Declined (0x7080 {1, 0}): both get 0x3088 {0x1828}, rows 53 reasons 7 / 8.
        TradeSend(game, a, 0x7081, Id(b.Pc));
        TradeClient(b);
        rows.Clear();
        TradeSend(game, b, 0x7080, 1, 0);
        Check(Only(TradeClient(a), 0x3088, "declined").SequenceEqual(Bytes((ushort)0x1828)) && Only(TradeClient(b), 0x3088, "declined").SequenceEqual(Bytes((ushort)0x1828)), "declined: 0x3088 {0x1828}");
        Check(rows.Select(r => r.Dw64).SequenceEqual([7, 8]) && a.Pc.StallState == 0 && b.Pc.TradeID == 0 && a.Pc.Inventory.HasOwner, "rows 53 (7, 8), states cleared");

        // The failure answer (0x7080 {2, error}) closes the trade with the error.
        TradeSend(game, a, 0x7081, Id(b.Pc));
        TradeClient(b);
        TradeSend(game, b, 0x7080, Concat(Bytes((byte)2), Bytes((ushort)0x1828)));
        Check(Only(TradeClient(a), 0x3088, "refused").SequenceEqual(Bytes((ushort)0x1828)) && game.Trades.Count == 0, "refusal answer closes the trade");

        // No answer within 30 s: the timer closes it (0x1826).
        TradeSend(game, a, 0x7081, Id(b.Pc));
        TradeClient(b);
        dwTick += 31000;
        game.Transactions.Update();
        Check(Only(TradeClient(a), 0x3088, "timeout").SequenceEqual(Bytes((ushort)0x1826)) && game.Transactions.Count == 0 && game.Trades.Count == 0, "timeout: 0x1826");
        TradeClient(b);

        // The cancel request: {1} to the canceller, 0x3088 {0x182C} to both; without a trade 0x181B.
        OpenTrade(game, a, b);
        TradeSend(game, a, 0x7084);
        var aMsgs = TradeClient(a);
        Check(Only(aMsgs, 0xB084, "cancel").SequenceEqual(Bytes((byte)1)) && Only(aMsgs, 0x3088, "cancel").SequenceEqual(Bytes((ushort)0x182C)), "cancel: {1}, 0x3088 {0x182C}");
        Check(Only(TradeClient(b), 0x3088, "cancel").SequenceEqual(Bytes((ushort)0x182C)) && b.Pc.StallState == 0, "the other side too");
        TradeSend(game, a, 0x7084);
        Check(Only(TradeClient(a), 0xB084, "no trade").SequenceEqual(Bytes((byte)2, (ushort)0x181B)), "no trade: {2, 0x181B}");

        // A confirm without a trade ends nothing but answers 0x181B.
        TradeSend(game, a, 0x7082);
        Check(Only(TradeClient(a), 0xB082, "no trade").SequenceEqual(Bytes((byte)2, (ushort)0x181B)), "confirm without a trade: 0x181B");

        // An exchange of nothing: both agree, 0x1823 closes the trade for the one who agreed last.
        OpenTrade(game, a, b);
        TradeSend(game, a, 0x7082);
        TradeSend(game, b, 0x7082);
        TradeSend(game, a, 0x7083);
        TradeClient(a);
        TradeClient(b);
        TradeSend(game, b, 0x7083);
        var bMsgs = TradeClient(b);
        Check(Only(bMsgs, 0xB083, "empty").SequenceEqual(Bytes((byte)2, (ushort)0x1823)) && Only(bMsgs, 0x3088, "empty").SequenceEqual(Bytes((ushort)0x1823)), "empty exchange: 0x1823 closes it");
        TradeClient(a);

        // A player who leaves the world closes his trade (0x182B for the other side).
        OpenTrade(game, a, b);
        game.DisconnectPlayer(a.Pc, 4);
        Check(Only(TradeClient(b), 0x3088, "left").SequenceEqual(Bytes((ushort)0x182B)) && b.Pc.StallState == 0 && b.Pc.TradeID == 0 && game.Trades.Count == 0, "disconnect: 0x182B");
        Check(!diag.Asserts.Any(t => !t.StartsWith("PC_TRIJOB_BLOCK", StringComparison.Ordinal)), "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void PlayerStall()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db, blocks, rows) = TradeGame(() => 1000);
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 1000, (101, TradePotionRef, 30, 13), (102, TradeSwordRef, 0, 14));
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1005f, 100000);
        blocks.Sent.Clear();

        // Open: 0xB0B1 {1}, 0x30B8 {Alice, title, 0} around her, state 4, row 70.
        TradeSend(game, a, 0x70B1, Str("Shop"));
        Check(Only(TradeClient(a), 0xB0B1, "open").SequenceEqual(Bytes((byte)1)), "0xB0B1 {1}");
        var around = TradeBlocks(blocks);
        Check(around.Single() is { Opcode: 0x30B8 } opened && opened.Payload.SequenceEqual(Concat(Id(a.Pc), Str("Shop"), Bytes(0u))), "0x30B8 {Alice, Shop, 0}");
        Check(a.Pc.IsFMarketOwner && a.Pc.StallState == 4 && game.Stalls.Count == 1, "Alice owns a stall");
        Check(rows.Single() is { Operation: 70 }, "row 70");
        rows.Clear();
        // A second open in the owner state does not reach the handler (the message filter of state byte 6).
        TradeSend(game, a, 0x70B1, Str("Shop"));
        Check(TradeClient(a).Count == 0 && game.Stalls.Count == 1, "a second open is dropped");

        // Change 2: the potion (slot 13, 30 for 500) into slot 0; the answer goes to the participants.
        TradeSend(game, a, 0x70BA, Concat(Bytes((byte)2, (byte)0, (byte)13, (ushort)30), BitConverter.GetBytes(500L), Bytes(1u, (ushort)0)));
        byte[] potionBytes = ItemBytes(a.Pc.Inventory[13]!);
        byte[] slots = Concat(Bytes((byte)0), potionBytes, Bytes((byte)13, (ushort)30), BitConverter.GetBytes(500L), Bytes((byte)0xFF));
        var change = TradeBlocks(blocks).Single();
        Check(change.Opcode == 0xB0BA && change.Payload.SequenceEqual(Concat(Bytes((byte)1, (byte)2, (ushort)0), slots)) && change.Clients.Length == 1, "0xB0BA {1, 2, 0, slots} to the owner");
        Check(rows.Single() is { Operation: 72, From: 13, To: 0, Gold: 500, Description: "30", RefItemID: (uint)TradePotionRef }, "row 72");
        rows.Clear();
        // A wrong count is 0x3C07 to the owner alone.
        TradeSend(game, a, 0x70BA, Concat(Bytes((byte)2, (byte)1, (byte)14, (ushort)2), BitConverter.GetBytes(500L), Bytes(1u, (ushort)0)));
        Check(Only(TradeClient(a), 0xB0BA, "count").SequenceEqual(Bytes((byte)2, (ushort)0x3C07)) && TradeBlocks(blocks).Count == 0, "wrong count: 0x3C07");

        // Change 5: the stall opens; then an item change is 0x3C2B.
        TradeSend(game, a, 0x70BA, Bytes((byte)5, (byte)1, (ushort)0));
        Check(TradeBlocks(blocks).Single().Payload.SequenceEqual(Bytes((byte)1, (byte)5, (byte)1, (ushort)0)), "0xB0BA {1, 5, 1, 0}");
        TradeSend(game, a, 0x70BA, Concat(Bytes((byte)2, (byte)1, (byte)14, (ushort)1), BitConverter.GetBytes(500L), Bytes(1u, (ushort)0)));
        Check(Only(TradeClient(a), 0xB0BA, "open").SequenceEqual(Bytes((byte)2, (ushort)0x3C2B)), "changing an open stall: 0x3C2B");

        // Bob enters: Alice gets 0x30B7 {2, Bob}, Bob {1, Alice, message, 1, 0, slots, 0 visitors}.
        TradeSend(game, b, 0x70B3, Id(a.Pc));
        Check(Only(TradeClient(a), 0x30B7, "enter").SequenceEqual(Concat(Bytes((byte)2), Id(b.Pc))), "0x30B7 {2, Bob}");
        Check(Only(TradeClient(b), 0xB0B3, "enter").SequenceEqual(Concat(Bytes((byte)1), Id(a.Pc), Str(""), Bytes((byte)1, (byte)0), slots, Bytes((byte)0))), "0xB0B3 {1, stall data}");
        Check(b.Pc.StallState == 2 && b.Pc.Stall == a.Pc.Stall, "Bob visits");

        // The stall chat goes to the participants: 0x3026 {9, Bob, hi}.
        TradeSend(game, b, 0x7025, Concat(Bytes((byte)9, (byte)3), Str("hi")));
        var chat = TradeBlocks(blocks).Single();
        Check(chat.Opcode == 0x3026 && chat.Payload.SequenceEqual(Concat(Bytes((byte)9), Str("Bob"), Str("hi"))) && chat.Clients.Length == 2, "stall chat to both");
        TradeClient(b);

        // Bob buys slot 0: the job writes his gold, moves the potion to his slot 13 and writes
        // Alice's gold; Bob gets 0xB0B4 {1, 0}, the participants 0x30B7 {3, 0, Bob, no slots}.
        db.Statements.Clear();
        TradeSend(game, b, 0x70B4, 0);
        Check(db.Statements.SequenceEqual([
            "EXEC UPDATE _Char SET RemainGold = 99500 WHERE CharID = 901",
            "STRG {?=CALL _STRG_MOVEITEM_NEW (38, 0, 900, 901, 13, 13, 0, 30, 0)}",
            "EXEC UPDATE _Char SET RemainGold = 1500 WHERE CharID = 900",
        ]), "sale statements: " + string.Join(" | ", db.Statements));
        Check(Only(TradeClient(b), 0xB0B4, "buy").SequenceEqual(Bytes((byte)1, (byte)0)), "0xB0B4 {1, 0}");
        var sold = TradeBlocks(blocks).Single();
        Check(sold.Opcode == 0x30B7 && sold.Payload.SequenceEqual(Concat(Bytes((byte)3, (byte)0), Str("Bob"), Bytes((byte)0xFF))) && sold.Clients.Length == 2, "0x30B7 {3, 0, Bob, slots}");
        Check(b.Pc.Inventory[13]?.ID64 == 101 && a.Pc.Inventory[13] == null && a.Pc.Record.RemainGold == 1500 && b.Pc.Record.RemainGold == 99500, "item and gold moved");
        Check(!a.Pc.AsyncQueryPending && !b.Pc.AsyncQueryPending && a.Pc.Stall!.Trade.Step == 0, "the sale is done");
        Check(rows.Select(r => r.Operation).SequenceEqual(new byte[] { 0x4B, 0x4D }), "rows 0x4B / 0x4D");
        Check(rows[0] is { From: 13, To: 0, Gold: 500, Description: "1500,Bob" } && rows[1] is { From: 0, To: 13, Gold: 500, Description: "99500,Alice,30" }, "sale row texts: " + rows[0].Description + " / " + rows[1].Description);
        rows.Clear();
        // An empty slot is 0x3C10.
        TradeSend(game, b, 0x70B4, 0);
        Check(Only(TradeClient(b), 0xB0B4, "empty").SequenceEqual(Bytes((byte)2, (ushort)0x3C10)), "an empty slot: 0x3C10");

        // Bob leaves: 0x30B7 {1, Bob} to Alice, {1} to Bob; leaving again disconnects (0x3C0F).
        TradeSend(game, b, 0x70B5);
        Check(Only(TradeClient(a), 0x30B7, "leave").SequenceEqual(Concat(Bytes((byte)1), Id(b.Pc))), "0x30B7 {1, Bob}");
        Check(Only(TradeClient(b), 0xB0B5, "leave").SequenceEqual(Bytes((byte)1)) && b.Pc.StallState == 0 && b.Pc.Stall == null, "Bob left");

        // The owner closes: 0x30B9 {Alice, 0x3C17} around her, {1}, row 71 (kind 1).
        TradeSend(game, a, 0x70B2);
        Check(TradeBlocks(blocks).Single() is { Opcode: 0x30B9 } closed && closed.Payload.SequenceEqual(Concat(Id(a.Pc), Bytes((ushort)0x3C17))), "0x30B9 {Alice, 0x3C17}");
        Check(Only(TradeClient(a), 0xB0B2, "close").SequenceEqual(Bytes((byte)1)) && !a.Pc.IsFMarketOwner && a.Pc.StallState == 0 && game.Stalls.Count == 0, "closed");
        Check(rows.Single() is { Operation: 71, Data: 1 }, "row 71 kind 1");
        TradeSend(game, a, 0x70B2);
        Check(Only(TradeClient(a), 0xB0B2, "not owner").SequenceEqual(Bytes((byte)2, (ushort)0x3C2A)), "closing without a stall: 0x3C2A");

        // An owner who leaves the world closes the stall (0x3C15) and the visitor is out of it.
        TradeSend(game, a, 0x70B1, Str("Again"));
        TradeSend(game, b, 0x70B3, Id(a.Pc));
        TradeClient(a);
        TradeClient(b);
        blocks.Sent.Clear();
        game.DisconnectPlayer(a.Pc, 4);
        Check(TradeBlocks(blocks).Any(m => m.Opcode == 0x30B9 && m.Payload.SequenceEqual(Concat(Id(a.Pc), Bytes((ushort)0x3C15)))), "0x30B9 {Alice, 0x3C15}");
        Check(b.Pc.Stall == null && b.Pc.StallState == 0 && game.Stalls.Count == 0, "the visitor is out");
        Check(!diag.Asserts.Any(t => !t.StartsWith("PC_TRIJOB_BLOCK", StringComparison.Ordinal)), "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
