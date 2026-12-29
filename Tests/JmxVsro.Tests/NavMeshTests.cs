using System.Diagnostics;
using System.Numerics;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Cells;
using JmxVsro.NavMesh.Geometry;
using JmxVsro.NavMesh.Loading;
using JmxVsro.NavMesh.Meshes;

namespace JmxVsro.Tests;

/// <summary>
/// The navigation library (JmxVsro.NavMesh): the pure parts, then read-only runs over the navigation
/// data of the local server install (skipped when it is not there). Nothing is written.
/// </summary>
internal static class NavMeshTests
{
    /// <summary>The data folder of the local vSRO server (read only).</summary>
    private const string DataRoot = @"D:\Silkroad\VSRO_TestIn\Data";

    private static NavWorld? s_world;

    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    // ------------------------------------------------------------------------------------------
    // Pure

    public static void RegionIdsAndRotationSuffix()
    {
        RegionId id = RegionId.Field(168, 97);
        Check(id.Value == 0x61A8 && id.X == 168 && id.Z == 97 && !id.IsDungeon, "field region");
        Check(new RegionId(0x8005).IsDungeon, "dungeon region");

        Vector3 position = new(1925f, 0f, -5f);
        RegionId region = id;
        Check(RegionId.StepOnce(ref position, ref region), "stepped");
        Check(region == RegionId.Field(169, 96) && position.X == 5f && position.Z == 1915f, "one step per axis");

        string name = "gate_r90";
        Check(NavWorld.CutRotationSuffix(ref name) == 90 && name == "gate", "_r90");
        name = "gate";
        Check(NavWorld.CutRotationSuffix(ref name) == -1 && name == "gate", "no suffix");
        name = "gate_r";
        Check(NavWorld.CutRotationSuffix(ref name) == 0 && name == "gate", "_r without digits gives 0");
        name = "r90";
        Check(NavWorld.CutRotationSuffix(ref name) == -1, "no '_' before r");
        name = "gate_x90";
        Check(NavWorld.CutRotationSuffix(ref name) == -1, "not r");
    }

