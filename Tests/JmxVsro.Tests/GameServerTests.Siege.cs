using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World.Controllers;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerFramework;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// Phase 7: the fortress siege (CSiegeFortressMgr, CSiegeFortress, CGameWorld_Siege, AQ_Siege, the
// siege world context controller and the siege tests of the guild requests).
internal static partial class GameServerTests
{
    private const int SiegeFortressID = 1;

    // The siege tables answer from memory: the fortress rows, the statements and their results.
    private sealed class FakeSiegeStore : ISiegeStore
    {
        public readonly List<InstanceSiegeFortress> Fortresses = [];
        public readonly List<string> Statements = [];
        public readonly List<string> Selects = [];
        public int ExecResult { get; set; }
        public int ProcResult { get; set; }
        public int ProcValue = 1;

        public bool HasTable(ShardTableSlot slot) => true;

        public bool SelectAll<T>(ShardTableSlot slot, List<T> list) where T : DBRecord
        {
            Selects.Add(slot.ToString());
            if (slot == ShardTableSlot.SiegeFortress)
                list.AddRange(Fortresses.Cast<T>());
            return true;
        }

        public bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord
        {
            Selects.Add(slot + " " + clause);
            return true;
        }

        public T? CreateRecord<T>(ShardTableSlot slot) where T : DBRecord => (T)Activator.CreateInstance(typeof(T))!;

        public void FreeRecord(ShardTableSlot slot, DBRecord? record)
        {
        }

        public int Execute(string sql)
        {
            Statements.Add("EXEC " + sql);
            return ExecResult;
        }

        public int ExecuteWithReturnValue(string sql, out int nValue)
        {
            Statements.Add("CALL " + sql);
            nValue = ProcValue;
            return ProcResult;
        }

        public int ExecuteWithParams(string sql, IList<DBParam> parameters)
        {
            Statements.Add("PARAMS " + sql);
            return 0;
        }
    }

