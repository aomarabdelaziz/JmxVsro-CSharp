using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerFramework;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// The siege quests (SiegeFortressMgr.cpp: GetSiegeQuestType sub_630F90, AddQuestDamage sub_6317D0,
// UpdateTopAttacker sub_631A30, AddQuestKill sub_6319A0, ResetQuestKills sub_631C70,
// ClearQuestDamage sub_631A80, OnQuestKill sub_631050, ClearQuests sub_631D20) and the dungeon
// leave notice CSiegeFortress::SendKind25ToShardManager (sub_61FA80).
internal static partial class GameServerTests
{
    private const int SiegeQuestStruct2Ref = 39001, SiegeQuestStruct3Ref = 39002, SiegeQuestStruct1Ref = 39003,
                      SiegeQuestObject2Ref = 39004, SiegeQuestStruct5Ref = 39005, SiegeQuestObject1Ref = 39006,
                      SiegeQuestObject4Ref = 39007, SiegeQuestStruct4Ref = 39008, SiegeQuestMobRef = 39009,
                      SiegeQuestItemRef = 39010;

    // A character of the reference outside the world (the lookup reads the TypeID only).
    private static MonsterObject SiegeQuestVictim(Game game, ReferenceData refData, int nRefID, uint dwGameID)
    {
        InstanceCOS record = new() { RefCharID = nRefID, HP = 1000, MP = 0 };
        record.ResolveRefObj(refData);
        MonsterObject victim = new(record, 0);
        Check(victim.Initialize(game.Map, dwGameID, 1, 1, 0), "victim " + nRefID);
        return victim;
    }

