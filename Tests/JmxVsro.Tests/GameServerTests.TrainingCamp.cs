using System.Text.RegularExpressions;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Social.CallUser;
using JmxVsro.GameServer.Social.TrainingCamps;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// Phase 5: the training camps (the shard notices 0x3C80, the login 0x3C81, the invitation 0x7472
// -> 0x3080 type 9 -> 0x7080 -> the camp job 0x7C80 / 0xBC80, the camp chat, the exp buffs of
// 0x7C85) and the party call (0x7519 / 0x751A, the shard manager's 0x3833).
internal static partial class GameServerTests
{
    // The camp tables in memory; the records come from the instance tables of a shard DB without
    // connection (they can build their updates), the selects filter by the numbers of the clause.
    private sealed class FakeCampStore(ShardDb db) : ITrainingCampStore
    {
        public readonly List<InstanceTrainingCamp> Camps = [];
        public readonly List<InstanceTrainingCampMember> Members = [];
        public readonly List<InstanceTrainingCampBuffStatus> Buffs = [];
        public readonly List<string> Updates = [];

        public ShardDb? Db => db;

        public bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord
        {
            long[] n = [.. Regex.Matches(clause, @"-?\d+").Select(m => long.Parse(m.Value))];
            IEnumerable<DBRecord> rows = slot switch
            {
                ShardTableSlot.TrainingCamp when clause.Contains("<>") => Camps.Where(c => c.ID != 0),
                ShardTableSlot.TrainingCamp => Camps.Where(c => c.ID == n[0]),
                ShardTableSlot.TrainingCampMember => Members.Where(m => m.CampID == n[0]),
                ShardTableSlot.TrainingCampBuffStatus => Buffs.Where(b => b.CampID == n[0] && b.RecipientCharID == n[1]).OrderBy(b => b.BuffSlotIdx),
                _ => [],
            };
            list.AddRange(rows.Cast<T>());
            return true;
        }

        public T? CreateRecord<T>(ShardTableSlot slot) where T : DBRecord => db.GetTable(slot)?.CreateRecord<T>();

        public void FreeRecords<T>(ShardTableSlot slot, List<T> list) where T : DBRecord => list.Clear();

        public int Execute(string sql)
        {
            Updates.Add(sql);
            return 1;
        }
    }

    private static DBTimestamp CampTime(DateTime t) => DBTimestamp.FromDateTime(t);

