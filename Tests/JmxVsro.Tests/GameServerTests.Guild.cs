using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// Phase 5: the guilds: the shard notices 0x38F5 (a guild created, a member joined, the chat), the
// guild data of a member, the guild chat (0x7025 type 5 -> 0x78FE {7}), the invitation (0x70F3 ->
// 0x3080 type 5 -> 0x7080 -> the job 2 0x78F7 / 0xB8F7) and the vote notice 0x3908.
internal static partial class GameServerTests
{
    // The guild tables in memory: no database is touched.
    private sealed class FakeGuildStore : IGuildStore
    {
        public readonly List<InstanceGuild> Guilds = [];
        public readonly List<InstanceGuildMember> Members = [];

        public bool LoadGuilds(List<InstanceGuild> list) { list.AddRange(Guilds); return true; }
        public bool LoadAlliances(List<InstanceAlliedClan> list) => true;
        public bool LoadWars(List<InstanceGuildWar> list) => true;
        public bool LoadGuildById(uint dwGuildID, List<InstanceGuild> list) { list.AddRange(Guilds.Where(g => g.ID == (int)dwGuildID)); return true; }
        public bool LoadMembers(uint dwGuildID, List<InstanceGuildMember> list) { list.AddRange(Members.Where(m => m.GuildID == (int)dwGuildID)); return true; }
        public int DeleteGPHistory(uint dwGuildID, out long value) { value = 0; return 1; }
        public bool LoadGPHistory(uint dwGuildID, List<InstanceGPHistory> list) => true;
        public T CreateRecord<T>(ShardTableSlot slot) where T : DBRecord, new() { T record = new(); record.InitData(); return record; }
    }

    private static InstanceGuildMember GuildMemberRecord(int nGuildID, int nCharID, string name, byte byClass, int nPermission)
    {
        InstanceGuildMember record = new();
        record.InitData();
        record.GuildID = nGuildID;
        record.CharID = nCharID;
        record.CharName = name;
        record.MemberClass = byClass;
        record.CharLevel = 30;
        record.Permission = nPermission;
        return record;
    }

