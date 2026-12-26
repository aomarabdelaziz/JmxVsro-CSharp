using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Drops;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The drops: the ground items (CGItem), the monster drop generator (CRefDropData), the drops of
// a dead monster (CGObjNPC::DropItems), the pick up (0x7034 operation 6 and the automatic command),
// the drop of an item / gold (operations 7 / 0x0A) and the slot of the death drop.
internal static partial class GameServerTests
{
    private const int DropPotionRef = 7201, DropMobRef = 7202;

    // The gold objects 1 / 2 / 3 and a droppable potion (DecayTime 60 s).
    private static RefObjItem[] DropRefs()
    {
        List<RefObjItem> refs = [];
        for (int i = 1; i <= 3; ++i)
        {
            RefObjItem gold = new() { ID = i, CodeName128 = "ITEM_ETC_GOLD_0" + i, TypeID = RefTypeID.Pack(0, 0, 3, 3, 5, 0), MaxStack = 1 };
            gold.Flags = RefObjFlags.CanPick | RefObjFlags.CanTrade;
            gold.DecayTime = 60f;
            gold.MaxContain = -1;
            refs.Add(gold);
        }
        RefObjItem potion = new() { ID = DropPotionRef, CodeName128 = "ITEM_ETC_DROP_POTION", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50 };
        potion.Flags = RefObjFlags.CanTrade | RefObjFlags.CanDrop | RefObjFlags.CanPick | RefObjFlags.CanDrop2;
        potion.DecayTime = 60f;
        potion.MaxContain = -1;
        refs.Add(potion);
        return [.. refs];
    }

    // The 0x3015 multicasts of a ground item: the reason and DWORD at the end.
    private static List<byte[]> DropSpawns(RecordingLink blocks, uint dwGameID) =>
        [.. TradeBlocks(blocks).Where(m => m.Opcode == MessageBlock.MsgObjectEnter).Select(m => m.Payload)
            .Where(p => p.AsSpan().IndexOf(BitConverter.GetBytes(dwGameID)) >= 0)];

    public static void DropsGenerator()
    {
        using DiagScope diag = new();
        ReferenceData refData = new();
        refData.MagicOpt.DropGoldMap[5] = new RefDropGold { Prob = 100, GoldMin = 1500, GoldMax = 2000 };
        MonsterDropGenerator gen = new(refData, () => 0);
        RefObjChar mob = new() { ID = 1, CodeName128 = "MOB_TEST", Lvl = 5 };

        // A normal monster (rarity 0): one round, the gold of the level (rand 0: GoldMin), RefItemID 2.
        List<InstanceItem> list = [];
        gen.Generate(mob, () => null, 0, list, 1f);
        Check(list.Count == 1 && list[0].RefItemID == 2 && list[0].Data == 1500, $"the gold of the level ({list.Count})");

        // A party monster (0x10): x9, RefItemID 3, two of... one round still (rarity 0).
        list.Clear();
        gen.Generate(mob, () => null, 0x10, list, 1f);
        Check(list.Count == 1 && list[0].RefItemID == 3 && list[0].Data == 13500, "the gold of a party monster x9");

        // A champion (rarity 1): two rounds of draws.
        list.Clear();
        gen.Generate(mob, () => null, 1, list, 1f);
        Check(list.Count == 2 && list.All(i => i.Data == 1500), "two rounds of a champion");

        // No row for the level: nothing.
        list.Clear();
        gen.Generate(new RefObjChar { ID = 2, CodeName128 = "MOB_TEST2", Lvl = 6 }, () => null, 0, list, 1f);
        Check(list.Count == 0, "no gold row");

        // Prob 0 and a draw of 100: no gold.
        refData.MagicOpt.DropGoldMap[7] = new RefDropGold { Prob = 0, GoldMin = 10, GoldMax = 20 };
        MonsterDropGenerator gen100 = new(refData, () => 100);
        list.Clear();
        gen100.Generate(new RefObjChar { ID = 3, CodeName128 = "MOB_TEST3", Lvl = 7 }, () => null, 0, list, 1f);
        Check(list.Count == 0, "the gold probability");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void DropsGroundItemsAndPickUp()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, _, _, player, source, client, blocks) = StorageFixture(201, "Dropper", [(5001, DropPotionRef, 7, 13)], DropRefs());
        game.Rand = () => 0;
        player.Record.RemainGold = 1000;
        TradeBlocks(blocks);
        client.Sent.Clear();
        List<(ushort Opcode, byte[] Payload)> Client()
        {
            var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            client.Sent.Clear();
            return list;
        }
        void Send(params byte[] payload)
        {
            Msg msg = new(0x7034);
            msg.WriteBytes(payload);
            msg.ReadPos = Msg.HeaderSize;
            source.Push(msg);
            game.PumpCommands(player);
        }

