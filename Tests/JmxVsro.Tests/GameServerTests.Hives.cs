using JmxVsro.GameServer;
using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 slice (b) step 2: the hives and nests of CGameAI (AIHive.cpp, AINest.cpp, GameAI.cpp),
// the tactics groups and the special spawn table (CManager_D6A9B4).
internal static partial class GameServerTests
{
    private const int SnowmanRef = 7404;

    public static void HivesAndNests()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint now = 0;
        var (game, services, _, blocks, _) = TradeGame(() => now);
        ReferenceData refData = services.RefData;
        refData.AddRefObj(new RefObjChar
        {
            ID = MobRef, CodeName128 = "MOB_CH_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 20, MaxHP = 500, MaxMP = 100,
            Speed1 = 20, Speed2 = 60, MaxContain = 30, BCRadius = 10,
        });
        refData.AddRefObj(new RefObjChar { ID = TownNpcRef, CodeName128 = "NPC_CH_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 2, 0), Lvl = 1, MaxHP = 100 });
        refData.AddRefObj(new RefObjChar { ID = AutoMobRef, CodeName128 = "MOB_AUTOMOB", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 1, MaxHP = 10 });
        refData.AddRefObj(new RefObjChar { ID = ThiefRef, CodeName128 = "MOB_TEST_THIEF", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 2), Lvl = 50, MaxHP = 10 });
        TradePlayer watcher = TradeEnter(game, services, 822, "Watcher", 1000f, 0);
        TradeBlocks(blocks);
        NavPlace place = watcher.Pc.Place;

        // Tactics: 9001 the monster's, 9003 the monster's with the champion tactics 9001, 9002 the NPC's, 9004 the thief's.
        refData.AddTactics(new RefTactics { TacticsID = 9001, Dw04 = MobRef });
        refData.AddTactics(new RefTactics { TacticsID = 9002, Dw04 = TownNpcRef });
        refData.AddTactics(new RefTactics { TacticsID = 9003, Dw04 = MobRef, Dw8C = 9001 });
        refData.AddTactics(new RefTactics { TacticsID = 9004, Dw04 = ThiefRef });
        // 501: two monsters, at once; 502: the NPC (HatchObjType 2); 503: one of two nests at a
        // time, per player; 504: always a champion or giant; 505: a nest without tactics.
        refData.AddHive(new RefHive { HiveID = 501, HatchObjType = 1 });
        refData.AddHive(new RefHive { HiveID = 502, HatchObjType = 2 });
        refData.AddHive(new RefHive { HiveID = 503, HatchObjType = 1, KeepMonsterCountType = 1, MonsterCountPerPC = 1f, OverwriteMaxTotalCount = 1, SpawnSpeed = 50, MaxIncrease = 40 });
        refData.AddHive(new RefHive { HiveID = 504, HatchObjType = 1 });
        refData.AddHive(new RefHive { HiveID = 505, HatchObjType = 1 });
        RefNest NestAt(uint dwNestID, uint dwHiveID, uint dwTacticsID, uint dwMax) => new()
        {
            NestID = dwNestID, HiveID = dwHiveID, TacticsID = dwTacticsID, RegionDBID = place.Region.Value,
            LocalPosX = place.Position.X, LocalPosY = place.Position.Y, LocalPosZ = place.Position.Z, MaxTotalCount = dwMax,
        };
        refData.AddNest(NestAt(601, 501, 9001, 2));
        refData.AddNest(NestAt(602, 502, 9002, 1));
        refData.AddNest(NestAt(603, 503, 9001, 3));
        refData.AddNest(NestAt(604, 503, 9001, 3));
        RefNest champion = NestAt(605, 504, 9003, 1);
        champion.ChampionGenPercentage = 101;
        refData.AddNest(champion);
        refData.AddNest(NestAt(606, 505, 9999, 1));

        // The AI: the hives of world 1 (505 dropped, logged), their slots, the NPC spawned in layer 0.
        Check(game.InitializeAI(), "the AI starts");
        GameAI ai = game.AI;
        Check(diag.Logs.Contains("Invalid Object Hatching Nest checked!! NESTID[606] Hatching TacticsID[9999]"), "the nest without tactics is logged");
        Check(ai.WorldHives[1].Keys.SequenceEqual(new uint[] { 501, 502, 503, 504 }), "hives: " + string.Join(",", ai.WorldHives[1].Keys));
        Check(ai.FindHive(1, 502)!.Index == 0 && ai.FindHive(1, 501)!.Index == 1 && ai.FindHive(1, 503)!.Index == 2 && ai.FindHive(1, 504)!.Index == 3, "indexes");
        GameWorld world = game.Worlds.FindWorld(1)!;
        GameWorldLayer layer0 = world.GetLayer(0)!, layer1 = world.GetLayer(1)!;
        Check(layer0.HiveSlots.Count == 1 && layer1.HiveSlots.Count == 4 && layer1.HiveSlots[2].Nests.Length == 2, "slots of the layers");
        Check(game.Npcs.Count == 1 && game.Npcs[0] is NpcNpcObject { LayerID: 0 } npc && npc.Nest == ai.FindNest(1, 502, 602)
              && npc.TacticsRef!.TacticsID == 9002 && layer0.HiveSlots[0].Nests[0].Count == 1, "the NPC of the nest in layer 0");
        Hive hive503 = ai.FindHive(1, 503)!;
        Check(hive503.Ref.SpawnSpeed == 40 && hive503.MaxCount == 6 && hive503.OverwriteMax && diag.Asserts.Contains("CAIHive::SetRef SpawnSpeed"), "SpawnSpeed cut to MaxIncrease, 6 per player");
        Check(layer1.HiveSlots[2].SpawnNest != null && layer1.HiveSlots[1].SpawnNest == null, "the spawn nest of OverwriteMaxTotalCount 1");

        // The passes: nothing within 1 s, then one monster per due nest and step.
        ai.Update();
        Check(game.Npcs.Count == 1, "no step within 1 s");
        now = 1000;
        ai.Update();
        Check(game.Npcs.Count == 4, "501, 503 and 504 spawn: " + game.Npcs.Count);
        now = 2000;
        ai.Update();
        Check(game.Npcs.Count == 5 && layer1.HiveSlots[1].Nests[0].Count == 2 && layer1.HiveSlots[1].Spawned == 2, "501 again; 503 is full; 504 at its count");
        now = 2500;
        ai.Update();
        now = 3000;
        ai.Update();
        Check(game.Npcs.Count == 5 && layer1.HiveSlots[2].Spawned == 1, "nothing more");

        MonsterObject mob601 = game.Npcs.OfType<MonsterObject>().First(m => m.Nest?.Ref.NestID == 601);
        Check(mob601.HiveID == 501 && mob601.TacticsRef!.TacticsID == 9001 && mob601.Rarity == 0 && mob601.LayerID == 1, "a monster of nest 601");
        MonsterObject mob605 = game.Npcs.OfType<MonsterObject>().First(m => m.Nest?.Ref.NestID == 605);
        Check(mob605.Rarity is MonsterClass.Champion or MonsterClass.Giant && mob605.TacticsRef!.TacticsID == 9001, "504: a champion or giant with the champion tactics");

        // Leaving: the full nest restarts its time; the hive counts one less.
        mob601.SetLifeState(3);
        game.UpdateNpcs(0f);
        NestSlot slot601 = layer1.HiveSlots[1].Nests[0];
        Check(slot601.Count == 1 && slot601.LastTime == 3000 && layer1.HiveSlots[1].Spawned == 1 && mob601.Nest == null, "the nest of a monster that left");
        MonsterObject mob503 = game.Npcs.OfType<MonsterObject>().First(m => m.Nest?.Hive == hive503);
        mob503.SetLifeState(3);
        game.UpdateNpcs(0f);
        HiveSlot slot503 = layer1.HiveSlots[2];
        Check(slot503.Spawned == 0 && slot503.SpawnNest != null && slot503.Nests.All(n => n.LastTime == 3000), "the full overwrite hive restarts its nests");

        // The spawn rate: two samples per average of the two-entry history; SpawnSpeed per 6 players, at most 40.
        hive503.UpdateSpawnRate(12, slot503);
        Check(slot503.PCAverage == 0 && slot503.SpawnRate == 0f, "one sample");
        hive503.UpdateSpawnRate(12, slot503);
        Check(slot503.PCAverage == 6 && slot503.PCCount == 6 && slot503.SpawnRate == 40f && slot503.Nests.All(n => n.Rate == 40f), "6 players: rate 40");
        hive503.UpdateSpawnRate(0, slot503);
        hive503.UpdateSpawnRate(0, slot503);
        Check(slot503.PCAverage == 6 && slot503.SpawnRate == 40f, "the history still holds 12: 6 players");
        hive503.UpdateSpawnRate(0, slot503);
        hive503.UpdateSpawnRate(0, slot503);
        Check(slot503.PCAverage == 0 && slot503.SpawnRate == 0f && slot503.Nests.All(n => n.Rate == 0f), "no players: rate 0");
        ai.OnSchedule();
        // A block counts its players twice (CMsgBlock::AddObject and NotifyEnter both count): 2 per nest.
        Check(slot503.PCSamples == 1 && slot503.PCSum == 4, "the watcher at both nests: " + slot503.PCSum);

        // The tactics groups.
        RefObjChar mobRef = (RefObjChar)refData.FindRefObj(MobRef)!;
        Check(ai.FindForRef(mobRef, false)!.TacticsID == 9003 && ai.FindForRef(mobRef, true)!.TacticsID == 9001, "with / without the flag");
        Check(ai.FindForRef(refData.FindRefObj(TownNpcRef), false)!.TacticsID == 9002, "the other list when one is empty");
        Check(ai.FindForRef(null, true) == null && ai.FindForRef(refData.FindRefObj(TradePotionRef), true) == null, "no group");

        // A new layer gets the slots; a world without hives none.
        GameWorldLayer extra = new(1, 7, 0);
        Check(ai.CreateInstanceHiveSlots(extra) && extra.HiveSlots.Count == 4 && extra.HiveSlots[1].Nests.Length == 1
              && extra.HiveSlots[1].Nests[0].Count == 0, "a new layer");
        Check(!ai.CreateInstanceHiveSlots(new GameWorldLayer(99, 1, 0)), "no hives of the world");

        // The special spawn table replaces the kind's spawn by weight (in a world players return to).
        game.SpecialSpawns.AddEntry(new SpecialSpawnEntry { Key = 1, Enabled = 1, Dw08 = 1, Weight = 100f, RefObjID = ThiefRef, Kind = 0 });
        Nest nest601 = ai.FindNest(1, 501, 601)!;
        uint dwThief = nest601.Spawn(1, 1, slot601);
        Check(game.FindObject(dwThief) is MonsterObject { IsThief: true } thief && thief.TacticsRef!.TacticsID == 9004 && slot601.Count == 2, "a thief instead");

        // The snowman of WINTER_EVENT_2009: without its reference a zeroed entry (asserted).
        game.SpecialSpawns.Initialize(refData, true);
        Check(game.SpecialSpawns.Entries.Count == 1 && game.SpecialSpawns.Entries[0].Enabled == 0 && diag.Asserts.Contains("AI_SPAWN_ENTRY::InitSnowman"), "no snowman");
        refData.AddRefObj(new RefObjChar { ID = SnowmanRef, CodeName128 = "MOB_EV_WINTER_SNOWMAN", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 1, MaxHP = 10 });
        game.SpecialSpawns.Initialize(refData, true);
        SpecialSpawnEntry snowman = game.SpecialSpawns.Entries[0];
        Check(snowman.Key == 20000 && snowman.Weight == 50f && snowman.Kind == 1 && snowman.RefObjID == SnowmanRef
              && game.SpecialSpawns.GetFixedDamage(SnowmanRef) == 1 && game.SpecialSpawns.GetEntryValue20(SnowmanRef) == 1
              && game.SpecialSpawns.GetTotalWeight() == 100, "the snowman");
        Check(!game.SpecialSpawns.AddEntry(new SpecialSpawnEntry { Key = 20000 })
              && game.SpecialSpawns.AddEntry(new SpecialSpawnEntry { Key = 2, Enabled = 1, Weight = 80f })
              && game.SpecialSpawns.GetTotalWeight() == 130, "keys unique; weights above 100");
        Check(diag.Asserts.Count == 2, "asserts: " + string.Join(" | ", diag.Asserts));
    }
}
