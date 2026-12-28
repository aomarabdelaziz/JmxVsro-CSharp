using System.Numerics;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Arena;
using JmxVsro.GameServer.World.Controllers;
using JmxVsro.GameServer.World.FlagEvent;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// Phase 7: the battle arena (CBattleArenaManager, CGameWorld_BattleArena), the flag world
// (CFlagWorldManager, CGameWorld_Flag), their controllers and the free battle teams.
internal static partial class GameServerTests
{
    // The worlds of the arena tests: world 1, the default instance world 2, the score arena 3 (its
    // area ARENA_SCORE served by this server) and the flag world 4.
    private static ReferenceData ArenaRefData()
    {
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots(
            (RefTableSlot.Climate, RefEntry(RefTableSlot.Climate, ClimateRow(1, 1))),
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer,
                DBRow.FromValues(RS("CHINA"), RI(1)), DBRow.FromValues(RS("ARENA_SCORE"), RI(1)))),
            (RefTableSlot.Region, RefEntry(RefTableSlot.Region,
                RegionRow(25000, "CHINA", "JANGAN", 1, 25001), RegionRow(25001, "CHINA", "JANGAN_E", 1, 25000),
                RegionRow(32769, "CHINA", "DUNGEON", 0))),
            (RefTableSlot.GameWorld, RefEntry(RefTableSlot.GameWorld, WorldRow(1, "WORLD", 0), WorldRow(2, "INS_DEFAULT", 1),
                WorldRow(3, "INS_ARENA_SCORE_8", 1), WorldRow(4, "INS_EVENT_RANDOMMATCH", 1))),
            (RefTableSlot.InstanceWorldRegion, RefEntry(RefTableSlot.InstanceWorldRegion,
                DBRow.FromValues(RI(1), RI(25000)), DBRow.FromValues(RI(1), RI(25001)), DBRow.FromValues(RI(1), RI(unchecked((short)32769))))))), "build");
        return data;
    }

    // A shard manager packet as the game receives it.
    private static Msg ShardMsg(ushort wOpcode, byte[] payload)
    {
        Msg msg = new(wOpcode);
        msg.WriteBytes(payload);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    // The world classes, the managers and the shard manager's packets (no local data needed).
    public static void ArenaFlagWorlds()
    {
        using DiagScope diag = new();
        uint dwTick = 100000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, ArenaRefData());
        Game game = new(services, () => dwTick) { SelfServerIndex = 1 };
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7), "worlds");
        Check(game.Worlds.TickSource() == 100000, "the worlds take the game's clock");

        // CGameWorldMgr::Initialize: the classes and controllers of the kinds.
        Check(game.Worlds.FindWorld(3) is BattleArenaWorld && game.Worlds.FindWorld(3)!.Controller is BattleArenaContextController,
              "INS_ARENA_SCORE_8: CGameWorld_BattleArena");
        Check(game.Worlds.FindWorld(4) is FlagEventWorld && game.Worlds.FindWorld(4)!.Controller is FlagWorldContextController,
              "INS_EVENT_RANDOMMATCH: CGameWorld_Flag");
        Check(game.Worlds.FindWorld(1)!.GetType() == typeof(GameWorld) && game.Worlds.FindWorld(2)!.GetType() == typeof(GameWorld), "plain worlds");
        Check(game.Worlds.BattleArenas.HasGameWorld(3) && !game.Worlds.BattleArenas.HasGameWorld(4), "the arena world of this server");

        // The update handlers of a new layer.
        BattleArenaWorld arenaWorld = (BattleArenaWorld)game.Worlds.FindWorld(3)!;
        FlagEventWorld flagWorld = (FlagEventWorld)game.Worlds.FindWorld(4)!;
        Check(arenaWorld.CreateLayer(1, 0) != null && arenaWorld.GetLayerHandlers(1) == 3, "arena layer: OnUpdate_OnPlayStarted, OnUpdate_Arena");
        Check(flagWorld.CreateLayer(1, 0) != null && flagWorld.GetLayerHandlers(1) == 7, "flag layer: InitialSpawn, OnPlayStarted, FlagChecker");
        game.Worlds.Update(game);
        Check(flagWorld.GetLayerHandlers(1) == 7, "a layer without users fires nothing");

        // The tables of the flag world.
        Check(FlagWorldManager.GetFlagPoleCodeName(1, 0) == "NPC_EVENT_FLAGWAR_FLAP_FLAGPOLE_RED"
              && FlagWorldManager.GetFlagPoleCodeName(2, 1) == "NPC_EVENT_FLAGWAR_FLAGPOLE_BLUE"
              && FlagWorldManager.GetFlagPoleCodeName(0, 0) == "NPC_EVENT_FLAGWAR_FLAP_FLAGPOLE_WHITE", "pole code names");
        Check(FlagWorldManager.GetFlagPoleCodeName(3, 0) == "" && diag.Asserts.Count == 1, "an unknown team asserts");
        diag.Asserts.Clear();
        Check(FlagWorldManager.GetTeamPosition(0) == new Vector3(2104f, 0f, -8f) && FlagWorldManager.GetTeamPosition(1) == new Vector3(-183f, 0f, 5f)
              && FlagWorldManager.GetTeamPosition(2) == Vector3.Zero, "team starts");
        Check(FlagWorldMatch.GetTeamSpot(2) == ((ushort)0x8009, new Vector3(339f, 0f, 198f)), "pole spots");
        Check(FlagWorldManager.GetEventMonsterPlace(1).Position == new Vector3(607f, 0f, 200f), "event monster places");

        // 0x34B1: the matches, the event time, the start and the end.
        FlagWorldManager flags = game.Worlds.FlagWorlds;
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)6, (ushort)4, (ushort)1)));
        Check(flags.FindMatch(0x10004) is { WorldID: 4, LayerID: 1 } && flags.HasWorld(0x10004), "kind 6: a match");
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)7, (ushort)4, (ushort)1, 900u)));
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)7, (ushort)4, (ushort)1, 901u)));
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)11, (ushort)4, (ushort)1, 901u)));
        Check(flags.FindMatch(0x10004)!.Members.SequenceEqual([900u]), "kinds 7 / 11: the members");
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)2, 777u)));
        Check(flags.EventTime == 777 && flags.LastTick == 0, "kind 2: the event time");
        Check(flags.State == 0 && flags.TickBase == uint.MaxValue, "not started");
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)4)));
        Check(flags.State == 1 && flags.TickBase == 100000, "kind 4: started now");
        dwTick = 100000 + 10000;
        Check(!flags.IsIntervalElapsed(), "no interval yet");
        dwTick = 100000 + 20001;
        Check(flags.IsIntervalElapsed() && flags.LastTick == 10001 && !flags.IsIntervalElapsed(), "the 10 s interval");
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)12)));
        Check(flags.TickBase == unchecked(dwTick - 1210000), "kind 12: the entry time is over");

        // The entry and the participants.
        flags.OpenEntry(game);
        flags.OpenEntry(game);
        Check(relayed.Count == 1 && relayed[0].Opcode == 0x74B0 && Payload(relayed[0]).SequenceEqual(Bytes((byte)8)) && flags.EntryOpen == 1, "OpenEntry: {8} once");
        relayed.Clear();
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)9)));
        Check(flags.EntryOpen == 0 && relayed.Count == 0 && diag.Asserts.Count == 0, "kind 9: the winners; the entry closes: " + string.Join(" | ", diag.Asserts));
        game.OnUnhandledMsg(ShardMsg(0xB4B0, Bytes((byte)1, 900u, (byte)0)));
        game.OnUnhandledMsg(ShardMsg(0xB4B0, Bytes((byte)1, 902u, (byte)3)));
        Check(flags.IsParticipant(900) && !flags.IsParticipant(902), "0xB4B0 kind 1: result 0 adds");
        game.OnUnhandledMsg(ShardMsg(0xB4B0, Bytes((byte)2, 900u, (byte)0)));
        Check(flags.Participants.Count == 0, "0xB4B0 kind 2: result 0 removes");
        game.OnUnhandledMsg(ShardMsg(0x74B7, Bytes(900u, 901u)));
        Check(relayed.Count == 1 && relayed[0].Opcode == 0xB4B7 && Payload(relayed[0]).SequenceEqual(Bytes(900u, (byte)2, 901u, (byte)2)),
              "0x74B7: offline players are 2");
        relayed.Clear();
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)5)));
        Check(flags.State == 0 && flags.Matches.Count == 0, "kind 5: finished");
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)10)));
        Check(diag.Asserts.Count == 1, "an unknown kind asserts");
        diag.Asserts.Clear();

        // 0x34D2 / 0xB4D0 / 0x74D1: the arenas and the registrations.
        BattleArenaManager arenas = game.Worlds.BattleArenas;
        dwTick = 500000;
        game.OnUnhandledMsg(ShardMsg(0x34D2, Bytes((byte)6, (ushort)3, (ushort)1, (byte)0, (byte)1)));
        Check(arenas.FindArena(0x10003) is BattleArenaInfoPoint { Kind: 0, Type: 1 }, "kind 6: a point arena");
        game.OnUnhandledMsg(ShardMsg(0x34D2, Bytes((byte)7, (ushort)3, (ushort)1, 900u)));
        Check(arenas.FindArena(0x10003)!.Members.Contains(900u), "kind 7: a member");
        Check(!arenas.IsArenaSlotTimeOver(0x10003) && !arenas.IsArenaInPlay(0x10003), "no slot yet");
        game.OnUnhandledMsg(ShardMsg(0x34D2, Bytes((byte)4, (byte)0, (byte)1)));
        Check(diag.Logs.Contains("Battle Arena Start in 10 sec 0 1!!") && !arenas.IsArenaSlotTimeOver(0x10003), "kind 4: the slot starts");
        dwTick += 15001;
        Check(arenas.IsArenaSlotTimeOver(0x10003) && arenas.IsArenaInPlay(0x10003), "15 s later: in play");
        game.OnUnhandledMsg(ShardMsg(0xB4D0, Bytes((byte)1, 900u, (byte)0, (byte)2, (byte)5)));
        Check(arenas.Registered.TryGetValue(900, out uint dwReg) && dwReg == (5u | 2u << 16), "0xB4D0 kind 1: registered");
        game.OnUnhandledMsg(ShardMsg(0xB4D0, Bytes((byte)2, 900u, (byte)0, (byte)2, (byte)5)));
        Check(!arenas.IsRegistered(900) && diag.Asserts.Count == 0, "0xB4D0 kind 2: unregistered");
        game.OnUnhandledMsg(ShardMsg(0x74D1, Bytes((byte)0, (byte)1, 900u)));
        Check(relayed.Count == 1 && relayed[0].Opcode == 0xB4D1 && Payload(relayed[0]).SequenceEqual(Bytes((byte)0, (byte)1, 900u, (byte)3, (byte)0)),
              "0x74D1: an offline player is 3");
        relayed.Clear();
        game.OnUnhandledMsg(ShardMsg(0x34D2, Bytes((byte)5, (byte)0)));
        Check(arenas.Arenas.Count == 0 && relayed.Count == 1 && relayed[0].Opcode == 0x74D0 && Payload(relayed[0]).SequenceEqual(Bytes((byte)17, (byte)0)),
              "kind 5: the arenas close, {17, kind} to the shard manager");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    // The players: the flag world participation, the teams in the state, the attack rules and the
    // free battle teams (local data).
    public static void ArenaFlagPlayers()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        var (game, services, _, blocks, _) = TradeGame(() => dwTick);
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 0);
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1010f, 0);
        blocks.Sent.Clear();

        // The free battle teams (0x7516).
        TradeSend(game, a, 0x7516, 6);
        Check(Only(TradeClient(a), 0xB516, "team 6").SequenceEqual(Bytes((byte)2, (ushort)0x8006)), "a team above 5 joining: 0x8006");
        TradeSend(game, a, 0x7516, 0);
        Check(Only(TradeClient(a), 0xB516, "team 0").SequenceEqual(Bytes((byte)2, (ushort)0x800A)), "the own team: 0x800A");
        TradeSend(game, a, 0x7516, 1);
        Check(TradeClient(a).Count == 0, "no answer to the player");
        var started = TradeBlocks(blocks);
        Check(started.Count(m => m.Opcode == 0x3041 && m.Payload.SequenceEqual(Concat(Id(a.Pc), Bytes((byte)2, (byte)1, (byte)10)))) == 1,
              "0x3041 {game ID, 2, 1, 10} to the region: " + string.Join(",", started.Select(m => m.Opcode.ToString("X4"))));
        TradeSend(game, a, 0x7516, 2);
        Check(Only(TradeClient(a), 0xB516, "state 0x13").SequenceEqual(Bytes((byte)2, (ushort)0x8006)), "while the change runs: another team refused");
        a.Pc.UpdateStateChanges(dwTick);
        a.Pc.UpdateStateChanges(dwTick + 10001);
        Check(a.Pc.FreeBattleTeam == 1 && a.Pc.State13 == 0, "10 s later: team 1");
        Check(TradeBlocks(blocks).Count(m => m.Opcode == 0xB516 && m.Payload.SequenceEqual(Concat(Bytes((byte)1), Id(a.Pc), Bytes((byte)1)))) == 1,
              "0xB516 {1, game ID, 1} to the region");
        TradeSend(game, a, 0x7516, 1);
        Check(Only(TradeClient(a), 0xB516, "same team").SequenceEqual(Bytes((byte)2, (ushort)0x800A)), "the same team: 0x800A");
        b.Pc.SetFreeBattleTeam(1);
        Check(!a.Pc.CheckAttackableDefault(b.Pc, 0, out ushort wTeamError) && wTeamError == 0x3020, "one free battle team: friends (0x3020)");
        b.Pc.SetFreeBattleTeam(2);
        a.Pc.CheckAttackableDefault(b.Pc, 0, out ushort wTeamError2);
        Check(wTeamError2 != 0x3020, $"two teams: no friends (then the field rules: {wTeamError2:X4})");
        a.Pc.SetFreeBattleTeam(0);
        b.Pc.SetFreeBattleTeam(0);
        blocks.Sent.Clear();

        // The flag world participation (0x74B2) and its answers.
        a.Pc.Record.MaxLevel = 10;
        TradeSend(game, a, 0x74B2);
        Check(Only(TradeClient(a), 0x34B1, "below 20").SequenceEqual(Bytes((byte)0xFF, (byte)5)) && relayed.Count == 0, "below max level 20: {0xFF, 5}");
        a.Pc.Record.MaxLevel = 30;
        TradeSend(game, a, 0x74B2);
        Check(relayed.Count == 1 && relayed[0].Opcode == 0x74B0 && Payload(relayed[0]).SequenceEqual(Bytes((byte)1, 900u, (byte)30)),
              "the request: 0x74B0 {1, JID, max level}");
        relayed.Clear();
        game.OnUnhandledMsg(ShardMsg(0xB4B0, Bytes((byte)1, 900u, (byte)0)));
        Check(Only(TradeClient(a), 0x34B1, "joined").SequenceEqual(Bytes((byte)0xFF, (byte)0)), "0xB4B0: {0xFF, result}");
        TradeSend(game, a, 0x74B2);
        Check(relayed.Count == 1 && Payload(relayed[0]).SequenceEqual(Bytes((byte)2, 900u)), "a participant cancels: 0x74B0 {2, JID}");
        relayed.Clear();
        game.OnUnhandledMsg(ShardMsg(0x74B7, Bytes(900u, 5u)));
        Check(relayed.Count == 1 && Payload(relayed[0]).SequenceEqual(Bytes(900u, (byte)1, 5u, (byte)2)), "0x74B7: {JID, 1}, an offline JID 2");
        relayed.Clear();
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)0xFF, 900u, (byte)0x11)));
        Check(Only(TradeClient(a), 0x34B1, "notice").SequenceEqual(Bytes((byte)0xFF, (byte)0x11)), "kind 0xFF: the notice");

        // The team byte of the state: the arena's team, else the flag world's (0xFF in world 1).
        static byte StateTeam(PlayerCharacter pc)
        {
            ByteStream stream = new(0x1000);
            pc.WriteState(stream, 2);
            return stream.Data[^1];
        }
        Check(StateTeam(a.Pc) == 0xFF, "no arena: 0xFF");
        game.OnUnhandledMsg(ShardMsg(0x34D2, Bytes((byte)6, (ushort)1, (ushort)1, (byte)0, (byte)1)));
        BattleArenaInfo arena = game.Worlds.BattleArenas.FindArena(0x10001)!;
        arena.AddTeamMember(900, 1);
        arena.AddTeamMember(901, 0);
        Check(StateTeam(a.Pc) == 1 && StateTeam(b.Pc) == 0, "the arena team");

        // CheckAttackableInBattleArena and the arena's lawful target rule.
        BattleArenaContextController arenaRule = new();
        Check(!arenaRule.CheckAttackable(a.Pc, b.Pc, 0, out ushort wError) && wError == 0x3006, "not in play: 0x3006");
        Check(!arenaRule.IsLawfulTarget(a.Pc, b.Pc), "not in play: not lawful");
        game.OnUnhandledMsg(ShardMsg(0x34D2, Bytes((byte)4, (byte)0, (byte)1)));
        dwTick += 15001;
        Check(arenaRule.CheckAttackable(a.Pc, b.Pc, 0, out wError) && wError == 0, "enemies in play");
        Check(arenaRule.IsLawfulTarget(a.Pc, b.Pc) && !arenaRule.IsLawfulTarget(a.Pc, a.Pc), "lawful; the player himself is not");
        Check(PlayerCharacter.GetAbnormalPvPValue(game, a.Pc, b.Pc) == 2, "GetAbnormalPvPValue: arena enemies 2");
        TradeSend(game, b, 0x7516, 1);
        Check(Only(TradeClient(b), 0xB516, "arena").SequenceEqual(Bytes((byte)2, (ushort)0x8006)), "free battle in an arena: refused");
        game.OnUnhandledMsg(ShardMsg(0x34D2, Bytes((byte)5, (byte)0)));
        Check(StateTeam(a.Pc) == 0xFF, "the arenas closed: 0xFF");
        relayed.Clear();

        // The flag world's attack rule (CGObjPC::vf406) and lawful target rule (vf405).
        FlagWorldContextController flagRule = new();
        Check(!flagRule.CheckAttackable(a.Pc, b.Pc, 0, out wError) && wError == 0, "no flag world: false, no error");
        Check(!flagRule.CheckAttackable(a.Pc, null, 0, out wError) && wError == 0x3006, "no target: 0x3006");
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)6, (ushort)1, (ushort)1)));
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)4)));
        FlagWorldMatch match = game.Worlds.FlagWorlds.FindMatch(0x10001)!;
        match.SetTeamOfJID(900, 0);
        match.SetTeamOfJID(901, 1);
        Check(flagRule.CheckAttackable(a.Pc, b.Pc, 0, out wError) && flagRule.IsLawfulTarget(a.Pc, b.Pc), "two teams: enemies");
        Check(!flagRule.IsFreeForJobMode(a.Pc) && !flagRule.CanEnterJobMode(a.Pc, 1, out wError) && wError == 0x18A2, "no job mode");
        dwTick += 10000;
        Check(PlayerCharacter.GetAbnormalPvPValue(game, a.Pc, b.Pc) == 2, "GetAbnormalPvPValue: flag world enemies 10 s after the start");
        Check(StateTeam(a.Pc) == 0xFF, "world 1: the flag world writes 0xFF");
        TradeSend(game, a, 0x7516, 1);
        Check(Only(TradeClient(a), 0xB516, "flag").SequenceEqual(Bytes((byte)2, (ushort)0x8006)), "free battle in a flag world: refused");
        game.OnUnhandledMsg(ShardMsg(0x34B1, Bytes((byte)5)));
        // The state of a player without a trijob record asserts in PC_TRIJOB_BLOCK (no job here).
        diag.Asserts.RemoveAll(t => t.StartsWith("PC_TRIJOB_BLOCK::WriteToStream", StringComparison.Ordinal));
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
