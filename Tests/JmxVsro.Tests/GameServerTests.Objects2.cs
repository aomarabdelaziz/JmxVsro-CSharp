using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Instances;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The objects leftovers before quest core (b): the special trade quotations (CGObjNPCNPC), the
// association reputations (0xBCDC, 0x74DF, 0x74E0), the Roc top requests, the summon delay and
// the special trade quest names.
internal static partial class GameServerTests
{
    // The quotation math and the reputation blocks (no game).
    public static void ObjectsQuotationAndReputation()
    {
        // 1.5 - (150 - 100) / 10 * 0.01 = 1.45 of 1000: 1450; the bounds 1100 and -400.
        InstanceQuot record = new() { ID = 1, Service = 1, AssocNPC = 77, RefItemID = 7101, BaseQuot = 1.5f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 100, FluctuateAmount = 10, CurStockAmount = 150 };
        NpcItemQuotation? quot = NpcNpcObject.CreateQuotation(record, 1000);
        Check(quot != null, "quotation: made");
        Check(quot!.UpperStock == 1100 && quot.LowerStock == -400, $"quotation: the bounds ({quot.LowerStock} .. {quot.UpperStock})");
        Check(quot.BasePrice == 1000 && quot.Price == 1450, $"quotation: the price 1450 (got {quot.Price})");
        // The stock falls by one step: 1.46.
        record.CurStockAmount = 140;
        Check(NpcNpcObject.UpdateQuotationPrice(quot) && quot.Price == 1460, $"quotation: 1460 (got {quot.Price})");
        Check(!NpcNpcObject.UpdateQuotationPrice(quot), "quotation: no change");
        // Clamped to the upper bound: 2.0.
        record.CurStockAmount = -1000;
        NpcNpcObject.UpdateQuotationPrice(quot);
        Check(quot.Price == 2000, $"quotation: clamped to 2.0 (got {quot.Price})");
        // A reference price of 0 makes the base price 1; no fluctuation makes no quotation.
        InstanceQuot free = new() { RefItemID = 7102, BaseQuot = 1f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 100, FluctuateAmount = 10, CurStockAmount = 100 };
        Check(NpcNpcObject.CreateQuotation(free, 0) is { BasePrice: 1, Price: 1 }, "quotation: base price 1");
        Check(NpcNpcObject.CreateQuotation(new InstanceQuot { BaseQuot = 1f, Quot_UB = 2f, FluctuateAmount = 0 }, 100) == null, "quotation: no fluctuation");

        // The reputations of 0xBCDC: two blocks of nine BYTEs and two DWORDs.
        AssociationReputations reps = new();
        AssociationReputation got = default;
        Check(reps.GetReputation(0, ref got) && got.Dw0C == 0 && got.Dw10 == 0, "reputation: zeroed");
        Check(!reps.GetReputation(2, ref got), "reputation: index 2");
        Msg state = new(AssociationReputations.MsgState);
        state.WriteByte(0);
        for (int n = 0; n < 2; ++n)
        {
            for (byte i = 0; i < 9; ++i)
                state.WriteByte((byte)(n * 10 + i));
            state.WriteUInt32((uint)(100 + n)).WriteUInt32((uint)(200 + n));
        }
        state.ReadPos = Msg.HeaderSize;
        reps.OnShardMsg(state);
        AssociationReputation second = default;
        Check(reps.GetReputation(1, ref second) && second.B0 == 10 && second.B8 == 18 && second.Dw0C == 101 && second.Dw10 == 201, "reputation: the second block");
        Msg written = new(0x1234);
        second.Write(written);
        byte[] bytes = written.PayloadSpan.ToArray();
        Check(bytes.Length == 17 && bytes[0] == 10 && bytes[8] == 18 && BitConverter.ToUInt32(bytes, 9) == 101 && BitConverter.ToUInt32(bytes, 13) == 201, "reputation: WriteReputation");
        Check(!reps.SetReputation(second, 2) && reps.SetReputation(second, 0x100), "reputation: the index is a BYTE");
        Check(reps.GetReputation(0, ref got) && got.Dw0C == 101, "reputation: index 0x100 is 0");
        // A failed check changes nothing.
        Msg failed = new(AssociationReputations.MsgState);
        failed.WriteByte(1);
        failed.ReadPos = Msg.HeaderSize;
        reps.OnShardMsg(failed);
        Check(reps.GetReputation(1, ref got) && got.Dw10 == 201, "reputation: a failed check");
        Check(MonsterObject.WorldTimerClass == 7 && MonsterObject.WorldTimerMs == 300000, "world timer: the constants");
    }

