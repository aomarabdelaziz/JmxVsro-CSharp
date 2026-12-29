using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Alchemy;
using JmxVsro.GameServer.Items.Gacha;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// Phase 3 items: the repair 0x703E / 0x703F, the gacha 0x7118 / 0x7119, the buy back 0x7168, the
// make-stuff 0x7155 / 0x7157 and the dropped request 0x702A.
internal static partial class GameServerTests
{
    private const int P3RondoRef = 7201, P3ResolvableRef = 7202, P3MaterialRef = 7203, P3RepairSwordRef = 7204;

    // The repair maths of an item (CalcRepair, ChangeDurability, CanRepair) without local data.
    public static void ItemsPhase3Repair()
    {
        using DiagScope diag = new();
        ReferenceData refData = new();
        RefObjItem sword = NoReqLevels(new RefObjItem
        {
            ID = P3RepairSwordRef, CodeName128 = "ITEM_CH_SWORD_P3", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 2), MaxStack = 1,
            ReqGender = 2, Dur = EquipDur, CostRepair = 200, CostRevive = 30, Flags = RefObjFlags.CanRepair | RefObjFlags.CanRevive,
        });
        refData.AddRefObj(sword);
        InventoryItem item = InventoryItem.Create(new InstanceItem { RefItemID = P3RepairSwordRef, Data = 50 }, refData)!;
        Check(item.Stats?.MaxDurability == 100, "repair: maximum durability 100");
        Check(item.CanRepair(refData) && item.CanRevive, "repair: the flags allow repair and revive");

        // CostRepair 200 / 100 = 2 gold a point: 60 gold buys 30 of the 50 missing points for 60.
        uint dwPrice = item.CalcRepair(60, out int nRepair, out ushort wResult);
        Check(wResult == 1 && nRepair == 30 && dwPrice == 60, $"repair: 30 points for 60 ({nRepair}, {dwPrice}, {wResult})");
        dwPrice = item.CalcRepair(1000, out nRepair, out wResult);
        Check(wResult == 1 && nRepair == 50 && dwPrice == 100, "repair: the missing 50 points for 100");
        item.CalcRepair(0, out _, out wResult);
        Check(wResult == 0x1C07, "repair: no gold 0x1C07");

        Check(item.ChangeDurability(80) == 100 && item.Record.Data == 100, "durability: capped at the maximum");
        item.CalcRepair(1000, out nRepair, out wResult);
        Check(wResult == 0x1C09 && nRepair == 0, "repair: full durability 0x1C09");

        // A broken item (Data 0, counted as 1) gets one point more.
        item.Record.Data = 0;
        Check(item.IsBroken, "durability: 0 is broken");
        item.CalcRepair(1000, out nRepair, out wResult);
        Check(wResult == 1 && nRepair == 100, $"repair: broken item one point more ({nRepair})");
        Check(diag.Asserts.Count == 0, "repair: no asserts: " + string.Join(" | ", diag.Asserts));

