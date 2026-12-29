using System.Numerics;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// The objects and the visibility of SR_GameServer (Phase 2, part 1): the game IDs, the agent
// multicast, the message blocks of a region (links, difference lists, the enter / leave messages)
// and an object walking on the navigation mesh of the local data.
internal static partial class GameServerTests
{
    // The messages the agent link sent, by session.
    private sealed class RecordingLink : IAgentLink
    {
        public readonly List<(uint Session, Msg Msg)> Sent = [];
        public void Send(uint dwAgentSession, Msg msg) => Sent.Add((dwAgentSession, msg));
        public IEnumerable<Msg> To(uint dwSession) => Sent.Where(s => s.Session == dwSession).Select(s => s.Msg);
    }

    // A player whose spawn data is its game ID.
    private sealed class TestPlayer(uint jid) : PlayerObject(PlayerStateByte.Count)
    {
        public override uint JID => jid;
        public override int CurHP => 0;
        public override int CurMP => 0;
        protected override void LoadRefParams(uint dwArg1) { }
        protected override void StoreHP(int nHP) { }
        protected override void StoreMP(int nMP) { }
        protected override void WriteVitalInfo(byte byMode, Msg msg) { }
        public override void UpdateSpeed() { }
        public override void StopMove(float fAngle, bool bNotify) { }
        public override void SetLifeState(byte byState) { }
        public override bool IsSpawnedForClient => true;
        public override bool CanChangeRegion(Region from, Region to) => true;
        public override void WriteSpawn(SpawnWriter writer) => writer.WriteUInt32(GameID);
    }

    // An NPC whose spawn data is its game ID; it counts the players that saw it.
    private sealed class TestNpc : GameObject
    {
        public int SeenCount;
        public override void WriteSpawn(SpawnWriter writer) => writer.WriteUInt32(GameID);
        public override void OnSeenBy(PlayerObject player) => ++SeenCount;
    }

    private static readonly RefObjCommon PlayerRef = new() { ID = 1907, CodeName128 = "CHAR_CH_MAN_ADVENTURER", TypeID = RefTypeID.Pack(0, 1, 1, 1, 0, 0) };
    private static readonly RefObjCommon NpcRef = new() { ID = 2000, CodeName128 = "NPC_CH_SMITH", TypeID = RefTypeID.Pack(0, 1, 1, 2, 2, 0) };

    // The client message of a 0x2209: the client ID, the opcode, then the rest.
    private static (uint Client, ushort Opcode, byte[] Payload) ClientMsg(Msg msg)
    {
        Check(msg.Opcode == AgentMulticast.MsgSingleClient, "a 0x2209");
        msg.ReadPos = Msg.HeaderSize;
        uint dwClient = msg.ReadUInt32();
        ushort wOpcode = msg.ReadUInt16();
        return (dwClient, wOpcode, msg.UnreadSpan.ToArray());
    }

    public static void ObjectIds()
    {
        GameObjectIds ids = new();
        Check(ids.Allocate() == 1 && ids.Allocate() == 2 && ids.Allocate() == 3, "IDs in turn");
        ids.Release(2);
        Check(ids.Allocate() == 4 && ids.Count == 3, "the next after the last, not the freed one");
        ids.Restart();
        Check(ids.Allocate() == 2, "after a restart the first free one");
        Check(ids.Allocate() == 5, "IDs in use are skipped");
    }