        // Drop gold 500 (0x0A): the answer, the gold object 8 away (rand 0) with reason 6 and no owner.
        Send(Concat([0x0A], BitConverter.GetBytes(500UL)));
        byte[] ack = Only(Client(), PlayerCharacter.MsgStorageUpdate, "the gold drop");
        Check(ack[0] == 1 && ack[1] == 0x0A, "0xB034 {1, 0x0A} " + Convert.ToHexString(ack));
        Check(player.Record.RemainGold == 500, "the gold left " + player.Record.RemainGold);
        GroundItem gold = game.GroundItems.Values.Single();
        Check(gold.Item.IsGold && gold.Record.Data == 500 && gold.Record.RefItemID == 1 && gold.PickOwnerJID == 0 && gold.LifeState == 2, "the gold object");
        byte[] spawn = DropSpawns(blocks, gold.GameID).Single();
        Check(spawn[^5] == PlaceReason.ItemDropByMonster && BitConverter.ToUInt32(spawn, spawn.Length - 4) == 0, "0x3015 reason 6, owner 0");

        // Pick it up (6): the gold back, the answer {1, 6, 0xFE, 500}, the turn 0x3036 to the block.
        uint dwGoldID = gold.GameID;
        Send(Concat([6], BitConverter.GetBytes(dwGoldID)));
        ack = Only(Client(), PlayerCharacter.MsgStorageUpdate, "the gold pick up");
        Check(ack.SequenceEqual(Concat([1, 6, 0xFE], BitConverter.GetBytes(500u))), "0xB034 of the gold " + Convert.ToHexString(ack));
        Check(player.Record.RemainGold == 1000 && game.GroundItems.Count == 0 && game.FindObject(dwGoldID) == null && gold.GameID == 0, "the gold is picked");
        Check(TradeBlocks(blocks).Any(m => m.Opcode == GameServer.Commands.StorageCommands.MsgPickTurn && BitConverter.ToUInt32(m.Payload, 0) == player.GameID), "0x3036");

        // Drop the potion (7, slot 13): the answer {1, 7, 13}, the item on the ground without its ID64,
        // its pick owner released by the answer (0x304D).
        Send(7, 13);
        ack = Only(Client(), PlayerCharacter.MsgStorageUpdate, "the item drop");
        Check(ack.SequenceEqual(new byte[] { 1, 7, 13 }), "0xB034 {1, 7, 13} " + Convert.ToHexString(ack));
        Check(player.Inventory[13] == null, "the slot is empty");
        GroundItem potion = game.GroundItems.Values.Single();
        Check(potion.Record.ID64 == 0 && potion.DroppedID64 == 5001 && potion.Dropper == "Dropper" && potion.PickOwnerJID == 0, "the dropped potion");
        var multi = TradeBlocks(blocks);
        Check(multi.Any(m => m.Opcode == GroundItem.MsgPickOwnerReleased && BitConverter.ToUInt32(m.Payload, 0) == potion.GameID), "0x304D");
        byte[] potionSpawn = multi.Where(m => m.Opcode == MessageBlock.MsgObjectEnter).Select(m => m.Payload).Single();
        Check(potionSpawn[^5] == PlaceReason.ItemDropByMonster && BitConverter.ToUInt32(potionSpawn, potionSpawn.Length - 4) == player.GameID, "0x3015 with the dropper's game ID");

        // A request of an unknown object: 3.
        Send(Concat([6], BitConverter.GetBytes(0x7FFFFFF0u)));
        ack = Only(Client(), PlayerCharacter.MsgStorageUpdate, "unknown pick");
        Check(ack[0] == 2 && BitConverter.ToUInt16(ack, 1) == 3, "0xB034 {2, 3} " + Convert.ToHexString(ack));

        // Pick the potion back: a new database item in slot 13, the answer with the item (mode 1).
        uint dwPotionID = potion.GameID;
        Send(Concat([6], BitConverter.GetBytes(dwPotionID)));
        ack = Only(Client(), PlayerCharacter.MsgStorageUpdate, "the item pick up");
        Check(player.Inventory[13] is { StockCount: 7 } back && ack.SequenceEqual(Concat([1, 6, 13], ItemBytes(back)))
              , "0xB034 of the item " + Convert.ToHexString(ack));
        Check(game.GroundItems.Count == 0 && game.FindObject(dwPotionID) == null && potion.GameID == 0, "the potion is picked");

