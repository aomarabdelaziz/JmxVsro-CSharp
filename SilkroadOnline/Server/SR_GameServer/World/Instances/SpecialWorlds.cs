using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Triggers;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// CGameWorld_Chins_Floor5 / CGameWorld_Chins_Floor6 (CGameWorld_Chins, GameWorld.cpp /
/// EventArg.h): the floors 5 and 6 of Chin's tomb, public instance worlds (m_dw3C 1) whose layer
/// check (slot 47) builds the trigger script of the floor.
/// </summary>
/// <remarks>Slot 10 only asserts the world ID, which is always this world's here.</remarks>
public sealed class QinShiFloorGameWorld(RefGameWorld refWorld, GameWorldKind kind) : GameWorld(refWorld, kind)
{
    // Floor 5: the four guardians {actor, monster, x, y, z}.
    private static readonly string[][] s_floor5Guardians =
    [
        ["Chins_Floor5_East", "MOB_TQ_EASTGUARDIAN", "16203", "-75", "-396"],
        ["Chins_Floor5_South", "MOB_TQ_SOUTHGUARDIAN", "222", "-38", "-15928"],
        ["Chins_Floor5_West", "MOB_TQ_WESTGUARDIAN", "-15163", "-10", "1733"],
        ["Chins_Floor5_North", "MOB_TQ_NORTHGUARDIAN", "267", "-10", "15848"],
    ];
    // Floor 5: the three portal spots, the six orders and the targets of the three portals.
    private static readonly int[][] s_floor5Spots = [[1498, 59, 1650], [1815, 68, -1334], [-1349, 68, 1101]];
    private static readonly int[][] s_floor5Orders = [[0, 1, 2], [0, 2, 1], [1, 2, 0], [1, 0, 2], [2, 0, 1], [2, 1, 0]];
    private static readonly string[][] s_floor5Dests = [["7086", "140", "73"], ["69", "140", "-7092"], ["-7089", "140", "-71"]];
    // Floor 6: the south and west waves, the four outer portals {actor, x, z}.
    private static readonly string[] s_floor6South =
        ["MOB_TQ_SNAKEGENERAL", "MOB_TQ_SNAKEGENERAL_CLON", "MOB_TQ_SNAKEGENERAL_CLON2", "MOB_TQ_SNAKEGENERAL_CLON3"];
    private static readonly string[] s_floor6West =
    [
        "MOB_TQ_TOMBBUGGHOST_CLON2", "MOB_TQ_SNAKESLAVE_CLON2", "MOB_TQ_TOMBBUGGHOST_CLON",
        "MOB_TQ_SNAKEWOMAN_CLON2", "MOB_TQ_TOMBBUGGHOST", "MOB_TQ_SNAKESLAVE_CLON",
        "MOB_TQ_SNAKEWOMAN_CLON", "MOB_TQ_SNAKEDEMON_CLON2", "MOB_TQ_SNAKESLAVE",
        "MOB_TQ_SNAKEDEMON_CLON", "MOB_TQ_SNAKEMAN_CLON2", "MOB_TQ_SNAKEWOMAN",
        "MOB_TQ_SNAKEMAN_CLON", "MOB_TQ_SNAKEDEMON", "MOB_TQ_SNAKEMAN",
    ];
    private static readonly string[][] s_floor6Portals =
    [
        ["Chins_Floor6_Portal1", "4585", "39"],
        ["Chins_Floor6_Portal2", "37", "-4586"],
        ["Chins_Floor6_Portal3", "-4587", "-40"],
        ["Chins_Floor6_Portal5", "-42", "4584"],
    ];

