using System.Reflection;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 3 item mall: the purchase request 0x7034 operation 0x18 (CGShop::BuyItem and its checks),
// the package item job (AQ_StorageUpdaterForPacakageItem) and OnPackageItemBought, the stock
// request 0x7121, the stock messages 0x3167, the rent info of a bought item and the silk update.
internal static partial class GameServerTests
{
    private const int MallPotionRef = 7201, MallGroupID = 7;
    private const uint MallPackageID = 5001;
    private const string MallPackageCode = "PACKAGE_ITEM_MALL_TEST_POTION", MallGroupCode = "GROUP_MALL_TEST";

    // The statement of the package item jobs and the rows it answers.
    private sealed class FakePackageQueries : IPackageItemQueries
    {
        public readonly List<string> Statements = [];
        public Func<string, IEnumerable<PackageItemRow>> Rows = _ => [];
        public int Result;

        public int Execute(string sql, List<PackageItemRow> rows)
        {
            Statements.Add(sql);
            rows.AddRange(Rows(sql));
            return Result;
        }
    }

    private static RefObjItem MallPotion() =>
        new() { ID = MallPotionRef, CodeName128 = "ITEM_MALL_TEST_POTION", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50, Flags = RefObjFlags.CanSell, MaxContain = -1 };

    // A shop group (no NPC) with one shop, one tab and one package (100 silk each) at slot 0.
    private static RefShopGroup MallGroup(RefObjItem item, out RefPackageItem package, out RefScrapOfPackageItem scrap)
    {
        package = new RefPackageItem { ID = MallPackageID, CodeName128 = MallPackageCode, ExpandTerm = "EXPAND_TERM_ALL" };
        package.Price.SetCost(1, 100);
        scrap = new RefScrapOfPackageItem { RefItemID = (uint)item.ID, RefObjItem = item };
        package.ScrapItemList.Add(scrap);
        RefShopTab tab = new() { ID = 1, CodeName128 = "MALL_TAB_TEST" };
        tab.GoodsSlots[0] = new RefShopGoods { PackageItem = package, SlotIndex = 0 };
        RefShop shop = new() { ID = 1, CodeName128 = "MALL_SHOP_TEST" };
        shop.TabList.Add(tab);
        RefShopGroup group = new() { ID = MallGroupID, CodeName128 = MallGroupCode };
        group.ShopList.Add(shop);
        return group;
    }

    // The request 0x7034 {0x18, WORD group, BYTE shop, BYTE tab, BYTE slot, code, WORD count, INT64 price, DWORD}.
    private static List<(ushort Opcode, byte[] Payload)> MallRequest(Game game, PlayerCharacter player, CommandSource source, RecordingLink client,
                                                                   ushort wGroup, byte byTab, byte bySlot, string code, ushort wCount, ulong qwPrice = 0)
    {
        Msg msg = new(0x7034);
        msg.WriteByte(0x18).WriteUInt16(wGroup).WriteByte(0).WriteByte(byTab).WriteByte(bySlot).WriteString(code)
           .WriteUInt16(wCount).WriteUInt64(qwPrice).WriteUInt32(0);
        msg.ReadPos = Msg.HeaderSize;
        source.Push(msg);
        game.PumpCommands(player);
        var sent = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
        client.Sent.Clear();
        return sent;
    }

    public static void MallPurchase()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem potion = MallPotion();
        var (game, services, db, player, source, client, _) = StorageFixture(920, "Shopper", [], potion);
        FakePackageQueries packages = new();
        game.PackageItemQueries = packages;
        RefShopGroup refGroup = MallGroup(potion, out _, out _);
        Check(game.ShopFactory.AddGroup(refGroup) != null, "group added");
        var rows = CaptureItemRows(services);
        byte[] Error(ushort wError) => Bytes((byte)2, wError);
        byte[] Answer(List<(ushort Opcode, byte[] Payload)> sent) =>
            sent.Where(m => m.Opcode == PlayerCharacter.MsgStorageUpdate).Select(m => m.Payload).SingleOrDefault() ?? [];

