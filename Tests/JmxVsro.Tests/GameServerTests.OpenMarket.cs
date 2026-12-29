using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Trade.OpenMarket;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// Phase 3: the open market (0x7506 .. 0x750C, 0x750E, the shard manager's 0x3510).
internal static partial class GameServerTests
{
    // A trade game whose open market jobs run at once, with the messages to the shard manager kept.
    private static (Game Game, GameServices Services, FakeShardQueries Db, List<ItemLogEntry> Rows, List<Msg> ToShard)
        OpenMarketGame()
    {
        uint dwTick = 0;
        var (game, services, db, _, rows) = TradeGame(() => dwTick);
        game.OpenMarketJobPoster = job =>
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };
        List<Msg> toShard = [];
        game.ShardManagerSender = msg =>
        {
            toShard.Add(msg);
            return true;
        };
        DateTime now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Local);
        game.LocalNow = () => now;
        return (game, services, db, rows, toShard);
    }

    private static byte[] OmPayload(Action<Msg> write)
    {
        Msg msg = new(0);
        write(msg);
        return msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();
    }

    private static bool IsError(byte[] payload, ushort wError) =>
        payload.Length == 3 && payload[0] == 2 && BitConverter.ToUInt16(payload, 1) == wError;

    public static void OpenMarketPutonAndReceipt()
    {
        var (game, services, db, rows, _) = OpenMarketGame();
        TradePlayer seller = TradeEnter(game, services, 501, "Seller", 1000f, 10_000_000, (800, TradePotionRef, 5, 13));
        game.IndexPlayerCharID(seller.Pc);

        // Outside the open market mode: 0x7009.
        byte[] request = OmPayload(m => m.WriteByte(1).WriteByte(13).WriteInt32(5).WriteInt32(TradePotionRef).WriteInt32(7).WriteUInt64(2_000_000));
        TradeSend(game, seller, OpenMarketOpcodes.PutonReq, request);
        Check(IsError(Only(TradeClient(seller), OpenMarketOpcodes.PutonAck, "puton outside"), OpenMarketError.NotInMode), "puton outside the mode: 0x7009");

        Check(game.StartOpenMarketSearch(seller.Pc) == 1 && seller.Pc.StallState == OpenMarketOpcodes.StateSearch, "the open market mode");
        TradeClient(seller);

        // The insert procedure returns 0 and the PersnalID 55.
        db.ParamsResult = (sql, p) =>
        {
            p[0].Value = 0;
            if (p.Count > 1)
                p[1].Value = 55;
            return 0;
        };
        TradeSend(game, seller, OpenMarketOpcodes.PutonReq, request);
        byte[] ack = Only(TradeClient(seller), OpenMarketOpcodes.PutonAck, "puton");
        // Set fee: 1 % of the price (tier 1), the sell fee 3 %.
        byte[] expected = OmPayload(m =>
        {
            m.WriteByte(1).WriteByte(1).WriteByte(13).WriteByte(0).WriteInt32(55).WriteInt32(TradePotionRef)
             .WriteUInt64(20_000).WriteUInt64(60_000);
        });
        Check(ack.AsSpan(0, expected.Length).SequenceEqual(expected) && ack.Length == expected.Length + 4, "puton answer");
        int nEnd = BitConverter.ToInt32(ack, expected.Length);
        Check(nEnd == InstanceRecordUtil.MkTime32(2026, 12, 28, 12, 0, 0), "puton end time: now + 3 days");
        Check(seller.Pc.Inventory[13] == null, "the item left the inventory");
        Check(seller.Pc.Record.RemainGold == 9_980_000, "the set fee was paid");
        Check(db.Statements.Any(s => s.StartsWith("PARAMS {?=CALL _OpenMarket_Insert(501,?,", StringComparison.Ordinal)
                                     && s.Contains("13,0,7101,7,0,800,", StringComparison.Ordinal)
                                     && s.Contains(",'2026-12-25 12:0:0','2026-12-28 12:0:0',2000000,20000,60000,0)}", StringComparison.Ordinal)),
              "insert statement");
        Check(db.Statements.Contains("EXEC UPDATE _Char SET RemainGold = 9980000 WHERE CharID = " + seller.Pc.CharID), "gold statement");
        Check(rows.Any(r => r.Operation == 0xA3 && r.Data == 55 && r.From == 13 && r.Description == "2026-12-25 12:0:0(+0 Day),5 ea"), "item log 0xA3");
        Check(seller.Pc.OpenMarket.Goods.Count == 1 && seller.Pc.OpenMarket.Goods[0].PersnalID == 55, "the agent keeps the goods");
        Check(seller.Pc.State[PlayerStateByte.AsyncQuery] == 0, "the player is free again");

        // The shard manager tells the goods was sold: status 1, 0x350D.
        int nSoldEnd = InstanceRecordUtil.MkTime32(2027, 1, 22, 12, 0, 0);
        Msg notice = new(OpenMarketOpcodes.SoldItemNotice);
        notice.WriteUInt32(seller.Pc.JID).WriteByte(1).WriteInt32(55).WriteUInt32(0).WriteByte(1).WriteInt32(nSoldEnd);
        notice.ReadPos = Msg.HeaderSize;
        game.OnOpenMarketSoldItemNotice(notice);
        byte[] changed = Only(TradeClient(seller), OpenMarketOpcodes.GoodsChanged, "sold notice");
        Check(changed.SequenceEqual(OmPayload(m => m.WriteByte(1).WriteInt32(55).WriteInt32(TradePotionRef).WriteByte(1).WriteInt32(nSoldEnd))), "0x350D");
        Check(seller.Pc.OpenMarket.Goods[0].Status == OpenMarketStatus.Sold, "sold status");

        // The money: price + deposit - sell fee.
        TradeSend(game, seller, OpenMarketOpcodes.ReceiptReq, OmPayload(m => m.WriteByte(1).WriteInt32(55)));
        byte[] receipt = Only(TradeClient(seller), OpenMarketOpcodes.ReceiptAck, "receipt");
        Check(receipt.SequenceEqual(OmPayload(m => m.WriteByte(1).WriteByte(1).WriteInt32(55))), "receipt answer");
        Check(seller.Pc.Record.RemainGold == 9_980_000 + 2_000_000 + 20_000 - 60_000, "the money was received");
        Check(db.Statements.Contains("PARAMS {?=CALL _OpenMarket_Receipt(501,55,255)}"), "receipt statement");
        Check(db.Statements.Contains("EXEC UPDATE _Char SET RemainGold = 11940000 WHERE CharID = " + seller.Pc.CharID), "receipt gold statement");
        Check(rows.Any(r => r.Operation == 0xA7 && r.Gold == 1_960_000 && r.Description == "2000000,20000,60000"), "item log 0xA7");
        Check(seller.Pc.OpenMarket.Goods.Count == 0, "the received goods left the agent");

        // The end of the search: state 0, {1}.
        TradeSend(game, seller, OpenMarketOpcodes.SearchEndReq);
        Check(Only(TradeClient(seller), OpenMarketOpcodes.SearchEndAck, "search end").SequenceEqual(new byte[] { 1 }) && seller.Pc.StallState == 0, "search end");
    }

    public static void OpenMarketSearchAndPurchase()
    {
        var (game, services, db, rows, toShard) = OpenMarketGame();
        TradePlayer buyer = TradeEnter(game, services, 601, "Buyer", 1000f, 5_000_000);
        game.IndexPlayerCharID(buyer.Pc);
        game.StartOpenMarketSearch(buyer.Pc);
        TradeClient(buyer);

        InstanceOpenMarket Offer(int nPersnalID, long nPrice) => new()
        {
            JID = 777, PersnalID = nPersnalID, CharName16 = "Seller", Status = 0, RefItemID = TradeSwordRef, TidGroupID = 9,
            ItemClass = 1, ItemID = 900 + nPersnalID, SellCnt = 1, Price = nPrice, Deposit = 10_000, UseCash = 0, Serial64 = 4242,
            RegDate = new DBTimestamp(2026, 12, 24, 0, 0, 0, 0), EndDate = new DBTimestamp(2026, 12, 27, 0, 0, 0, 0),
        };
        db.Rows = (slot, text) => slot switch
        {
            ShardTableSlot.OpenMarket => [Offer(1, 1_000_000), Offer(2, 9_000_000)],
            ShardTableSlot.Item => [new InstanceItem { ID64 = 901, RefItemID = TradeSwordRef, Data = 100, Serial64 = 4242 }],
            _ => [],
        };

        // A search on page 1 is refused; on page 0 it lists the goods.
        TradeSend(game, buyer, OpenMarketOpcodes.SearchReq, OmPayload(m => m.WriteByte(1).WriteByte(1).WriteInt32(9).WriteByte(0).WriteString("")));
        Check(IsError(Only(TradeClient(buyer), OpenMarketOpcodes.SearchAck, "page 1"), OpenMarketError.BadSearch), "search on page 1: 0x701B");
        TradeSend(game, buyer, OpenMarketOpcodes.SearchReq, OmPayload(m => m.WriteByte(1).WriteByte(0).WriteInt32(9).WriteByte(0).WriteString("")));
        byte[] page = Only(TradeClient(buyer), OpenMarketOpcodes.SearchAck, "search");
        Check(page[0] == 1 && page[1] == 2 && page[2] == 1, "search: two goods, one page");
        Check(db.Statements.Any(s => s.Contains("WHERE TidGroupID=9 AND Status=0 AND (0 > DATEDIFF(minute, enddate, '2026-12-25 12:0:0'))", StringComparison.Ordinal)), "search statement");
        Check(game.OpenMarket.Contexts[buyer.Pc.CharID].Goods.Count == 2, "the search results");

        // Too expensive: 0x700D.
        TradeSend(game, buyer, OpenMarketOpcodes.PurchaseReq, OmPayload(m => m.WriteString("Seller").WriteInt32(2).WriteUInt32(0)));
        Check(IsError(Only(TradeClient(buyer), OpenMarketOpcodes.PurchaseAck, "expensive"), OpenMarketError.NotEnoughGold), "purchase without gold: 0x700D");

        // A purchase the procedure refuses as sold (-1): status 1 and 0x701A.
        db.ParamsResult = (sql, p) =>
        {
            p[0].Value = -1;
            return 0;
        };
        TradeSend(game, buyer, OpenMarketOpcodes.PurchaseReq, OmPayload(m => m.WriteString("Seller").WriteInt32(1).WriteUInt32(0)));
        Check(IsError(Only(TradeClient(buyer), OpenMarketOpcodes.PurchaseAck, "refused"), OpenMarketError.NotOnSale), "purchase refused: 0x701A");
        Check(game.OpenMarket.FindContextGoods(buyer.Pc.CharID, "Seller", 1)!.Status == OpenMarketStatus.Sold, "refused goods status 1");
        Check(buyer.Pc.Record.RemainGold == 5_000_000 && buyer.Pc.Inventory[13] == null, "nothing was paid or given");

        // A purchase: the item in the first bag slot, the price paid, the seller told.
        game.OpenMarket.FindContextGoods(buyer.Pc.CharID, "Seller", 1)!.Status = OpenMarketStatus.OnSale;
        db.ParamsResult = (sql, p) =>
        {
            p[0].Value = 1;
            p[1].Value = 77;
            return 0;
        };
        TradeSend(game, buyer, OpenMarketOpcodes.PurchaseReq, OmPayload(m => m.WriteString("Seller").WriteInt32(1).WriteUInt32(0)));
        var client = TradeClient(buyer);
        byte[] bought = Only(client, OpenMarketOpcodes.PurchaseAck, "purchase");
        Check(buyer.Pc.Inventory[13] is { ID64: 901 } item && bought.AsSpan(0, 6).SequenceEqual(OmPayload(m => m.WriteByte(1).WriteInt32(1).WriteByte(13)))
              && bought.AsSpan(6).SequenceEqual(ItemBytes(buyer.Pc.Inventory[13]!)), "purchase answer and item");
        Check(buyer.Pc.Record.RemainGold == 4_000_000, "the price was paid");
        Check(client.Any(m => m.Opcode == 0x304E), "the gold update");
        Check(db.Statements.Any(s => s.StartsWith("PARAMS {?=CALL _OpenMarket_Purchase(" + buyer.Pc.CharID + ",777,?,13,1,1,901,1,'2027-1-22 12:0:0')}", StringComparison.Ordinal)), "purchase statement");
        Check(db.Statements.Contains("EXEC UPDATE _Char SET RemainGold = 4000000 WHERE CharID = " + buyer.Pc.CharID), "purchase gold statement");
        Check(toShard.Count == 1 && toShard[0].Opcode == OpenMarketOpcodes.SoldItemNotice, "the sold notice to the shard manager");
        Check(rows.Any(r => r.Operation == 0xA6 && r.To == 13) && rows.Any(r => r.Operation == 0xA5 && r.CharID == 77 && r.Description == "2026-12-24 0:0:0,Buyer"), "item logs 0xA6 / 0xA5");
        Check(game.OpenMarket.FindContextGoods(buyer.Pc.CharID, "Seller", 1) == null, "the bought goods left the search results");
    }

    public static void OpenMarketFeesAndExpiry()
    {
        var (game, services, _, _, _) = OpenMarketGame();
        OpenMarketManager market = game.OpenMarket;
        Check(OpenMarketManager.GetPriceTier(0) == -1 && OpenMarketManager.GetPriceTier(999_999) == 0
              && OpenMarketManager.GetPriceTier(1_000_000) == 1 && OpenMarketManager.GetPriceTier(100_000_000) == 3, "price tiers");
        Check(market.CalcSetFee(999_999) == 0 && market.CalcSetFee(5_000_000) == 50_000 && market.CalcSetFee(0) == -1, "set fees");
        int[] rates = [0, 1, 1, 1];
        OpenMarketManager.ParseFeeRates("0, 2,4", rates);
        Check(rates.SequenceEqual(new[] { 0, 2, 4, 1 }), "fee rates from the configuration");

        TradePlayer pc = TradeEnter(game, services, 701, "Ticket", 1000f, 0);
        game.IndexPlayerCharID(pc.Pc);
        Check(market.CalcSellFee(pc.Pc, 5_000_000) == 150_000 && pc.Pc.OpenMarket.CalcFreeSlots(pc.Pc) == 10, "no ticket: 3 %, 10 slots");
        Check(pc.Pc.TimedJobMgr.Init(game, pc.Pc, new List<InstanceTimedJob> { new() { Category = PlayerCharacter.TimedJobOpenMarketTicket, JobID = 3333, Data1 = 10, Data2 = 2 * 86400, Data3 = 1 } }), "ticket job");
        Check(market.CalcSellFee(pc.Pc, 5_000_000) == 50_000 && pc.Pc.GetOpenMarketTicketDays() == 2, "the ticket's sell fee and days");

        // CheckExpired: a goods on sale over its end gets 28 more days and status 2; a sold one over its end goes.
        OpenMarketAgent agent = pc.Pc.OpenMarket;
        agent.Goods.Add(new OpenMarketGoods { PersnalID = 1, Status = OpenMarketStatus.OnSale, EndDate = new DBTimestamp(2026, 12, 20, 0, 0, 0, 0) });
        agent.Goods.Add(new OpenMarketGoods { PersnalID = 2, Status = OpenMarketStatus.Sold, EndDate = new DBTimestamp(2026, 12, 20, 0, 0, 0, 0) });
        agent.Goods.Add(new OpenMarketGoods { PersnalID = 3, Status = OpenMarketStatus.OnSale, EndDate = new DBTimestamp(2026, 12, 30, 0, 0, 0, 0) });
        List<OpenMarketGoods> changed = [];
        agent.CheckExpired(changed, game.LocalNow());
        Check(changed.Count == 2 && changed[0].Status == OpenMarketStatus.Expired && changed[0].EndDate == new DBTimestamp(2027, 1, 17, 0, 0, 0, 0)
              && changed[1].Status == OpenMarketStatus.None, "expiry");
        Check(agent.Goods.Count == 2 && agent.FindGoods(2) == null, "the gone goods left the agent");
    }
}
