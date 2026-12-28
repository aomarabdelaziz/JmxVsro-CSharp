using JmxVsro.BSNet;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Instances;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.Tests;

// Phase 7, the instances: the world result codes, the data driven world parameters and its entry
// checks, the layer jobs of the shard manager (0x3C15) with the box office and the public
// instances, and the statements of the instance world record job.
internal static partial class GameServerTests
{
    private static void AddWorldConfig(ReferenceData refData, string group, string name, string type, string value) =>
        refData.AddGameWorldConfig(new RefGameWorldConfig { GroupCodeName128 = group, ValueCodeName128 = name, Type = type, Value = value });

    // Two NormalizeA worlds: 2 (INS_A, public, level 30+, squad 8, untouchable 2.5 s) and 3 (INS_LIMIT, private, entry LIMIT).
    private static (Game Game, ReferenceData RefData) InstanceGame()
    {
        ReferenceData refData = CharDataRefData();
        refData.AddGameWorld(new RefGameWorld { ID = 1, WorldCodeName128 = "WORLD_A" });
        refData.AddGameWorld(new RefGameWorld { ID = 2, WorldCodeName128 = "INS_A", WorldMaxCount = 4, Type = 1, ConfigGroupCodeName128 = "GRP_A" });
        refData.AddGameWorld(new RefGameWorld { ID = 3, WorldCodeName128 = "INS_LIMIT", WorldMaxCount = 4, Type = 0, ConfigGroupCodeName128 = "GRP_L" });
        foreach (string group in new[] { "GRP_A", "GRP_L" })
            AddWorldConfig(refData, group, "GAME_WORLD_NORMALIZE_TYPE", "STRING", "GAME_WORLD_NORMALIZE_TYPE_A");
        AddWorldConfig(refData, "GRP_A", "ENTER_LIMIT_CONDITION_LEVEL_MINIMUM_NUM", "INT32", "30");
        AddWorldConfig(refData, "GRP_A", "MAX_SQUAD_MEMBER_COUNT", "INT32", "8");
        AddWorldConfig(refData, "GRP_A", "GAMEWORLD_ENTRY_UNTOUCHABLE_TIME", "FLOAT32", "2.5");
        AddWorldConfig(refData, "GRP_A", "PARTYMONSTER_SPAWN", "STRING", "on");
        AddWorldConfig(refData, "GRP_A", "ENTERWORLD_LIMIT_CONDITION_TRADE", "STRING", "ON");
        AddWorldConfig(refData, "GRP_L", "ENTER_LIMIT_CONDITION_ENTRY", "STRING", "LIMIT");
        Game game = CharDataServices(refData).Game;
        Check(game.Worlds.Initialize(refData, ServerIndexOf(7), 7), "worlds");
        return (game, refData);
    }

