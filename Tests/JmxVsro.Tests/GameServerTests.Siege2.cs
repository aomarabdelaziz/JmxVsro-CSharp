using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerFramework;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// The fortress war leftovers: the battle records (CSiegeFortress::OnBattleDeath, AddBattleKill,
// WriteBattleRecordToStream, SendFortressInfoC), the dungeon count of a day
// (IsDungeonCountOutdated), the spot tests of the structures (CGame::IsRef0D0FortressFree,
// CGObjChar::CanUseStructure).
internal static partial class GameServerTests
{
    public static void SiegeBattleAndDungeon()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwNow = 100000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, SiegeMapRefData());
        services.Queries = new FakeShardQueries();
        Game game = new(services, () => dwNow) { SelfServerIndex = 1 };
        game.LocalNow = () => new DateTime(2026, 5, 1, 12, 0, 0);
        game.ShardManagerSender = _ => true;
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);

        FakeSiegeStore store = new();
        store.Fortresses.Add(new InstanceSiegeFortress { FortressID = SiegeFortressID, GuildID = 0, TaxRatio = 5, Tax = 0 });
        SiegeFortressManager siege = game.Siege;
        siege.Store = store;
        siege.SelfBodyProvider = () => 99;
        List<SiegeQueryJob> posted = [];
        siege.QueryPoster = job => { posted.Add(job); return true; };
        Check(siege.Initialize(), "initialize: " + string.Join(" | ", diag.Asserts));
        SiegeFortress fortress = siege.FindFortress(SiegeFortressID)!;
        Check(game.Worlds.Initialize(refData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        siege.BindWorlds();

        TradePlayer aWho = TradeEnter(game, services, 1, "Attacker", 1000f, 0);
        TradePlayer bWho = TradeEnter(game, services, 2, "Defender", 1010f, 0);
        PlayerCharacter a = aWho.Pc, b = bWho.Pc;
        TradeClient(aWho);
        TradeClient(bWho);
        TradeBlocks(blocks);

        // IsDungeonCountOutdated: a count made on another day.
        InstanceSiegeFortress record = fortress.Record!;
        record.CreatedDungeonCount = 0;
        Check(!fortress.IsDungeonCountOutdated(game), "no dungeon made: not outdated");
        record.CreatedDungeonCount = 1;
        record.CreatedDungeonTime = DBTimestamp.FromDateTime(new DateTime(2026, 4, 30, 23, 0, 0));
        Check(fortress.IsDungeonCountOutdated(game), "made yesterday: outdated");
        record.CreatedDungeonTime = DBTimestamp.FromDateTime(new DateTime(2026, 5, 1, 1, 0, 0));
        Check(!fortress.IsDungeonCountOutdated(game), "made today: not outdated");

        // The spot tests: an unknown spot is not a free structure spot and cannot be used.
        Check(!siege.IsRef0D0FortressFree(0x7FFFFFF0), "an unknown spot is not free");
        Check(!a.CanUseStructure(game, 0x7FFFFFF0), "an unknown spot cannot be used");

        // No battle record yet: nothing is written.
        Msg none = new(SiegeFortress.MsgSiegeNotify);
        Check(!fortress.WriteBattleRecordToStream(a, none), "no battle record");

        // OnBattleDeath: the victim's record {0, 1} and the killer's {1, 0}, both added at once and
        // saved by QUERY_SIEGE_BATTLE_RECORD_ADD; each player gets 0x385F {17, FortressID, kills, deaths}.
        fortress.OnBattleDeath(game, b, a);
        Check(posted.Count == 2 && posted.All(j => j.Kind == SiegeQueryJob.KindBattleRecordAdd), "two battle records posted");
        Check(fortress.FindBattleRecord(b.CharID) is { KillCount: 0, KilledCount: 1, CurRank: 0 }, "the victim's record");
        Check(fortress.FindBattleRecord(a.CharID) is { KillCount: 1, KilledCount: 0, CurRank: 0 }, "the killer's record");
        byte[] victimNotice = Only(TradeClient(bWho), SiegeFortress.MsgSiegeNotify, "the victim's battle record");
        Check(victimNotice.SequenceEqual(Concat([17], Bytes((uint)SiegeFortressID), Bytes(0u), Bytes(1u))), "0x385F {17, 1, 0, 1}: " + Convert.ToHexString(victimNotice));
        byte[] killerNotice = Only(TradeClient(aWho), SiegeFortress.MsgSiegeNotify, "the killer's battle record");
        Check(killerNotice.SequenceEqual(Concat([17], Bytes((uint)SiegeFortressID), Bytes(1u), Bytes(0u))), "0x385F {17, 1, 1, 0}: " + Convert.ToHexString(killerNotice));

        Msg stream = new(SiegeFortress.MsgSiegeNotify);
        Check(fortress.WriteBattleRecordToStream(a, stream), "the killer's record is written");
        RunSiegeJobs(posted);
        Check(diag.Asserts.All(t => !t.Contains("Siege", StringComparison.Ordinal)), "no siege assert: " + string.Join(" | ", diag.Asserts));
    }
}