        // Another player's item: 0x1812 until its pick owner is released (30 s), then it decays (60 s).
        InstanceItem record = new();
        record.InitData();
        record.RefItemID = DropPotionRef;
        record.Data = 3;
        GroundItem owned = game.CreateGroundItem(record, player.WorldID, player.LayerID, null)!;
        owned.SetPickOwner(999);
        Check(owned.DropToGround(game, player.WorldID, player.LayerID, player.Place, PlaceReason.ItemDrop) == 1, "dropped");
        TradeBlocks(blocks);
        Check(player.CheckPickItem(game, owned.GameID) == 1, "a pick owner not on this server passes (CanPickItem 1)");
        game.UpdateItems(29f);
        Check(owned.PickOwnerJID == 999 && TradeBlocks(blocks).Count == 0, "still owned at 29 s");
        game.UpdateItems(1.5f);
        Check(owned.PickOwnerJID == 0 && TradeBlocks(blocks).Any(m => m.Opcode == GroundItem.MsgPickOwnerReleased), "released at 30 s");
        uint dwOwnedID = owned.GameID;
        game.UpdateItems(30f);
        Check(game.GroundItems.Count == 0 && game.FindObject(dwOwnedID) == null && owned.GameID == 0, "decayed at 60 s (the ID released)");
        Check(TradeBlocks(blocks).Any(m => m.Opcode == MessageBlock.MsgObjectLeave && BitConverter.ToUInt32(m.Payload, 0) == dwOwnedID), "0x3016");

        // Out of range: 4 (the item 8 away, the range 5).
        GroundItem far = game.CreateGroundItem(record, player.WorldID, player.LayerID, null)!;
        Check(far.DropToGround(game, player.WorldID, player.LayerID, player.Place, PlaceReason.ItemDrop) == 1, "dropped far");
        Check(!player.CanPickItem(game, far.GameID, out ushort wFar, 5f, out _) && wFar == 4, "out of range 4");

        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void DropsAutoPickUp()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        foreach (RefObjItem refItem in DropRefs())
            services.RefData.AddRefObj(refItem);
        game.Rand = () => 0;
        TradePlayer who = TradeEnter(game, services, 1, "Picker", 1000f, 0);
        PlayerCharacter pc = who.Pc;
        InstanceItem record = new();
        record.InitData();
        record.RefItemID = DropPotionRef;
        record.Data = 3;
        GroundItem item = game.CreateGroundItem(record, pc.WorldID, pc.LayerID, null)!;
        Check(item.DropToGround(game, pc.WorldID, pc.LayerID, pc.Place, PlaceReason.ItemDrop) == 1, "dropped");
        TradeBlocks(blocks);

        // 0x7074 {1, 2, 1, id}: queued {1, 1}; Init (CheckPickItem 1, the ranges 2 / 10), Approach
        // (8 away: within 10, the navigator stopped), Execute: 0x7034 {6, id} to the player's source.
        TradeSend(game, who, AutoCommandActor.MsgRequest, Concat([1, 2, 1], BitConverter.GetBytes(item.GameID)));
        Check(TradeClient(who).Any(m => m.Opcode == AutoCommandActor.MsgResult && m.Payload.SequenceEqual(new byte[] { 1, 1 })), "queued {1, 1}");
        List<Msg> pushed = [];
        for (int i = 0; i < 6 && pushed.Count == 0; ++i)
        {
            dwNow += 50;
            pc.AutoCommands.Update(game, out ushort wError);
            // Init leaves the result of CheckPickItem (1) as the error, as the original.
            Check(wError is 0 or 1, "auto pick up error " + wError);
            while (who.Source.TryPop(out Msg? m))
                pushed.Add(m);
        }
        Check(pushed.Count == 1 && pushed[0].Opcode == 0x7034
              && pushed[0].Data.AsSpan(Msg.HeaderSize, 5).SequenceEqual(Concat([6], BitConverter.GetBytes(item.GameID))), "the pushed pick up");
        Check(pc.AutoCommands.Commands.Single().State == AutoCommandState.Wait, "waiting");
        dwNow += 50;
        pc.AutoCommands.Update(game, out _);
        Check(pc.AutoCommands.Commands.Count == 0, "the wait ends the command");

