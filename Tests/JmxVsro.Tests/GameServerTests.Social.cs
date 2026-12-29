using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// The social / storage leftovers: the guild and alliance crests (jobs 38 .. 41, ToItemResult),
// the master election check (AQ_GuildQuery), the guild war's game world test, the guild chest
// (load, 0x3253 / 0x3255 / 0x3254, the lock release, the gold operations and their statements).
internal static partial class GameServerTests
{
    public static void SocialGuildLeftovers()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, _, _, _) = TradeGame(() => 1000);
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        TradePlayer a = TradeEnter(game, services, 920, "Carol", 1000f, 5000);

        FakeGuildStore store = new();
        InstanceGuild guildRecord = new();
        guildRecord.InitData();
        guildRecord.ID = 60;
        guildRecord.Name = "Hawks";
        guildRecord.Lvl = 1;
        store.Guilds.Add(guildRecord);
        store.Members.Add(GuildMemberRecord(60, 920, "Carol", PlayerGuild.MasterClass, -1));
        game.Guilds.Store = store;
        PartyShard(game, GuildOpcodes.Notify, Bytes((byte)0, 60u));
        Guild guild = game.Guilds.FindGuild(60)!;
        a.Pc.Record.GuildID = 60;
        a.Pc.EnterGuild(game);
        Check(a.Pc.Guild == guild, "Carol in the guild");
        TradeClient(a);
        relayed.Clear();

        // The crests: a guild below level 4 0x4C4A; the item error of the answers.
        Check(game.Guilds.RegisterGuildCrest(null, null) == 2, "no player 2");
        Check(game.Guilds.RegisterGuildCrest(a.Pc, new byte[0x100]) == GuildError.GuildLevel, "crest level 0x4C4A");
        Check(GuildManager.ToItemResult(1) == 1 && GuildManager.ToItemResult(0x4C0D) == 0x18BA && GuildManager.ToItemResult(0x4C1E) == 0x18BC
              && GuildManager.ToItemResult(0x4C2F) == 0x18BD && GuildManager.ToItemResult(0x4C4A) == 0x18BB && GuildManager.ToItemResult(0x4C4E) == 2,
              "ToItemResult");
        guildRecord.Lvl = 4;
        Check(game.Guilds.UnregisterGuildCrest(a.Pc) == GuildError.NoCrest, "no crest 0x4C4F");
        Check(game.Guilds.RegisterGuildCrest(a.Pc, new byte[0x100]) == 1, "crest job 38 started");
        Check(relayed.Count == 1 && relayed[0].Opcode == GuildOpcodes.JobRequest && Payload(relayed[0])[0] == 38, "0x78F7 {38, ..}");
        relayed.Clear();
        // The shard manager's answer ends the player's guild job.
        PartyShard(game, GuildOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
        TradeClient(a);
        guildRecord.CurCrestRev = 1;
        Check(game.Guilds.RegisterGuildCrest(a.Pc, new byte[0x100]) == GuildError.CrestExists, "crest exists 0x4C4E");
        Check(game.Guilds.UnregisterGuildCrest(a.Pc) == 1 && relayed.Count == 1 && Payload(relayed[0])[0] == 39, "crest job 39");
        relayed.Clear();
        PartyShard(game, GuildOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
        TradeClient(a);
        guildRecord.Lvl = 5;
        Check(game.Guilds.RegisterAllianceCrest(a.Pc, new byte[0x100]) == GuildError.NoAlliance, "alliance crest without alliance 0x4C2F");

        // The election check: the statement with the master's CharID and 45, then its answers.
        List<GuildQueryJob> queries = [];
        game.Guilds.QueryPoster = job => { queries.Add(job); return true; };
        ushort wElection = game.Guilds.RequestMasterElection(a.Pc);
        if (wElection == 1)
        {
            Check(queries.Count == 1 && queries[0].Query == "{?=CALL _Guild_Master_Election_Available (920,45)}"
                  && queries[0].JID == 920 && queries[0].GuildID == 60, "election statement: " + (queries.Count > 0 ? queries[0].Query : "none"));
            queries[0].Result = 0;
            game.Guilds.OnQueryDone(queries[0], true);
            Check(Only(TradeClient(a), GuildOpcodes.ElectionAck, "election 0").SequenceEqual(Bytes((byte)2, (ushort)GuildError.Election)), "0xB105 {2, 0x4C33}");
            queries[0].Result = 1;
            game.Guilds.OnQueryDone(queries[0], true);
            Check(relayed.Count == 1 && Payload(relayed[0])[0] == 21, "the job 21 after the check");
            relayed.Clear();
            PartyShard(game, GuildOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
            TradeClient(a);
            game.Guilds.OnQueryDone(queries[0], false);
            Check(Only(TradeClient(a), GuildOpcodes.ElectionAck, "election failed").SequenceEqual(Bytes((byte)2, (ushort)GuildError.Failed)), "0xB105 {2, 2}");
        }
        else
        {
            Check(wElection == GuildError.Election && queries.Count == 0, "election refused before the check: " + wElection.ToString("X4"));
        }

        // The guild chest: the sizes by level, the load, the client messages and the lock release.
        guildRecord.Lvl = 1;
        Check(guild.GetChestSize() == 0, "level 1 no chest");
        guildRecord.Lvl = 2;
        Check(guild.GetChestSize() == 30, "level 2 30 slots");
        guildRecord.Lvl = 5;
        Check(guild.GetChestSize() == 120, "level 5 120 slots");
        guildRecord.Lvl = 2;
        Check(StorageCommands.GuildChestGold(game, a.Pc, new StorageUpdate { Operation = StorageOp.GuildChestDepositGold }) == ChestError.NotLoaded,
              "gold without a guild chest 3");
        // The lock went while the chest was loading: nothing opens.
        Check(guild.LockMember == null && a.Pc.OnGuildChestLoaded(game, new CharacterData(), 777) && !a.Pc.IsGuildChestLoaded
              && a.Pc.GuildChestGold == 0 && TradeClient(a).Count == 0, "without the lock the chest stays closed");
        guild.OnLockChanged(1, 920);
        TradeClient(a);
        Check(a.Pc.OnGuildChestLoaded(game, new CharacterData(), 777), "guild chest loaded");
        Check(a.Pc.IsGuildChestLoaded && a.Pc.GuildChest.Size == 30 && a.Pc.GuildChest.Capacity == 210 && a.Pc.GuildChestGold == 777, "30 of 210 slots, gold 777");
        var chestMsgs = TradeClient(a);
        Check(chestMsgs.Select(m => m.Opcode).SequenceEqual(new ushort[] { 0x3253, 0x3255, 0x3254 })
              && chestMsgs[0].Payload.SequenceEqual(BitConverter.GetBytes(777L)), "0x3253 {777}, 0x3255, 0x3254: " + string.Join(",", chestMsgs.Select(m => m.Opcode.ToString("X4"))));
        Check(!a.Pc.OnGuildChestLoaded(game, new CharacterData(), 1), "a second load fails");

        // The gold operations: outside the NPC menu 0x1834; the gold-only statement of the job.
        StorageUpdate deposit = new() { Operation = StorageOp.GuildChestDepositGold, PC = a.Pc, PC2 = a.Pc };
        deposit.SetCost(0, 100);
        Check(StorageCommands.GuildChestGold(game, a.Pc, deposit) == StorageError.Busy, "not in the menu 0x1834");
        deposit.Slot = StorageOp.None;
        deposit.SrcSlot = StorageOp.None;
        StorageUpdateJob? job = StorageUpdateJob.Create(null, services.Queries, a.Pc, deposit);
        Check(job != null && job.Queries.Count == 1 && job.Queries[0] == "{?=CALL _UPDATE_GUILD_N_CHAR_GOLD (60,777, 920,5000)}",
              "guild gold statement: " + (job != null && job.Queries.Count > 0 ? job.Queries[0] : "none"));

        // The release of the lock clears the guild chest.
        guild.OnLockChanged(2, 920);
        Check(!a.Pc.IsGuildChestLoaded && a.Pc.GuildChestGold == 0, "the lock release clears the guild chest");

        var asserts = diag.Asserts.Where(t => !t.StartsWith("PC_TRIJOB_BLOCK::", StringComparison.Ordinal)).ToList();
        Check(asserts.Count == 0, "no asserts: " + string.Join(" | ", asserts));
    }
}
