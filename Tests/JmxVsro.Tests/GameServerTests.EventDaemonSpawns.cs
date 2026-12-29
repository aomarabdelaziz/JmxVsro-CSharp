using System.Numerics;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Content.Events;
using JmxVsro.GameServer.ServerEvents;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The spawns of the event daemons (CEDA_ObjSpawner: SpawnMonsters, the pandora box, SpawnItems),
// CEventDaemonMgr::GenerateEventDaemon and the pandora box quest event (CQEV_PANDORA_BOX_100LV::OnUseBox).
internal static partial class GameServerTests
{
    private const int DaemonMobRef = 7450, DaemonMobRef2 = 7451, PandoraRef = 7452, PandoraStrongRef = 7453, DaemonStackRef = 7454;

    public static void EventDaemonSpawns()
    {
        using DiagScope diag = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData());
        Game game = services.Game;
        services.RefData.AddRefObj(new RefObjChar { ID = DaemonMobRef, CodeName128 = "MOB_DAEMON_A", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 5, MaxHP = 100 });
        services.RefData.AddRefObj(new RefObjChar { ID = DaemonMobRef2, CodeName128 = "MOB_DAEMON_B", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 6, MaxHP = 100 });

        // Mode 1 with By20 (no box): the list in turn by the tick.
        EventDaemonSpawnData list = new() { Mode = 1, By20 = 1, Count = 2 };
        list.RefObjIDs.AddRange([DaemonMobRef, DaemonMobRef2]);
        EventDaemonObjSpawner spawner = new();
        spawner.Init(new EventDaemon { WorldID = 1, LayerID = 1 }, list);
        Check(spawner.DecideMonsterToSpawn(game, 1)?.ID == DaemonMobRef && spawner.DecideMonsterToSpawn(game, 2)?.ID == DaemonMobRef2
              && spawner.DecideMonsterToSpawn(game, 3)?.ID == DaemonMobRef, "mode 1: (tick - 1) % count");

        // Mode 1 without By20: a random entry (rand() % count).
        game.Rand = () => 7;
        EventDaemonSpawnData random = new() { Mode = 1, Count = 2 };
        random.RefObjIDs.AddRange([DaemonMobRef, DaemonMobRef2]);
        EventDaemonObjSpawner randomSpawner = new();
        randomSpawner.Init(new EventDaemon(), random);
        Check(randomSpawner.DecideMonsterToSpawn(game, 1)?.ID == DaemonMobRef2, "mode 1: rand() % count");

        // Mode 0 with By20: the lowest level first, then one more per tick up to the highest; the
        // levels without monsters are logged.
        EventDaemonSpawnData levels = new() { Mode = 0, By20 = 1, Count = 3, By25 = 5 };
        EventDaemonObjSpawner levelSpawner = new();
        levelSpawner.Init(new EventDaemon(), levels);
        List<int> seen = [];
        for (int i = 1; i <= 4; ++i)
        {
            Check(levelSpawner.DecideMonsterToSpawn(game, i) == null, "no monster of the level");
            seen.Add(levelSpawner.Level);
        }
        Check(seen.SequenceEqual(new[] { 3, 4, 5, 5 }), "levels: " + string.Join(",", seen));
        Check(diag.Logs.Contains("CEDA_ObjSpawner::DecideMonsterToSpawn() - can't find monster [Level: 3]")
              && diag.Logs.Contains("CEDA_ObjSpawner::DecideMonsterToSpawn() - can't find monster [Level: 5]"), "can't find monster");
        Check(EventDaemonObjSpawner.PickMonsterByLevel(game, 0) == null && EventDaemonObjSpawner.PickMonsterByLevel(game, 141) == null, "levels 1 .. 140 only");

        // The pandora list: past the list the box finishes (no box here: nothing) and nothing spawns.
        EventDaemonSpawnData pandora = new() { Mode = 1, By20 = 1, Count = 1, Dw270 = 1 };
        pandora.RefObjIDs.Add(DaemonMobRef);
        EventDaemonObjSpawner pandoraSpawner = new();
        pandoraSpawner.Init(new EventDaemon(), pandora);
        Check(pandoraSpawner.DecideMonsterToSpawn(game, 5)?.ID == DaemonMobRef, "the wave of SpawnIndex 0 whatever the tick");