        // 0x7121 for a group without stock items: {2, 2}; an unknown group too.
        Msg stockReq = new(MallCommands.MsgShopReq);
        stockReq.WriteUInt16(MallGroupID);
        stockReq.ReadPos = Msg.HeaderSize;
        source.Push(stockReq);
        game.PumpCommands(player);
        var stockAnswer = client.Sent.Select(s => ClientMsg(s.Msg)).ToList();
        client.Sent.Clear();
        Check(stockAnswer is [{ Opcode: ShopGroup.MsgStockInfo } a] && a.Payload.SequenceEqual(Error(2)), "0x7121 without stock: {2, 2}");

        // The refusals of CGShop::CheckBuy: no statement for any of them.
        player.SetSilk(1500, 0, 0, 0);
        Check(Answer(MallRequest(game, player, source, client, MallGroupID, 0, 0, "PACKAGE_ITEM_OTHER", 10)).SequenceEqual(Error(0x18AB)), "wrong code name: 0x18AB");
        Check(Answer(MallRequest(game, player, source, client, MallGroupID, 1, 0, MallPackageCode, 10)).SequenceEqual(Error(0x1806)), "tab past the tabs: 0x1806");
        Check(Answer(MallRequest(game, player, source, client, MallGroupID, 0, 1, MallPackageCode, 10)).SequenceEqual(Error(0x1809)), "empty slot: 0x1809");
        Check(Answer(MallRequest(game, player, source, client, 99, 0, 0, MallPackageCode, 10)).SequenceEqual(Error(2)), "unknown group: 2");
        Check(diag.Logs.Any(l => l.Contains("SilkShop was not registered. You can't buy any cash item. shopGroup_id(99), shopIndex_InGroup(0)")), "unknown group: logged");
        player.SetSilk(999, 0, 0, 0);
        Check(Answer(MallRequest(game, player, source, client, MallGroupID, 0, 0, MallPackageCode, 10)).SequenceEqual(Error(0x1880)), "too little silk: 0x1880");
        player.SetSilk(1500, 0, 0, 0);
        byte[] pointAnswer = Answer(MallRequest(game, player, source, client, MallGroupID, 0, 0, MallPackageCode, 10, 5));
        Check(pointAnswer.SequenceEqual(Error(2)), "point silk the player does not have: 2, got " + Convert.ToHexString(pointAnswer));
        Check(packages.Statements.Count == 0 && player.Inventory[13] == null, "refusals: no statement, no item");

        // A purchase: 10 potions for 1000 silk. The database answers the item's serial and ID64
        // and the remaining silk; 0x3153 goes before the answer 0xB034.
        player.SetSilk(1500, 0, 0, 0);
        packages.Rows = _ =>
        [
            new PackageItemRow(24, 13, 4444, 8888, MallPotionRef, 0, 1),
            new PackageItemRow(24, 0, 500, 2, 0, 1, 0),
        ];
        var sent = MallRequest(game, player, source, client, MallGroupID, 0, 0, MallPackageCode, 10);
        Check(packages.Statements is [var stmt] &&
              stmt == $"{{CALL _STRG_ADD_PACKAGEITEM (24,{player.CharID},19,{MallPackageID},10,{player.Record.RemainGold},1000,0,0,0,'{player.NickName}')}}",
              "purchase: statement " + string.Join("; ", packages.Statements));
        Check(sent.Count == 2 && sent[0].Opcode == PlayerCharacter.MsgSilk && sent[0].Payload.SequenceEqual(Bytes(500u, 0u, 0u)),
              "purchase: 0x3153 with the remaining silk first");
        Check(Answer(sent).SequenceEqual(Bytes((byte)1, (byte)0x18, (ushort)MallGroupID, (byte)0, (byte)0, (byte)0, (byte)1, (byte)13, (ushort)10, 0u)),
              "purchase: answer " + Convert.ToHexString(Answer(sent)));
        Check(player.Inventory[13] is { ID64: 8888, StockCount: 10 } bought && bought.Record.Serial64 == 4444 && !player.AsyncQueryPending,
              "purchase: the item with its ID64 and serial");
        Check(player.GetSilk(0) == 500, "purchase: silk");
        Check(rows.Count == 1 && rows[0].MakeQuery() ==
              $"{{CALL _ADDLOGITEM ({player.CharID},{MallPotionRef},4444,10, 0,35,0,13, '','500/0,0', 0)}}",
              "purchase: item log (operation 35, the silk left, the count): " + string.Join("; ", rows.Select(r => r.MakeQuery())));
        rows.Clear();