    public static void PlayerTrainingCamp()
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
        DateTime now = new(2026, 12, 1, 12, 0, 0);
        game.LocalNow = () => now;
        ShardDb campDb = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
        Check(campDb.RegisterInstanceTables(), "register the instance tables");
        FakeCampStore store = new(campDb);
        TrainingCampManager camps = game.TrainingCamps;
        camps.Store = store;
        camps.QueryPoster = (job, _) =>
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            job.ReturnToPool();
            return true;
        };
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 200000);
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1005f, 1000);
        TradePlayer c = TradeEnter(game, services, 902, "Carol", 1010f, 1000);
        foreach (TradePlayer p in new[] { a, b, c })
            game.IndexPlayerCharID(p.Pc);
        a.Pc.Params.Set(ParamID.Level, ParamCategory.Base, 0, 60f);
        b.Pc.Params.Set(ParamID.Level, ParamCategory.Base, 0, 20f);

        // The camp 5 with its leader Alice (six empty buff slots).
        InstanceTrainingCamp campRecord = store.CreateRecord<InstanceTrainingCamp>(ShardTableSlot.TrainingCamp)!;
        campRecord.ID = 5;
        campRecord.CreationDate = CampTime(now.AddDays(-10));
        campRecord.Rank = 5;
        store.Camps.Add(campRecord);
        InstanceTrainingCampMember leader = store.CreateRecord<InstanceTrainingCampMember>(ShardTableSlot.TrainingCampMember)!;
        leader.CampID = 5;
        leader.CharID = 900;
        leader.CharName = "Alice";
        leader.MemberClass = 0;
        leader.JoinDate = CampTime(now.AddDays(-10));
        store.Members.Add(leader);
        for (byte i = 0; i < 6; ++i)
            store.Buffs.Add(NewCampBuff(store, 900, i, 0, 0, new DateTime(2000, 1, 1)));

        // The shard manager's notice 0x3C80 {0, camp}: the camp is loaded with its leader.
        PartyShard(game, TrainingCampOpcodes.Notice, Bytes((byte)0, 5u));
        Check(camps.FindCampByID(5) is { } camp && camps.FindCampByCharID(900) == camp && camp.Leader == leader, "camp 5 loaded");

        // Alice logs in: the camp takes her, 0x3C81 {the camp} to her.
        Check(camps.OnPlayerLogin(a.Pc) && a.Pc.TrainingCamp?.GetID() == 5 && a.Pc.GetTrainingCampID() == 5, "Alice in camp 5");
        Only(TradeClient(a), TrainingCampOpcodes.LoginInfo, "login info");

        // Carol without a camp: the leave and kick are refused 0x680B; the chat 0x200F.
        TradeSend(game, c, TrainingCampOpcodes.LeaveReq);
        Check(Only(TradeClient(c), TrainingCampOpcodes.LeaveAck, "leave").SequenceEqual(Bytes((byte)2, (ushort)0x680B)), "0xB474 {2, 0x680B}");
        TradeSend(game, c, TrainingCampOpcodes.KickReq, Str("Bob"));
        Check(Only(TradeClient(c), TrainingCampOpcodes.KickAck, "kick").SequenceEqual(Bytes((byte)2, (ushort)0x680B)), "0xB473 {2, 0x680B}");
        TradeSend(game, c, 0x7025, Concat(Bytes((byte)16, (byte)1), Str("hi")));
        Check(Only(TradeClient(c), 0xB025, "chat").AsSpan(0, 3).SequenceEqual(Bytes((byte)2, (ushort)0x200F)), "0xB025 {2, 0x200F}");

        // Alice kicks an unknown member: 0xB473 {2, 0x6815}; herself: 0x6816.
        TradeSend(game, a, TrainingCampOpcodes.KickReq, Str("Nobody"));
        Check(Only(TradeClient(a), TrainingCampOpcodes.KickAck, "kick unknown").SequenceEqual(Bytes((byte)2, (ushort)0x6815)), "0xB473 {2, 0x6815}");
        TradeSend(game, a, TrainingCampOpcodes.KickReq, Str("alice"));
        Check(Only(TradeClient(a), TrainingCampOpcodes.KickAck, "kick self").SequenceEqual(Bytes((byte)2, (ushort)0x6816)), "0xB473 {2, 0x6816}");

        // The leader's request 0x7471 within the camp's first week... the camp is ten days old: the job 1.
        TradeSend(game, a, TrainingCampOpcodes.B471Req);
        Check(relayed.Count == 1 && relayed[0].Opcode == TrainingCampOpcodes.JobRequest
              && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)1), Id(a.Pc), Bytes(5u, 900u))), "0x7C80 {1, owner, camp, CharID}");
        relayed.Clear();
        PartyShard(game, TrainingCampOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
        Check(Only(TradeClient(a), TrainingCampOpcodes.B471Ack, "B471").SequenceEqual(Bytes((byte)1)), "0xB471 {1}");

        // The invitation of Bob: the question 0x3080 {9, Alice, "Alice"} to him.
        TradeSend(game, a, TrainingCampOpcodes.InviteReq, Id(b.Pc));
        byte[] question = Only(TradeClient(b), 0x3080, "invitation");
        Check(question[0] == 9 && question.AsSpan(1, 4).SequenceEqual(Id(a.Pc)) && question.AsSpan(5).SequenceEqual(Str("Alice")), "0x3080 {9, Alice, \"Alice\"}");
        TradeClient(a);

        // Bob's yes: the join job 0x7C80 {2, owner, camp, Bob's JID} to the shard manager.
        TradeSend(game, b, 0x7080, 1, 1);
        Check(relayed.Count == 1 && relayed[0].Opcode == TrainingCampOpcodes.JobRequest
              && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)2), Id(a.Pc), Bytes(5u, 901u))), "0x7C80 {2, owner, camp, JID}");
        relayed.Clear();

        // The shard manager adds Bob (0x3C80 {2, ...}: a trainee with the save-up buff on and a
        // donor buff of Alice), then answers the job: 0x3C80 {10, 1, the camp} to Bob.
        store.Buffs.Add(NewCampBuff(store, 901, 0, 1, 0, now.AddMinutes(-30)));
        store.Buffs.Add(NewCampBuff(store, 901, 1, 4, 900, now.AddMinutes(-20)));
        PartyShard(game, TrainingCampOpcodes.Notice, Concat(Bytes((byte)2, 5u, 5u, 901u, 1907u), Str("Bob"), Bytes((byte)2, (byte)20),
                                                               CampTimestampBytes(now), Bytes((byte)20, (byte)20, 0u)));
        Check(camps.FindCampByCharID(901) != null && camps.FindCampByID(5)!.FindMember(901) is { IsTrainee: true }, "Bob a member");
        PartyShard(game, TrainingCampOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1)));
        byte[] joined = Only(TradeClient(b), TrainingCampOpcodes.Notice, "joined");
        Check(joined.AsSpan(0, 2).SequenceEqual(Bytes((byte)10, (byte)1)) && b.Pc.TrainingCamp?.GetID() == 5, "0x3C80 {10, 1, ...} and Bob in camp 5");
        Check(relayed.Count == 1 && relayed[0].Opcode == TrainingCampOpcodes.MemberChange && Payload(relayed[0])[0] == 13, "0x7C81 {13, ...} position");
        relayed.Clear();

        // The camp chat: 0x7C81 {6, camp, 16, name, text}.
        TradeSend(game, b, 0x7025, Concat(Bytes((byte)16, (byte)1), Str("hi")));
        Check(relayed.Count == 1 && Payload(relayed[0]).SequenceEqual(Concat(Bytes((byte)6, 5u, (byte)16), Str("Bob"), Str("hi"))), "0x7C81 {6, 5, 16, Bob, hi}");
        relayed.Clear();
        TradeClient(b);

        // Bob's login: his donor buff 0xB483 {1, 1, {1420, 900, points}} and the save-up buff 0x3C82 {1, 1410, points}.
        Check(camps.OnPlayerLogin(b.Pc), "Bob logs in");
        var login = TradeClient(b);
        Check(Only(login, TrainingCampOpcodes.ExpBuffAck, "donor buffs").SequenceEqual(Bytes((byte)1, (byte)1, 1420u, 900u, 0u)), "0xB483 {1, 1, 1420, 900, 0}");
        Check(Only(login, TrainingCampOpcodes.SaveUpBuffState, "save-up").SequenceEqual(Bytes((byte)1, 1410u, 0u)), "0x3C82 {1, 1410, 0}");

        // The mentor buff 0x7C85 {Bob, donor 900, 50}: the save-up buff ends (0x3C82 {5}) and the
        // donor buff starts again (0xB483 {0, 1, 1440, 900, 50}); both records are saved.
        PartyShard(game, TrainingCampOpcodes.MentorExpBuff, Concat(Str("Bob"), Bytes(900u, 50u)));
        var buffed = TradeClient(b);
        Check(Only(buffed, TrainingCampOpcodes.SaveUpBuffState, "save-up end").SequenceEqual(Bytes((byte)5)), "0x3C82 {5}");
        Check(Only(buffed, TrainingCampOpcodes.ExpBuffAck, "donor buff").SequenceEqual(Bytes((byte)0, (byte)1, 1440u, 900u, 50u)), "0xB483 {0, 1, 1440, 900, 50}");
        Check(store.Updates.Count == 2, $"two buff updates (got {store.Updates.Count})");

        // Bob leaves within his first day: 0xB474 {2, 0x6821}; Alice may not leave: 0x6816.
        TradeSend(game, b, TrainingCampOpcodes.LeaveReq);
        Check(Only(TradeClient(b), TrainingCampOpcodes.LeaveAck, "first day").SequenceEqual(Bytes((byte)2, (ushort)0x6821)), "0xB474 {2, 0x6821}");
        TradeSend(game, a, TrainingCampOpcodes.LeaveReq);
        Check(Only(TradeClient(a), TrainingCampOpcodes.LeaveAck, "leader").SequenceEqual(Bytes((byte)2, (ushort)0x6816)), "0xB474 {2, 0x6816}");

        // A failed job: the shard manager's {job, 2, error} answers the requester.
        TradeSend(game, a, TrainingCampOpcodes.B471Req);
        relayed.Clear();
        PartyShard(game, TrainingCampOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)2, (ushort)0x6812)));
        Check(Only(TradeClient(a), TrainingCampOpcodes.B471Ack, "B471 failed").SequenceEqual(Bytes((byte)2, (ushort)0x6812)), "0xB471 {2, 0x6812}");

        // The party call without a party: 0xB51A {2, 0x1C33}; the call of the shard manager's
        // answer 7: 0xB51C {2, 0x1C29}; a missing world 2.
        TradeSend(game, a, CallUserOpcodes.PartyCallMemberReq, Bytes(901u));
        Check(Only(TradeClient(a), CallUserOpcodes.PartyCallMemberAck, "party call").SequenceEqual(Bytes((byte)2, (ushort)0x1C33)), "0xB51A {2, 0x1C33}");
        PartyShard(game, CallUserOpcodes.ShardNotice, Concat(Bytes((byte)4, (byte)7, 900u, 0x10001u, (ushort)25000), new byte[12], Bytes(5u)));
        Check(Only(TradeClient(a), CallUserOpcodes.TeleportAck, "teleport answer").SequenceEqual(Bytes((byte)2, (ushort)0x1C29)), "0xB51C {2, 0x1C29}");
        PartyShard(game, CallUserOpcodes.ShardNotice, Concat(Bytes((byte)4, (byte)1, 900u, 0x1FFFFu, (ushort)25000), new byte[12], Bytes(5u)));
        Check(Only(TradeClient(a), CallUserOpcodes.TeleportAck, "no world").SequenceEqual(Bytes((byte)2, (ushort)2)), "0xB51C {2, 2}");
        Check(CallUserManager.ToErrorCode(0x16) == 0x1C2B && CallUserManager.ToErrorCode(0x99) == 2, "ToErrorCode");

        // The teleport of kind 1 starts the point teleport of the player (state 1).
        PartyShard(game, CallUserOpcodes.ShardNotice, Concat(Bytes((byte)1, 902u, 0x10001u, (ushort)25000), new byte[12], Bytes(5u)));
        Check(c.Pc.TeleportState == 1, "Carol teleports");

        // Bob logs out: the member loses him and he his camp.
        game.DisconnectPlayer(b.Pc, 4);
        Check(b.Pc.TrainingCamp == null && camps.FindCampByID(5)!.FindMember(901)!.User == null, "logout detaches Bob");

        // The camp is disbanded: Alice loses it, 0x3C80 {1} to her.
        PartyShard(game, TrainingCampOpcodes.Notice, Bytes((byte)1, 5u));
        Check(camps.FindCampByID(5) == null && camps.FindCampByCharID(900) == null && a.Pc.TrainingCamp == null, "camp 5 disbanded");
        Check(!diag.Asserts.Any(t => t.Contains("Camp", StringComparison.OrdinalIgnoreCase)), "no camp asserts: " + string.Join(" | ", diag.Asserts));
    }

    private static InstanceTrainingCampBuffStatus NewCampBuff(FakeCampStore store, int nCharID, byte bySlot, byte byType, int nDonor, DateTime start)
    {
        InstanceTrainingCampBuffStatus buff = store.CreateRecord<InstanceTrainingCampBuffStatus>(ShardTableSlot.TrainingCampBuffStatus)!;
        buff.CampID = 5;
        buff.RecipientCharID = nCharID;
        buff.BuffSlotIdx = bySlot;
        buff.BuffType = byType;
        buff.DonorCharID = nDonor;
        buff.StartingTime = CampTime(start);
        buff.ClearAllDirty();
        return buff;
    }

    // A TIMESTAMP_STRUCT of 16 bytes.
    private static byte[] CampTimestampBytes(DateTime t) =>
        Bytes((ushort)t.Year, (ushort)t.Month, (ushort)t.Day, (ushort)t.Hour, (ushort)t.Minute, (ushort)t.Second, 0u);
}