    public static void AgentMulticastSend()
    {
        RecordingLink link = new();
        AgentMulticast multicast = new(link);
        Msg msg = new(0x3016);
        msg.WriteUInt32(0x11223344);
        multicast.Reset();
        multicast.AddTarget(new ClientAddress(5, 100));
        multicast.AddTarget(new ClientAddress(6, 200));
        multicast.AddTarget(new ClientAddress(5, 101));
        multicast.Send(msg);
        Check(link.Sent.Count == 2 && link.Sent[0].Session == 5 && link.Sent[1].Session == 6, "one message per agent, in the order of first use");
        Msg first = link.Sent[0].Msg;
        first.ReadPos = Msg.HeaderSize;
        Check(first.Opcode == 0x220A && first.ReadUInt32() == 0x11223344 && first.ReadUInt32() == 100 && first.ReadUInt32() == 101
              && first.ReadUInt16() == 2 && first.ReadUInt16() == 0x3016, "0x220A: payload, clients, count, opcode");

        // 1100 clients do not fit: two 0x220F lists (1019 + 81), then 0x220E with the payload.
        link.Sent.Clear();
        multicast.Reset();
        for (uint i = 0; i < 1100; ++i)
            multicast.AddTarget(new ClientAddress(9, i));
        multicast.Send(msg);
        Check(link.Sent.Select(s => s.Msg.Opcode).SequenceEqual(new ushort[] { 0x220F, 0x220F, 0x220E }), "lists then the body");
        Msg list2 = link.Sent[1].Msg;
        list2.ReadPos = Msg.HeaderSize;
        Check(list2.ReadUInt16() == 0x3016 && list2.ReadUInt16() == 81 && list2.ReadUInt32() == 1019, "the second list");
        Check(link.Sent[2].Msg.PayloadSize == 4, "the body is the payload");

        link.Sent.Clear();
        multicast.Send(msg);
        Check(link.Sent.Count == 0, "the lists are emptied by a send");
        Msg client = AgentMulticast.AllocForClient(0x3017, 77);
        Check(ClientMsg(client) is { Client: 77, Opcode: 0x3017, Payload.Length: 0 }, "0x2209 for one client");
    }