        // GenerateEventDaemon: a job without ticks fails (asserted, logged, not linked).
        EventDaemonManager mgr = new();
        EventDaemonJob none = new() { Name = "NONE", By20 = 1, Dw28 = 5, Dw2C = 0 };
        none.Actions.Add(new EventDaemonSpawnData());
        Check(mgr.GenerateEventDaemon(none, 1, 1) == null && mgr.Daemons.Count == 0
              && diag.Logs.Contains("CEventDaemonMgr::GenerateEventDaemon(): failed to create EventJob! [NONE]"), "a daemon without ticks");
        EventDaemonJob ok = new() { Name = "OK", By20 = 1, Dw28 = 5, Dw2C = 3 };
        ok.Actions.Add(new EventDaemonSpawnData { Kind = 1, Dw27C = 999999 });
        EventDaemon? made = mgr.GenerateEventDaemon(ok, 1, 2);
        Check(made is { WorldID: 1, LayerID: 2, TickCount: 3 } && mgr.Daemons.Count == 1 && made.Actions[0] is EventDaemonObjSpawner
              && mgr.Jobs.Count == 0, "generated, linked, the job not registered");
        // An item spawn of an unknown reference: nothing, and the clamp is not reached.
        mgr.Update(game, 0);
        Check(made!.Tick == 1 && ((EventDaemonSpawnData)ok.Actions[0]).By19 == 0, "unknown item: nothing");

