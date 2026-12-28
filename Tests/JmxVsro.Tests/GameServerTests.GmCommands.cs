using JmxVsro.ServerFramework;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands.Gm;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Protocol;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.Tests;

// The GM command request 0x7010 (CGObjPC::OnGMCommandReq, Commands\Gm).
internal static partial class GameServerTests
{
    private const int GmMobRef = 9410;

    // The GM levels of the tests: the IP groups 1 .. 6 hold the security level byBy at level byLevel.
    private static GMLevelManager GmLevels(byte bySecLevel, byte byLevel)
    {
        GMLevelManager levels = new(name => (uint)(name[^1] - '0'), (group, ip) => group == bySecLevel && ip == byLevel);
        levels.Init();
        return levels;
    }

    public static void GmCommandRequests()
    {
        // The command levels (CGMLevelManager::HasCommandLevel).
        GMLevelManager level2 = GmLevels(3, 2);
        Check(level2.HasCommandLevel(4, 3) && !level2.HasCommandLevel(7, 3) && !level2.HasCommandLevel(99, 3) && !level2.HasCommandLevel(4, 1),
              "HasCommandLevel: the level of the security level against the command's");

        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db, _, _) = TradeGame(() => 100000);
        List<Msg> shard = [];
        game.ShardManagerSender = msg => { shard.Add(msg); return true; };
        List<OverlapJobLocal> jobs = [];
        game.TimedJobPoster = job => { jobs.Add(job); return true; };
        TradePlayer gm = TradeEnter(game, services, 1, "Gm", 1000f, 0);
        TradePlayer other = TradeEnter(game, services, 2, "Other", 1005f, 0);
        TradeClient(other);

        static byte[] Ok(ushort w) => [1, (byte)w, (byte)(w >> 8)];
        static byte[] Err(ushort w) => [2, (byte)w, (byte)(w >> 8)];
        static byte[] F(float f) => BitConverter.GetBytes(f);
        void Send(ushort wCommand, params byte[] args) => TradeSend(game, gm, GmCommands.MsgGmCommandRequest, Concat(Bytes(wCommand), args));
        List<byte[]> Answers()
        {
            // The answers 0xB010 (a kill also sends the experience and the like).
            return [.. TradeClient(gm).Where(m => m.Opcode == GmCommands.MsgGmCommandAck).Select(m => m.Payload)];
        }
        // The shard messages since the last call (opcode, payload).
        List<(ushort Opcode, byte[] Payload)> Shard()
        {
            var list = shard.Select(m => (m.Opcode, Payload(m))).ToList();
            shard.Clear();
            return list;
        }
        static byte[] GmLog(string text) => Concat(Bytes((ushort)0x302C, 1u), Str(text));
        static byte[] Relay(ushort wCommand, params byte[] args) => Concat(Bytes((ushort)0x7010, 1u, wCommand), args);

        // No GM level: every command is refused (0x1403), nothing goes to the shard manager.
        Send(4);
        Check(Answers().Single().SequenceEqual(Err(0x1403)) && Shard().Count == 0, "no level: 0x1403");

        // Level 2: command 7 needs 5.
        services.GMLevels = GmLevels(3, 2);
        Send(7, Concat(Bytes((uint)TradePotionRef, (byte)3)));
        Check(Answers().Single().SequenceEqual(Err(0x1403)), "command 7 needs level 5");
        services.GMLevels = GmLevels(3, 6);

        // An unknown command without a level: 0x1403; command 9 has a level but no case: {2, 5} and the empty answer.
        Send(99);
        Check(Answers().Single().SequenceEqual(Err(0x1403)), "command 99: no level");
        Send(9);
        var answers = Answers();
        Check(answers.Count == 2 && answers[0].SequenceEqual(Err(5)) && answers[1].Length == 0 && Shard().Count == 0, "command 9: {2, 5} then the empty answer");

        // 4 ShowMeStatistics.
        Send(4);
        Check(Answers().Single().SequenceEqual(Concat(Ok(4), Bytes(2u, (uint)game.Npcs.Count, 0u))), "ShowMeStatistics answer");
        Check(Shard().Single() is { Opcode: GameOpcodes.ShardRelay } log4 && log4.Payload.SequenceEqual(GmLog($"ShowMeStatistics: [PC: 2, NPC: {game.Npcs.Count}, ItemOnGrd: 0")),
              "ShowMeStatistics log 0x7808 {0x302C, JID, text}");