        // The packed bytes of a gacha free parameter entry.
        Check(PlayerCharacter.PackBytes3Dword(new GachaFreeParamEntry()) == 0, "gacha: an empty entry packs to 0");
    }

    // The requests with a player in the world (local data).
    public static void ItemsPhase3Requests()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem rondo = EnchantItem(P3RondoRef, MakeStuffResolveMaterial.RondoCodeName, RefTypeID.Pack(0, 0, 3, 3, 11, 6), nMaxStack: 100);
        RefObjItem material = EnchantItem(P3MaterialRef, "ITEM_ETC_ARCHEMY_MATERIAL_P3_01", RefTypeID.Pack(0, 0, 3, 3, 11, 5), nMaxStack: 50);
        RefObjItem resolvable = EnchantItem(P3ResolvableRef, "ITEM_ETC_ARCHEMY_RESOLVE_P3", RefTypeID.Pack(0, 0, 3, 3, 11, 4), nMaxStack: 10,
            parameters: [(0, 2, material.CodeName128), (1, 1, material.CodeName128), (2, 1, material.CodeName128), (3, 1, material.CodeName128)]);
        EnchantHarness h = EnchantFixture(1300, [(401, StorageSwordRef, 40, 6), (402, P3RondoRef, 10, 15), (403, P3ResolvableRef, 2, 14)],
                                          rondo, material, resolvable);
        PlayerCharacter player = h.Player;
        player.Record.RemainGold = 1000;

        // 0x702A: dropped, no answer.
        h.Send(0x702A, (byte)1, (byte)2);
        Check(h.Answers().Count == 0, "0x702A: no answer");

        // The NPC requests with an unknown target: FindTarget 0 answered with the opcode's ack.
        h.Send(0x703E, 0x12345678u, (byte)1, (byte)6);
        Check(h.AnswerIs(0xB03E, Bytes((byte)2, (ushort)0)), "repair: unknown NPC" + h.LastDump);
        h.Send(0x703F, 0x12345678u);
        Check(h.AnswerIs(0xB03F, Bytes((byte)2, (ushort)0)), "repair all: unknown NPC" + h.LastDump);
        h.Send(0x7118, 0x12345678u, 1u, (byte)13);
        Check(h.AnswerIs(0xB118, Bytes((byte)2, (ushort)0)), "gacha: unknown NPC" + h.LastDump);
        h.Send(0x7119, 0x12345678u);
        Check(h.AnswerIs(0xB119, Bytes((byte)2, (ushort)0)), "gacha operator: unknown NPC" + h.LastDump);
        h.Send(0x7168, 0x12345678u, (byte)0);
        Check(h.AnswerIs(0xB168, Bytes((byte)2, (ushort)0)), "buy back: unknown NPC" + h.LastDump);

        // The buy back list is empty (nothing was sold): index 0 answers 0x18D3.
        Msg buyBack = new(0x7168);
        buyBack.WriteByte(0);
        buyBack.ReadPos = Msg.HeaderSize;
        Check(player.BuyBackList.BuyBack(h.Game, player, buyBack) == 0x18D3, "buy back: empty list 0x18D3");

        // The list follows a server move: CBuyBackList::Write / Read round trip (mode 3 records).
        InventoryItem sword = player.Inventory[6]!;
        Check(player.BuyBackList.Add(sword.Record, 70, 1, 3) == 1, "buy back: one item kept");
        Msg moved = new(0);
        player.BuyBackList.Write(moved);
        moved.WriteUInt32(0xCAFEBABE);
        moved.ReadPos = Msg.HeaderSize;
        BuyBackList copy = new();
        copy.Read(moved, h.Game.RefData);
        Check(copy.Items.Count == 1 && copy.Items[0] is { Price: 70, Value: 3 } back
              && back.Record.RefItemID == sword.Record.RefItemID && back.Record.Data == sword.Record.Data
              && back.Record.Serial64 == sword.Record.Serial64 && back.Record.OptLevel == sword.Record.OptLevel,
              "buy back: the list read back");
        Check(moved.UnreadSize == 4 && moved.ReadUInt32() == 0xCAFEBABE, "buy back: the read stops after the list");
        player.BuyBackList.Clear();

        // The durability of the equipped sword (slot 6): 30 points for 50 gold, 0x3052 {6, 70}.
        player.ApplyRepair(h.Game, 6, 30, 50);
        var answers = h.Answers();
        Check(player.Inventory[6]!.Record.Data == 70 && player.Record.RemainGold == 950, "repair: durability 70, gold 950");
        Check(answers.Count >= 1 && answers[0].Opcode == 0x3052 && answers[0].Payload.SequenceEqual(Bytes((byte)6, 70u)),
              "repair: 0x3052 {6, 70}: " + EnchantDump(answers));

        // 0x7155: cancel, no count, a slot outside the bag, the compound without a recipe.
        h.Send(0x7155, (byte)1);
        Check(h.AnswerIs(0xB155, [1, 1]), "make-stuff: cancel {1, 1}" + h.LastDump);
        h.Send(0x7155, (byte)2, (byte)1, (byte)0);
        Check(h.AnswerIs(0xB155, Bytes((byte)2, (ushort)0x5810)), "make-stuff: no count 0x5810" + h.LastDump);
        h.Send(0x7155, (byte)2, (byte)1, (byte)1, (byte)5);
        Check(h.AnswerIs(0xB155, Bytes((byte)2, (ushort)0x5811)), "make-stuff: equipment slot 0x5811" + h.LastDump);
        h.Send(0x7155, (byte)2, (byte)2, (byte)1, (byte)14);
        Check(h.AnswerIs(0xB155, Bytes((byte)2, (ushort)0x5806)), "make-stuff: compound without a recipe 0x5806" + h.LastDump);

        // 0x7157: no count, a slot outside the bag, the material item is no equipment.
        h.Send(0x7157, (byte)0);
        Check(h.AnswerIs(0xB157, Bytes((byte)2, (ushort)0x5810)), "resolve equipment: no count 0x5810" + h.LastDump);
        h.Send(0x7157, (byte)1, (byte)6);
        Check(h.AnswerIs(0xB157, Bytes((byte)2, (ushort)0x5811)), "resolve equipment: slot 6 0x5811" + h.LastDump);
        h.Send(0x7157, (byte)1, (byte)14);
        Check(h.AnswerIs(0xB157, Bytes((byte)2, (ushort)0x5806)), "resolve equipment: not equipment 0x5806" + h.LastDump);

        // The material resolution: 2 items of price 0 need 2 rondos; the four materials (2 x 2,
        // then 2 x 1 three times) go onto a new stack and its growth; the item and 2 rondos go.
        h.Rows.Clear();
        h.Send(0x7155, (byte)2, (byte)1, (byte)1, (byte)14);
        answers = h.Answers();
        Check(answers.Count > 0 && answers[^1].Opcode == 0xB155 && answers[^1].Payload.SequenceEqual(Bytes((byte)1, (byte)2, (byte)14, 2u)),
              "resolve material: {1, 2, 14, 2}: " + EnchantDump(answers));
        Check(player.Inventory[14] == null && player.Inventory[15]?.StockCount == 8, "resolve material: the item gone, 8 rondos left");
        int nMaterials = player.Inventory.Items().Where(e => e.Item.Record.RefItemID == P3MaterialRef).Sum(e => (int)e.Item.StockCount);
        Check(nMaterials == 10, "resolve material: 10 materials: " + nMaterials);
        Check(h.Rows.Any(r => r.Operation == 0x8A && r.RefItemID == P3ResolvableRef), "resolve material: logged 0x8A");
        Check(player.MakeStuff.Active == 0, "resolve material: one item, the job ends at once");
        Check(diag.Asserts.Count == 0, "items phase 3: no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