    public static void SiegeQuests()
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
        List<Msg> toShard = [];
        game.ShardManagerSender = msg => { toShard.Add(msg); return true; };
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);
        (int Ref, ushort TypeID)[] kinds =
        [
            (SiegeQuestStruct2Ref, RefTypeID.Pack(0, 1, 1, 2, 5, 2)), (SiegeQuestStruct3Ref, RefTypeID.Pack(0, 1, 1, 2, 5, 3)),
            (SiegeQuestStruct1Ref, RefTypeID.Pack(0, 1, 1, 2, 5, 1)), (SiegeQuestObject2Ref, RefTypeID.Pack(0, 1, 1, 2, 4, 2)),
            (SiegeQuestStruct5Ref, RefTypeID.Pack(0, 1, 1, 2, 5, 5)), (SiegeQuestObject1Ref, RefTypeID.Pack(0, 1, 1, 2, 4, 1)),
            (SiegeQuestObject4Ref, RefTypeID.Pack(0, 1, 1, 2, 4, 4)), (SiegeQuestStruct4Ref, RefTypeID.Pack(0, 1, 1, 2, 5, 4)),
            (SiegeQuestMobRef, RefTypeID.Pack(0, 1, 1, 2, 1, 1)),
        ];
        foreach (var (nRef, wTypeID) in kinds)
            refData.AddRefObj(new RefObjChar { ID = nRef, CodeName128 = "SIEGE_QUEST_" + nRef, TypeID = wTypeID, Lvl = 1, MaxHP = 1000 });
        refData.AddRefObj(new RefObjItem { ID = SiegeQuestItemRef, CodeName128 = "ITEM_ETC_SIEGE_QUEST_TEST", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50 });
        // Type 1 (a structure of type 2): at 2 kills 3 x GUST_Mob_Exp skill experience, the count starts again.
        refData.AddSiegeTestQuest(new RefSiegeQuest { Service = 1, QuestID = 801, QuestName = "SQ_GATE", QuestType = 1, RewardConditionTargetCount = 2, IsAccumulation = 0 });
        refData.AddSiegeTestQuestReward(new RefSiegeQuestReward { Service = 1, QuestID = 801, RewardType = 2, RewardRefID = 0, RewardValue = 3 });
        // Type 7 (a player): at 1 kill 5 items, the count accumulates.
        refData.AddSiegeTestQuest(new RefSiegeQuest { Service = 1, QuestID = 802, QuestName = "SQ_PC", QuestType = 7, RewardConditionTargetCount = 1, IsAccumulation = 1 });
        refData.AddSiegeTestQuestReward(new RefSiegeQuestReward { Service = 1, QuestID = 802, RewardType = 1, RewardRefID = SiegeQuestItemRef, RewardValue = 5 });
        // Type 4 (a siege object of type 2): at 1 kill 2 items, the count starts again.
        refData.AddSiegeTestQuest(new RefSiegeQuest { Service = 1, QuestID = 803, QuestName = "SQ_RAM", QuestType = 4, RewardConditionTargetCount = 1, IsAccumulation = 0 });
        refData.AddSiegeTestQuestReward(new RefSiegeQuestReward { Service = 1, QuestID = 803, RewardType = 1, RewardRefID = SiegeQuestItemRef, RewardValue = 2 });

        FakeSiegeStore store = new();
        store.Fortresses.Add(new InstanceSiegeFortress { FortressID = SiegeFortressID, GuildID = 0, TaxRatio = 5, Tax = 0 });
        SiegeFortressManager siege = game.Siege;
        siege.Store = store;
        siege.SelfBodyProvider = () => 99;
        siege.QueryPoster = _ => true;
        Check(siege.Initialize(), "initialize: " + string.Join(" | ", diag.Asserts));
        SiegeFortress fortress = siege.FindFortress(SiegeFortressID)!;
        Check(game.Worlds.Initialize(refData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        game.Map.UseAgentLink(new RecordingLink());
        siege.BindWorlds();

        TradePlayer aWho = TradeEnter(game, services, 1, "QuestA", 1000f, 0);
        TradePlayer bWho = TradeEnter(game, services, 2, "QuestB", 1010f, 0);
        PlayerCharacter a = aWho.Pc, b = bWho.Pc;
        game.IndexPlayerCharID(a);
        game.IndexPlayerCharID(b);
        a.Params.Set(ParamID.Level, ParamCategory.Base, 0, 1f);
        a.Params.Update();
        a.UpdateLevelData(refData);
        TradeClient(aWho);
        TradeClient(bWho);

        // GetSiegeQuestType: the structure types 2, 3, 1, the siege object type 2, the structure
        // type 5, the siege object types 1 / 4, a player; 0 for another character, 0 (asserted) for none.
        uint dwGameID = 0x7F000;
        int[] expected = [1, 2, 3, 4, 5, 6, 6, 0, 0];
        for (int i = 0; i < kinds.Length; i++)
        {
            MonsterObject chr = SiegeQuestVictim(game, refData, kinds[i].Ref, ++dwGameID);
            Check(SiegeFortressManager.GetSiegeQuestType(chr) == expected[i], $"quest type of {kinds[i].Ref}: {SiegeFortressManager.GetSiegeQuestType(chr)}");
        }
        Check(SiegeFortressManager.GetSiegeQuestType(a) == 7, "a player is type 7");
        int nAsserts = diag.Asserts.Count;
        Check(SiegeFortressManager.GetSiegeQuestType(null) == 0 && diag.Asserts.Count == nAsserts + 1, "no character: 0, asserted");

        // The victim key: a player's CharID, else the negated game ID.
        MonsterObject gate = SiegeQuestVictim(game, refData, SiegeQuestStruct2Ref, 0x7F100);
        MonsterObject mob = SiegeQuestVictim(game, refData, SiegeQuestMobRef, 0x7F101);
        Check(SiegeFortressManager.GetSiegeQuestKey(a) == a.CharID, "the key of a player");
        Check(SiegeFortressManager.GetSiegeQuestKey(gate) == -0x7F100L, "the key of an object");

        // AddQuestDamage: only a player attacker and a victim with a quest type count.
        siege.AddQuestDamage(gate, a, 50);
        siege.AddQuestDamage(a, mob, 50);
        Check(siege.QuestDamageVictimCount == 0 && siege.FindTopAttacker(a) == null && siege.FindTopAttacker(mob) == null, "no damage counted");
        siege.AddQuestDamage(a, gate, 100);
        Check(siege.FindQuestDamage(gate, a.CharID) is { VictimGameID: 0x7F100, Damage: 100 } da && da.AttackerID == a.CharID, "a's damage");
        Check(siege.FindTopAttacker(gate)?.AttackerID == a.CharID, "a is the top attacker");
        // Another attacker with more damage becomes the top one; the top's own hits keep it.
        siege.AddQuestDamage(b, gate, 150);
        Check(siege.FindTopAttacker(gate)?.AttackerID == b.CharID, "b did more: top");
        siege.AddQuestDamage(a, gate, 60);
        Check(siege.FindQuestDamage(gate, a.CharID)?.Damage == 160 && siege.FindTopAttacker(gate)?.AttackerID == a.CharID, "a did 160: top again");
        siege.AddQuestDamage(b, gate, 5);
        Check(siege.FindTopAttacker(gate)?.AttackerID == a.CharID, "b at 155 stays below");

        // AddQuestKill / ResetQuestKills: types 1 .. 7, a BYTE count; another type asserts.
        nAsserts = diag.Asserts.Count;
        Check(siege.AddQuestKill(a.CharID, 0) == null && siege.AddQuestKill(a.CharID, 8) == null && diag.Asserts.Count == nAsserts + 2, "types 0 / 8 assert");
        Check(siege.AddQuestKill(9999, 3)?.Count == 1 && siege.AddQuestKill(9999, 3) is { Count: 2, QuestType: 3, CharID: 9999 }, "the kills count up");
        siege.ResetQuestKills(3, 9999);
        Check(siege.FindQuestKills(3, 9999)?.Count == 0, "reset to 0");
        nAsserts = diag.Asserts.Count;
        siege.ResetQuestKills(3, 12345);
        Check(diag.Asserts.Count == nAsserts + 1, "an unknown CharID asserts");

        // OnQuestKill type 1: the top attacker a counts the kill, the victim's damage goes.
        int nSExp = a.Record.SExpOffset;
        siege.OnQuestKill(SiegeFortressID, b, gate, 1);
        Check(siege.FindQuestKills(1, a.CharID)?.Count == 1 && siege.FindQuestKills(1, b.CharID) == null, "the top attacker a counts the kill");
        Check(siege.QuestDamageVictimCount == 0 && siege.FindTopAttacker(gate) == null, "the victim's damage is cleared");
        Check(a.Record.SExpOffset == nSExp, "one kill: no reward yet");
        // No top attacker: asserted, nothing counted.
        nAsserts = diag.Asserts.Count;
        siege.OnQuestKill(SiegeFortressID, a, gate, 1);
        Check(diag.Asserts.Count == nAsserts + 1 && siege.FindQuestKills(1, a.CharID)?.Count == 1, "no top attacker asserts");
        // The second kill reaches the target: 3 x GUST_Mob_Exp (10) skill experience, then the count is reset.
        siege.AddQuestDamage(a, gate, 10);
        siege.OnQuestKill(SiegeFortressID, a, gate, 1);
        Check(a.Record.SExpOffset - nSExp == (long)(30 * (double)a.DropRate), $"the skill experience reward: {a.Record.SExpOffset - nSExp}");
        Check(siege.FindQuestKills(1, a.CharID)?.Count == 0, "not accumulated: the count starts again");

        // Type 6 counts only while the siege runs.
        MonsterObject guard = SiegeQuestVictim(game, refData, SiegeQuestObject1Ref, 0x7F102);
        siege.AddQuestDamage(a, guard, 10);
        siege.OnQuestKill(SiegeFortressID, a, guard, 6);
        Check(siege.FindQuestKills(6, a.CharID) == null && siege.FindTopAttacker(guard) != null, "type 6 outside the siege: nothing");
        siege.ShardInfo.SiegeRunning = 1;
        siege.OnQuestKill(SiegeFortressID, a, guard, 6);
        Check(siege.FindQuestKills(6, a.CharID)?.Count == 1 && siege.FindTopAttacker(guard) == null, "type 6 during the siege counts");
        siege.ShardInfo.SiegeRunning = 0;

        // Type 4 (a siege object of type 2): the item cannot be added (the storage job is not
        // posted), so the player gets 0x385F {24} (fortress log "Item" 27); the count starts again.
        MonsterObject ram = SiegeQuestVictim(game, refData, SiegeQuestObject2Ref, 0x7F104);
        siege.AddQuestDamage(a, ram, 20);
        siege.OnQuestKill(SiegeFortressID, a, ram, 4);
        byte[] failed = Only(TradeClient(aWho), SiegeFortress.MsgSiegeNotify, "the item failure notice");
        Check(failed.SequenceEqual(new byte[] { SiegeFortressManager.NotifyQuestItemFailed }) && failed[0] == 24, "0x385F {24}: " + Convert.ToHexString(failed));
        Check(siege.FindQuestKills(4, a.CharID)?.Count == 0, "type 4 not accumulated");

        // Type 7 (a player): the item reward to the solo top attacker (fortress log "Item" 26), no notice.
        services.StorageJobPoster = _ => true;
        siege.AddQuestDamage(a, b, 20);
        siege.OnQuestKill(SiegeFortressID, a, b, 7);
        Check(siege.FindQuestKills(7, a.CharID)?.Count == 1, "the player kill counts (accumulated)");
        Check(Enumerable.Range(0, 45).Any(i => a.Inventory[i] is { } item && item.Record.RefItemID == SiegeQuestItemRef && item.Record.Data == 5), "the reward item is in the inventory");
        Check(TradeClient(aWho).All(m => m.Opcode != SiegeFortress.MsgSiegeNotify), "no 0x385F {24} when the item is added");

        // TakeDamageInSiege: a player's hit on a quest victim counts its damage.
        MonsterObject wall = SiegeQuestVictim(game, refData, SiegeQuestStruct3Ref, 0x7F103);
        wall.TakeDamageInSiege(game, a, 7, 0, CharacterObject.HitKindSkill);
        Check(siege.FindQuestDamage(wall, a.CharID)?.Damage == 7, "the siege damage slot counts the quest damage");

        // ClearQuests (the siege end): every count and damage entry goes; the 7 types stay.
        siege.ClearQuests();
        Check(siege.FindQuestKills(7, a.CharID) == null && siege.QuestDamageVictimCount == 0 && siege.FindTopAttacker(wall) == null, "cleared");
        Check(siege.AddQuestKill(a.CharID, 7)?.Count == 1, "the types are kept after the clear");

        // SendKind25ToShardManager: 0x385F {25, FortressID} to the shard manager.
        toShard.Clear();
        Check(fortress.SendKind25ToShardManager(game) == 1 && toShard.Count == 1, "the dungeon leave notice is sent");
        Msg kind25 = toShard[0];
        kind25.ReadPos = Msg.HeaderSize;
        Check(kind25.Opcode == SiegeFortress.MsgSiegeNotify && kind25.ReadByte() == 25 && kind25.ReadUInt32() == SiegeFortressID, "0x385F {25, FortressID}");
    }
}
