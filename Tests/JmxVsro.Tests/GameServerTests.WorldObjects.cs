using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The world objects: the custom teleport descriptions (GOBJ_SPAWN_INFO), the fortress points of the
// reference teleports, and on the local data the structures, their teleports and the event zones.
internal static partial class GameServerTests
{
    private const int TestGateRefID = 9101, TestZoneRefID = 9102, TestPortalRefID = 9103;

    public static void WorldObjects()
    {
        using DiagScope diag = new();

        // The condition: the kinds 2 .. 8 as they are, 1 for the others; the set kinds.
        SpawnCondition cond = new();
        Check(cond.GetKind() == 1 && cond.Kind == -1, "a reset condition");
        cond.Kind = SpawnCondition.Guild;
        Check(cond.GetKind() == SpawnCondition.Guild, "kind 8");
        StructObject other = new(new InstanceStruct());
        cond.Kind = SpawnCondition.NotInSet;
        Check(cond.Check("x", other), "not in an empty set");
        cond.Kind = SpawnCondition.InSet;
        Check(!cond.Check("x", other), "in an empty set");
        cond.CheckCallback = (name, _) => name == "gate";
        Check(cond.Check("gate", other) && !cond.Check("x", other), "the callback replaces the kind");

        // The description into a message: the count, then per point its kind and the place.
        SpawnInfo info = new();
        Check(!info.IsSet, "not set at first");
        info.Condition.Kind = SpawnCondition.NotInSet;
        info.Points.Add(GamePoint.Place(GameWorldManager.MakeKey(1, 1), 25001, new Vector3(10.7f, -3f, 20f)));
        Check(info.IsValid(), "valid");
        Msg msg = new(0x3020);
        info.Write(msg);
        msg.ReadPos = Msg.HeaderSize;
        Check(msg.ReadByte() == 1 && msg.ReadByte() == 2 && msg.ReadUInt16() == 25001, "count, kind 2, region");
        Check(msg.ReadInt32() == 10 && msg.ReadInt32() == -3 && msg.ReadInt32() == 20, "the position as integers");
        GamePoint target = default;
        target.InitTarget();
        Check(target.Kind == 0xFFFFFFFF && !target.IsValid(), "InitTarget");

        // The fortress points: mode 2 is TypeID 4-1-1-2 with GenWorldID the value; mode 1 4-1-1-1.
        ReferenceData refData = new();
        RefObjStruct ownerStruct = new() { ID = 9201, CodeName128 = "STRUCT_OWNER", TypeID = RefTypeID.Pack(0, 0, 4, 1, 1, 2) };
        RefObjStruct allyStruct = new() { ID = 9202, CodeName128 = "STRUCT_ALLY", TypeID = RefTypeID.Pack(0, 0, 4, 1, 1, 1) };
        refData.AddRefObj(ownerStruct);
        refData.AddRefObj(allyStruct);
        refData.AddSiegeTestTeleport(new RefTeleport { ID = 501, CodeName128 = "OWNER_POINT", AssocRefObj = ownerStruct, GenWorldID = 7 });
        refData.AddSiegeTestTeleport(new RefTeleport { ID = 502, CodeName128 = "ALLY_POINT", AssocRefObj = allyStruct, GenWorldID = 7 });
        refData.AddSiegeTestTeleport(new RefTeleport { ID = 503, CodeName128 = "NO_OBJECT", GenWorldID = 7 });
        Check(SiegeFortressManager.PickFortressStruct(refData, 7, 2, 0)?.ID == 501, "mode 2");
        Check(SiegeFortressManager.PickFortressStruct(refData, 7, 1, 0)?.ID == 502, "mode 1");
        Check(SiegeFortressManager.PickFortressStruct(refData, 8, 2, 0) == null, "another world");
        Check(SiegeFortressManager.PickFortressStruct(refData, 7, 3, 0) == null && diag.Asserts.Count > 0, "mode 3 asserts");

        // The event zone of a character that is none answers 0.
        Game bare = new(new GameServices(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData()), () => 1000u);
        Check(bare.ApplyRef0D0(null, 1, 1) == 0 && bare.FindListBObject(GameWorldManager.MakeKey(1, 1), 0) == null, "no character / zone 0");

        WorldObjectsOnLocalMap();
    }

