using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Servers;
using JmxVsro.GameServer.Timing;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Controllers;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// The game worlds and the map of SR_GameServer (Phase 1, part 2): the world kinds, the world
// manager, the simple dungeon data and a map built from the navigation mesh of the local data.
internal static partial class GameServerTests
{
    private const string LocalDataRoot = @"D:\Silkroad\VSRO_TestIn\Data";

    // ID, code, Type, MaxCount, MaxUser, EntryType, EntranceType, LeaveType, Duration, EmptyRemain, ConfigGroup.
    private static DBRow WorldRow(int nID, string strCode, int nType, string strConfig = "") =>
        DBRow.FromValues(RI(nID), RS(strCode), RI(nType), RI(1), RI(32), RI(1), RI(2), RI(3), RI(3600), RI(60), RS(strConfig));

    private static DBRow ConfigRow(int nID, string strGroup, string strName, string strValue, string strType) =>
        DBRow.FromValues(RI(1), RI(nID), RS(strGroup), RS(strName), RS(strValue), RS(strType));

    private static GameServerIndex ServerIndexOf(params ushort[] bodies)
    {
        GameServerIndex index = new();
        index.Collect(bodies.Select(b => (b, (string?)"SR_GameServer")));
        return index;
    }

    public static void WorldKinds()
    {
        Check(GameWorldManager.KindOf("INS_DEFAULT", null) == GameWorldKind.Default, "default");
        Check(GameWorldManager.KindOf("ins_fort_ja", null) == GameWorldKind.Siege, "siege, case ignored");
        Check(GameWorldManager.KindOf("INS_QNO_EU_IVY_3", null) == GameWorldKind.QuestInstance, "quest instance");
        Check(GameWorldManager.KindOf("INS_QINSHI_FLOOR_6", null) == GameWorldKind.QinShiFloor6, "qin shi floor 6");
        Check(GameWorldManager.KindOf("INS_EVENT_RANDOMMATCH", null) == GameWorldKind.Flag, "flag");
        Check(GameWorldManager.KindOf("INS_ARENA_FLAG_16", "X") == GameWorldKind.BattleArena, "arena before the normalize type");
        Check(GameWorldManager.KindOf("WORLD", null) == GameWorldKind.Plain, "plain");
        Check(GameWorldManager.KindOf("WORLD", "game_world_normalize_type_a") == GameWorldKind.NormalizeA, "normalize A");
        Check(GameWorldManager.KindOf("WORLD", "GAME_WORLD_NORMALIZE_TYPE_B") == null, "unknown normalize type");
    }

