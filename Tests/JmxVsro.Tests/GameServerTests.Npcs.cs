using System.Numerics;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.Tests;

// Phase 4 slice (b): the NPC and monster objects (CGObjNPC, CGObjMob, CGObjNPCNPC), their spawn
// (CGameWorldMgr::SpawnMonster, CGameWorld::SpawnObject), spawn data, regeneration and removal.
internal static partial class GameServerTests
{
    private const int MobRef = 7400, TownNpcRef = 7401, AutoMobRef = 7402, ThiefRef = 7403;

    public static void SpawnKinds()
    {
        Check(SpawnKind.GetFactor(0) == 1.0 && SpawnKind.GetFactor(1) == 2.0 && SpawnKind.GetFactor(4) == 20.0 && SpawnKind.GetFactor(5) == 100.0
              && SpawnKind.GetFactor(6) == 4.0 && SpawnKind.GetFactor(7) == 30.0 && SpawnKind.GetFactor(3) == 1.0, "class factors");
        Check(SpawnKind.GetFactor(0x10) == 10.0 && SpawnKind.GetFactor(0x11) == 20.0, "a party monster: x10");
        Check(SpawnKind.Narrow(4, 10) == 1 && SpawnKind.Narrow(4, 11) == 4, "a giant up to level 10 is a champion");
        Check(SpawnKind.Narrow(0x11, 5) == 1 && SpawnKind.Narrow(0x14, 45) == 0x14, "level below 10: the class nibble only; from 40 untouched");
        Vector3 pos = new(100f, 0f, 100f);
        RegionId region = new(25000);
        Game.RandomOffset(ref pos, 0f, ref region, 0f);
        Check(pos == new Vector3(100f, 0f, 100f) && region.Value == 25000, "no radius: no offset");
        for (int i = 0; i < 50; i++)
        {
            pos = new(100f, 0f, 100f);
            Game.RandomOffset(ref pos, 30f, ref region, 0f);
            Check(Vector3.Distance(pos, new Vector3(100f, 0f, 100f)) <= 30.001f && pos.Y == 0f, "within the radius");
        }
    }