    // The structures, their teleports and the event zones on the navigation mesh of the local data.
    private static void WorldObjectsOnLocalMap()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        ReferenceData refData = LocalMapRefData();
        RefObjStruct gateRef = new() { ID = TestGateRefID, CodeName128 = "STORE_TEST_GATE", TypeID = RefTypeID.Pack(0, 0, 4, 1, 2, 1) };
        RefObjStruct zoneRef = new() { ID = TestZoneRefID, CodeName128 = Game.EventZoneCodeName, TypeID = RefTypeID.Pack(0, 0, 4, 2, 0, 0) };
        RefObjStruct portalRef = new() { ID = TestPortalRefID, CodeName128 = "INS_QUEST_TELEPORT", TypeID = RefTypeID.Pack(0, 0, 4, 1, 2, 1) };
        refData.AddRefObj(gateRef);
        refData.AddRefObj(zoneRef);
        refData.AddRefObj(portalRef);
        refData.AddTestEventZone(77, "test_zone", "OBJECT");
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, refData);
        Game game = new(services, () => dwTick) { SelfServerIndex = 1 };
        game.ShardManagerSender = _ => true;
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        uint dwKey = GameWorldManager.MakeKey(1, 1);

        // A structure enters the world; the code name search ignores the case.
        NavPlace place = new(new RegionId(25000), new Vector3(1000f, 0f, 1000f));
        StructObject? gate = game.CreateStruct(gateRef, 1, 1, place, 0f);
        Check(gate != null && gate.IsStruct && game.Structs.Contains(gate) && game.FindObject(gate.GameID) == gate, "the structure");
        Check(gate!.LifeState == 1 && gate.Info15F == 1, "its life state and info");
        Check(game.FindStructByCodeName(dwKey, "store_test_gate") == gate, "the code name search");
        Check(game.FindStructByCodeName(GameWorldManager.MakeKey(1, 2), "STORE_TEST_GATE") == null, "another layer");

        // The custom teleport: interaction 0x1C while attached.
        SpawnInfo info = new();
        info.Condition.Kind = SpawnCondition.NotInSet;
        info.Points.Add(GamePoint.Place(dwKey, 25001, new Vector3(10f, 0f, 20f)));
        Check(game.AttachTeleportByCodeName(dwKey, "STORE_TEST_GATE", info) == 1 && gate.SpawnInfo.IsSet, "attached");
        Msg interactions = new(0x3020);
        gate.WriteObjectInteractions(interactions);
        interactions.ReadPos = Msg.HeaderSize;
        byte byCount = interactions.ReadByte();
        bool bTeleport = false;
        for (int i = 0; i < byCount; ++i)
            bTeleport |= interactions.ReadByte() == 0x1C;
        Check(bTeleport && interactions.ReadByte() == 1 && interactions.ReadByte() == 2, "the interactions with the teleport");
        Check(game.DetachTeleportByCodeName(dwKey, "STORE_TEST_GATE") && !gate.SpawnInfo.IsSet, "detached");
        Check(game.AttachTeleportByCodeName(dwKey, "STORE_NONE", info) == 1 && game.AttachTeleportByCodeNameRef(dwKey, "STORE_NONE", info) == 0,
              "no structure: 1 / 0");

        // The spawn data: the reference object ID, the game ID, the region.
        SpawnWriter writer = new();
        gate.WriteSpawn(writer);
        ReadOnlySpan<byte> data = writer.Data;
        Check(BitConverter.ToUInt32(data[..4]) == TestGateRefID && BitConverter.ToUInt32(data[4..8]) == gate.GameID
              && BitConverter.ToUInt16(data[8..10]) == 25000, "the spawn data");

        // A runtime teleport and an item gate structure.
        GameGate gameGate = new() { WorldKey = dwKey, RegionID = 25000, Position = new Vector3(1100f, 0f, 1000f) };
        gameGate.Info.Condition.Kind = SpawnCondition.NotInSet;
        gameGate.Info.Points.Add(GamePoint.Place(dwKey, 25001, new Vector3(5f, 0f, 5f)));
        StructObject? teleport = game.CreateTeleport("STORE_TEST_GATE", gameGate);
        Check(teleport != null && teleport.SpawnInfo.IsSet && teleport.SpawnInfo.Points[0].RegionID == 25001, "the runtime teleport");
        StructObject? itemGate = game.SpawnGateStruct("STORE_TEST_GATE", gameGate, 3, 4567, null);
        Check(itemGate != null && itemGate.Info15E == 3 && itemGate.Info160 == 0 && itemGate.Info164 == 4567 && itemGate.InfoName == "NoName",
              "the item gate's structure info");
        Check(game.CreateTeleport("STORE_UNKNOWN", gameGate) == null, "an unknown structure");

        // The portal of a triggered actor.
        StructObject? portal = game.CreatePortal(dwKey, 25000, new Vector3(1200f, 0f, 1000f), dwKey, 25001, new Vector3(1f, 0f, 1f));
        Check(portal != null && portal.Ref?.ID == TestPortalRefID && portal.SpawnInfo.Condition.Kind == SpawnCondition.NotInSet, "the portal");

        // An event zone object: found by its zone, switched open / closed (the life value).
        RefEventZone zone = refData.EventZones[77];
        StructObject? zoneObj = game.CreateStruct(zoneRef, 1, 1, place, 0f, zone);
        Check(zoneObj is EventZoneObject { ZoneState: EventZoneObject.StateClosed, EventZoneID: 77 }, "the event zone object");
        EventZoneObject eventZone = (EventZoneObject)zoneObj!;
        Check(game.FindListBObject(dwKey, 77) == eventZone && game.FindListBObject(dwKey, 78) == null, "FindListBObject");
        eventZone.SetZoneState(EventZoneObject.StateOpen);
        Check(eventZone.ZoneState == EventZoneObject.StateOpen && eventZone.LifeValue == 1, "open");
        eventZone.SetZoneState(EventZoneObject.StateClosed);
        Check(eventZone.LifeValue == 0, "closed");

        // A closed zone stops a character walking in (1); an open zone of kind 0 lets it pass (0).
        var (walker, _, _) = EnterLocalPlayer(game, 720, "Walker", 1000f);
        Check(walker.UseTeleport(game, zone, 1) == 1, "the closed zone stops");
        eventZone.SetZoneState(EventZoneObject.StateOpen);
        Check(walker.UseTeleport(game, zone, 1) == 0, "the open zone passes");
        Check(game.ApplyRef0D0(walker, 77, 1) == 0 && game.ApplyRef0D0(walker, 9999, 1) == 0, "ApplyRef0D0");

        // The removal unlinks the structure.
        game.RemoveObject(gate);
        Check(!game.Structs.Contains(gate) && game.FindStructByCodeName(dwKey, "STORE_TEST_GATE") != gate, "removed");
    }
}