    /// <summary>
    /// CGameWorld_Chins_Floor5::vf47 (0x5EF090) / CGameWorld_Chins_Floor6::vf47 (0x5EF9B0): the
    /// triggered actors of the floor in the layer's actor manager (<see cref="CheckFloor5"/>,
    /// <see cref="CheckFloor6"/>). A missing layer or actor is asserted: 0 (the actors made so far
    /// stay). Else 1.
    /// </summary>
    public override byte CheckWorldLayer(Game game, ushort wWorldID, ushort wLayerID)
    {
        if (GetLayer(wLayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld_Chins::CheckWorldLayer: layer");
            return 0;
        }
        uint dwWorldLayer = GameWorldManager.MakeKey(wWorldID, wLayerID);
        return Kind == GameWorldKind.QinShiFloor5 ? CheckFloor5(layer.ActorManager, dwWorldLayer) : CheckFloor6(layer.ActorManager, dwWorldLayer);
    }

    /// <summary>
    /// CGameWorld_Chins_Floor5::vf47 (0x5EF090): the four guardians (east, south, west, north, one
    /// each, region -32765) trigger the flame master; the flame master (needing the four) opens
    /// three portals to Chins_Floor6 (region -32766) at the three spots in one of the six orders
    /// (rand() % 6, drawn before the portal actor is made). The guardians are started.
    /// </summary>
    private static byte CheckFloor5(TriggeredActorManager mgr, uint dwWorldLayer)
    {
        foreach (string[] guardian in s_floor5Guardians)
        {
            if (mgr.CreateActor(dwWorldLayer, "WaveSpawner", guardian[0]) is not { } guard)
            {
                Diagnostics.AssertFail("CGameWorld_Chins_Floor5::CheckWorldLayer: " + guardian[0]);
                return 0;
            }
            guard.AddMobShowerStep(guardian[1], "1", "-32765", guardian[2], guardian[3], guardian[4])
                 .SetParam("Chins_Floor5_FlameMaster", "Trigger");
        }

        if (mgr.CreateActor(dwWorldLayer, "WaveSpawner", "Chins_Floor5_FlameMaster") is not { } master)
        {
            Diagnostics.AssertFail("CGameWorld_Chins_Floor5::CheckWorldLayer: Chins_Floor5_FlameMaster");
            return 0;
        }
        master.AddMobShowerStep("MOB_TQ_FLAMEMASTER", "1", "-32765", "-1210", "-51", "-932")
              .SetParam("Chins_Floor5_East", "NeededTrigger1")
              .SetParam("Chins_Floor5_West", "NeededTrigger2")
              .SetParam("Chins_Floor5_North", "NeededTrigger3")
              .SetParam("Chins_Floor5_South", "NeededTrigger4")
              .SetParam("Chins_Floor5_Portal", "Trigger");

        int nOrder = Random.Shared.Next(6);
        if (mgr.CreateActor(dwWorldLayer, "PortalSpawner", "Chins_Floor5_Portal") is not { } portal)
        {
            Diagnostics.AssertFail("CGameWorld_Chins_Floor5::CheckWorldLayer: Chins_Floor5_Portal");
            return 0;
        }
        for (int i = 0; i < 3; ++i)
        {
            int[] spot = s_floor5Spots[s_floor5Orders[nOrder][i]];
            portal.AddRuntimePortalStep("Chins_Floor6", "-32765", Itoa(spot[0]), Itoa(spot[1]), Itoa(spot[2]), "-32766",
                                        s_floor5Dests[i][0], s_floor5Dests[i][1], s_floor5Dests[i][2]);
        }
        mgr.PushInitialize("Chins_Floor5_East", "Chins_Floor5_West", "Chins_Floor5_North", "Chins_Floor5_South");
        return 1;
    }

    /// <summary>
    /// CGameWorld_Chins_Floor6::vf47 (0x5EF9B0): the black snake (east) opens portal 1, the snake
    /// general and his three clones (south) portal 2, fifteen groups of five (west) portal 3, the
    /// white snake (north) portal 5 (region -32766); portals 1, 2, 3 and 5 lead to the centre
    /// ("this" instance) and trigger portal 4 there. The four waves are started.
    /// </summary>
    private static byte CheckFloor6(TriggeredActorManager mgr, uint dwWorldLayer)
    {
        if (mgr.CreateActor(dwWorldLayer, "WaveSpawner", "Chins_Floor6_East") is not { } east)
            return FailFloor6("Chins_Floor6_East");
        east.AddMobShowerStep("MOB_TQ_BLACKSNAKE", "1", "-32766", "8207", "132", "-10")
            .SetParam("Chins_Floor6_Portal1", "Trigger");

        if (mgr.CreateActor(dwWorldLayer, "WaveSpawner", "Chins_Floor6_South") is not { } south)
            return FailFloor6("Chins_Floor6_South");
        TriggeredActorStep? step = null;
        foreach (string code in s_floor6South)
            step = south.AddMobShowerStep(code, "1", "-32766", "-17", "132", "-8213");
        step!.SetParam("Chins_Floor6_Portal2", "Trigger");

        if (mgr.CreateActor(dwWorldLayer, "WaveSpawner", "Chins_Floor6_West") is not { } west)
            return FailFloor6("Chins_Floor6_West");
        foreach (string code in s_floor6West)
            step = west.AddMobShowerStep(code, "5", "-32766", "-8199", "132", "25");
        step!.SetParam("Chins_Floor6_Portal3", "Trigger");

        if (mgr.CreateActor(dwWorldLayer, "WaveSpawner", "Chins_Floor6_North") is not { } north)
            return FailFloor6("Chins_Floor6_North");
        north.AddMobShowerStep("MOB_TQ_WHITESNAKE", "1", "-32766", "37", "132", "8199")
             .SetParam("Chins_Floor6_Portal5", "Trigger");

        foreach (string[] entry in s_floor6Portals)
        {
            if (mgr.CreateActor(dwWorldLayer, "PortalSpawner", entry[0]) is not { } portal)
                return FailFloor6(entry[0]);
            portal.AddRuntimePortalStep("this", "-32766", entry[1], "-49", entry[2], "-32766", "0", "1785", "59")
                  .SetParam("Chins_Floor6_Portal4", "Trigger");
        }

        if (mgr.CreateActor(dwWorldLayer, "PortalSpawner", "Chins_Floor6_Portal4") is not { } centre)
            return FailFloor6("Chins_Floor6_Portal4");
        centre.AddRuntimePortalStep("this", "-32766", "-131", "1890", "2535", "-32766", "-73", "140", "7089");

        mgr.PushInitialize("Chins_Floor6_East", "Chins_Floor6_West", "Chins_Floor6_North", "Chins_Floor6_South");
        return 1;
    }

    private static byte FailFloor6(string actor)
    {
        Diagnostics.AssertFail("CGameWorld_Chins_Floor6::CheckWorldLayer: " + actor);
        return 0;
    }

    // sprintf_s "%d".
    private static string Itoa(int nValue) => nValue.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// CGameWorld_RocFront (GameWorld_Siege.cpp, chunk 80): the front of the Roc mountain
/// (INS_ROC_FRONT). A new layer gets the update handlers of
/// <see cref="RocFrontWorldEventHandlers"/>: the Tahomet Roc spawns with the first player, its
/// death opens the teleport to the Roc front gate and the users are moved there 60 s later.
/// </summary>
/// <remarks>
/// Slot 10 (sub_5EE6B0, the world's reference; asserted for another ID) is the base's lookup.
/// OnObjectEnter (vf14, 0x5FCF30) and OnPCLeave (vf15, 0x5FCF90) only call IsMonster / IsPC
/// past the base (the registrations of the source are empty), so they are the base's. The
/// handlers are given the game of the world manager; a manager made alone (no game) adds none.
/// </remarks>
public sealed class RocFrontGameWorld(RefGameWorld refWorld, GameWorldManager worlds) : GameWorld(refWorld, GameWorldKind.RocFront)
{
    /// <summary>
    /// CGameWorld_RocFront::vf13 (CreateLayer, 0x5FCCA0): the base's layer; a new layer gets
    /// OnUpdate_InitialSpawn and OnUpdate (kind 2, event 19).
    /// </summary>
    public override GameWorldLayer? CreateLayer(ushort wLayerID, uint dwInstanceID, uint dwOpenTime = 0)
    {
        GameWorldLayer? layer = base.CreateLayer(wLayerID, dwInstanceID, dwOpenTime);
        if (layer != null && worlds.Game is { } game)
            RocFrontWorldEventHandlers.InitializeLayer(game, layer);
        return layer;
    }
}

/// <summary>
/// CGameWorld_RocTop (GameWorld_Siege.cpp): the top of the Roc mountain, a public instance world
/// (m_dw3C 1): no riding pet or cart in INS_ROC_TOP (CheckEnter 0x1C30, IsCosRidingAllowed 0), the
/// players counted in the log on entry and leave; the layer check gives the Roc top manager its
/// world key, and the open Roc top world closes 600 s after the last layer was made. A new layer
/// gets its RocTop_* data and update handlers, the Roc and the seal stone monsters their timers
/// and death handlers (<see cref="RocTopWorldEventHandlers"/>).
/// </summary>
/// <remarks>
/// The handlers are given the game of the world manager (<see cref="GameWorldManager.Game"/>); a
/// manager made alone (no game) gives the layers their data only and the monsters no handler.
/// </remarks>
public sealed class RocTopGameWorld(RefGameWorld refWorld, GameWorldManager worlds) : GameWorld(refWorld, GameWorldKind.RocTop)
{
    /// <summary>m_dwCloseTick: when the open Roc top world closes (the tick of the last CreateLayer + 600 s).</summary>
    public uint CloseTick { get; private set; }

    /// <summary>
    /// CGameWorld_RocTop::vf13 (CreateLayer, 0x5FF660): the world's layer; a new layer gets the
    /// RocTop_* data and the update handlers (<see cref="RocTopWorldEventHandlers.InitializeLayer"/>);
    /// in every case the close time is 600 s from now.
    /// </summary>
    public override GameWorldLayer? CreateLayer(ushort wLayerID, uint dwInstanceID, uint dwOpenTime = 0)
    {
        GameWorldLayer? layer = base.CreateLayer(wLayerID, dwInstanceID, dwOpenTime);
        if (layer != null)
            RocTopWorldEventHandlers.InitializeLayer(worlds.Game, layer, worlds.TickSource());
        CloseTick = unchecked(worlds.TickSource() + 600000);
        return layer;
    }

    private bool IsRocTop => Ref.WorldCodeName128 == "INS_ROC_TOP";

    /// <summary>CGameWorld_RocTop::vf48: 0 in INS_ROC_TOP.</summary>
    public override bool IsCosRidingAllowed => !IsRocTop;

    /// <summary>CGameWorld_RocTop::vf20: a player riding or with a cart may not enter INS_ROC_TOP (0x1C30); else the base check.</summary>
    public override byte CheckEnter(PlayerObject player, ushort wLayerID)
    {
        if (IsRocTop && player is PlayerCharacter pc && (pc.CosMgr.Ride != null || pc.CosMgr.Cart != null))
            return unchecked((byte)0x1C30);
        return base.CheckEnter(player, wLayerID);
    }

    /// <summary>CGameWorld_RocTop::vf47: the layer must exist (asserted, 0); the Roc top manager's world key, 1.</summary>
    public override byte CheckWorldLayer(Game game, ushort wWorldID, ushort wLayerID)
    {
        if (GetLayer(wLayerID) == null)
        {
            Diagnostics.AssertFail("CGameWorld_RocTop::CheckWorldLayer: layer");
            return 0;
        }
        worlds.RocTop.SetWorldKey(wWorldID | (uint)wLayerID << 16);
        return 1;
    }

    /// <summary>
    /// CGameWorld_RocTop::vf14 (0x5FFA50): the base entry; a monster gets its handlers
    /// (<see cref="RocTopWorldEventHandlers.AttachMonsterHandlers"/>) and is logged, a player's
    /// layer count is logged.
    /// </summary>
    public override byte OnObjectEnter(ushort wLayerID, GameObject obj)
    {
        byte byResult = base.OnObjectEnter(wLayerID, obj);
        if (obj.IsMonster)
        {
            if (worlds.Game is { } game)
                RocTopWorldEventHandlers.AttachMonsterHandlers(game, obj);
            Diagnostics.Log(0x3000000, $"RocWorldLog MonsterAdvent MonsterCodename: [{obj.Ref?.CodeName128}]");
        }
        if (obj is PlayerObject)
            LogUserCount(wLayerID);
        return byResult;
    }

    /// <summary>CGameWorld_RocTop::vf15: the base leave and the layer count.</summary>
    public override byte OnPlayerLeave(PlayerObject player, ushort wLayerID)
    {
        byte byResult = base.OnPlayerLeave(player, wLayerID);
        LogUserCount(wLayerID);
        return byResult;
    }

    /// <summary>
    /// CGameWorld_RocTop::vf16 (chunk 110): the base update; while the Roc top world is open and its
    /// close time has passed it closes without closing the world (CloseWorld of the manager's key,
    /// flag 0), and the shard manager gets UIIT_MSG_QUEST_ROC_DISAPPEAR.
    /// </summary>
    public override void Update(Game game)
    {
        base.Update(game);
        RocTopManager manager = worlds.RocTop;
        if (manager.Closed != 0 || CloseTick > worlds.TickSource())
            return;
        if (manager.CloseWorld(game, manager.WorldID, manager.LayerID, false))
            RocTopManager.SendNotice(game, RocTopManager.NoticeDisappear);
    }

    // LogRocTopUserCount: "RocWorldInfo Layer : %d UserCount : %d ".
    private void LogUserCount(ushort wLayerID)
    {
        if (GetLayer(wLayerID) is { } layer)
            Diagnostics.Log(LogFlags.Notify, $"RocWorldInfo Layer : {wLayerID} UserCount : {layer.Users.Count} ");
    }
}