        // 1 FindPlayer: here, the area name and position; elsewhere, the relay.
        Send(1, Str("Other"));
        string pos = $"Pos of Other: JANGAN ({other.Pc.Place.Position.X:F2}, {other.Pc.Place.Position.Y:F2}, {other.Pc.Place.Position.Z:F2})";
        Check(Answers().Single().SequenceEqual(Concat(Ok(1), Str(pos))), "FindPlayer answer " + pos);
        Check(Shard().Single().Payload.SequenceEqual(GmLog("FindPlayer: " + pos)), "FindPlayer log");
        Send(1, Str("Faraway"));
        Check(Answers().Count == 0 && Shard().Single() is { Opcode: GameOpcodes.ShardRelay } relay1 && relay1.Payload.SequenceEqual(Relay(1, Str("Faraway"))),
              "FindPlayer of a player elsewhere: relayed, no answer");

        // 5 ShowMeCharData; nothing written for a player who is not here.
        Send(5, Str("Other"));
        byte[] stat = Answers().Single();
        Check(stat.AsSpan(0, 3).SequenceEqual(Ok(5)) && System.Text.Encoding.ASCII.GetString(stat, 5, stat.Length - 5).StartsWith("Stat of Other >> Level: ", StringComparison.Ordinal),
              "ShowMeCharData answer");
        Shard();
        Send(5, Str("Nobody"));
        Check(Answers().Single().Length == 0 && Shard().Count == 0, "ShowMeCharData of nobody: the empty answer, no log");

        // 25 / 26 Who.
        Send(25, Str("Nobody"));
        Check(Answers().Single().SequenceEqual(Concat(Bytes((byte)2, (ushort)25), Str("Nobody"), Bytes((ushort)0x1404))), "Who1 of nobody");
        Send(26, Str("Other"));
        Check(Answers().Single().SequenceEqual(Concat(Bytes((byte)1, (ushort)26), Str(GmCommands.NoNickName))), "Who2 without a nick name");
        Check(Shard().Single().Payload.SequenceEqual(GmLog("Who2: Other")), "Who2 log");

        // 13 BanPlayer of nobody.
        Send(13, Str("Nobody"));
        Check(Answers().Single().SequenceEqual(Err(0x1404)), "BanPlayer of nobody: 0x1404");

        // 14 Invisible and back; 15 refused in body mode 2.
        Send(14);
        Check(gm.Pc.BodyMode == 4 && Answers().Single().SequenceEqual(Ok(14)) && Shard().Single().Payload.SequenceEqual(GmLog("Normal: To Invisible")), "Invisible");
        Send(15);
        Check(gm.Pc.BodyMode == 3 && Answers().Single().SequenceEqual(Ok(15)) && Shard().Single().Payload.SequenceEqual(GmLog("Invisible: To Invincible")), "Invincible from Invisible");
        Send(15);
        Check(gm.Pc.BodyMode == 0 && Answers().Single().SequenceEqual(Ok(15)) && Shard().Single().Payload.SequenceEqual(GmLog("Invincible: To Normal")), "Invincible again: normal");
        gm.Pc.SetBodyMode(2, 0xFF, 0f, 0);
        Send(14);
        Check(gm.Pc.BodyMode == 2 && Answers().Single().SequenceEqual(Err(0x1405)) && Shard().Count == 0, "body mode 2: 0x1405");
        gm.Pc.SetBodyMode(0, 0xFF, 0f, 0);

        // 10 SetGameTime: relayed, no answer.
        Send(10, 7);
        var shard10 = Shard();
        Check(Answers().Count == 0 && shard10.Count == 2 && shard10[0].Payload.SequenceEqual(Relay(10, [7])) && shard10[1].Payload.SequenceEqual(GmLog("SetGameTime to 7")),
              "SetGameTime relayed and logged");