    public static void PlayerGuildFlow()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, _, blocks, _) = TradeGame(() => 1000);
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        TradePlayer a = TradeEnter(game, services, 910, "Alice", 1000f, 1000);
        TradePlayer b = TradeEnter(game, services, 911, "Bob", 1005f, 1000);
        blocks.Sent.Clear();

        FakeGuildStore store = new();
        InstanceGuild guildRecord = new();
        guildRecord.InitData();
        guildRecord.ID = 50;
        guildRecord.Name = "Wolves";
        guildRecord.Lvl = 1;
        store.Guilds.Add(guildRecord);
        store.Members.Add(GuildMemberRecord(50, 910, "Alice", PlayerGuild.MasterClass, -1));
        game.Guilds.Store = store;

        // The shard manager's notice of a new guild {0, guild}: loaded from the store.
        PartyShard(game, GuildOpcodes.Notify, Bytes((byte)0, 50u));
        Guild? guild = game.Guilds.FindGuild(50);
        Check(guild != null && guild.Name == "Wolves" && guild.FindMember(910) != null && guild.IsMemberMaster(910), "guild 50 loaded with its master");
        Check(game.Guilds.FindGuildByName("Wolves") == guild, "found by name");

        // The member enters: the guild data 0x34B3, 0x3101 .., 0x34B4 and the guild of the player.
        a.Pc.Record.GuildID = 50;
        a.Pc.EnterGuild(game);
        var aClient = TradeClient(a);
        Check(a.Pc.Guild == guild && a.Pc.GuildID == 50 && a.Pc.GuildName == "Wolves", "Alice in the guild");
        Check(aClient.Any(m => m.Opcode == GuildOpcodes.DataBegin) && aClient.Any(m => m.Opcode == GuildOpcodes.Data)
              && aClient.Any(m => m.Opcode == GuildOpcodes.DataEnd), "guild data sent: " + string.Join(",", aClient.Select(m => m.Opcode.ToString("X4"))));
        blocks.Sent.Clear();

        // The guild chat goes to the shard manager 0x78FE {7, guild, 5, name, text}; Bob has no guild.
        TradeSend(game, a, 0x7025, Concat(Bytes((byte)5, (byte)1), Str("hi")));
        Check(relayed.Count == 1 && relayed[0].Opcode == GuildOpcodes.ShardGuild
              && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)7, 50u, (byte)5), Str("Alice"), Str("hi"))), "guild chat relayed");
        Check(Only(TradeClient(a), 0xB025, "chat answer").SequenceEqual(Bytes((byte)1, (byte)5, (byte)1)), "0xB025 {1, 5, 1}");
        relayed.Clear();
        TradeSend(game, b, 0x7025, Concat(Bytes((byte)5, (byte)1), Str("hi")));
        Check(Only(TradeClient(b), 0xB025, "no guild").SequenceEqual(Bytes((byte)2, (ushort)0x200B, (byte)5, (byte)1)), "0xB025 {2, 0x200B}");
        Check(relayed.Count == 0, "nothing relayed without a guild");

        // The shard manager's chat notice {7, guild, 5, name, text}: 0x3026 to the members.
        PartyShard(game, GuildOpcodes.Notify, Concat(Bytes((byte)7, 50u, (byte)5), Str("Alice"), Str("hi")));
        var chat = TradeBlocks(blocks).Single();
        Check(chat.Opcode == GuildOpcodes.ChatLocal && chat.Payload.SequenceEqual(Concat(Bytes((byte)5), Str("Alice"), Str("hi"))) && chat.Clients.Length == 1, "0x3026 to the member");

        // The invitation: Bob gets the question 0x3080 {5, Alice}; his yes posts the job 2.
        TradeSend(game, a, GuildOpcodes.InviteReq, Id(b.Pc));
        Check(Only(TradeClient(b), 0x3080, "question").SequenceEqual(Concat(Bytes((byte)5), Id(a.Pc))), "0x3080 {5, Alice}");
        TradeSend(game, b, 0x7080, 1, 1);
        Check(relayed.Count == 1 && relayed[0].Opcode == GuildOpcodes.JobRequest
              && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)2), Id(a.Pc), Bytes(50u, 911u))), "0x78F7 {2, Alice, 50, Bob}: "
              + (relayed.Count > 0 ? Convert.ToHexString(Payload(relayed[0])) : "none"));
        relayed.Clear();

        // The member notice {2, guild, member} comes first, then the job answer attaches Bob.
        Msg joined = new(GuildOpcodes.Notify);
        joined.WriteByte(2).WriteUInt32(50).WriteInt32(911).WriteString("Bob").WriteByte(PlayerGuild.DefaultClass).WriteByte(30)
              .WriteInt32(0).WriteInt32(0).WriteInt32(0).WriteInt32(0).WriteInt32(0).WriteString("").WriteInt32(0).WriteByte(0);
        joined.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(joined);
        Check(guild!.FindMember(911) != null, "Bob is a member");
        Check(TradeBlocks(blocks).Any(m => m.Opcode == GuildOpcodes.Notify), "the members hear of Bob");
        PartyShard(game, GuildOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
        var bClient = TradeClient(b);
        Check(b.Pc.Guild == guild && bClient.Any(m => m.Opcode == GuildOpcodes.DataBegin), "Bob attached with the guild data");

        // A vote {1, vote, kind 0, guild, count, CharIDs}: the guild's candidate, 0x3908 {1, ...} to the members.
        blocks.Sent.Clear();
        PartyShard(game, GuildOpcodes.VoteNotify, Bytes((byte)1, 9u, (byte)0, 50u, (byte)2, 910u, 911u));
        Check(game.Votes.FindVote(9) is { GuildID: 50 } && guild.HasMasterCandidate(0), "vote 9 of the guild");
        var voteNotice = TradeBlocks(blocks).Single();
        Check(voteNotice.Opcode == GuildOpcodes.VoteNotify && voteNotice.Clients.Length == 2, "0x3908 to both members");
        TradeSend(game, a, GuildOpcodes.VoteCandidatesReq, Bytes(9u));
        Check(Only(TradeClient(a), 0xB106, "candidates").AsSpan(0, 5).SequenceEqual(Bytes((byte)1, 9u)), "0xB106 {1, 9, ...}");

        // A logout lets the member entry go.
        game.DisconnectPlayer(b.Pc, 1);
        Check(b.Pc.Guild == null && guild.FindMember(911)?.User == null, "Bob detached");
        // The test players have no trade job block and log out with reason 1 (asserts of their own).
        var asserts = diag.Asserts.Where(t => !t.StartsWith("PC_TRIJOB_BLOCK::", StringComparison.Ordinal) && t != "CGObjPC::Disconnect: reason 1").ToList();
        Check(asserts.Count == 0, "no guild asserts: " + string.Join(" | ", asserts));
    }
}