        // Init and Approach run in one update (8 away: Execute next); an item taken meanwhile fails
        // the Execute's CheckTarget: 3.
        GroundItem held = game.CreateGroundItem(record, pc.WorldID, pc.LayerID, null)!;
        Check(held.DropToGround(game, pc.WorldID, pc.LayerID, pc.Place, PlaceReason.ItemDrop) == 1, "dropped 2");
        TradeSend(game, who, AutoCommandActor.MsgRequest, Concat([1, 2, 1], BitConverter.GetBytes(held.GameID)));
        dwNow += 50;
        pc.AutoCommands.Update(game, out _);
        Check(pc.AutoCommands.Commands.Single().State == AutoCommandState.Execute, "executing next");
        held.SetOwner(pc);
        dwNow += 50;
        int nResult = pc.AutoCommands.Update(game, out ushort wHeld);
        Check(nResult == 2 && wHeld == 3 && pc.AutoCommands.Commands.Count == 0, $"taken: {nResult} {wHeld:X}");

        // A held item at Init: CheckPickItem 0x1813, answered 0xB034 {2, 0x1813}.
        TradeClient(who);
        TradeSend(game, who, AutoCommandActor.MsgRequest, Concat([1, 2, 1], BitConverter.GetBytes(held.GameID)));
        TradeClient(who);
        dwNow += 50;
        nResult = pc.AutoCommands.Update(game, out wHeld);
        Check(nResult == 2 && wHeld == 0x1813, $"held: {nResult} {wHeld:X}");
        Check(Only(TradeClient(who), PlayerCharacter.MsgStorageUpdate, "the refusal").SequenceEqual(Concat([2], BitConverter.GetBytes((ushort)0x1813))), "0xB034 {2, 0x1813}");
        held.SetOwner(null);
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void DropsMonsterDeath()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, services, _, blocks, _) = TradeGame(() => 100000);
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);
        foreach (RefObjItem refItem in DropRefs())
            refData.AddRefObj(refItem);
        refData.MagicOpt.DropGoldMap[1] = new RefDropGold { Prob = 100, GoldMin = 50, GoldMax = 60 };
        game.Rand = () => 0;
        RefObjChar mobRef = new() { ID = DropMobRef, CodeName128 = "MOB_CH_DROP", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 1, MaxHP = 100, ExpToGive = 40 };
        mobRef.DecayTime = 5f;
        refData.AddRefObj(mobRef);

        TradePlayer who = TradeEnter(game, services, 1, "Hunter", 1000f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UpdateLevelData(refData);
        RefTactics tactics = new() { TacticsID = 9300, Dw04 = DropMobRef };
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, pc.Place, 0f, 0)!;
        Check(mob.Inventory.HasOwner && mob.Inventory[0] is { IsGold: true } g && g.Record.Data == 50, "the monster's inventory holds its gold");
        TradeBlocks(blocks);
        TradeClient(who);

        mob.TakeDamage(game, pc, mob.MaxHP, 0, CharacterObject.HitKindSkill);
        Check(mob.LifeState == 2, "the monster is dead");
        GroundItem gold = game.GroundItems.Values.Single();
        Check(gold.Item.IsGold && gold.Record.Data == 50 && gold.PickOwnerJID == pc.JID && gold.Dropper == "MOB_CH_DROP", "the dropped gold");
        byte[] spawn = DropSpawns(blocks, gold.GameID).Single();
        Check(spawn[^5] == PlaceReason.ItemDrop && BitConverter.ToUInt32(spawn, spawn.Length - 4) == mob.GameID, "0x3015 reason 5, the monster's game ID");
        Check(pc.CheckPickItem(game, gold.GameID) == 1, "the killer may pick it");
        // (The test monster has no automatic monster: SkillSystem_Initialize asserts, as in the death tests.)
        diag.Asserts.RemoveAll(a => a.StartsWith("SkillSystem_Initialize", StringComparison.Ordinal));
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void DropsDeathPenaltySlot()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, _, _, player, _, _, _) = StorageFixture(202, "Dying", [(6001, StorageSwordRef, 0, 14), (6002, DropPotionRef, 2, 20)], DropRefs());
        Check(!PlayerCharacter.IsMovableItem(player.Inventory[14]) && PlayerCharacter.IsMovableItem(player.Inventory[20]), "CanDrop2 decides");
        Check(!PlayerCharacter.IsMovableItem(null), "no item");
        // rand() % 2 + 1: 1 picks the sword (not movable), 2 the potion.
        game.Rand = () => 0;
        Check(player.RandomSelectNonEmptySlotForDeathPenalty(game, 0) == 0xFF, "the sword may not drop");
        game.Rand = () => 1;
        Check(player.RandomSelectNonEmptySlotForDeathPenalty(game, 0) == 20, "the potion's slot");
        // With penalty points an equipment slot first (rand() % 13 = 1: empty), then the bag.
        Check(player.RandomSelectNonEmptySlotForDeathPenalty(game, 5) == 20, "an empty equipment slot falls back to the bag");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
