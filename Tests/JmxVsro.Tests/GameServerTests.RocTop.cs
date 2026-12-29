using System.Text;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Instances;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using static JmxVsro.Tests.ServerCommonTests;
using H = JmxVsro.GameServer.World.Instances.RocTopWorldEventHandlers;
using F = JmxVsro.GameServer.World.Instances.RocFrontWorldEventHandlers;

namespace JmxVsro.Tests;

// The Roc top world (CGameWorld_RocTop, ROCTOP_WORLD_EVENT_HANDLERS, the helpers of the Roc top
// manager): the layer data, the update steps, the monsters' handlers, on the local map.
internal static partial class GameServerTests
{
    private const int RocRefID = 8801, RocSpiritRefID = 8802, RocTahometRefID = 8803, RocTeleportRefID = 8804, RocGateRefID = 8805;

    // The local map with world 1 as the Roc top world (INS_ROC_TOP); world 2 (the map needs two) has no region.
    private static ReferenceData RocTopRefData(string worldCodeName = "INS_ROC_TOP")
    {
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots(
            (RefTableSlot.Climate, RefEntry(RefTableSlot.Climate, ClimateRow(1, 1))),
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer, DBRow.FromValues(RS("CHINA"), RI(1)))),
            (RefTableSlot.Region, RefEntry(RefTableSlot.Region,
                RegionRow(25000, "CHINA", "JANGAN", 1, 25001), RegionRow(25001, "CHINA", "JANGAN_E", 1, 25000),
                RegionRow(32769, "CHINA", "DUNGEON", 0))),
            (RefTableSlot.GameWorld, RefEntry(RefTableSlot.GameWorld, WorldRow(1, worldCodeName, 0), WorldRow(2, "INS_DEFAULT", 1))),
            (RefTableSlot.InstanceWorldRegion, RefEntry(RefTableSlot.InstanceWorldRegion,
                DBRow.FromValues(RI(1), RI(25000)), DBRow.FromValues(RI(1), RI(25001)), DBRow.FromValues(RI(1), RI(unchecked((short)32769))))))), "build");
        ushort wMonster = RefTypeID.Pack(0, 1, 1, 2, 1, 0);
        data.AddRefObj(new RefObjChar { ID = RocRefID, CodeName128 = "MOB_RM_ROC", TypeID = wMonster, Lvl = 100, MaxHP = 1000 });
        data.AddRefObj(new RefObjChar { ID = RocSpiritRefID, CodeName128 = "MOB_RM_SPIRITS", TypeID = wMonster, Lvl = 100, MaxHP = 100 });
        data.AddRefObj(new RefObjChar { ID = RocTahometRefID, CodeName128 = "MOB_RM_TAHOMET_ROC", TypeID = wMonster, Lvl = 100, MaxHP = 100 });
        data.AddRefObj(new RefObjStruct { ID = RocTeleportRefID, CodeName128 = "INS_QUEST_TELEPORT", TypeID = RefTypeID.Pack(0, 0, 4, 1, 2, 1) });
        data.AddRefObj(new RefObjStruct
        {
            ID = RocGateRefID, CodeName128 = "STORE_RC_TAHOMET_GATE", TypeID = RefTypeID.Pack(0, 0, 4, 1, 2, 1),
            Teleport = new RefTeleport { ID = 880, CodeName128 = "GATE_RC_MOUNTAIN_GATE", GenRegion = data.FindRegion(25001), GenPosX = 10, GenPosY = 0, GenPosZ = 20 },
        });
        data.AddRefObj(new RefObjStruct
        {
            ID = RocGateRefID + 1, CodeName128 = "STORE_ROC_FRONT_GATE", TypeID = RefTypeID.Pack(0, 0, 4, 1, 2, 1),
            Teleport = new RefTeleport { ID = 881, CodeName128 = "GATE_RC_ROC_FRONT_GATE", GenRegion = data.FindRegion(25001), GenPosX = 30, GenPosY = 0, GenPosZ = 40 },
        });
        return data;
    }

    // A handler argument of the objects, ready to be read.
    private static GameEventArg RocArg(params object[] objects)
    {
        GameEventArg arg = new();
        foreach (object obj in objects)
            arg.WriteObject(obj);
        arg.Rewind();
        return arg;
    }

    public static void RocTopWorld()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, RocTopRefData());
        Game game = new(services, () => dwTick) { SelfServerIndex = 1 };
        List<Msg> shard = [];
        game.ShardManagerSender = msg => { shard.Add(msg); return true; };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7), "worlds: " + string.Join(" | ", diag.Asserts));
        Check(game.Map.Initialize(LocalDataRoot), "map: " + string.Join(" | ", diag.Asserts) + " :: " + string.Join(" | ", diag.Logs.TakeLast(5)));
        Check(game.Worlds.FindWorld(1) is RocTopGameWorld, "INS_ROC_TOP: CGameWorld_RocTop");
        RocTopGameWorld world = (RocTopGameWorld)game.Worlds.FindWorld(1)!;

        // CreateLayer: the RocTop_* values and the two update handlers (kind 2, event 19).
        GameWorldLayer layer = world.CreateLayer(1, 0)!;
        Check(layer.GetData(H.Initialstage) == 1 && layer.GetData(H.LastTime) == 1000 && layer.GetData(H.Step) == 0
              && layer.GetData(H.ElapsedTime) == 0 && layer.GetData(H.RocObject) == 0 && layer.GetData(H.CrazyMessageStep) == 0
              && layer.GetData(H.EscapeMessageStep) == 0, "the layer data");
        Check(layer.GetData("RocTop_MOB_RM_SPIRITS") == 1 && layer.GetData("RocTop_MOB_RM_SPIRITS_CLON3") == 1, "the spirit values 1");
        IReadOnlyList<GameEventHandler> updates = layer.EventHandlers.GetHandlers(GameEvents.KindAfter, GameEvents.LayerUpdate);
        Check(updates.Count == 2 && updates[0] is H.OnUpdate_InitialSpawn && updates[1] is H.OnUpdate, "OnUpdate_InitialSpawn, OnUpdate");
        Check(world.CloseTick == 601000, "the close tick 600 s on");

        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        var (pc, _, client) = EnterLocalPlayer(game, 900, "RocKiller", 1000f);
        List<(ushort Opcode, byte[] Payload)> Client()
        {
            var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            client.Sent.Clear();
            return list;
        }
        Client();

        // The first update: the eight seal stones (no reference here: each spawn fails, asserted); the handler answers 4 (unlinked).
        int nAsserts = diag.Asserts.Count;
        layer.Update(game);
        Check(diag.Asserts.Count == nAsserts + 8 && diag.Asserts.Exists(a => a.Contains("MOB_RM_SEALSTONE_8")), "the seal stones asserted");
        Check(!updates[0].Active && updates[1].Active && layer.GetData(H.Initialstage) == 1, "InitialSpawn once");

        // OnUpdate: the elapsed time; step 0 does nothing.
        dwTick += 5000;
        layer.Update(game);
        Check(layer.GetData(H.ElapsedTime) == 5000 && layer.GetData(H.LastTime) == 6000, "the elapsed time");

        // Step 1: the script "roc_entrance" (42 s) at the event time, step 2, the next event 42 s on; the gate is not open (no notice).
        layer.SetData(H.Step, 1);
        layer.SetData(H.NextEventTime, 7000);
        dwTick += 1000;
        layer.Update(game);
        Check(layer.GetData(H.Step) == 1 && Client().Count == 0, "step 1 before the event time");
        dwTick += 1000;
        layer.Update(game);
        var script = Client();
        Check(script.Count == 1 && script[0].Opcode == PlayerCharacter.MsgEnterScriptMode
              && Encoding.ASCII.GetString(script[0].Payload, 2, 12) == "roc_entrance" && BitConverter.ToUInt32(script[0].Payload, 14) == 42,
              "step 1: the script mode");
        Check(layer.GetData(H.Step) == 2 && layer.GetData(H.NextEventTime) == 7000 + 42000 && diag.Logs.Contains("RocWorldLog RodWorldStep : 1"),
              "step 2, the next event");
        Check(shard.Count == 0, "the closed gate: no notice");

        // Step 2: the Roc of region 26045 (not in the local map: asserted, the step stays).
        dwTick += 42000;
        nAsserts = diag.Asserts.Count;
        layer.Update(game);
        Check(diag.Logs.Contains("RocWorldLog RodWorldStep : 2") && layer.GetData(H.Step) == 2 && diag.Asserts.Count == nAsserts + 1, "step 2: no Roc");

        // The Roc enters: its timers, its death handler, RocTop_pRocObject.
        RefTactics tactics = new() { TacticsID = 9000, Dw04 = RocRefID };
        RefObjChar rocRef = (RefObjChar)services.RefData.FindRefObj(RocRefID)!;
        MonsterObject roc = (MonsterObject)game.SpawnObject(1, 1, rocRef, null, tactics, pc.Place, 0f, 0)!;
        Check(roc.EventHandlers.GetHandlers(GameEvents.KindNotify, MonsterObject.Tick1sEvent).Count == 8
              && roc.EventHandlers.GetHandlers(GameEvents.KindNotify, MonsterObject.Tick60sEvent) is [H.OnTimer { Interval: 300000 }]
              && roc.EventHandlers.GetHandlers(GameEvents.KindBefore, GameEvents.Killed) is [H.OnRocDead], "the Roc's handlers");
        Check(layer.GetData(H.RocObject) == roc.GameID && diag.Logs.Contains("RocWorldLog MonsterAdvent MonsterCodename: [MOB_RM_ROC]"), "the Roc object");

        // Step 3: the crazy messages: 0 waits 30 min; 1 sends 30 minutes (0x300C {0x0C14, 30}).
        layer.SetData(H.Step, 3);
        layer.SetData(H.NextEventTime, 0);
        layer.Update(game);
        uint dwElapsed = (uint)layer.GetData(H.ElapsedTime);
        Check(layer.GetData(H.CrazyMessageStep) == 1 && layer.GetData(H.NextEventTime) == dwElapsed + 1800000 && Client().Count == 0, "crazy step 0");
        layer.SetData(H.NextEventTime, 0);
        layer.Update(game);
        var crazy = Client();
        Check(crazy.Count == 1 && crazy[0].Opcode == RocTopManager.MsgLayerNotice && crazy[0].Payload.SequenceEqual(new byte[] { 0x14, 0x0C, 30 })
              && layer.GetData(H.CrazyMessageStep) == 2 && layer.GetData(H.NextEventTime) == dwElapsed + 900000, "crazy step 1: 30 minutes");
        // From 8 on 0xFF, step 4 at 12.
        layer.SetData(H.CrazyMessageStep, 11);
        layer.SetData(H.NextEventTime, 0);
        layer.Update(game);
        crazy = Client();
        Check(crazy.Count == 1 && crazy[0].Payload[2] == 0xFF && layer.GetData(H.CrazyMessageStep) == 12 && layer.GetData(H.Step) == 4
              && diag.Logs.Contains("RocWorldLog RodWorldStep : 4"), "crazy step 11: 0xFF, step 4");

        // The remaining time messages: 0x300C {0x0C15, minutes}, the escape step up; none past the sixth.
        GameEventArg rocArg = RocArg(roc);
        Check(new H.OnTimer_Second_SendMessageTimeRemaining(game).Handle(rocArg) == 4, "the remaining time handler: 4");
        var escape = Client();
        Check(escape.Count == 1 && escape[0].Payload.SequenceEqual(new byte[] { 0x15, 0x0C, 30 }) && layer.GetData(H.EscapeMessageStep) == 1, "30 minutes left");
        layer.SetData(H.EscapeMessageStep, 6);
        rocArg.Rewind();
        Check(new H.OnTimer_Second_SendMessageTimeRemaining(game).Handle(rocArg) == 4 && Client().Count == 0, "past the sixth");

        // OnTimer_Second: the skill (none here: asserted) of the Roc object; without the Roc object 2.
        rocArg.Rewind();
        nAsserts = diag.Asserts.Count;
        Check(new H.OnTimer_Second(game).Handle(rocArg) == 4 && diag.Asserts.Count == nAsserts + 1, "OnTimer_Second: no skill");
        layer.SetData(H.RocObject, 0);
        rocArg.Rewind();
        Check(new H.OnTimer_Second(game).Handle(rocArg) == 2, "OnTimer_Second: no Roc object");
        layer.SetData(H.RocObject, roc.GameID);

        // OnTimer: the spirits by their death time; the spawn at region 26045 fails here.
        layer.SetData("RocTop_MOB_RM_SPIRITS", 0);
        layer.SetData("RocTop_MOB_RM_SPIRITS_CLON", 0);
        layer.SetData("RocTop_MOB_RM_SPIRITS_CLON2", 0);
        layer.SetData("RocTop_MOB_RM_SPIRITS_CLON3", 0);
        rocArg.Rewind();
        Check(new H.OnTimer(game).Handle(rocArg) == 0, "OnTimer: no spirit dead (3 - 4 spawns)");
        layer.SetData("RocTop_MOB_RM_SPIRITS_CLON2", 5);
        rocArg.Rewind();
        Check(new H.OnTimer(game).Handle(rocArg) == 0 && !diag.Logs.Contains("Spirits Spawn Filaed !!"), "OnTimer: one dead spirit, three unset: none spawned");
        layer.SetData("RocTop_MOB_RM_SPIRITS", 7);
        layer.SetData("RocTop_MOB_RM_SPIRITS_CLON", 9);
        rocArg.Rewind();
        Check(new H.OnTimer(game).Handle(rocArg) == 2 && diag.Logs.Contains("Spirits Spawn Filaed !!"), "OnTimer: the spawn fails");
        GameEventArg pcArg = RocArg(pc);
        Check(new H.OnTimer(game).Handle(pcArg) == 2, "OnTimer: not the Roc");

        // OnSoulDead: the killer's layer value of the spirit gets the elapsed time.
        MonsterObject spirit = (MonsterObject)game.SpawnObject(1, 1, (RefObjChar)services.RefData.FindRefObj(RocSpiritRefID)!, null, tactics, pc.Place, 0f, 0)!;
        dwElapsed = (uint)layer.GetData(H.ElapsedTime);
        Check(new H.OnSoulDead(game).Handle(RocArg(spirit, pc)) == 2
              && layer.GetData("RocTop_MOB_RM_SPIRITS") == dwElapsed
              && diag.Logs.Contains("RocWorldLog SoulDead MonsterCodeName : MOB_RM_SPIRITS , AttackerID : RocKiller"), "OnSoulDead");

        // The seal stone monsters: alive, the handler unlinks itself; dead, the counter runs out: the break stone text, step 1.
        RefObjChar tahometRef = (RefObjChar)services.RefData.FindRefObj(RocTahometRefID)!;
        MonsterObject tahomet = (MonsterObject)game.SpawnObject(1, 1, tahometRef, null, tactics, pc.Place, 0f, 0)!;
        IReadOnlyList<GameEventHandler> deaths = tahomet.EventHandlers.GetHandlers(GameEvents.KindBefore, GameEvents.Killed);
        Check(deaths is [H.OnSealStoneSpawnMonsterDead], "the seal stone monster's handler");
        Check(tahomet.EventHandlers.Fire(GameEvents.KindBefore, GameEvents.Killed, new GameEventArg().WriteObject(tahomet).WriteObject(pc)) == 0
              && !deaths[0].Active && Client().Count == 0, "alive: unlinked");
        MonsterObject lastStone = (MonsterObject)game.SpawnObject(1, 1, tahometRef, null, tactics, pc.Place, 0f, 0)!;
        lastStone.Record.HP = 0;
        dwElapsed = (uint)layer.GetData(H.ElapsedTime);
        Check(lastStone.EventHandlers.Fire(GameEvents.KindBefore, GameEvents.Killed, new GameEventArg().WriteObject(lastStone).WriteObject(pc)) == 4,
              "dead: 4");
        var breakStone = Client();
        Check(breakStone.Count == 1 && BitConverter.ToUInt16(breakStone[0].Payload, 0) == RocTopManager.LayerNoticeText
              && Encoding.ASCII.GetString(breakStone[0].Payload, 4, breakStone[0].Payload.Length - 4) == H.NoticeBreakStone, "the break stone text");
        Check(layer.GetData(H.Step) == 1 && layer.GetData(H.NextEventTime) == dwElapsed + 600000 && game.Worlds.RocTop.IsCounter18Empty
              && diag.Logs.Exists(l => l.StartsWith("RocWorldLog SealStoneSpawnMonsterAllDead LastSealStoneSpawnMonsterCodeName: MOB_RM_TAHOMET_ROC AttackerID : RocKiller", StringComparison.Ordinal)),
              "step 1, the next event 10 min on");

        // The Roc dies: the teleport structure at its place with the gate point for the killer's layer users; step 5, 30 min.
        Check(roc.EventHandlers.Fire(GameEvents.KindBefore, GameEvents.Killed, new GameEventArg().WriteObject(roc).WriteObject(pc)) == 4,
              "OnRocDead: 4");
        StructObject? teleport = game.FindStructByCodeName(GameWorldManager.MakeKey(1, 1), "INS_QUEST_TELEPORT");
        Check(teleport != null && teleport.SpawnInfo.IsSet && teleport.SpawnInfo.Condition.Kind == SpawnCondition.InSet
              && teleport.SpawnInfo.Condition.IDs.Contains(pc.CharID) && teleport.SpawnInfo.Points.Count == 1
              && teleport.SpawnInfo.Points[0].RegionID == 25001 && teleport.SpawnInfo.Points[0].WorldKey == GameWorldManager.MakeKey(1, 1),
              "the teleport for the killer's users");
        dwElapsed = (uint)layer.GetData(H.ElapsedTime);
        Check(layer.GetData(H.Step) == 5 && layer.GetData(H.NextEventTime) == dwElapsed + 1800000
              && diag.Logs.Contains("RocWorldLog RocDead AttackerID : RocKiller"), "step 5, 30 min");

        // OnTimer_Second_WorldClosed of another object: 4; OnSealStoneDead: logged, unlinked, 4.
        pcArg.Rewind();
        Check(new H.OnTimer_Second_WorldClosed(game).Handle(pcArg) == 4, "WorldClosed: not the Roc");
        Check(new H.OnSealStoneDead(game).Handle(RocArg(tahomet, pc)) == 4
              && diag.Logs.Contains("RocWorldLog SealStoneDead SealStoneCodeName: MOB_RM_TAHOMET_ROC AttackerID : RocKiller"), "OnSealStoneDead");

        // Step 5: at the event time the users are expelled (no game server of the gate's region here: nobody moves), step 6.
        layer.SetData(H.NextEventTime, 0);
        layer.Update(game);
        Check(layer.GetData(H.Step) == 6 && diag.Logs.Contains("RocWorldLog RodWorldStep : 5") && pc.Layer == layer, "step 5: expelled, step 6");

        // SendToLayer: kind 2 text, an unknown kind asserted, no world: nothing.
        RocTopManager.SendToLayer(game, GameWorldManager.MakeKey(1, 1), 2, 0, "TEXT");
        var text = Client();
        Check(text.Count == 1 && text[0].Payload.SequenceEqual(new byte[] { 0x16, 0x0C, 4, 0, (byte)'T', (byte)'E', (byte)'X', (byte)'T' }), "SendToLayer kind 2");
        nAsserts = diag.Asserts.Count;
        RocTopManager.SendToLayer(game, GameWorldManager.MakeKey(1, 1), 4, 0, string.Empty);
        RocTopManager.SendToLayer(game, GameWorldManager.MakeKey(9, 1), 0, 0, string.Empty);
        Check(diag.Asserts.Count == nAsserts + 1 && Client().Count == 0, "SendToLayer: kind 4 asserted, no world");
    }
}