    // The client's objectstring.ifo has IDs that come twice: the last row of an ID stays.
    public static void RepeatedZoneIds()
    {
        string root = Path.Combine(Path.GetTempPath(), "jmxvsro_zones_" + Environment.ProcessId);
        string file = Path.Combine(root, "navmesh", "objectstring.ifo");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            File.WriteAllText(file, "JMXVOBJI1000\r\n3\r\n" +
                "0x00000001 0x0 168 97 0x0 0x0 0x0 0x0 \"FIRST\"\r\n" +
                "0x00000002 0x0 168 97 0x0 0x0 0x0 0x0 \"OTHER\"\r\n" +
                "0x00000001 0x0 168 97 0x0 0x0 0x0 0x0 \"LAST\"\r\n");
            NavWorld world = new();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Check((bool)typeof(NavWorld).GetMethod("LoadEventZones", flags)!.Invoke(world, [new JmxVsro.NavMesh.IO.NavFileSystem(root)])!, "the file is accepted");
            var order = (List<JmxVsro.NavMesh.Zones.NavZoneDef>)typeof(NavWorld).GetField("_zoneDefOrder", flags)!.GetValue(world)!;
            Check(order.Select(static d => d.Name).SequenceEqual(["last", "other"]), "the last row, in the place of the first");
        }
        finally
        {
            File.Delete(file);
            Directory.Delete(Path.GetDirectoryName(file)!);
            Directory.Delete(root);
        }
    }

    public static void GeometryConventions()
    {
        // The engine's RotationY turns +x to +z (its _13 is +sin, the mirror of System.Numerics).
        Vector3 turned = Vector3.Transform(Vector3.UnitX, NavMath.RotationY(MathF.PI / 2));
        Check(MathF.Abs(turned.X) < 1e-6f && MathF.Abs(turned.Z - 1f) < 1e-6f, "x to z");
        Matrix4x4 placement = NavMath.Placement(new Vector3(100f, 5f, 200f), 0.7f);
        Vector3 local = new(3f, 1f, -4f);
        Vector3 back = Vector3.Transform(Vector3.Transform(local, placement), NavMath.InverseAffine(placement));
        Check(Vector3.Distance(back, local) < 1e-3f, "inverse of the placement");

        Check(DungeonMesh.IsSameEdge(new(0, 0, 0), new(10, 0, 0), new(1, 0, 1), new(11, 0, 0)), "same direction");
        Check(DungeonMesh.IsSameEdge(new(0, 0, 0), new(10, 0, 0), new(10, 0, 1), new(0, 0, 1)), "reversed");
        Check(!DungeonMesh.IsSameEdge(new(0, 0, 0), new(10, 0, 0), new(0, 0, 6), new(10, 0, 0)), "5 units apart");
    }

    public static void MeshCacheLru()
    {
        var unloaded = new List<int>();
        var cache = new MeshCache<int, string>(key => key < 0 ? null : $"mesh{key}", mesh => unloaded.Add(int.Parse(mesh[4..])), 3);
        Check(cache.Acquire(-1) is null && cache.Count == 0, "a failed load is not kept");
        Check(cache.Acquire(1) == "mesh1" && cache.Acquire(1) == "mesh1", "loaded once");
        Check(cache.Release(1) == 1 && cache.Release(1) == 0 && cache.UnusedCount == 1, "unused after the last user");
        Check(cache.Acquire(1) == "mesh1" && cache.UnusedCount == 0, "back from the unused list");
        cache.Release(1);
        cache.Acquire(2);
        cache.Release(2);
        Check(unloaded.Count == 0 && cache.UnusedCount == 2, "two unused kept");
        cache.Acquire(3);
        cache.Release(3); // the list reaches 3: the oldest goes
        Check(unloaded.SequenceEqual([1]) && cache.Find(1) is null && cache.Count == 2, "the oldest unused is unloaded");
        cache.Clear();
        Check(cache.Count == 0 && unloaded.Count == 3, "cleared");
    }

    // ------------------------------------------------------------------------------------------
    // The navigation data of the local server (read only)

    private static NavWorld? LoadWorld()
    {
        if (s_world is not null)
            return s_world;
        if (!Directory.Exists(Path.Combine(DataRoot, "navmesh")))
            return null;
        var world = new NavWorld();
        Check(world.Load(DataRoot), "the tables load");
        s_world = world;
        return world;
    }

    public static void TablesAndDungeonInfo()
    {
        NavWorld? world = LoadWorld();
        if (world is null)
        {
            Console.WriteLine("    (skipped: no navigation data at " + DataRoot + ")");
            return;
        }
        MapLoader loader = world.Loader!;
        Check(loader.ObjectCount > 0 && loader.Tile2DIds.Length > 0, "object.ifo and tile2d.ifo");
        Check(loader.IsRegionEnabled(RegionId.Field(168, 97)), "Jangan is enabled");
        Check(!loader.IsRegionEnabled(new RegionId(0x8001)), "a dungeon region is not a field region");
        DungeonInfo? info = loader.GetDungeonInfo(new RegionId(0x8001));
        Check(info is not null && info.DofName == @"dungeon\wchina\dunhwang_cv.dof", "dungeoninfo.txt line 1, lower case");
        // The entrances come from objext.ifo objects placed in the field; this install has none.
        Console.WriteLine($"    {loader.ObjectCount} objects, {loader.Tile2DIds.Length} tiles, {loader.Dungeons.Count()} dungeons, " +
                          $"{loader.Dungeons.Sum(d => d.Entrances.Count)} entrances");
    }

    /// <summary>
    /// Loads every enabled field region and every dungeon, links and activates them as the game
    /// server does at start, then resolves cells and moves on a grid of points.
    /// </summary>
    public static void WholeWorldLoadAndQueries()
    {
        NavWorld? world = LoadWorld();
        if (world is null)
        {
            Console.WriteLine("    (skipped: no navigation data)");
            return;
        }
        MapLoader loader = world.Loader!;
        long memoryBefore = GC.GetTotalMemory(true);
        var watch = Stopwatch.StartNew();
        var fields = new List<RegionId>();
        for (int z = 0; z < 256; z++)
        {
            for (int x = 0; x < 256; x++)
            {
                var region = RegionId.Field((byte)x, (byte)z);
                if (!loader.IsRegionEnabled(region))
                    continue;
                Check(world.LoadRegion(region, false), $"field region {region} loads");
                fields.Add(region);
            }
        }
        int dungeons = 0;
        foreach (DungeonInfo dungeon in loader.Dungeons.OrderBy(d => d.Id.Value))
        {
            if (world.LoadRegion(dungeon.Id, false))
                dungeons++;
        }
        world.VisitMeshes();
        world.ActivateMeshes();
        watch.Stop();
        long memoryAfter = GC.GetTotalMemory(true);
        Console.WriteLine($"    {fields.Count} field regions, {dungeons} dungeons, {loader.CachedMeshCount} object meshes, " +
                          $"{world.Zones.Count} zones in {watch.ElapsedMilliseconds} ms, {(memoryAfter - memoryBefore) / (1024 * 1024)} MB");
        Check(fields.Count > 1000, "the field regions");
        Check(dungeons > 0, "dungeons load");

        // Cells and moves on a grid of points of every region.
        int resolved = 0, onObjects = 0, moves = 0, refused = 0;
        var probes = new List<Vector3>();
        watch.Restart();
        foreach (RegionId region in fields)
        {
            var terrain = (TerrainMesh)world.GetRegionMesh(region)!;
            probes.Clear();
            for (int i = 0; i < 4; i++)
                probes.Add(new Vector3(240f + 480f * i, 0f, 240f + 480f * (3 - i)));
            // A cell of the first object instances, just above its floor.
            for (int i = 0; i < terrain.Instances.Length && i < 3; i++)
            {
                MeshInstance instance = terrain.Instances[i];
                if (instance.CellMesh is not { Cells.Length: > 0 } mesh)
                    continue;
                NavTriangle triangle = mesh.Cells[mesh.Cells.Length / 2].Triangle;
                probes.Add(instance.ToParent((triangle.V0 + triangle.V1 + triangle.V2) / 3f) + new Vector3(0f, 0.5f, 0f));
            }
            foreach (Vector3 probe in probes)
            {
                var place = new NavPlace(region, probe);
                if (!world.ResolveCell(ref place))
                    continue;
                resolved++;
                if (place.Region != region)
                    continue; // an instance cell outside the region: the neighbour resolves it
                if (place.Placement is MeshInstance)
                    onObjects++;
                else
                    Check(place.Cell is NavCellQuad quad && quad.Contains(Point2.From(place.Position)), "a terrain cell holds the place");
                for (int direction = 0; direction < 8; direction++)
                {
                    float angle = direction * MathF.PI / 4f;
                    NavPlace start = place;
                    NavPlace next = place;
                    next.Position.X += 30f * MathF.Cos(angle);
                    next.Position.Z += 30f * MathF.Sin(angle);
                    NavMoveResult result = world.ResolveMove(1, 0, ref start, ref next, null, NavWorld.NoObject);
                    moves++;
                    if ((result & NavMoveResult.Refused) != 0)
                    {
                        refused++;
                        continue;
                    }
                    Check(next.Cell is not null, "a move ends on a cell");
                    Check(next.Region.IsDungeon || (next.Position.X >= 0f && next.Position.X < RegionId.Size &&
                                                    next.Position.Z >= 0f && next.Position.Z < RegionId.Size), "a move ends in its region");
                    Vector3 offset = RegionId.OffsetXZ(place.Position, place.Region, next.Position, next.Region);
                    float travelled = new Vector2(offset.X, offset.Z).Length();
                    Check(next.Region.IsDungeon != place.Region.IsDungeon || travelled < 31f, $"a move goes no further than asked ({travelled})");
                }
            }
        }
        watch.Stop();
        Console.WriteLine($"    {resolved} places ({onObjects} on objects), {moves} moves ({refused} refused) in {watch.ElapsedMilliseconds} ms");
        Check(resolved > fields.Count, "most places resolve");
        Check(onObjects > 1000, "places on object meshes");
        Check(refused < moves / 2, "most short moves pass");

        // Line of sight between two near places of the open field.
        var from = new NavPlace(RegionId.Field(168, 97), new Vector3(960f, 0f, 960f));
        var to = new NavPlace(RegionId.Field(168, 97), new Vector3(980f, 0f, 960f));
        if (world.ResolveCell(ref from) && world.ResolveCell(ref to))
            world.CanSee(ref from, to); // must not throw

        // Dungeons: a cell of every block, its cell index, and short moves from it.
        int dungeonPlaces = 0, dungeonMoves = 0, dungeonRefused = 0;
        var neighbours = new List<int>();
        foreach (DungeonInfo info in loader.Dungeons.OrderBy(d => d.Id.Value))
        {
            DungeonMesh? dungeon = world.GetDungeon(info.Id);
            if (dungeon is null)
                continue;
            Check(dungeon.CellCount > 0, "dungeon cells");
            dungeon.GetNeighbors(0, neighbours);
            foreach (DungeonBlock block in dungeon.Blocks)
            {
                if (block.Mesh is not { Cells.Length: > 0 } mesh)
                    continue;
                NavTriangle triangle = mesh.Cells[mesh.Cells.Length / 2].Triangle;
                var place = new NavPlace(info.Id, block.ToParent((triangle.V0 + triangle.V1 + triangle.V2) / 3f) + new Vector3(0f, 0.5f, 0f));
                if (!world.ResolveCell(ref place))
                    continue;
                dungeonPlaces++;
                Check(place.Placement is DungeonBlock && place.Cell!.GetDungeonCellIndex(place) != uint.MaxValue, "a dungeon place has a block and a cell index");
                for (int direction = 0; direction < 8; direction++)
                {
                    float angle = direction * MathF.PI / 4f;
                    NavPlace start = place;
                    NavPlace next = place;
                    next.Position.X += 20f * MathF.Cos(angle);
                    next.Position.Z += 20f * MathF.Sin(angle);
                    NavMoveResult result = world.ResolveMove(1, 0, ref start, ref next, null, NavWorld.NoObject);
                    dungeonMoves++;
                    if ((result & NavMoveResult.Refused) != 0)
                        dungeonRefused++;
                    else
                        Check(next.Cell is not null && (next.Region == info.Id || !next.Region.IsDungeon), "a dungeon move ends on a cell");
                }
            }
        }
        Console.WriteLine($"    dungeons: {dungeonPlaces} places, {dungeonMoves} moves ({dungeonRefused} refused)");
        Check(dungeonPlaces > 0, "dungeon places resolve");
    }

    /// <summary>Releases every region again: the caches end empty but for their unused lists.</summary>
    public static void ReleaseWorld()
    {
        NavWorld? world = s_world;
        if (world is null)
            return;
        world.Clear();
        Check(world.LoadedRegionCount == 0, "every region released");
        s_world = null;
    }
}