        EventDaemonSpawnsLocal();
    }

    // The spawns on the local navigation mesh (skipped without it).
    private static void EventDaemonSpawnsLocal()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, services, _, _, _) = TradeGame(() => 0);
        ReferenceData refData = services.RefData;
        refData.AddRefObj(new RefObjChar { ID = DaemonMobRef, CodeName128 = "MOB_DAEMON_A", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 5, MaxHP = 100 });
        refData.AddRefObj(new RefObjChar { ID = DaemonMobRef2, CodeName128 = "MOB_DAEMON_B", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 6, MaxHP = 100 });
        refData.AddRefObj(new RefObjChar { ID = PandoraRef, CodeName128 = "MOB_EVENT_PANDORA", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 1, MaxHP = 1000 });
        refData.AddRefObj(new RefObjChar { ID = PandoraStrongRef, CodeName128 = "MOB_EVE_STRONG_AM_CRAB_CLON", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 21, MaxHP = 100 });
        refData.AddRefObj(new RefObjItem { ID = DaemonStackRef, CodeName128 = "ITEM_ETC_NO_STACK", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 0 });
        refData.AddTactics(new RefTactics { TacticsID = 9450, Dw04 = DaemonMobRef });
        refData.AddTactics(new RefTactics { TacticsID = 9451, Dw04 = DaemonMobRef2 });
        refData.AddTactics(new RefTactics { TacticsID = 9452, Dw04 = PandoraRef });
        refData.AddTactics(new RefTactics { TacticsID = 9453, Dw04 = PandoraStrongRef });
        Check(game.InitializeAI(), "the AI");
        TradePlayer watcher = TradeEnter(game, services, 845, "Watcher", 1000f, 0);
        NavPlace place = watcher.Pc.Place;
        EventDaemonPos pos = new() { Region = place.Region.Value, X = place.Position.X, Y = place.Position.Y, Z = place.Position.Z };

        // Plain monsters: By19 2 within 50 of the place, kind By26C, in the daemon's world.
        EventDaemonJob plain = new() { Name = "PLAIN", By20 = 1, Dw28 = 1, Dw2C = 2 };
        EventDaemonSpawnData plainSpawn = new() { Pos = pos, Mode = 1, By20 = 1, Count = 1, By19 = 2, PosMode = 1 };
        plainSpawn.RefObjIDs.Add(DaemonMobRef);
        plain.Actions.Add(plainSpawn);
        EventDaemon? plainDaemon = game.EventDaemons.GenerateEventDaemon(plain, 1, 1);
        Check(plainDaemon != null, "the plain daemon");
        game.EventDaemons.Update(game, 0);
        List<MonsterObject> plainMobs = game.Npcs.OfType<MonsterObject>().Where(m => m.Ref?.ID == DaemonMobRef).ToList();
        Check(plainMobs.Count == 2 && plainMobs.All(m => m.WorldID == 1 && m.LayerID == 1 && m.DaemonName.Length == 0 && m.Tactics != null)
              && plainMobs.All(m => RegionId.OffsetXZ(place.Position, place.Region, m.Place.Position, m.Place.Region).Length() <= 50.01f),
              "two monsters within 50: " + plainMobs.Count);
        game.EventDaemons.Update(game, 1000);
        game.EventDaemons.Update(game, 1000);
        Check(game.Npcs.OfType<MonsterObject>().Count(m => m.Ref?.ID == DaemonMobRef) == 4 && game.EventDaemons.Daemons.Count == 0,
              "a wave per tick, then the daemon ends");
        // The game's object update runs the daemons too.
        EventDaemonJob viaGame = new() { Name = "GAME", By20 = 1, Dw28 = 1, Dw2C = 1 };
        EventDaemonSpawnData viaGameSpawn = new() { Pos = pos, Mode = 1, By20 = 1, Count = 1, By19 = 1, PosMode = 1 };
        viaGameSpawn.RefObjIDs.Add(DaemonMobRef2);
        viaGame.Actions.Add(viaGameSpawn);
        game.EventDaemons.GenerateEventDaemon(viaGame, 1, 1);
        game.Update(1f);
        Check(game.Npcs.OfType<MonsterObject>().Count(m => m.Ref?.ID == DaemonMobRef2) == 1, "CGame::UpdateObjects runs the daemon");

        // A place without a cell: logged, nothing spawns.
        EventDaemonSpawnData nowhere = new() { Pos = new EventDaemonPos { Region = 1, X = 1f }, Mode = 1, By20 = 1, Count = 1, By19 = 1, PosMode = 1 };
        nowhere.RefObjIDs.Add(DaemonMobRef);
        EventDaemonObjSpawner nowhereSpawner = new();
        nowhereSpawner.Init(new EventDaemon { WorldID = 1, LayerID = 1 }, nowhere);
        nowhereSpawner.SpawnMonsters(game, 1, 1);
        Check(diag.Logs.Contains("invalid monster gen position is designated! [1, 1.000000, 0.000000, 0.000000]"), "invalid gen position");

        // The pandora box quest event: the box, a job of 240 ticks of 5 s in the player's world.
        QEV_PANDORA_BOX_100LV ev = new();
        ev.SetupLevelMonsters(game);
        ev.DaemonSerial = 41;
        int nNpcs = game.Npcs.Count;
        Check(ev.OnUseBox(game, watcher.Pc, place) == 1 && ev.DaemonSerial == 42, "the box used");
        EventDaemon daemon = game.EventDaemons.Daemons.Single();
        EventDaemonSpawnData box = (EventDaemonSpawnData)daemon.Job!.Actions[0];
        MonsterObject pandora = box.PandoraBox!;
        Check(daemon.JobName == "E060517_PANDORA_BOX_LV100_41" && daemon.Job.By20 == 1 && daemon.Job.Dw28 == 5 && daemon.TickCount == 240
              && daemon.WorldID == watcher.Pc.WorldID && daemon.LayerID == watcher.Pc.LayerID, "the job");
        Check(box is { Kind: 0, By19: 4, Mode: 1, By20: 1, PosMode: 1, By26C: 7, W26E: 100, Dw270: 1, Count: 10 }
              && box.RefObjIDs.Count == 10 && box.RefObjIDs.All(id => id == PandoraStrongRef)
              && box.Pos.Region == place.Region.Value && box.Pos.X == pandora.Place.Position.X && box.Pos.Z == pandora.Place.Position.Z
              && pandora.Ref?.ID == PandoraRef && game.Npcs.Count == nNpcs + 1, "the spawn of the box");

        // Tick 1: the box registers (the job name, special kind 1), nothing spawns.
        game.EventDaemons.Update(game, 0);
        Check(pandora.DaemonName == "E060517_PANDORA_BOX_LV100_41" && (pandora.Flags & NpcFlags.Special) != 0 && pandora.SpecialKind == 1
              && game.Npcs.Count == nNpcs + 1, "tick 1: registered");
        // Tick 2: the HP follow the ticks (1000 - 1000 * 2 / 240 = 992 per mille), the first wave of 4.
        game.EventDaemons.Update(game, 5000);
        EventDaemonObjSpawner boxSpawner = (EventDaemonObjSpawner)daemon.Actions[0];
        List<MonsterObject> wave = game.Npcs.OfType<MonsterObject>().Where(m => m.Ref?.ID == PandoraStrongRef).ToList();
        Check(pandora.CurHP * 1000 / pandora.MaxHP == 992 && !pandora.RegenHP, $"HP per mille: {pandora.CurHP} / {pandora.MaxHP}");
        Check(wave.Count == 4 && wave.All(m => m.DaemonName == daemon.JobName) && box.By274 == 4 && boxSpawner.SpawnIndex == 1, "the first wave");
        // Tick 3: no wave while the monsters of the last one live.
        game.EventDaemons.Update(game, 5000);
        Check(game.Npcs.OfType<MonsterObject>().Count(m => m.Ref?.ID == PandoraStrongRef) == 4, "no wave while monsters live");
        // The monsters leave: the live count goes down (OnSummonedMobDead), the next tick spawns again.
        foreach (MonsterObject mob in wave)
            mob.SetLifeState(3);
        game.UpdateNpcs(0f);
        Check(box.By274 == 0, "the live count: " + box.By274);
        game.EventDaemons.Update(game, 5000);
        Check(game.Npcs.OfType<MonsterObject>().Count(m => m.Ref?.ID == PandoraStrongRef) == 4 && boxSpawner.SpawnIndex == 2, "the second wave");

        // The box leaves: OnPandoraDead kills the daemon (FinishPandora: the box takes its max HP).
        pandora.SetLifeState(3);
        game.UpdateNpcs(0f);
        Check(box.PandoraBox == null && daemon.LifeState == 3, "the box ends its daemon");
        game.EventDaemons.Update(game, 0);
        Check(game.EventDaemons.Daemons.Count == 0, "the daemon removed");

        // A box that left the game: "Invalid Pandora", forgotten.
        EventDaemonSpawnData stale = new() { Dw270 = 1, PandoraBox = pandora };
        EventDaemonObjSpawner staleSpawner = new();
        staleSpawner.Init(new EventDaemon { WorldID = 1, LayerID = 1 }, stale);
        staleSpawner.UpdatePandoraHP(game, 240, 5);
        Check(stale.PandoraBox == null && diag.Logs.Contains("Invalid Pandora (5, 240) World(1, 1)"), "invalid pandora");

        // Items: an equipment By19 times at the place with the plus clamped to 1 .. 8.
        int nItems = game.GroundItems.Count;
        EventDaemonSpawnData swords = new() { Pos = pos, Kind = 1, By19 = 2, Dw27C = TradeSwordRef, By280 = 0 };
        EventDaemonObjSpawner itemSpawner = new();
        itemSpawner.Init(new EventDaemon { WorldID = 1, LayerID = 1 }, swords);
        itemSpawner.OnTick(game, 1, 1);
        List<GroundItem> dropped = game.GroundItems.Values.Where(g => g.Record.RefItemID == TradeSwordRef).ToList();
        Check(swords.By280 == 1 && dropped.Count == 2 && dropped.All(g => g.Record.OptLevel == 1 && g.Record.Data == (int)EquipDur.L
              && g.Record.MagParamNum == 0 && g.WorldID == 1 && g.LayerID == 1), "two swords +1");
        // Stacks: clamped to 1 .. MaxStack.
        EventDaemonSpawnData potions = new() { Pos = pos, Kind = 1, By19 = 0, Dw27C = TradePotionRef, W282 = 70 };
        itemSpawner.Init(new EventDaemon { WorldID = 1, LayerID = 1 }, potions);
        itemSpawner.OnTick(game, 1, 1);
        Check(potions.By19 == 1 && potions.W282 == 50
              && game.GroundItems.Values.Count(g => g.Record.RefItemID == TradePotionRef && g.Record.Data == 50) == 1, "a stack of 50");
        // MaxStack 0: the CLAMP line, the stack 0.
        EventDaemonSpawnData noStack = new() { Pos = pos, Kind = 1, By19 = 1, Dw27C = DaemonStackRef };
        itemSpawner.Init(new EventDaemon { WorldID = 1, LayerID = 1 }, noStack);
        itemSpawner.OnTick(game, 1, 1);
        Check(noStack.W282 == 0 && game.GroundItems.Count == nItems + 4, "MaxStack 0: stack 0");
    }
}