// The Roc front world (CGameWorld_RocFront, ROCFRONT_WORLD_EVENT_HANDLERS), on the local map.
internal static partial class GameServerTests
{
    public static void RocFrontWorld()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, RocTopRefData("INS_ROC_FRONT"));
        Game game = new(services, () => dwTick) { SelfServerIndex = 1 };
        game.ShardManagerSender = _ => true;
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7), "worlds: " + string.Join(" | ", diag.Asserts));
        Check(game.Map.Initialize(LocalDataRoot), "map: " + string.Join(" | ", diag.Asserts));
        Check(game.Worlds.FindWorld(1) is RocFrontGameWorld, "INS_ROC_FRONT: CGameWorld_RocFront");
        GameWorld world = game.Worlds.FindWorld(1)!;

        // CreateLayer: the two update handlers (kind 2, event 19), no data.
        GameWorldLayer layer = world.CreateLayer(1, 0)!;
        IReadOnlyList<GameEventHandler> updates = layer.EventHandlers.GetHandlers(GameEvents.KindAfter, GameEvents.LayerUpdate);
        Check(updates.Count == 2 && updates[0] is F.OnUpdate_InitialSpawn && updates[1] is F.OnUpdate, "OnUpdate_InitialSpawn, OnUpdate");
        Check(layer.GetData(F.Initialized) == 0, "not initialised");

        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        var (pc, _, _) = EnterLocalPlayer(game, 901, "RocFront", 1000f);

        // The Tahomet place: the player's place with region 25789 (not in the local map: no spawn, not initialised, 0).
        Check(F.TahometPlace(pc).Region.Value == 25789 && F.TahometPlace(pc).Position.X == 1002.03f, "the Tahomet place");
        Check(new F.OnUpdate_InitialSpawn(game).Handle(RocArg(pc)) == 0 && layer.GetData(F.Initialized) == 0, "no spawn: 0");
        Check(new F.OnUpdate_InitialSpawn(game).Handle(RocArg(new object())) == 2, "no player: 2");

        // OnUpdate: 2 until initialised; then the elapsed time, step 0 nothing.
        Check(new F.OnUpdate(game).Handle(RocArg(pc)) == 2, "OnUpdate: not initialised");
        layer.SetData(F.Initialized, 1);
        layer.SetData(F.LastTime, 1000);
        dwTick += 4000;
        Check(new F.OnUpdate(game).Handle(RocArg(pc)) == 0 && layer.GetData(F.ElapsedTime) == 4000 && layer.GetData(F.LastTime) == 5000, "the elapsed time");

        // Step 1 before the next event: nobody moves; at it (no game server of the gate's region here) still in the layer; step 2 asserted.
        layer.SetData(F.Step, 1);
        layer.SetData(F.NextEventTime, 9000);
        dwTick += 1000;
        Check(new F.OnUpdate(game).Handle(RocArg(pc)) == 0 && pc.Layer == layer, "step 1 before the event");
        dwTick += 4000;
        Check(new F.OnUpdate(game).Handle(RocArg(pc)) == 0 && pc.Layer == layer, "step 1 at the event");
        layer.SetData(F.Step, 2);
        int nAsserts = diag.Asserts.Count;
        Check(new F.OnUpdate(game).Handle(RocArg(pc)) == 2 && diag.Asserts.Count == nAsserts + 1, "step 2: asserted");
        layer.SetData(F.Step, 0);

        // OnDead: another monster or no killer 2; the Tahomet Roc gets SpawnRocQuestTeleport's answer (the place is out of the map).
        Check(new F.OnDead(game).Handle(RocArg(pc, pc)) == 2, "OnDead: not the Tahomet Roc");
        RefTactics tactics = new() { TacticsID = 9000, Dw04 = RocTahometRefID };
        MonsterObject tahomet = (MonsterObject)game.SpawnObject(1, 1, (RefObjChar)services.RefData.FindRefObj(RocTahometRefID)!, null, tactics, pc.Place, 0f, 0)!;
        GameEventArg noKiller = new GameEventArg().WriteObject(tahomet).WriteObject(null);
        noKiller.Rewind();
        Check(new F.OnDead(game).Handle(noKiller) == 2, "OnDead: no killer");
        int nDead = new F.OnDead(game).Handle(RocArg(tahomet, pc));
        Check(nDead == 9999 && layer.GetData(F.Step) == 0, "OnDead out of the map: 9999 (" + nDead + ")");

        // OnPartyStatusChanged: kind 3 of another JID nothing; kind 1 sends the player home and unlinks.
        F.OnPartyStatusChanged party = new(game);
        F.OnLeaveWorld leave = new(game) { PartyHandler = party };
        layer.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.LeaveWorld, leave);
        layer.EventHandlers.AddHandler(GameEvents.KindNotify, GameEvents.PartyMember, party);
        GameEventArg other = new GameEventArg().WriteObject(pc).WriteByte(3).WriteUInt32(pc.JID + 1);
        other.Rewind();
        Check(party.Handle(other) == 0 && party.Active, "another JID: kept");

        // OnLeaveWorld: the party handler off, itself unlinked; 0 up to step 2, 2 past it.
        Check(leave.Handle(RocArg(pc)) == 0 && !party.Active && !leave.Active, "OnLeaveWorld: 0, both off");
        layer.SetData(F.Step, 3);
        Check(new F.OnLeaveWorld(game).Handle(RocArg(pc)) == 2, "OnLeaveWorld past step 2: 2");

        F.OnPartyStatusChanged party2 = new(game);
        layer.EventHandlers.AddHandler(GameEvents.KindNotify, GameEvents.PartyMember, party2);
        GameEventArg left = new GameEventArg().WriteObject(pc).WriteByte(1).WriteUInt32(0);
        left.Rewind();
        Check(party2.Handle(left) == 0 && !party2.Active, "kind 1: sent home, unlinked");
    }
}
