using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The quest engine slots ported last: the random rows of Quest::CGameServer (slots 44 .. 46,
// CReferenceData::PickTrapMonster / PickEventItem), the quest structures (slot 32
// CreateNPCByCodeName), the chat by proxy (slot 169) and CGObjPC::SetCharacterState (slot 171).
internal static partial class GameServerTests
{
    private const int QesTrapRefID = 9301, QesTrap2RefID = 9302, QesItemRefID = 9311, QesItem2RefID = 9312, QesItem3RefID = 9313;
    private const int QesPortalRefID = 9321, QesMobRefID = 9322;

    public static void QuestEngineSlots()
    {
        using DiagScope diag = new();

        // PickTrapMonster: rand() % count over the list of the key; an unknown key draws nothing.
        ReferenceData refData = new();
        RefObjCommon trap1 = new() { ID = QesTrapRefID, CodeName128 = "MOB_TQ_TRAP_A" };
        RefObjCommon trap2 = new() { ID = QesTrap2RefID, CodeName128 = "MOB_TQ_TRAP_B" };
        refData.AddTestTrapMonster("TQ", trap1);
        refData.AddTestTrapMonster("TQ", trap2);
        int nDraws = 0;
        int nNext = 0;
        int Rand() { ++nDraws; return nNext; }
        nNext = 5;
        Check(refData.PickTrapMonster("TQ", Rand) == trap2 && nDraws == 1, "trap: 5 % 2 picks the second");
        nNext = 0x7FFE;
        Check(refData.PickTrapMonster("TQ", Rand) == trap1, "trap: 0x7FFE % 2 picks the first");
        nDraws = 0;
        Check(refData.PickTrapMonster("tq", Rand) == null && refData.PickTrapMonster("XX", Rand) == null && nDraws == 0,
              "trap: an unknown key (the case kept) is null without a draw");

        // PickEventItem: kind 0 the key only; kinds 1 .. 3 step the key down to one with items.
        RefObjCommon item0 = new() { ID = QesItemRefID, CodeName128 = "ITEM_TEST_A" };
        RefObjCommon item1 = new() { ID = QesItem2RefID, CodeName128 = "ITEM_TEST_B" };
        RefObjCommon item2 = new() { ID = QesItem3RefID, CodeName128 = "ITEM_TEST_C" };
        refData.AddTestEventItem(0, 3, item0);
        refData.AddTestEventItem(2, 3, item1);
        refData.AddTestEventItem(2, 3, item2);
        refData.AddTestEventItem(3, 0, item0);
        nNext = 3;
        Check(refData.PickEventItem(3, 0, Rand) == item0 && refData.PickEventItem(9, 0, Rand) == null, "event item kind 0: the key only");
        Check(refData.PickEventItem(9, 2, Rand) == item2, "event item kind 2: key 9 steps down to 3, 3 % 2");
        Check(refData.PickEventItem(2, 2, Rand) == null, "event item kind 2: no key at or below");
        Check(refData.PickEventItem(9, 1, Rand) == null, "event item kind 1: an empty map");
        Check(refData.PickEventItem(9, 3, Rand) == item0, "event item kind 3: down to key 0");
        int nAsserts = diag.Asserts.Count;
        Check(refData.PickEventItem(9, 4, Rand) == null && diag.Asserts.Count == nAsserts + 1, "event item: kind 4 asserts");

        // Slots 44 .. 46 through the quest server (one item per list: whatever rand() draws).
        ReferenceData slotData = new();
        slotData.AddTestTrapMonster("TQ", trap1);
        slotData.AddTestEventItem(1, 7, item1);
        Game game = new(new GameServices(new ShardDb { Mode = ShardDb.GameServerMode }, slotData), () => 1000u);
        Check(game.Quests.Server.GetRandomRow9C0("TQ") == QesTrapRefID && game.Quests.Server.GetRandomRow9C0("XX") == 0, "slot 44");
        Check(game.Quests.Server.GetRandomRowByKind(9, 1) == QesItem2RefID && game.Quests.Server.GetRandomRowByKind(9, 2) == 0, "slot 45");
        Check(game.Quests.Server.GetRandomRowNameByKind(9, 1) == "ITEM_TEST_B" && game.Quests.Server.GetRandomRowNameByKind(6, 1) == string.Empty,
              "slot 46");
        Check(!diag.Logs.Exists(l => l.StartsWith("Not ported yet", StringComparison.Ordinal)), "nothing noted");

        // Slot 169 of an object that is not a character: the illegal entry.
        StructObject structure = new(new InstanceStruct());
        nAsserts = diag.Asserts.Count;
        Check(!structure.ChattingByProxy("x") && diag.Asserts.Count == nAsserts + 1
              && diag.Logs.Exists(l => l == "## Illegal ##  IGObj::ChattingByProxy Entered! TypeID: 0"), "the illegal entry of a structure");

        QuestEngineSlotsOnLocalMap();
    }

    // The quest structures, the chat by proxy and the character states on the local data.
    private static void QuestEngineSlotsOnLocalMap()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        ReferenceData refData = LocalMapRefData();
        RefObjStruct portalRef = new() { ID = QesPortalRefID, CodeName128 = "INS_QUEST_TELEPORT", TypeID = RefTypeID.Pack(0, 0, 4, 1, 2, 1) };
        RefObjChar mobRef = new() { ID = QesMobRefID, CodeName128 = "MOB_QES_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0) };
        refData.AddRefObj(portalRef);
        refData.AddRefObj(mobRef);
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, refData);
        Game game = new(services, () => dwTick) { SelfServerIndex = 1 };
        game.ShardManagerSender = _ => true;
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        uint dwKey = GameWorldManager.MakeKey(1, 1);

        // Slot 32: the structure of the code name in the world / layer, linked but not in the world.
        StructObject? portal = game.Quests.Server.CreateNPCByCodeName("INS_QUEST_TELEPORT", dwKey);
        Check(portal != null && portal.Ref?.ID == QesPortalRefID && portal.WorldID == 1 && portal.LayerID == 1
              && game.Structs.Contains(portal) && game.FindObject(portal.GameID) == portal && portal.LifeState == 0, "slot 32: the structure");
        Check(game.Quests.Server.CreateNPCByCodeName("INS_NONE", dwKey) == null, "slot 32: an unknown code name");
        int nAsserts = diag.Asserts.Count;
        Check(game.Quests.Server.CreateNPCByCodeName("MOB_QES_TEST", dwKey) == null && diag.Asserts.Count > nAsserts, "slot 32: not a structure");

        // The entry of the death teleports: in the world at the place; a failed entry removes it.
        NavPlace place = new(new RegionId(25000), new Vector3(1000f, 0f, 1000f));
        Check(game.EnterQuestStruct(portal!, place, 1.0f) && portal!.LifeState == 1 && portal.World != null, "entered");
        StructObject? lost = game.Quests.Server.CreateNPCByCodeName("INS_QUEST_TELEPORT", dwKey);
        NavPlace nowhere = new(new RegionId(1), new Vector3(1000f, 0f, 1000f));
        Check(lost != null && !game.EnterQuestStruct(lost, nowhere, 0f) && !game.Structs.Contains(lost) && game.FindObject(lost.GameID) == null,
              "a failed entry removes the structure");

        // Slot 169 of a character: 0x3026 {13, game ID, text} to the region; an empty text nothing.
        var (player, _, client) = EnterLocalPlayer(game, 720, "Proxy", 1000f);
        blocks.Sent.Clear();
        Check(!player.ChattingByProxy("SN_TALK_TEST"), "slot 169 answers 0");
        var region = blocks.Sent.Select(s => Multi(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
        blocks.Sent.Clear();
        Check(region.Count == 1 && region[0].Opcode == GameOpcodes.ChatNotice
              && region[0].Payload.SequenceEqual(Concat(Bytes((byte)13), BitConverter.GetBytes(player.GameID), Str("SN_TALK_TEST"))), "slot 169: the region chat");
        player.ChattingByProxy(string.Empty);
        Check(blocks.Sent.Count == 0, "slot 169: an empty text sends nothing");

        // Slot 171: the state values of the kinds.
        Check(player.SetCharacterState(2, 4) && player.State[PlayerStateByte.Stall] == 4, "kind 2: the stall byte");
        Check(player.SetCharacterState(3, 0x101) && player.State[PlayerStateByte.State07] == 1, "kind 3: state byte 7 (the BYTE)");
        player.SetCharacterState(6, 0x04030201);
        Check(player.State[8] == 1 && player.State[9] == 2 && player.State[10] == 3 && player.State[11] == 4, "kind 6: the DWORD at 8");
        player.SetCharacterState(7, 1);
        Check(player.State[PlayerStateByte.PK] == 1, "kind 7: the PK state");
        player.SetCharacterState(8, 1);
        Check(player.State[PlayerStateByte.State0D] == 1, "kind 8: state byte 0x0D");
        player.SetCharacterState(9, 1);
        Check(player.State[PlayerStateByte.Riding] == 1, "kind 9: the ride byte");
        player.SetCharacterState(10, 2);
        Check(player.State[PlayerStateByte.Job] == 2, "kind 10: the job state");
        player.SetCharacterState(11, 1);
        Check(player.State[PlayerStateByte.Teleport] == 1 && player.FindTeleportJob() == null, "kind 11: the teleport state without a job");
        player.SetCharacterState(12, 1);
        Check(player.State[PlayerStateByte.World] == 1, "kind 12: the world byte");
        player.SetCharacterState(13, 3);
        Check(player.State[PlayerStateByte.State12] == 3, "kind 13: state byte 0x12");
        player.SetCharacterState(15, 2);
        Check(player.State[PlayerStateByte.State14] == 2, "kind 15: state byte 0x14");
        nAsserts = diag.Asserts.Count;
        Check(player.SetCharacterState(0x104, 1) && diag.Asserts.Count == nAsserts + 1, "kind 4 (the BYTE of 0x104) asserts");
        Check(!diag.Logs.Exists(l => l.StartsWith("Not ported yet", StringComparison.Ordinal)), "nothing noted");
        _ = client;
    }
}