    // A town NPC's quotations (0x30E0, the stock tick), the association requests, the Roc top
    // requests, the summon delay and the special trade quest names, in the trade game.
    public static void ObjectsTownNpcAndAssociation()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        uint dwTick = 0;
        var (game, services, _, _, _) = TradeGame(() => dwTick);
        List<OverlapJobLocalProbe> posted = [];
        game.TimedJobPoster = job => { posted.Add(new OverlapJobLocalProbe(job)); return true; };
        List<Msg> shard = [];
        game.ShardManagerSender = msg => { shard.Add(msg); return true; };
        TradePlayer pc = TradeEnter(game, services, 611, "Assoc", 1000f, 0);

        // The special trade NPC and its quest name.
        services.RefData.AddRefObj(new RefObjChar { ID = 7611, CodeName128 = "NPC_TK_SPECIAL", TypeID = RefTypeID.Pack(0, 1, 1, 2, 2, 0), Lvl = 1, MaxHP = 100 });
        NpcObject? spawned = game.SpawnObject(1, 1, (RefObjChar)services.RefData.FindRefObj(7611)!, null, new RefTactics { TacticsID = 9611, Dw04 = 7611 }, pc.Pc.Place, 0f, 0);
        Check(spawned is NpcNpcObject, "special trade NPC: a town NPC");
        NpcNpcObject npc = (NpcNpcObject)spawned!;
        Check(npc.GetSpecialTradeQuestName() == "QNO_TRADE_TK_SPECIAL_1", "special trade NPC: the quest name");

        // Two quotations: 0x30E0 in RefItemID order, then the 10 minute stock tick saves both rows.
        InstanceQuot b = new() { ID = 2, Service = 1, AssocNPC = 7611, RefItemID = 7102, BaseQuot = 1f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 100, FluctuateAmount = 10, CurStockAmount = 100 };
        InstanceQuot a = new() { ID = 1, Service = 1, AssocNPC = 7611, RefItemID = 7101, BaseQuot = 1.5f, Quot_LB = 0.5f, Quot_UB = 2f, BaseStockAmount = 100, FluctuateAmount = 10, CurStockAmount = 150 };
        Check(npc.AddQuotationForTest(b, 500) && npc.AddQuotationForTest(a, 1000) && npc.HasQuotations, "quotations: added");
        Msg all = new(NpcNpcObject.MsgQuotation);
        npc.WriteQuotations(all, null);
        byte[] body = all.PayloadSpan.ToArray();
        Check(body.Length == 17 && body[0] == 2 && BitConverter.ToUInt32(body, 1) == 7101 && BitConverter.ToUInt32(body, 5) == 1450
              && BitConverter.ToUInt32(body, 9) == 7102 && BitConverter.ToUInt32(body, 13) == 500, "quotations: 0x30E0 of all");
        Msg one = new(NpcNpcObject.MsgQuotation);
        npc.WriteQuotations(one, npc.FindQuotation(7102));
        body = one.PayloadSpan.ToArray();
        Check(body.Length == 9 && body[0] == 1 && BitConverter.ToUInt32(body, 1) == 7102, "quotations: 0x30E0 of one");
        BSLib.DB.DBTable quotTable = SaveTable(InstanceQuot.Table);
        a.Owner = quotTable;
        b.Owner = quotTable;
        a.ClearDirty(2);
        b.ClearDirty(2);
        npc.UpdateQuotationStock(game);
        Check(a.CurStockAmount == 140 && npc.FindQuotation(7101)!.Price == 1460, "quotation stock: 150 → 140, 1460");
        Check(b.CurStockAmount == 90, "quotation stock: 100 → 90");
        Check(posted.Count == 2, $"quotation stock: two rows saved (got {posted.Count})");
        b.CurStockAmount = 5;
        npc.UpdateQuotationStock(game);
        Check(b.CurStockAmount == 0, "quotation stock: not below 0");