    // A terrain region of one layer on a map without navigation data.
    private static (GameMap Map, TerrainRegion Region, RecordingLink Link) BlockRegion()
    {
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots(
            (RefTableSlot.Climate, RefEntry(RefTableSlot.Climate, ClimateRow(1, 1))),
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer, DBRow.FromValues(RS("CHINA"), RI(1)))),
            (RefTableSlot.Region, RefEntry(RefTableSlot.Region, RegionRow(25000, "CHINA", "JANGAN", 1))))), "build");
        RecordingLink link = new();
        GameMap map = new(data, new GameWorldManager(), () => 1, link);
        TerrainRegion region = new(1);
        Check(region.Initialize(data.FindRegion(25000)!, map, 1), "region");
        region.Activate(map, 1, 1);
        region.BuildBlockDiffs();
        return (map, region, link);
    }

    // The object enters the block as the world code does (the block is not the object's own).
    private static T Spawn<T>(T obj, GameMap map, uint dwID, RefObjCommon refObj, MessageBlock block) where T : GameObject
    {
        obj.Initialize(map, dwID, refObj, 1, 1);
        block.AddObject(obj, null, 1);
        return obj;
    }

    public static void MessageBlockLinks()
    {
        using DiagScope diag = new();
        (_, TerrainRegion region, _) = BlockRegion();
        Check(region.BlockAt(0, 0).Linked.Count == 3 && region.BlockAt(2, 2).Linked.Count == 8 && region.BlockAt(5, 3).Linked.Count == 5,
            "corner 3, inside 8, edge 5 (no regions around)");
        Check(region.BlockAt(2, 3).ID == 0x00020003 && region.GetBlock(0x00020003) == region.BlockAt(2, 3), "ID: x cell high, z cell low");
        List<MessageBlock> diff = region.BlockAt(2, 2).Diffs[region.BlockAt(3, 2)];
        Check(diff.SequenceEqual(new MessageBlock[] { region.BlockAt(1, 1), region.BlockAt(1, 2), region.BlockAt(1, 3) }),
            "the blocks (2,2) sees that (3,2) does not: column 1");
        NavPlace place = new(new RegionId(25000), new Vector3(700f, 0f, 330f));
        Check(region.FindBlock(place) == region.BlockAt(2, 1) && region.BlockAt(2, 1).Contains(place), "the block of a place");
        Check(diag.Asserts.Count == 0, "no asserts");
    }

    // A player of layer 1 entering next to a block whose layer 1 was never made still gets the
    // objects of layer 0 there (the structures), so the game IDs it later gets on leaving, once
    // that layer exists, are all objects its client has (the client asserts on an unknown one).
    public static void MessageBlockLayer0()
    {
        using DiagScope diag = new();
        (GameMap map, TerrainRegion region, RecordingLink link) = BlockRegion();
        MessageBlock b22 = region.BlockAt(2, 2), b32 = region.BlockAt(3, 2);

        TestNpc structure = new();
        structure.Initialize(map, 40, NpcRef, 1, 0);
        b22.AddObject(structure, null, 1);
        Check(b22.GetLayer(1) == null && b22.GetLayer(0)!.Objects.ContainsKey(40), "a layer-0 object, layer 1 not made");

        TestPlayer player = new(1001) { Client = new ClientAddress(3, 7), Link = link };
        Spawn(player, map, 60, PlayerRef, b32);
        var spawned = link.To(3).Select(ClientMsg).Where(m => m.Opcode == 0x3019).Select(m => BitConverter.ToUInt32(m.Payload)).ToList();
        Check(spawned.Contains(40), "the layer-0 object is spawned: " + string.Join(",", spawned));

        // Layer 1 of the block is made by a monster; leaving lists the structure, which the client has.
        Spawn(new TestNpc(), map, 50, NpcRef, b22);
        link.Sent.Clear();
        b32.RemoveObject(player, null);
        var gone = link.To(3).Select(ClientMsg).Where(m => m.Opcode == 0x3017).ToList();
        Check(gone.Count >= 1 && gone.All(m => m.Payload[0] == 2), "mode 2 lists");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void MessageBlockVisibility()
    {
        using DiagScope diag = new();
        (GameMap map, TerrainRegion region, RecordingLink link) = BlockRegion();
        MessageBlock b22 = region.BlockAt(2, 2), b32 = region.BlockAt(3, 2), b42 = region.BlockAt(4, 2);

        TestNpc npc = Spawn(new TestNpc(), map, 50, NpcRef, b22);
        Check(link.Sent.Count == 0 && b22.GetLayer(1)!.Objects.ContainsKey(50), "an NPC in an empty neighbourhood sends nothing");

        // Player 1 (agent 3, client 7) enters next to the NPC: it gets the NPC (begin, data, end).
        TestPlayer p1 = new(1001) { Client = new ClientAddress(3, 7), Link = link };
        Spawn(p1, map, 60, PlayerRef, b32);
        var toP1 = link.To(3).Select(ClientMsg).ToList();
        Check(toP1.Count == 3 && toP1.All(m => m.Client == 7), "three client messages");
        Check(toP1[0].Opcode == 0x3017 && toP1[0].Payload.SequenceEqual(new byte[] { 1, 1, 0 }), "0x3017: mode 1, one object");
        Check(toP1[1].Opcode == 0x3019 && BitConverter.ToUInt32(toP1[1].Payload) == 50, "0x3019: the NPC's spawn data");
        Check(toP1[2].Opcode == 0x3018 && toP1[2].Payload.Length == 0, "0x3018");
        Check(npc.SeenCount == 1, "the NPC learns the player sees it");
        Check(b32.GetPlayerCount(1) == 2 && b22.GetPlayerCount(1) == 1, "the counts: own block twice, the blocks that see it once (as in the original)");

        // Player 2 enters two blocks away from the NPC: it gets player 1, player 1 is told (0x3015).
        link.Sent.Clear();
        TestPlayer p2 = new(1002) { Client = new ClientAddress(4, 8), Link = link };
        Spawn(p2, map, 70, PlayerRef, b42);
        Check(link.To(4).Select(ClientMsg).Count(m => m.Opcode == 0x3019) == 1, "player 2 gets player 1 only");
        Msg enter = link.To(3).Single();
        enter.ReadPos = Msg.HeaderSize;
        Check(enter.Opcode == 0x220A && enter.ReadUInt32() == 70 && enter.ReadByte() == 1 && enter.ReadUInt32() == 7
              && enter.ReadUInt16() == 1 && enter.ReadUInt16() == 0x3015, "0x3015 to player 1: spawn data, reason, its client");

        // Player 2 steps into the block of player 1: only the column it now sees is sent (the NPC).
        link.Sent.Clear();
        b42.RemoveObject(p2, b32);
        b32.AddObject(p2, b42, 0);
        var step = link.To(4).Select(ClientMsg).ToList();
        Check(step.Count == 3 && BitConverter.ToUInt32(step[1].Payload) == 50, "the NPC comes into sight");
        Check(!link.To(3).Any(), "player 1 is not told again");

        // Player 2 leaves the world: the game IDs around it go (mode 2), player 1 gets 0x3016.
        link.Sent.Clear();
        b32.RemoveObject(p2, null);
        var gone = link.To(4).Select(ClientMsg).Where(m => m.Opcode == 0x3017).ToList();
        Check(gone.Count == 2 && gone.All(m => m.Payload[0] == 2), "two blocks with objects, mode 2");
        Msg leave = link.To(3).Single();
        leave.ReadPos = Msg.HeaderSize;
        Check(leave.Opcode == 0x220A && leave.ReadUInt32() == 70 && leave.ReadUInt32() == 7 && leave.ReadUInt16() == 1
              && leave.ReadUInt16() == 0x3016, "0x3016 to player 1");
        Check(!b32.GetLayer(1)!.Players.ContainsKey(70), "player 2 is gone");

        // The region time goes to the players of its layers (0x3809).
        link.Sent.Clear();
        region.SetTime(0x1234);
        Msg time = link.To(3).Single();
        time.ReadPos = Msg.HeaderSize;
        Check(time.ReadUInt16() == 0x1234 && region.Time == 0x1234, "0x3809 to player 1");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    // A player entering, walking and leaving world 1 on the local navigation data (with LocalMap's
    // regions 25000 / 25001).
    private static void WalkOnLocalMap(GameMap map, GameWorldManager worlds, DiagScope diag)
    {
        RecordingLink link = new();
        GameObjectIds ids = new();
        GameWorldLayer? layer = worlds.FindWorld(1)!.CreateLayer(1, 0);
        Check(layer != null, "layer 1 of world 1");
        TestPlayer player = new(5000) { Client = new ClientAddress(2, 9), Link = link };
        Check(player.Initialize(map, ids.Allocate(), PlayerRef, 1, 1), "initialise");
        NavPlace start = new(new RegionId(25000), new Vector3(1000f, 0f, 1000f));
        Check(player.EnterWorld(1, 1, start, start, 0f, 1), "enter world: " + string.Join(" | ", diag.Logs.TakeLast(2)));
        Region west = map.FindRegion(1, 25000)!;
        Check(player.Region == west && player.Block == west.FindBlock(player.Place) && player.Block!.GetLayer(1)!.Players.ContainsKey(player.GameID),
            "in its region and block");
        Check(layer!.Users[5000] == player, "a user of the layer by JID");

        // Walk east over the region edge from rows near it (the town walls stop some rows): the
        // block follows the place.
        foreach (float fZ in new[] { 1000f, 300f, 1500f, 700f, 1800f, 100f })
        {
            NavPlace edge = new(new RegionId(25000), new Vector3(1880f, 0f, fZ));
            if (!map.Navigation.ResolveCell(ref edge) || player.MoveToPlace(edge, PlaceReason.Teleport) == 0)
                continue;
            Check(player.Block == west.FindBlock(player.Place) && player.Block!.GetLayer(1)!.Players.ContainsKey(player.GameID),
                "teleported into the edge block");
            NavPlace next = player.Place;
            next.Position.X = 1960f;
            player.MoveToPlace(next, 0);
            if (player.Place.Region.Value == 25001)
                break;
        }
        Check(player.Place.Region.Value == 25001 && player.Region == map.FindRegion(1, 25001), "walked into the east region: " + player.Place.Region);
        Check(player.Block == player.Region!.FindBlock(player.Place), "the block of the place after the walk");
        Check(player.Block!.GetLayer(1)!.Players.ContainsKey(player.GameID), "in that block");

        player.LeaveWorld();
        Check(player.Block == null && player.Region == null, "left the world");
        Check(map.FindRegion(1, 25000)!.Blocks.Concat(map.FindRegion(1, 25001)!.Blocks).All(b => (b.GetLayer(1)?.Players.Count ?? 0) == 0),
            "no block keeps it");
    }
}