        // The shard's silk update (OnShardMsg_AA00): 0x3154 {reason, type, offset}, then 0x3153.
        Msg silk = new(0xAA00);
        silk.WriteUInt32(player.JID).WriteUInt32(800).WriteUInt32(300).WriteByte(0).WriteByte(1);
        silk.ReadPos = Msg.HeaderSize;
        game.OnShardSilkUpdate(silk);
        var silkSent = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
        client.Sent.Clear();
        Check(silkSent.Count == 2 && silkSent[0].Opcode == PlayerCharacter.MsgSilkUpdate && silkSent[0].Payload.SequenceEqual(Bytes((byte)1, (byte)0, 300u)) &&
              silkSent[1].Opcode == PlayerCharacter.MsgSilk && silkSent[1].Payload.SequenceEqual(Bytes(800u, 0u, 0u)) && player.GetSilk(0) == 800,
              "silk update: 0x3154 then 0x3153");

        // A rejected purchase (0x80010002) logs; OnPackageItemBought fails, which logs the player
        // out (CGObjPC::OnQuerySucceeded) without an answer.
        packages.Statements.Clear();
        packages.Rows = _ => [new PackageItemRow(24, 0x80010002, 0, 0, 0, 2, 0)];
        player.SetSilk(1500, 0, 0, 0);
        sent = MallRequest(game, player, source, client, MallGroupID, 0, 0, MallPackageCode, 10);
        Check(packages.Statements.Count == 1 && diag.Logs.Any(l => l.Contains("Package purchase failed 0x80010002")) &&
              diag.Logs.Any(l => l.Contains("AQ succeeded but AsyncQueryCompleted() error occurred [AQType: 18]")), "rejected: logged");
        Check(sent.All(m => m.Opcode != PlayerCharacter.MsgStorageUpdate), "rejected: no answer");
        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));
        _ = db;

        // A statement that fails (a negative result) fails the job: logged, no answer (another player).
        var (game2, _, _, player2, source2, client2, _) = StorageFixture(922, "Shopper2", [], MallPotion());
        FakePackageQueries failing = new() { Result = -1 };
        game2.PackageItemQueries = failing;
        game2.ShopFactory.AddGroup(MallGroup(MallPotion(), out _, out _));
        player2.SetSilk(1500, 0, 0, 0);
        sent = MallRequest(game2, player2, source2, client2, MallGroupID, 0, 0, MallPackageCode, 1);
        Check(failing.Statements.Count == 1 && diag.Logs.Any(l => l.Contains("_STRG_ADD_PACKAGEITEM Failed (2940)")), "failed statement: logged");
        Check(sent.All(m => m.Opcode != PlayerCharacter.MsgStorageUpdate), "failed statement: no answer");
    }


    // The stock of a package (the stock request, the stock statement, the shard manager's 0x3167
    // both ways, the out-of-stock result) and the rent info of a bought item.
    public static void MallStockAndRent()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem potion = MallPotion();
        var (game, services, db, player, source, client, _) = StorageFixture(921, "Stocker", [], potion);
        FakePackageQueries packages = new();
        game.PackageItemQueries = packages;
        RefShopGroup refGroup = MallGroup(potion, out RefPackageItem package, out RefScrapOfPackageItem scrap);

        // The group is found by its code name (CReferenceData::FindShopGroup).
        var index = (CountryCodeIndex<RefShopGroup>)typeof(ReferenceData)
            .GetField("_shopGroupsByCodeName", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(services.RefData)!;
        index.Add(0, MallGroupCode, refGroup);
        // A rent row with a period that ends ahead, named by the scrap item's Param1 Desc.
        DateTime now = new(2026, 12, 25, 10, 0, 0);
        game.LocalNow = () => now;
        RefRentItem rent = new() { CodeName = "RENT_TEST", RefItemID = MallPotionRef, Flags = 1, B04 = 1,
                                   Ts0C = DBTimestamp.FromDateTime(now), Ts1C = DBTimestamp.FromDateTime(now.AddDays(7)) };
        ((Dictionary<string, RefRentItem>)typeof(ReferenceData)
            .GetField("_rentItems", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(services.RefData)!).Add(rent.CodeName, rent);
        scrap.Params[0].Desc = rent.CodeName;

        InstanceShopItemStockQuantity stock = new() { RefShopGroupCodeName = MallGroupCode, RefPackageItemCodeName = MallPackageCode, StockQuantity = 3 };
        db.Rows = (slot, _) => slot == ShardTableSlot.ShopItemStockQuantity ? [stock] : [];
        List<ushort> toShardManager = [];
        List<byte[]> shardPayloads = [];
        game.ShardManagerSender = msg =>
        {
            toShardManager.Add(msg.Opcode);
            shardPayloads.Add(Payload(msg));
            return true;
        };
        game.ShopFactory.Context.CreateRentRecord = () => new InstanceRentItemInfo();
        ShopGroup? group = game.ShopFactory.AddGroup(refGroup);
        Check(group != null && group.StockQuantityItems.ContainsKey(MallPackageID), "stock item of the group");
        Check(db.Statements.Contains($"ShopItemStockQuantity WHERE RefShopGroupCodeName='{MallGroupCode}' AND RefPackageItemCodeName='{MallPackageCode}' AND Service = 1"),
              "stock statement: " + string.Join("; ", db.Statements));
        db.Statements.Clear();
        byte[] Error(ushort wError) => Bytes((byte)2, wError);
        byte[] Answer(List<(ushort Opcode, byte[] Payload)> sent) =>
            sent.Where(m => m.Opcode == PlayerCharacter.MsgStorageUpdate).Select(m => m.Payload).SingleOrDefault() ?? [];

        // 0x7121: {1, WORD group, BYTE count, {DWORD package, WORD quantity}}.
        Msg stockReq = new(MallCommands.MsgShopReq);
        stockReq.WriteUInt16(MallGroupID);
        stockReq.ReadPos = Msg.HeaderSize;
        source.Push(stockReq);
        game.PumpCommands(player);
        var stockAnswer = client.Sent.Select(s => ClientMsg(s.Msg)).ToList();
        client.Sent.Clear();
        Check(stockAnswer is [{ Opcode: ShopGroup.MsgStockInfo } a] && a.Payload.SequenceEqual(Bytes((byte)1, (ushort)MallGroupID, (byte)1, MallPackageID, (ushort)3)),
              "0x7121: the stock");

        // Another game server sold one (0x3167 from the shard manager).
        Msg sold = new(Shop.MsgStockSold);
        sold.WriteUInt16(MallGroupID).WriteUInt32(MallPackageID).WriteByte(1);
        sold.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(sold);
        Check(stock.StockQuantity == 2, "0x3167 from the shard manager: the stock less one");

        // A purchase of the stock package with a rent row: the statement with the stock group, the
        // stock information and 0x3167 to the shard manager, the rent statement, the rent tail.
        player.SetSilk(1500, 0, 0, 0);
        db.ParamsResult = (_, parameters) =>
        {
            parameters[0].Value = 0;
            return 0;
        };
        packages.Rows = _ =>
        [
            new PackageItemRow(24, 13, 5555, 9999, MallPotionRef, 0, 1),
            new PackageItemRow(24, 0, 500, 2, 0, 1, 0),
        ];
        var sent = MallRequest(game, player, source, client, MallGroupID, 0, 0, MallPackageCode, 10);
        Check(packages.Statements is [var stmt] &&
              stmt == $"{{CALL _STRG_ADD_PACKAGEITEM_WITH_STOCKQUANTITY (24,{player.CharID},19,{MallGroupID},{MallPackageID},10,{player.Record.RemainGold},1000,0,0,0,'{player.NickName}')}}",
              "stock purchase: statement " + string.Join("; ", packages.Statements));
        Check(stock.StockQuantity == 1, "stock purchase: the stock less one");
        Check(toShardManager.SequenceEqual([Shop.MsgStockSold]) && shardPayloads[0].SequenceEqual(Bytes((ushort)MallGroupID, MallPackageID, (byte)1)),
              "stock purchase: 0x3167 to the shard manager");
        Check(sent.Count == 3 && sent[0].Opcode == ShopGroup.MsgStockInfo && sent[0].Payload.SequenceEqual(Bytes((byte)1, (ushort)MallGroupID, (byte)1, MallPackageID, (ushort)1)),
              "stock purchase: the stock information first: " + string.Join(", ", sent.Select(m => m.Opcode.ToString("X4"))));
        Check(db.Statements.Any(s => s == "PARAMS {?=CALL _Rent_Info_Manager (0, 9999, 1, 1, 0, '2026-12-25 10:0:0', '2027-1-1 10:0:0', '2000-1-1 0:0:0', 0, 0 )}"),
              "stock purchase: the rent statement: " + string.Join("; ", db.Statements));
        InventoryItem? item = player.Inventory[13];
        Check(item?.Record.RentItemInfo is { nRentType: 1, nCanDelete: 1 } info && info.nItemDBID == 9999, "stock purchase: the rent info");
        byte[] answer = Answer(sent);
        Check(answer.Length > 12 && answer.AsSpan(0, 12).SequenceEqual(Bytes((byte)1, (byte)0x18, (ushort)MallGroupID, (byte)0, (byte)0, (byte)0, (byte)1, (byte)13, (ushort)10, (byte)1)),
              "stock purchase: the answer with the rent tail: " + Convert.ToHexString(answer));

        // Out of stock in the database (6351): the stock is 0, the item goes, {2, 6351}.
        player.Inventory.RemoveItem(13);
        player.SetSilk(1500, 0, 0, 0);
        packages.Statements.Clear();
        packages.Rows = _ =>
        [
            new PackageItemRow(24, 13, 6666, 7777, MallPotionRef, 0, 1),
            new PackageItemRow(24, (uint)PackageItemJob.ResultOutOfStock, 0, 0, 0, 2, 0),
        ];
        sent = MallRequest(game, player, source, client, MallGroupID, 0, 0, MallPackageCode, 10);
        Check(Answer(sent).SequenceEqual(Error((ushort)PackageItemJob.ResultOutOfStock)), "out of stock: {2, 6351}, got " + string.Join(", ", sent.Select(m => m.Opcode.ToString("X4") + ":" + Convert.ToHexString(m.Payload))) + " " + string.Join("; ", diag.Logs.TakeLast(3)));
        Check(stock.StockQuantity == 0 && player.Inventory[13] == null, "out of stock: stock 0, no item");

        // Now the stock is empty: 0x18CF before any statement.
        packages.Statements.Clear();
        Check(Answer(MallRequest(game, player, source, client, MallGroupID, 0, 0, MallPackageCode, 10)).SequenceEqual(Error(0x18CF)), "empty stock: 0x18CF");
        Check(packages.Statements.Count == 0, "empty stock: no statement");
        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));
    }
}