        // 0x74E0: the DWORDs of both reputations; 0x74DF: no job (3), then the low level (4).
        Msg state = new(AssociationReputations.MsgState);
        state.WriteByte(0);
        for (int n = 0; n < 2; ++n)
        {
            for (byte i = 0; i < 9; ++i)
                state.WriteByte(i);
            state.WriteUInt32((uint)(10 + n)).WriteUInt32((uint)(20 + n));
        }
        state.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(state);
        TradeSend(game, pc, AssociationCommands.MsgAssociationReputationRequest);
        byte[] rep = Only(TradeClient(pc), AssociationCommands.MsgAssociationReputationAck, "reputation");
        Check(rep.Length == 16 && BitConverter.ToUInt32(rep, 0) == 10 && BitConverter.ToUInt32(rep, 4) == 20
              && BitConverter.ToUInt32(rep, 8) == 11 && BitConverter.ToUInt32(rep, 12) == 21, "reputation: 0xB4E0");
        pc.Pc.InitTrijob(new InstanceCharTrijob { JobType = 0 }, null);
        TradeSend(game, pc, AssociationCommands.MsgAssociationInfoRequest, 1);
        byte[] info = Only(TradeClient(pc), AssociationCommands.MsgAssociationInfoAck, "association info");
        Check(info.Length == 2 && info[0] == 1 && info[1] == 3, "association info: no job");
        pc.Pc.Trijob!.JobType = 1;
        pc.Pc.Record.MaxLevel = 104;
        TradeSend(game, pc, AssociationCommands.MsgAssociationInfoRequest, 1);
        info = Only(TradeClient(pc), AssociationCommands.MsgAssociationInfoAck, "association info");
        Check(info.Length == 2 && info[0] == 1 && info[1] == 4, "association info: below level 105");
        pc.Pc.Record.MaxLevel = 105;
        TradeSend(game, pc, AssociationCommands.MsgAssociationInfoRequest, 1);
        info = Only(TradeClient(pc), AssociationCommands.MsgAssociationInfoAck, "association info");
        Check(info.Length == 1 + 2 * 17 && info[0] == 0 && BitConverter.ToUInt32(info, 10) == 10 && BitConverter.ToUInt32(info, 31) == 21, "association info: both blocks");
        // Kind 0 at an NPC that is not an association NPC: 2.
        byte[] atNpc = [0, .. BitConverter.GetBytes(npc.GameID)];
        TradeSend(game, pc, AssociationCommands.MsgAssociationInfoRequest, atNpc);
        info = Only(TradeClient(pc), AssociationCommands.MsgAssociationInfoAck, "association info");
        Check(info.Length == 2 && info[0] == 1 && info[1] == 2, "association info: not an association NPC");

        // The Roc top requests to the shard manager.
        shard.Clear();
        Check(RocTopManager.RequestCloseLayer(game, 1, 1) == 1 && shard.Count == 1 && shard[0].Opcode == RocTopManager.MsgCloseLayer, "Roc top: the close request");
        byte[] close = shard[0].PayloadSpan.ToArray();
        Check(close.Length == 5 && close[0] == 2 && BitConverter.ToUInt16(close, 1) == 1 && BitConverter.ToUInt16(close, 3) == 1, "Roc top: {2, world, layer}");
        Check(RocTopManager.RequestCloseLayer(game, 1, 77) == 6 && shard.Count == 1, "Roc top: no such layer");
        RocTopManager.SendNotice(game, RocTopManager.NoticeAppear);
        Msg notice = shard[1];
        notice.ReadPos = Msg.HeaderSize;
        Check(notice.Opcode == Game.MsgShardNotice && notice.ReadUInt16() == 0x300C && notice.ReadUInt16() == 0x0C16 && notice.ReadString() == RocTopManager.NoticeAppear, "Roc top: the notice");
        Check(game.Worlds.RocTop.SetWorldKey(GameWorldManager.MakeKey(9, 3)) == GameWorldManager.MakeKey(9, 3), "Roc top: the key set");
        Check(game.Worlds.RocTop.WorldID == 9 && game.Worlds.RocTop.LayerID == 3, "Roc top: the world key");

        // The summon delay: 60 s, refused while it runs, counted down by the 1 s tick.
        Check(pc.Pc.StartSummonDelay() && pc.Pc.SummonDelaySeconds == 60 && !pc.Pc.StartSummonDelay(), "summon delay: started");
        dwTick += 1000;
        pc.Pc.Update(1f, dwTick, game);
        Check(pc.Pc.SummonDelaySeconds == 59, $"summon delay: one second (got {pc.Pc.SummonDelaySeconds})");

        // The COS owner of a player is none.
        Check(CosObject.OwnerOf(pc.Pc) == null, "COS owner: a player has none");
    }

    // A posted timed job (only counted).
    private sealed record OverlapJobLocalProbe(object Job);
}