    public static void WorldManager()
    {
        using DiagScope diag = new();
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots(
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer,
                DBRow.FromValues(RS("CHINA"), RI(1)), DBRow.FromValues(RS("ARENA_SCORE"), RI(2)), DBRow.FromValues(RS("ARENA_FLAG"), RI(1)))),
            (RefTableSlot.GameWorld, RefEntry(RefTableSlot.GameWorld,
                WorldRow(1, "WORLD", 0), WorldRow(2, "INS_DEFAULT", 1), WorldRow(3, "INS_ARENA_FLAG_8", 1),
                WorldRow(4, "INS_ARENA_SCORE_8", 1), WorldRow(5, "INS_STRANGE", 1, "STRANGE"), WorldRow(6, "INS_NORM", 0, "NORM"))),
            (RefTableSlot.GameWorldConfig, RefEntry(RefTableSlot.GameWorldConfig,
                ConfigRow(1, "STRANGE", "GAME_WORLD_NORMALIZE_TYPE", "GAME_WORLD_NORMALIZE_TYPE_Z", "STRING"),
                ConfigRow(2, "NORM", "GAME_WORLD_NORMALIZE_TYPE", "GAME_WORLD_NORMALIZE_TYPE_A", "STRING"),
                ConfigRow(3, "NORM", "LIMIT", "12", "INT32"),
                ConfigRow(4, "NORM", "NOTEXIST_PARTY_RESTRICTION_ITEM", "ON", "STRING"),
                ConfigRow(5, "NORM", "NOTEXIST_PARTY_RESTRICTION_EXP", "on", "STRING"))))), "build");
        Check(data.GetGameWorldParamString("GAME_WORLD_NORMALIZE_TYPE", "NORM") == "GAME_WORLD_NORMALIZE_TYPE_A", "param string");
        Check(data.GetGameWorldParamInt("LIMIT", "NORM") == 12 && data.GetGameWorldParamString("LIMIT", "NORM") == null, "param int, type checked");

        // This server is body 7, the game server at position 1 (the flag arena area's server).
        GameWorldManager worlds = new();
        Check(worlds.Initialize(data, ServerIndexOf(7, 9), 7), "initialize");
        Check(string.Join(",", worlds.Worlds.Keys) == "1,2,3,4,6", "the unknown normalize type is skipped");
        Check(diag.Logs.Contains("Unknown GAME_WORLD_NORMALIZE_TYPE [GAME_WORLD_NORMALIZE_TYPE_Z] (World : INS_STRANGE)"), "unknown type log");
        Check(diag.Asserts.Count == 1, "unknown type asserts");
        Check(worlds.FindWorld(6)!.Kind == GameWorldKind.NormalizeA && worlds.FindWorld(2)!.Kind == GameWorldKind.Default, "kinds");
        Check(worlds.ArenaWorlds.Count == 1 && worlds.ArenaWorlds.ContainsKey(3), "only the arena of this server's area");
        Check(worlds.WorldsByCodeName["INS_DEFAULT"].ID == 2, "code name index");
        Check(worlds.FindWorld(1)!.GetLayer(0) != null, "layer 0 exists");

        // The world context controllers (sub_5F5B60): kinds 2 (instance), 1 (default), 5 (arena), 7 (NormalizeA).
        Check(worlds.FindWorld(1)!.Controller is InstanceWorldContextController { Kind: 2 }, "plain world: instance controller");
        Check(worlds.FindWorld(2)!.Controller is DefaultWorldContextController { Kind: 1 }, "default world: default controller");
        Check(worlds.FindWorld(3)!.Controller is BattleArenaContextController { Kind: 5 }, "arena world: arena controller");
        Check(worlds.FindWorld(6)!.Controller is NormalizeAWorldContextController
        {
            Kind: 7, NoPartyRestrictAttack: false, NoPartyRestrictItem: true, NoPartyRestrictExp: false,
        }, "NormalizeA: only an exact \"ON\" sets a flag");
        Check(new SiegeWorldContextController().Kind == 3 && new FlagWorldContextController().Kind == 4, "siege 3, flag 4");

        // CGameWorldMgr::IsInstanceDataOpen: the layer is open with the record's packed OpenedTime.
        JmxVsro.BSLib.DB.DBTimestamp opened = JmxVsro.BSLib.DB.DBTimestamp.FromDateTime(new DateTime(2026, 12, 27, 10, 20, 30));
        Check(worlds.FindWorld(1)!.CreateLayer(1, 77, JmxVsro.ServerCommon.Shard.GameWorldContext.PackTime(0, opened)) is { OpenTime: not 0 }, "layer 1 with its open time");
        JmxVsro.ServerCommon.Records.CharInstanceGameWorldData record = new() { WorldID = 1, LayerID = 1, OpenedTime = opened };
        Check(worlds.IsInstanceDataOpen(record), "the record's layer is open");
        record.OpenedTime = JmxVsro.BSLib.DB.DBTimestamp.FromDateTime(new DateTime(2026, 12, 27, 10, 20, 31));
        Check(!worlds.IsInstanceDataOpen(record), "another open time: an older instance");
        record.LayerID = 0;
        Check(!worlds.IsInstanceDataOpen(record), "layer 0 has no open time");
        worlds.FindWorld(1)!.ResetLayers();

        diag.Asserts.Clear();
        Check(worlds.CanReturnTo(1) && !worlds.CanReturnTo(2), "returnable: type 0");
        Check(diag.Asserts.Count == 0, "no asserts for known worlds");
        Check(!worlds.CanReturnTo(0) && !worlds.CanReturnTo(6), "0 and above the count (5 worlds) fail");
        Check(!worlds.CanReturnTo(5), "a skipped world fails");
        Check(diag.Asserts.Count == 3, "each failure asserts");
    }

    private static byte[] DungeonFile(ushort wRegion, uint dwEnd, params int[] rowCounts)
    {
        using MemoryStream ms = new();
        using BinaryWriter w = new(ms);
        w.Write((byte)1);
        w.Write(9u);          // the offset
        w.Write(0xDEADBEEFu); // padding before the data
        w.Write(wRegion);
        w.Write((uint)rowCounts.Length);
        uint n = 0;
        foreach (int nCount in rowCounts)
        {
            w.Write((uint)nCount);
            for (int i = 0; i < nCount; ++i)
            {
                w.Write(++n);
                w.Write(n + 100);
                w.Write(n + 200);
            }
        }
        w.Write(dwEnd);
        w.Flush();
        return ms.ToArray();
    }

    public static void SimpleDungeonDataRead()
    {
        using DiagScope diag = new();
        Check(SimpleDungeonData.FileName(32769) == "AINavData_32769.DAT", "file name");
        SimpleDungeonData? data = SimpleDungeonData.Read(new MemoryStream(DungeonFile(32769, 0, 2, 0, 1)), "a");
        Check(data != null && data.RegionID == 32769 && data.Rows.Length == 3, "read");
        Check(data!.Rows[0].Length == 2 && data.Rows[1].Length == 0 && data.Rows[2][0] == new SimpleDungeonCell(3, 103, 203), "cells");
        Check(diag.Logs.Count == 0, "no log for a good file");

        Check(SimpleDungeonData.Read(new MemoryStream(DungeonFile(1, 5, 1)), "b") == null, "bad end mark");
        Check(diag.Logs.Contains("Invalid SimpleDungeonData File [b]"), "bad end log");
        Check(SimpleDungeonData.Read(new MemoryStream([1, 0x40, 0, 0, 0, 0]), "c") == null, "offset past the end");
        Check(diag.Logs.Contains("SimpleDungeonData[c] offset is Invalid!!"), "offset log");
        Check(SimpleDungeonData.Read(new MemoryStream(DungeonFile(1, 0, 4)[..20]), "d") == null, "truncated file");
    }

    // The local data is there (the tests of the local map are skipped without it).
    private static bool HasLocalMapData() =>
        File.Exists(Path.Combine(LocalDataRoot, "navmesh", "nv_61a8.nvm"))
        && File.Exists(Path.Combine(LocalDataRoot, "navmesh", "ainavdata_32769.dat"));

    // The reference data of the local map: world 1 with the field regions 25000/25001 and the
    // dungeon 32769; world 2 (an instance world) with none.
    private static ReferenceData LocalMapRefData()
    {
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots(
            (RefTableSlot.Climate, RefEntry(RefTableSlot.Climate, ClimateRow(1, 1))),
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer, DBRow.FromValues(RS("CHINA"), RI(1)))),
            (RefTableSlot.Region, RefEntry(RefTableSlot.Region,
                RegionRow(25000, "CHINA", "JANGAN", 1, 25001), RegionRow(25001, "CHINA", "JANGAN_E", 1, 25000),
                RegionRow(32769, "CHINA", "DUNGEON", 0))),
            (RefTableSlot.GameWorld, RefEntry(RefTableSlot.GameWorld, WorldRow(1, "WORLD", 0), WorldRow(2, "INS_DEFAULT", 1))),
            (RefTableSlot.InstanceWorldRegion, RefEntry(RefTableSlot.InstanceWorldRegion,
                DBRow.FromValues(RI(1), RI(25000)), DBRow.FromValues(RI(1), RI(25001)), DBRow.FromValues(RI(1), RI(unchecked((short)32769))))))), "build");
        return data;
    }

    // A map from the navigation mesh of the local data (skipped without it): world 1 has the field
    // regions 25000/25001 (Jangan, next to each other) and the dungeon 32769; world 2 has none.
    public static void LocalMap()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        ReferenceData data = LocalMapRefData();

        GameWorldManager worlds = new();
        Check(worlds.Initialize(data, ServerIndexOf(7), 7), "worlds");
        GameMap map = new(data, worlds, () => 1);
        Check(map.GetServerRegionsOfWorld(1).SequenceEqual(new ushort[] { 25000, 25001, 32769 }), "server regions of world 1");
        Check(map.Initialize(LocalDataRoot), "map initialize");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
        Check(diag.Logs.Contains("Loading GameWorld WorldSet[1] Regions!!") && diag.Logs.Contains("Region Data count[ 3 ] Loading is completed!!"), "world 1 logs");
        Check(diag.Logs.Contains("There is no assigned region!!! check out _RefRegion Table !!!"), "world 2 has no regions");
        Check(diag.Logs.Contains("SimpleDungeonData Data [AINavData_32769.DAT] Loaded") && diag.Logs.Contains("Creating Map is completed!!"), "map logs");
        Check(!diag.Logs.Exists(l => l.StartsWith("LINK_REGION ERROR", StringComparison.Ordinal)), "links found");

        Region west = map.FindRegion(1, 25000)!, east = map.FindRegion(1, 25001)!;
        Check(west is TerrainRegion && west.Linked[4] == east && east.Linked[3] == west, "east / west links");
        Check(west.Linked.Count(r => r != null) == 1, "one link each");
        DungeonRegion dungeon = (DungeonRegion)map.FindRegion(1, 32769)!;
        Check(dungeon.Mesh != null && dungeon.CellCount == dungeon.Mesh.CellCount && dungeon.CellCount > 0, "dungeon mesh");
        Check(dungeon.CellTable == map.FindSimpleDungeonData(32769) && dungeon.CellTable!.RegionID == 32769, "dungeon cell table");
        Check(map.FindWorldMap(1)!.ClimateRegions[1].Count == 2, "the field regions join climate 1");
        Check(map.CountActiveRegions() == 3, "active regions");

        // The weather round: each region of world 1 in turn; the dungeon gets no time.
        GameTime time = new();
        Region?[] turns = [map.OnTimeChanged(time), map.OnTimeChanged(time), map.OnTimeChanged(time), map.OnTimeChanged(time)];
        Check(turns[0] == west && turns[1] == east && turns[2] == null && turns[3] == west, "weather round");

        Check(map.SetGameServerOnline(1, false) == 3 && !west.CanEnterFlag && !dungeon.CanEnterFlag, "position 1 offline");
        Check(map.SetGameServerOnline(7, true) == 0, "the body ID does not match the position (as in the original)");
        map.SetGameServerOnline(1, true);
        Check(west.CanEnterFlag, "back online");

        WalkOnLocalMap(map, worlds, diag);
        Check(diag.Asserts.Count == 0, "no asserts after the walk: " + string.Join(" | ", diag.Asserts));

        map.Clear();
        Check(map.WorldMaps.Count == 0 && worlds.FindWorld(1)!.WorldMap == null && map.DungeonData.Count == 0, "clear");
    }
}