        // 17 Recall User: the GM's place and world / layer; with a place of the request, layer 1 of its world.
        Send(17, Str("Other"));
        NavMesh.NavPlace place = gm.Pc.Place;
        var shard17 = Shard();
        Check(Answers().Count == 0 && shard17.Count == 2
              && shard17[0].Payload.SequenceEqual(Concat(Relay(17, Str("Other")), Bytes(place.Region.Value), F(place.Position.X), F(place.Position.Y), F(place.Position.Z), Bytes(0x00010001u)))
              && shard17[1].Payload.SequenceEqual(GmLog("Recall User: Other")), "Recall User relay");
        Send(17, Concat(Str("Other"), Bytes((ushort)25001), F(1f), F(2f), F(3f), Bytes((ushort)5)));
        Check(Shard()[0].Payload.SequenceEqual(Concat(Relay(17, Str("Other")), Bytes((ushort)25001), F(1f), F(2f), F(3f), Bytes(0x00010005u))), "Recall User to a place");
        Send(17, Str(new string('x', 0x14)));
        var shard17b = Shard();
        Check(shard17b.Count == 1 && shard17b[0].Payload.SequenceEqual(GmLog("Recall User: " + new string('x', 0x14))), "Recall User: a long name only logs");

        // 18 Recall Guild of an unknown guild.
        Send(18, Str("NoGuild"));
        Check(Answers().Single().SequenceEqual(Err(0x1406)), "Recall Guild: 0x1406");

        // 42 / 43 / 48 / 50: the shard manager messages.
        Send(42);
        Check(Answers().Single().SequenceEqual(Ok(42)) && Shard().Single() is { Opcode: GmCommands.MsgShardGm34BB, Payload: [0] }, "42: 0x34BB {0}");
        Send(48, 9);
        Check(Answers().Single().SequenceEqual(Ok(48)) && Shard().Single() is { Opcode: GmCommands.MsgShardGm74B0 } s48 && s48.Payload.SequenceEqual(Concat([3], Bytes(9u))), "48: 0x74B0 {3, DWORD}");
        Send(50, 6, 3, 1);
        Check(Answers().Single().SequenceEqual(Ok(50)) && Shard().Single() is { Opcode: GmCommands.MsgShardGm74D0 } s50
              && s50.Payload.SequenceEqual(Concat([3, 6], Bytes(1u), [3, 1], [gm.Pc.GetMaxLevel()])), "50 kind 6 mode 3: the maximum level");
        Send(50, 1, 2);
        Check(Answers().Single().SequenceEqual(Ok(50)) && Shard().Single().Payload.SequenceEqual(new byte[] { 3, 1, 2 }), "50 kind 1: {3, kind, mode}");
        Send(50, 1, 4);
        Check(Answers().Single().SequenceEqual(Err(50)) && Shard().Count == 0, "50 mode 4: {2, 50}");

        // 32 the siege structure job 10 of an unknown fortress (CSiegeFortressMgr::Sub6341B0, not 1)
        // and an unknown kind: {2, 32}.
        Send(32, Concat([10], Bytes(1u, 2u)));
        Check(Answers().Single().SequenceEqual(Err(32)) && !diag.Logs.Any(l => l.Contains("Not ported yet: the siege structure jobs")), "32 kind 10: {2, 32}");
        Send(32, 3);
        Check(Answers().Single().SequenceEqual(Err(32)), "32 unknown kind");

        // 22 / 55: the event daemons and the triggers.
        Send(22, Str("Job"));
        Check(Answers().Single().SequenceEqual(Ok(22)) && Shard().Single().Payload.SequenceEqual(GmLog("EventDaemon Unregistered: [Job]")), "22 unregister");
        Send(55, Str("NoTrigger"));
        Check(Answers().Single().SequenceEqual(Err(55)), "55 without the trigger: {2, 55}");

        // 28 the quest reset: the statement, {1, 28}; 27 without a quest name: the empty answer.
        Send(28);
        Check(Answers().Single().SequenceEqual(Ok(28)) && jobs.OfType<BrutalQueryJob>().Single().Query == "{CALL _ResetQuestByCharName ( 'Gm' )}", "28: the reset statement");
        jobs.Clear();
        Send(27, Str(""));
        Check(Answers().Single().Length == 0 && jobs.Count == 0, "27 without a quest: nothing");
        Send(30, Str("QNO_X'"));
        Check(jobs.OfType<BrutalQueryJob>().Single().Query == "{CALL _RemoveQuestByCharName ( 'Gm', 'QNO_X'' )}", "30: the names as they are");
        Answers();
        jobs.Clear();