    public static void NpcSpawn()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, _, blocks, _) = TradeGame(() => 0);
        services.RefData.AddRefObj(new RefObjChar
        {
            ID = MobRef, CodeName128 = "MOB_CH_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 20, MaxHP = 500, MaxMP = 100,
            Speed1 = 20, Speed2 = 60, MaxContain = 30, PD = 10, BCRadius = 10,
        });
        services.RefData.AddRefObj(new RefObjChar { ID = TownNpcRef, CodeName128 = "NPC_CH_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 2, 0), Lvl = 1, MaxHP = 100 });
        services.RefData.AddRefObj(new RefObjChar { ID = AutoMobRef, CodeName128 = "MOB_AUTOMOB", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 1, MaxHP = 10 });
        services.RefData.AddRefObj(new RefObjChar { ID = ThiefRef, CodeName128 = "MOB_TEST_THIEF", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 2), Lvl = 50, MaxHP = 10 });
        TradePlayer watcher = TradeEnter(game, services, 821, "Watcher", 1000f, 0);
        TradeBlocks(blocks);
        NavPlace place = watcher.Pc.Place;
        RefObjChar mobRef = (RefObjChar)services.RefData.FindRefObj(MobRef)!;
        RefTactics tactics = new() { TacticsID = 9000, Dw04 = MobRef };

        // Without a tactics and no tactics group of the reference: nothing, logged.
        Check(game.SpawnObject(1, 1, mobRef, null, null, place, 0f, 0) == null
              && diag.Logs.Contains("::SpwanNPCAt() can't find tactics!! [CodeName: MOB_CH_TEST]") && game.Npcs.Count == 0, "no tactics");

        // A champion (kind 1, level 20 keeps it): HP x2, speeds x1.5, interaction 5.
        NpcObject? spawned = game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 1);
        Check(spawned is MonsterObject, "a monster");
        MonsterObject mob = (MonsterObject)spawned!;
        Check(mob.Rarity == 1 && mob.Class == MonsterClass.Champion && mob.RarityScale == 1.5f && mob.HiveID == 0 && mob.BCRadius == 15
              && mob.TacticsRef == tactics && mob.Nest == null, "rarity");
        Check(mob.Record.HP == 1000 && mob.MaxHP == 1000 && mob.CurHP == 1000 && mob.Record.MP == 200, $"HP: {mob.Record.HP} / {mob.MaxHP}");
        Check(mob.Movement.WalkSpeed == 30f && mob.Movement.RunSpeed == 90f && mob.GetParam(ParamID.RunSpeed) == 90f && mob.GetParam(ParamID.Param140) == 100f
              && mob.GetParam(5) == 10f && mob.GetParam(0x21) == 15f && mob.Level == 20, "parameters");
        Check(mob.Flags == NpcFlags.Interaction && mob.HasInteraction(5) && mob.LifeState == 1 && mob.LifeTime == MonsterObject.NoLifeTime, "flags, alive");
        Check(game.Npcs.Count == 1 && game.FindObject(mob.GameID) == mob, "indexed");

        // The watcher sees it: 0x3015 {spawn data, reason 1}.
        var enter = TradeBlocks(blocks).Where(m => m.Opcode == MessageBlock.MsgObjectEnter).ToList();
        Check(enter.Count == 1, "one 0x3015");
        ByteStream expected = new(0x400);
        mob.WriteData(expected, 2);
        byte[] payload = enter[0].Payload;
        Check(payload.AsSpan(0, payload.Length - 1).SequenceEqual(expected.Data) && payload[^1] == 1, "0x3015: the spawn data and reason 1");
        Check(BitConverter.ToInt32(payload, 0) == MobRef && BitConverter.ToUInt32(payload, 4) == mob.GameID
              && payload[^5] == NpcFlags.Interaction && payload[^4] == 1 && payload[^3] == 5 && payload[^2] == 1, "RefCharID, game ID, flags, interactions, rarity");

        // Regeneration: MaxContain HP every 4 s; the region hears nothing (no abnormal state).
        mob.Record.HP = 100;
        game.UpdateNpcs(4f);
        Check(mob.Record.HP == 130, "MaxContain regeneration: " + mob.Record.HP);
        Check(TradeBlocks(blocks).All(m => m.Opcode != CharacterObject.MsgVitalChange), "no 0x3057 to the region");

        // A town NPC: kind narrowed away, no flags, no regeneration.
        RefObjChar npcRef = (RefObjChar)services.RefData.FindRefObj(TownNpcRef)!;
        NpcObject? npc = game.SpawnObject(1, 1, npcRef, null, tactics, place, 0f, 0x11);
        Check(npc is NpcNpcObject && npc.Flags == 0 && npc.Interactions.Count == 0 && npc.Record.HP == 100 && npc.MaxHP == 100, "a town NPC");
        npc!.Record.HP = 50;
        game.UpdateNpcs(4f);
        Check(npc.Record.HP == 50 && game.Npcs.Count == 2, "a town NPC does not regenerate");
        TradeBlocks(blocks);

        // Leaving: removed with 0x3016, the game ID free again.
        uint dwMobID = mob.GameID;
        mob.SetLifeState(3);
        game.UpdateNpcs(0f);
        Check(game.Npcs.Count == 1 && game.FindObject(dwMobID) == null && !game.ObjectIds.IsInUse(dwMobID), "removed");
        var leave = TradeBlocks(blocks).Where(m => m.Opcode == MessageBlock.MsgObjectLeave).ToList();
        Check(leave.Count == 1 && BitConverter.ToUInt32(leave[0].Payload, 0) == dwMobID, "0x3016");

        // The auto monster lives 60 s; a thief 20 s and adds its random byte to the spawn data.
        NpcObject? auto = game.SpawnObject(1, 1, (RefObjChar)services.RefData.FindRefObj(AutoMobRef)!, null, tactics, place, 0f, 0);
        Check(auto is MonsterObject { LifeTime: 60000 }, "the auto monster's life time");
        game.UpdateNpcs(59f);
        Check(auto!.LifeState == 1, "alive after 59 s");
        uint dwAutoID = auto.GameID;
        game.UpdateNpcs(1.5f);
        Check(auto.LifeState == 3 && game.FindObject(dwAutoID) == null, "gone after 60 s");
        MonsterObject thief = (MonsterObject)game.SpawnObject(1, 1, (RefObjChar)services.RefData.FindRefObj(ThiefRef)!, null, tactics, place, 0f, 0)!;
        ByteStream thiefData = new(0x400);
        thief.WriteData(thiefData, 2);
        Check(thief.LifeTime == 20000 && thief.IsThief && thiefData.Data[^2] == 0, "a thief: 20 s, rarity 0 then its random byte");

        // The whole SpawnMonster path: no radius, no nest: at the place.
        NpcObject? viaWorld = game.SpawnMonster(place, 1, 1, mobRef, null, tactics, 1f, 0f, 0, out bool bCollided, bNotify: true);
        Check(viaWorld is MonsterObject { Rarity: 0 } && !bCollided && viaWorld.Place.SamePosition(place), "SpawnMonster at the place");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
