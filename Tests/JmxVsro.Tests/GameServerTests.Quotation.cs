using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// Phase 3: the quotation of the trade goods (0x74D4 → 0xB4D4).
internal static partial class GameServerTests
{
    public static void ItemQuotation()
    {
        uint dwTick = 0;
        var (game, services, db, _, _) = TradeGame(() => dwTick);
        game.QuotationJobPoster = job =>
        {
            Check(game.FindPlayerByJID(601)?.AsyncQueryPending == true, "quotation: the player is busy while posted");
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };
        services.RefData.FindRefObj(TradePotionRef)!.Price = 1000;
        services.RefData.FindRefObj(TradeSwordRef)!.Price = 0;
        db.Rows = (slot, text) => slot == ShardTableSlot.Quot
            ? [
                // 1.5 - (150 - 100) / 10 / 100 = 1.45 → 145.
                new InstanceQuot { ID = 1, Service = 1, AssocNPC = 77, RefItemID = TradePotionRef, BaseQuot = 1.5f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 100, FluctuateAmount = 10, CurStockAmount = 150 },
                // 1.95 + 0.1 above the upper bound: 2.0, but the price is 0 → 0.
                new InstanceQuot { ID = 2, Service = 1, AssocNPC = 77, RefItemID = TradeSwordRef, BaseQuot = 1.95f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 100, FluctuateAmount = 10, CurStockAmount = 0 },
              ]
            : [];

        TradePlayer pc = TradeEnter(game, services, 601, "Trader", 1000f, 0);
        TradeSend(game, pc, QuotationCommands.QuotationReq, BitConverter.GetBytes(77u));
        Check(db.Statements.Contains("Quot WHERE AssocNPC=77 and Service <> 0"), "quotation: the select of the NPC");
        byte[] answer = Only(TradeClient(pc), ItemQuotationJob.MsgAnswer, "quotation");
        Check(answer.Length == 2 + 2 * 6, "quotation: two entries");
        Check(BitConverter.ToUInt16(answer, 0) == 2, "quotation: the count");
        Check(BitConverter.ToInt32(answer, 2) == TradePotionRef && BitConverter.ToUInt16(answer, 6) == 145, "quotation: 145 percent");
        Check(BitConverter.ToInt32(answer, 8) == TradeSwordRef && BitConverter.ToUInt16(answer, 12) == 0, "quotation: a price of 0 gives 0");
        Check(!pc.Pc.AsyncQueryPending, "quotation: the player is free again");

        // The upper bound clamp, through a real price.
        InstanceQuot high = new() { BaseQuot = 1.95f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 100, FluctuateAmount = 10, CurStockAmount = 0 };
        Check(ItemQuotationJob.CalcPercent(high, 1000) == 200, "quotation: clamped to the upper bound");
        InstanceQuot low = new() { BaseQuot = 0.6f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 0, FluctuateAmount = 10, CurStockAmount = 500 };
        Check(ItemQuotationJob.CalcPercent(low, 1000) == 50, "quotation: clamped to the lower bound");

        // A failed select: the empty answer and the player is disconnected.
        db.Succeeds = s => s != ShardTableSlot.Quot;
        TradeSend(game, pc, QuotationCommands.QuotationReq, BitConverter.GetBytes(77u));
        byte[] failed = Only(TradeClient(pc), ItemQuotationJob.MsgAnswer, "quotation failed");
        Check(failed.Length == 2 && BitConverter.ToUInt16(failed, 0) == 0, "quotation failed: no entries");
        Check(pc.Pc.LifeState == 3, "quotation failed: the player is disconnected");
    }
}