        // 31 the move to an NPC: unknown code name; an NPC in the database (connection 1) of an unknown world.
        Send(31, Str("NPC_NONE"));
        Check(Answers().Single().SequenceEqual(Err(31)), "31 unknown code name");
        RefObjChar npcRef = new() { ID = GmMobRef + 1, CodeName128 = "NPC_CH_O'NE", TypeID = RefTypeID.Pack(0, 1, 1, 2, 2, 0), Rarity = 0 };
        services.RefData.AddRefObj(npcRef);
        db.ParamsResult = (sql, parameters) =>
        {
            parameters[0].Value = 77;
            parameters[1].Value = 25000;
            parameters[2].RealValue = 10.0;
            return 0;
        };
        Send(31, Str("NPC_CH_O'NE"));
        Check(Answers().Single().SequenceEqual(Err(31)) && db.Statements.Contains("PARAMS {CALL _GetNPCPosByCodename ('NPC_CH_O''NE', ?, ?, ?, ?, ? )}"),
              "31 through _GetNPCPosByCodename (quotes doubled), unknown world 77: {2, 31}");
        db.ParamsResult = (_, _) => -1;
        Send(31, Str("NPC_CH_O'NE"));
        Check(Answers().Single().SequenceEqual(Err(31)) && diag.Logs.Any(l => l.Contains("[CGObjPC::OnCommandMoveToNpc] DB Query Error(-1)")), "31 DB error");

        // 7 DropItem: a potion at the GM, {1, 7}.
        int nItems = game.GroundItems.Count;
        Send(7, Concat(Bytes((uint)TradePotionRef, (byte)3)));
        Check(Answers().Single().SequenceEqual(Ok(7)) && game.GroundItems.Count == nItems + 1, "DropItem: one item on the ground");
        var dropped = game.GroundItems.Values.Last();
        Check(dropped.Record.RefItemID == TradePotionRef && dropped.Record.Data == 3 && dropped.PickOwnerJID == 0, "the potion: 3, no pick owner");
        Check(Shard().Single().Payload.SequenceEqual(GmLog("DropItem: [3 of ITEM_ETC_HP_POTION_01]")), "DropItem log");
        Send(7, Concat(Bytes(123456u, (byte)1)));
        Check(Answers().Single().SequenceEqual(Ok(7)) && Shard().Count == 0, "DropItem of an unknown item: {1, 7}, no log");

        // 38 DropRentItem of an unknown rent code.
        Send(38, Concat(Str("RENT_NONE"), [1]));
        Check(Answers().Single().SequenceEqual(Err(38)), "38 unknown rent code");

        // 6 SummonMonster: no RefObjID / not a monster {2, 6}.
        Send(6, Concat(Bytes(0u, (byte)1)));
        Check(Answers().Single().SequenceEqual(Err(6)), "6 without a RefObjID");
        Send(6, Concat(Bytes((uint)TradePotionRef, (byte)1)));
        Check(Answers().Single().SequenceEqual(Err(6)), "6 of an item");

        // 20 KillMob: a monster takes its whole HP; an unknown object ends at once.
        RefObjChar mobRef = new() { ID = GmMobRef, CodeName128 = "MOB_GM_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 1, MaxHP = 100 };
        services.RefData.AddRefObj(mobRef);
        RefTactics tactics = new() { TacticsID = 9411, Dw04 = GmMobRef };
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, gm.Pc.Place, 0f, 0)!;
        Shard();
        Send(20, Concat(Bytes(mob.GameID), [0]));
        Check(Answers().Single().SequenceEqual(Ok(20)) && mob.LifeState == 2 && Shard().Single().Payload.SequenceEqual(GmLog("KillMob: [MOB_GM_TEST]")), "KillMob: dead");
        Send(20, Concat(Bytes(0xFFFFFFF0u), [0]));
        Check(Answers().Count == 0 && Shard().Count == 0, "KillMob of an unknown object: no answer, no log");
    }
}