    // The local map with world 1 as the fortress world INS_FORT_JA (fortress FORTRESS_JA on the
    // association server CHINA) and world 2 as the fortress's dungeon world.
    private static ReferenceData SiegeMapRefData()
    {
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots(
            (RefTableSlot.Climate, RefEntry(RefTableSlot.Climate, ClimateRow(1, 1))),
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer, DBRow.FromValues(RS("CHINA"), RI(1)))),
            (RefTableSlot.Region, RefEntry(RefTableSlot.Region,
                RegionRow(25000, "CHINA", "JANGAN", 1, 25001), RegionRow(25001, "CHINA", "JANGAN_E", 1, 25000),
                RegionRow(32769, "CHINA", "DUNGEON", 0))),
            (RefTableSlot.GameWorld, RefEntry(RefTableSlot.GameWorld,
                WorldRow(1, "INS_FORT_JA", 0, "GRP_FORT_JA"), WorldRow(2, "INS_DEFAULT", 1, "GRP_FORT_DUNGEON"))),
            (RefTableSlot.GameWorldConfig, RefEntry(RefTableSlot.GameWorldConfig,
                ConfigRow(1, "GRP_FORT_JA", "REF_SIEGE_FORTRESS", "FORTRESS_JA", "STRING"),
                ConfigRow(2, "GRP_FORT_JA", "REF_REGION_BIND_ASSOC_SERVER", "CHINA", "STRING"),
                ConfigRow(3, "GRP_FORT_DUNGEON", "ENTER_GATE_TARGAET_REGION", "25000", "INT32"),
                ConfigRow(4, "GRP_FORT_DUNGEON", "ENTER_GATE_TARGAET_X", "100.5", "FLOAT32"),
                ConfigRow(5, "GRP_FORT_DUNGEON", "ENTER_GATE_TARGAET_Y", "0", "FLOAT32"),
                ConfigRow(6, "GRP_FORT_DUNGEON", "ENTER_GATE_TARGAET_Z", "900", "FLOAT32"))),
            (RefTableSlot.InstanceWorldRegion, RefEntry(RefTableSlot.InstanceWorldRegion,
                DBRow.FromValues(RI(1), RI(25000)), DBRow.FromValues(RI(1), RI(25001)), DBRow.FromValues(RI(1), RI(unchecked((short)32769))))))), "build");
        data.AddSiegeFortress(new RefSiegeFortress { FortressID = SiegeFortressID, CodeName128 = "FORTRESS_JA", LinkedTeleportCodeName = "GATE_FORT_JA", RequestFee = 1000 });
        data.AddSiegeDungeon(new RefSiegeDungeon { FortressID = SiegeFortressID, WorldID = 2 });
        data.AddSiegeTestTeleport(new RefTeleport { ID = 77, CodeName128 = "gate_fort_ja" });
        return data;
    }

    // A 0x385F notice of the shard manager (kind, then the bytes).
    private static Msg SiegeShardMsg(byte byKind, params byte[] payload)
    {
        Msg msg = new(SiegeFortress.MsgSiegeNotify);
        msg.WriteByte(byKind);
        msg.WriteBytes(payload);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    // A request body read by a job of the manager.
    private static Msg SiegeRequest(params byte[] payload)
    {
        Msg msg = new(SiegeCommands.MsgSiegeNpcRequest);
        msg.WriteBytes(payload);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    public static void Siege()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwNow = 100000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, SiegeMapRefData());
        FakeShardQueries db = new();
        services.Queries = db;
        Game game = new(services, () => dwNow) { SelfServerIndex = 1 };
        game.LocalNow = () => new DateTime(2026, 5, 1, 12, 0, 0);
        game.ShardManagerSender = _ => true;
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);

        // CSiegeFortressMgr::Initialize: the fortress rows and their sub records.
        FakeSiegeStore store = new();
        store.Fortresses.Add(new InstanceSiegeFortress { FortressID = SiegeFortressID, GuildID = 0, TaxRatio = 5, Tax = 12345 });
        SiegeFortressManager siege = game.Siege;
        siege.Store = store;
        siege.SelfBodyProvider = () => 99;
        List<SiegeQueryJob> posted = [];
        siege.QueryPoster = job => { posted.Add(job); return true; };
        Check(siege.Initialize(), "initialize: " + string.Join(" | ", diag.Asserts));
        Check(siege.Fortresses.Count == 1 && siege.FindFortress(SiegeFortressID) is { } loaded && loaded.Tax == 12345, "one fortress");
        SiegeFortress fortress = siege.FindFortress(SiegeFortressID)!;
        Check(fortress.GatePointID == 77 && fortress.DungeonGateRegion == 25000 && fortress.DungeonGatePos.X == 100.5f
              && fortress.DungeonWorldKey == 0xFFFF0002u, "the dungeon gate and the gate point");
        Check(store.Selects.Contains("SiegeFortressRequest WHERE FortressID = 1"), "the sub records by FortressID: " + string.Join(" | ", store.Selects));
        Check(diag.Logs.Contains("At initialize Server, Loading Siege data :: CurrentTax = 12345"), "the load log");

        // CGameWorldMgr::Initialize: world 1 is the fortress world with the siege controller.
        Check(game.Worlds.Initialize(refData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        siege.BindWorlds();
        Check(game.Worlds.FindWorld(1) is SiegeGameWorld { Fortress: not null } fortWorld && fortWorld.IsTimerSet(0), "the siege world and its fortress");
        Check(game.Worlds.FindWorld(1)!.Controller is SiegeWorldContextController, "the siege controller");
        Check(fortress.WorldID == 1 && fortress.ServerIndex == 1 && siege.FortressIDOfWorld(1) == SiegeFortressID && siege.FortressIDOfWorld(2) == 0,
              "the fortress of world 1");
        Check(!fortress.IsOnThisServer(game), "the fortress runs on another server");

        TradePlayer aWho = TradeEnter(game, services, 1, "Attacker", 1000f, 0);
        TradePlayer bWho = TradeEnter(game, services, 2, "Defender", 1010f, 0);
        PlayerCharacter a = aWho.Pc, b = bWho.Pc;
        SetTestLevel(a, refData, 30);
        SetTestLevel(b, refData, 30);
        TradeClient(aWho);
        TradeClient(bWho);
        TradeBlocks(blocks);
        WorldContextController controller = a.Controller;
        Check(controller is SiegeWorldContextController, "the players' controller");

        // The shard notices: kind 51 (the request period), 49 (the tax period), 2 (the siege starts).
        siege.OnShardMsg(SiegeShardMsg(51));
        siege.OnShardMsg(SiegeShardMsg(49));
        Check(siege.IsRequestPeriod && siege.IsTaxPeriod && !siege.IsSiegeRunning, "request and tax periods");
        var notices = TradeBlocks(blocks).Where(m => m.Opcode == SiegeFortress.MsgSiegeNotify).ToList();
        Check(notices.Count == 2 && notices[0].Payload[0] == 51 && notices[1].Payload[0] == 49, "0x385F {51} and {49} to the players");

        // The lawful target rule and the attack rule without a siege.
        Check(!controller.IsLawfulTarget(a, b), "no lawful target without a siege");
        Check(controller.CheckAttackable(a, b, 0, out ushort wDefault) == a.CheckAttackableDefault(b, 0, out ushort wExpected) && wDefault == wExpected,
              "without a siege the default attack rule");

        // Kind 7: the tax ratio of a fortress of another server.
        siege.OnShardMsg(SiegeShardMsg(7, Concat(Bytes((uint)SiegeFortressID), Bytes((ushort)12))));
        Check(fortress.TaxRatio == 12, "the tax ratio from the shard");
        byte[] ratio = TradeBlocks(blocks).Single(m => m.Opcode == SiegeFortress.MsgSiegeNotify).Payload;
        Check(ratio.SequenceEqual(Concat([7], Bytes((uint)SiegeFortressID), Bytes((ushort)12))), "0x385F {7, FortressID, ratio}");

        // The NPC jobs: the tax info (kind 0), a ratio out of range (kind 1, 0x2815), the tax
        // collection without the owner guild (kind 2, 0x2806).
        siege.Sub62F4E0(a, SiegeRequest(Bytes((uint)SiegeFortressID)));
        byte[] taxInfo = Only(TradeClient(aWho), SiegeFortress.MsgSiegeAnswer, "the tax info");
        Check(taxInfo.SequenceEqual(Concat([0, 1], Bytes((uint)SiegeFortressID), Bytes((ushort)12), BitConverter.GetBytes(12345L))),
              "0xB05E {0, 1, FortressID, ratio, tax}: " + Convert.ToHexString(taxInfo));
        Check(posted.Count == 1 && posted[0].Kind == SiegeQueryJob.KindTaxAccumulate, "the tax not yet saved is saved");
        RunSiegeJobs(posted);
        Check(store.Statements.Contains("EXEC UPDATE _SiegeFortress SET Tax = 12345 WHERE FortressID = 1"), "QUERY_SIEGE_TAX_ACCUMULATE: " + string.Join(" | ", store.Statements));
        Check(fortress.TaxIncome == 12345, "the saved tax");
        siege.Sub62F640(a, SiegeRequest(Concat(Bytes((uint)SiegeFortressID), Bytes((ushort)30))));
        Check(Only(TradeClient(aWho), SiegeFortress.MsgSiegeAnswer, "the ratio refusal").SequenceEqual(Concat([1, 2], Bytes((ushort)0x2815))), "ratio 30: 0x2815");
        siege.Sub62F7C0(a, SiegeRequest(Concat(Bytes((uint)SiegeFortressID), BitConverter.GetBytes(100L))));
        Check(Only(TradeClient(aWho), SiegeFortress.MsgSiegeAnswer, "the collect refusal").SequenceEqual(Concat([2, 2], Bytes((ushort)0x2806))), "not of the owner guild: 0x2806");
        siege.Sub632020(a, SiegeRequest(Bytes((uint)SiegeFortressID)));
        Check(Only(TradeClient(aWho), SiegeFortress.MsgSiegeAnswer, "the hired NPCs").SequenceEqual(new byte[] { 3, 1, 0 }), "0xB05E {3, 1, NPCHired}");

        // A siege NPC request of an unknown NPC: 0xB05E {kind, 2, the FindInteractionNPC error}.
        TradeSend(game, aWho, SiegeCommands.MsgSiegeNpcRequest, Concat(Bytes(0x7FFFFFF0u), [0]));
        byte[] refused = Only(TradeClient(aWho), SiegeFortress.MsgSiegeAnswer, "the NPC refusal");
        Check(refused.Length == 4 && refused[0] == 0 && refused[1] == 2, "0xB05E {0, 2, error}: " + Convert.ToHexString(refused));

        // Kind 12: a guild's request at a fortress of another server; the guild is in the siege.
        siege.OnShardMsg(SiegeShardMsg(12, Concat(Bytes((uint)SiegeFortressID), Bytes(500u), [0])));
        Check(fortress.FindRequest(500) is { RequestType: 0 } && fortress.IsSiegeGuild(500), "the request of guild 500");
        Check(diag.Asserts.Contains("CSiegeFortress::AddGuildRequest: no guild"), "an unknown guild asserts");
        Check(!siege.IsInSiege(500) && siege.PassesSiegeGuild(500), "no siege yet: the guild passes");

        // Kind 2: the siege starts.
        siege.OnShardMsg(SiegeShardMsg(2));
        Check(siege.IsSiegeRunning, "the siege runs");
        Check(siege.IsInSiege(500) && !siege.PassesSiegeGuild(500) && !siege.Sub635470(500) && siege.PassesSiegeGuild(501),
              "the siege tests of the guild requests");
        // A fortress without an owner has the GuildID 0: a player without a guild is in its siege.
        Check(!siege.PassesSiegeGuild(0), "GuildID 0 matches the fortress without owner (as in the original)");
        GuildCommands.OnGuildLeaveAllianceRequest(game, a, SiegeRequest());
        Check(Only(TradeClient(aWho), 0xB0FC, "the leave alliance refusal").SequenceEqual(Concat([2], Bytes((ushort)0x4C76))), "0x4C76 during the siege");
        GuildCommands.OnGuildKickAllianceGuildRequest(game, a, SiegeRequest(Bytes(501u)));
        Check(Only(TradeClient(aWho), 0xB0FD, "the kick alliance guild refusal").SequenceEqual(Concat([2], Bytes((ushort)0x4C77))), "0x4C77 during the siege");
        TradeBlocks(blocks);

        // The siege attack rule: two players without a guild are of the same guild (0x303C).
        Check(!controller.CheckAttackable(a, b, 0, out ushort wError) && wError == 0x303C, "the same guild ID: 0x303C");
        Check(controller.IsLawfulTarget(a, b) == false, "the same guild ID: not lawful");
        Check(!controller.IsLawfulTarget(a, a), "itself: not lawful");

        // TakeDamageInSiege: the killed player dies in the siege (the wait of 180 ticks).
        b.TakeDamage(game, a, 100000, 0, CharacterObject.HitKindSkill);
        Check(b.LifeState == 2 && b.SiegeResurrectWait == PlayerCharacter.SiegeResurrectSeconds, "dead in the siege, 180 ticks to wait");
        Check(Only(TradeClient(bWho), PlayerCharacter.MsgDeathNotice, "the death notice").Length == 1, "0x3011 to the dead player");
        // CSiegeFortress::OnBattleDeath: the battle records of the victim {0, 1} and the killer {1, 0}.
        Check(posted.Count == 2 && posted.All(j => j.Kind == SiegeQueryJob.KindBattleRecordAdd), "the battle records are added: " + string.Join(", ", posted.Select(j => j.Kind)));
        RunSiegeJobs(posted);
        Check(fortress.FindBattleRecord(b.CharID) is { KillCount: 0, KilledCount: 1 } && fortress.FindBattleRecord(a.CharID) is { KillCount: 1, KilledCount: 0 },
              "the victim's death and the killer's kill");
        Check(a.Record.TotalPK == 0 && b.DeathPvPValue == 6, "no murder in a siege: PvP value 6");

        // The resurrection waits above 165 ticks; the siege tick counts down.
        b.Record.MaxLevel = 10;
        TradeSend(game, bWho, 0x3053, 2);
        Check(b.LifeState == 2, "the resurrection waits during the siege");
        controller.Tick1s(game, b);
        Check(b.SiegeResurrectWait == PlayerCharacter.SiegeResurrectSeconds - 1, "the siege tick counts down");
        b.SiegeResurrectWait = 165;
        TradeSend(game, bWho, 0x3053, 2);
        Check(b.LifeState == 1, "at 165 the resurrection is allowed");

        // Kind 6: the siege ends with its schedule; the requests are cleared.
        byte[] begin = new byte[16], end = new byte[16];
        begin[2] = 5;
        end[2] = 6;
        siege.OnShardMsg(SiegeShardMsg(6, Concat(begin, end)));
        Check(!siege.IsSiegeRunning && fortress.Requests.Count == 0 && siege.PassesSiegeGuild(500), "the siege ended");
        Check(siege.ShardInfo.SiegeBegin.Month == 5 && siege.ShardInfo.SiegeEnd.Month == 6, "the schedule of the next siege");

        // The introduction notice 0x3542 {0, FortressID, text}.
        Msg intro = new(0x3542);
        intro.WriteByte(0);
        intro.WriteUInt32(SiegeFortressID);
        intro.WriteString("Welcome");
        intro.ReadPos = Msg.HeaderSize;
        siege.OnIntroductionMsg(intro);
        Check(fortress.Record!.Introduction == "Welcome", "the introduction");
        Check(diag.Asserts.All(t => !t.Contains("Siege", StringComparison.Ordinal) || t == "CSiegeFortress::AddGuildRequest: no guild"),
              "no other siege assert: " + string.Join(" | ", diag.Asserts));
    }

    // The posted siege queries run on the test's thread, as their overlap task would.
    private static void RunSiegeJobs(List<SiegeQueryJob> jobs)
    {
        SiegeQueryJob[] queued = [.. jobs];
        jobs.Clear();
        foreach (SiegeQueryJob job in queued)
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
        }
    }
}