    public static void InstanceWorlds()
    {
        using DiagScope diag = new();

        // CGameWorldMgr::ToErrorCode.
        (uint Result, ushort Error)[] codes =
        [
            (2, 3), (6, 3), (7, 0x1C29), (0x0E, 0x1C25), (0x10, 0x1C2F), (0x19, 0x1C2F), (0x1B, 0x1C2F), (0x11, 0x1C27), (0x12, 0x1C28),
            (0x13, 0x1C2A), (0x14, 0x1C2C), (0x15, 0x1C2D), (0x16, 0x1C2B), (0x1C, 0x1C2B), (0x17, 0x1C2E), (0x1D, 0x1C2E), (0x18, 0x1C10),
            (0x1A, 0x1C30), (0x1F, 0x1C32), (1, 2), (0x1E, 2), (0x10017, 0x1C2E),
        ];
        foreach ((uint dwResult, ushort wCode) in codes)
            Check(GameWorldManager.ToErrorCode(dwResult) == wCode, "ToErrorCode " + dwResult);
        Check(GameWorldManager.MakeKey(2, 3) == 0x00030002, "key");

        (Game game, _) = InstanceGame();
        GameWorld? worldA = game.Worlds.FindWorld(2);
        GameWorld? worldL = game.Worlds.FindWorld(3);
        Check(game.Worlds.FindWorld(1) is { } plain && plain.GetType() == typeof(GameWorld) && !plain.IsPublicInstance, "a plain world");
        Check(worldA is NormalizeAGameWorld && worldL is NormalizeAGameWorld && worldA.Manager == game.Worlds, "NormalizeA worlds");

        // LoadParams: values of the config group; "on" is not "ON".
        NormalizeAGameWorld a = (NormalizeAGameWorld)worldA!;
        NormalizeAGameWorld l = (NormalizeAGameWorld)worldL!;
        Check(a.IsPublicInstance && !l.IsPublicInstance, "type 1 public, type 0 private");
        Check(a.LevelMin == 30 && a.LevelMax == 0xFF && a.SquadMax == 8 && a.EntryUntouchableTime == 2.5f && !a.PartyMonsterSpawn && a.LimitTrade
              && a.EnterLimit == "UNLIMITED", "world A parameters");
        Check(l.EnterLimit == "LIMIT" && l.SquadMax == 6 && l.EntryUntouchableTime == 6.0f, "world L parameters");

        // CheckEnter: a level 20 player is below the minimum (20); LIMIT refuses everyone (16). CanEnter answers 0x18F5.
        PlayerCharacter pc = game.CreatePlayer(900, FullCharData())!;
        Check(a.CheckEnter(pc, 0) == 20 && l.CheckEnter(pc, 0) == 16, "entry checks");
        Check(!a.CanEnter(game, pc, out ushort wError) && wError == 0x18F5, "CanEnter refused");

        // The wait response of the wicket's question is registered (query type 7).
        Check(game.Transactions.FindQuery(GameWorldWaitQuery.QueryType) is GameWorldWaitQuery, "query type 7");

        // AQ_GameWorld: the statements of the update and of the last world mark.
        CharInstanceGameWorldData record = new()
        {
            DungeonKeyID = 5, WorldID = 2, LayerID = 3, OpenedTime = DBTimestamp.FromDateTime(new DateTime(2026, 1, 2, 3, 4, 5)),
        };
        GameWorldQueryJob update = new(game);
        Check(update.Init(GameWorldQueryJob.KindUpdate, pc, record)
              && update.Query == "{?=CALL _CharInstanceWorldDataUpdate(77,5,2,3, '2026-01-02 03:04:05',0,0,0,0,0,0,'0-00-00 00:00:00')}", "update: " + update.Query);
        GameWorldQueryJob mark = new(game);
        Check(mark.Init(GameWorldQueryJob.KindMarkLast, pc, record) && mark.Query == "{?=CALL _CharInstanceWorldDataMarkUpLastWorld(77,2,3,1)}", "mark: " + mark.Query);
        Check(!new GameWorldQueryJob(game).Init(2, pc, record), "kind 2 refused");

        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    private static Msg LayerJob(byte byKind, ushort wWorld, ushort wLayer, uint dwInstance = 0, GameWorldCreateParam? param = null)
    {
        Msg msg = new(0x3C15);
        msg.WriteByte(byKind);
        if (byKind is 1 or 2 or 3)
            msg.WriteUInt16(wWorld).WriteUInt16(wLayer);
        if (byKind == 1)
        {
            msg.WriteUInt32(dwInstance).WriteUInt32(0);
            (param ?? new GameWorldCreateParam()).WriteToMsg(msg);
        }
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    public static void InstanceLayerJobs()
    {
        using DiagScope diag = new();
        (Game game, _) = InstanceGame();
        List<Msg> toShard = [];
        game.ShardManagerSender = m => { toShard.Add(m); return true; };
        GameWorld world = game.Worlds.FindWorld(2)!;
        uint dwKey = GameWorldManager.MakeKey(2, 2);

        // Kind 1: the layer opens with its parameters, its wicket (kind 2 collects player 900, state 5 lets nobody in) and its public instance.
        GameWorldCreateParam param = new() { Dw0 = 900, B4 = 2, B12 = 5, Duration = 60000 };
        Msg open = LayerJob(1, 2, 2, 77, param);
        game.OnUnhandledMsg(open);
        GameWorldLayer? layer = world.GetLayer(2);
        Check(open.UnreadSize == 0 && layer != null && layer.InstanceID == 77 && layer.Param.Duration == 60000 && layer.Param.B4 == 2, "layer 2 opened");
        Check(game.Worlds.BoxOffice.FindWicket(dwKey, false) is { } wicket && wicket.DungeonKey == 77 && wicket.JIDs.SequenceEqual([900u]), "wicket");
        Check(game.Worlds.PublicInstances.Find(dwKey) is { } instance && instance.World == world && instance.Layer == layer, "public instance");

        // Kind 3: the layer is closing; empty and its world not served here (no map): nothing is sent.
        game.OnUnhandledMsg(LayerJob(3, 2, 2));
        Check(layer!.IsClosing && toShard.Count == 0, "closing, nothing sent");

        // Kind 2: the layer closes; the public instance and the wicket go.
        game.OnUnhandledMsg(LayerJob(2, 2, 2));
        Check(game.Worlds.PublicInstances.Find(dwKey) == null && !game.Worlds.BoxOffice.Wickets.ContainsKey(dwKey), "closed");

        // A private world gets a wicket and no public instance.
        game.OnUnhandledMsg(LayerJob(1, 3, 1, 5, new GameWorldCreateParam { B4 = 5, B12 = 5 }));
        Check(game.Worlds.BoxOffice.Wickets.ContainsKey(GameWorldManager.MakeKey(3, 1)) && game.Worlds.PublicInstances.Find(GameWorldManager.MakeKey(3, 1)) == null,
              "private world wicket");

        // 0x3CE8 for an unknown layer does nothing.
        Msg remain = new(0x3CE8);
        remain.WriteUInt16(2).WriteUInt16(3).WriteByte(9);
        remain.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(remain);
        Check(remain.UnreadSize == 0, "0x3CE8 read");

        // An unknown kind is logged.
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
        game.OnUnhandledMsg(LayerJob(9, 0, 0));
        Check(diag.Asserts.SequenceEqual(["CGameWorldMgr::OnMsg3C15: kind 9"]) && diag.Logs.Contains("Unknow GameWorldJobNM [9]"), "unknown kind: " + string.Join(" | ", diag.Logs));
    }
}
