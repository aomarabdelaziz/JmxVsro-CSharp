using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Social.Parties;

namespace JmxVsro.Tests;

// Phase 5: the parties: the invitation (0x7060 -> 0x3080 -> 0x7080), the create job to the shard
// manager (0x7866 / 0xB866), the shard notices (0x3864), the party chat, the leave and the gold
// share.
internal static partial class GameServerTests
{
    // A notice or job answer of the shard manager, handled at once.
    private static void PartyShard(Game game, ushort wOpcode, params byte[] payload)
    {
        Msg msg = new(wOpcode);
        msg.WriteBytes(payload);
        msg.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(msg);
    }

    // The invitation of a to b to a new party of the type, b's yes and the shard manager's party ID.
    private static void OpenParty(Game game, List<Msg> relayed, TradePlayer a, TradePlayer b, byte byType, uint dwPartyID)
    {
        TradeSend(game, a, PartyOpcodes.CreateReq, Concat(Id(b.Pc), Bytes(byType)));
        TradeSend(game, b, 0x7080, 1, 1);
        PartyShard(game, PartyOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1, dwPartyID)));
        Check(a.Pc.PartyID == dwPartyID && b.Pc.PartyID == dwPartyID, "party established");
        relayed.Clear();
        TradeClient(a);
        TradeClient(b);
    }

    public static void PlayerPartyFlow()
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
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 1000);
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1005f, 1000);
        blocks.Sent.Clear();

        // Below level 5 the master is refused: 0xB060 {2, 0x2C0A}.
        TradeSend(game, a, PartyOpcodes.CreateReq, Concat(Id(b.Pc), Bytes((byte)3)));
        Check(Only(TradeClient(a), PartyOpcodes.CreateAck, "level").SequenceEqual(Bytes((byte)2, (ushort)0x2C0A)), "0xB060 {2, 0x2C0A}");
        a.Pc.Params.Set(ParamID.Level, ParamCategory.Base, 0, 10f);
        b.Pc.Params.Set(ParamID.Level, ParamCategory.Base, 0, 10f);

        // The invitation: the target gets the question 0x3080 {2, requester, type}; both ask.
        TradeSend(game, a, PartyOpcodes.CreateReq, Concat(Id(b.Pc), Bytes((byte)3)));
        Check(Only(TradeClient(b), 0x3080, "invitation").SequenceEqual(Concat(Bytes((byte)2), Id(a.Pc), Bytes((byte)3))), "0x3080 {2, Alice, 3}");
        Check(a.Pc.PartyState == 1 && b.Pc.PartyState == 1, "both in party state 1");

        // A no: 0xB060 / 0xB067 {2, 0x2C0C}, both back in state 0, nothing to the shard manager.
        TradeSend(game, b, 0x7080, 1, 0);
        Check(Only(TradeClient(a), PartyOpcodes.CreateAck, "refused").SequenceEqual(Bytes((byte)2, (ushort)0x2C0C)), "requester 0x2C0C");
        Check(Only(TradeClient(b), PartyOpcodes.JoinAck, "refused").SequenceEqual(Bytes((byte)2, (ushort)0x2C0C)), "target 0x2C0C");
        Check(a.Pc.PartyState == 0 && b.Pc.PartyState == 0 && relayed.Count == 0, "refusal clears the states");

        // A yes: the create job 0x7866 {0, owner, type, both members} goes to the shard manager.
        TradeSend(game, a, PartyOpcodes.CreateReq, Concat(Id(b.Pc), Bytes((byte)3)));
        TradeClient(b);
        TradeSend(game, b, 0x7080, 1, 1);
        Check(relayed.Count == 1 && relayed[0].Opcode == PartyOpcodes.JobRequest
              && Payload(relayed[0]).AsSpan(0, 6).SequenceEqual(Concat(Bytes((byte)0), Id(a.Pc), Bytes((byte)3))), "0x7866 {0, Alice, 3, ...}");
        relayed.Clear();

        // The shard manager's answer 0xB866 {job, 1, party ID}: the party with both members.
        PartyShard(game, PartyOpcodes.JobAnswer, Concat(Id(a.Pc), Bytes((byte)1, 77u)));
        var aClient = TradeClient(a);
        var bClient = TradeClient(b);
        Check(Only(aClient, PartyOpcodes.CreateAck, "created").SequenceEqual(Bytes((byte)1, 900u)), "0xB060 {1, 900}");
        Check(Only(bClient, PartyOpcodes.JoinAck, "joined").SequenceEqual(Bytes((byte)1, 901u)), "0xB067 {1, 901}");
        Check(aClient.Any(m => m.Opcode == PartyOpcodes.Info) && bClient.Any(m => m.Opcode == PartyOpcodes.Info), "0x3065 to both");
        Check(game.Parties.Count == 1 && a.Pc.PartyID == 77 && b.Pc.PartyID == 77, "party 77");
        Check(a.Pc.IsPartyMaster && !b.Pc.IsPartyMaster && a.Pc.PartyState == 2 && b.Pc.PartyState == 2, "master and states");
        Check(game.Parties.FindParty(77) is { MemberCount: 2, Type: 3, MasterJID: 900 }, "party members");
        blocks.Sent.Clear();

        // The party chat goes to the shard manager 0x3864 {7, party, name, text}.
        TradeSend(game, a, 0x7025, Concat(Bytes((byte)4, (byte)1), Str("hi")));
        Check(relayed.Count == 1 && relayed[0].Opcode == PartyOpcodes.ShardNotice
              && Payload(relayed[0]).AsSpan(0, 5).SequenceEqual(Bytes((byte)7, 77u))
              && Payload(relayed[0]).AsSpan(Payload(relayed[0]).Length - 4).SequenceEqual(Str("hi")), "party chat relayed");
        relayed.Clear();
        TradeClient(a);

        // The shard manager's chat notice: 0x3026 {4, name, text} to both members.
        PartyShard(game, PartyOpcodes.ShardNotice, Concat(Bytes((byte)7, 77u), Str("Alice"), Str("hi")));
        var chat = TradeBlocks(blocks).Single();
        Check(chat.Opcode == PartyOpcodes.Chat && chat.Payload.SequenceEqual(Concat(Bytes((byte)4), Str("Alice"), Str("hi"))) && chat.Clients.Length == 2, "0x3026 to the members");

        // The gold of a party sharing the items: 1001 splits 501 / 500.
        Check(game.Parties.FindParty(77)!.ShareGold(a.Pc, 1001, a.Pc.Place), "gold shared");
        Check(a.Pc.Record.RemainGold == 1501 && b.Pc.Record.RemainGold == 1500, $"gold 1501 / 1500 (got {a.Pc.Record.RemainGold} / {b.Pc.Record.RemainGold})");
        TradeClient(a);
        TradeClient(b);

        // Bob leaves: 0x3864 {3, party, JID, 2} to the shard manager; its notice removes him.
        TradeSend(game, b, PartyOpcodes.LeaveReq);
        Check(relayed.Count == 1 && Payload(relayed[0]).SequenceEqual(Bytes((byte)3, 77u, 901u, (byte)2)), "leave relayed");
        Check(b.Pc.Party == null && b.Pc.PartyState == 0, "Bob without a party");
        relayed.Clear();
        PartyShard(game, PartyOpcodes.ShardNotice, Bytes((byte)3, 77u, 901u, (byte)2));
        var left = TradeBlocks(blocks).Single();
        Check(left.Opcode == PartyOpcodes.ShardNotice && left.Payload.SequenceEqual(Bytes((byte)3, 901u, (byte)2)), "0x3864 {3, 901, 2}");
        Check(game.Parties.FindParty(77) is { MemberCount: 1 }, "one member left");

        // The dismiss notice: the party is gone, Alice has none.
        PartyShard(game, PartyOpcodes.ShardNotice, Bytes((byte)1, 77u, (byte)0));
        var dismissed = TradeBlocks(blocks).Single();
        Check(dismissed.Payload.SequenceEqual(Bytes((byte)1, (ushort)0)), "0x3864 {1, 0}");
        Check(game.Parties.Count == 0 && a.Pc.Party == null && a.Pc.PartyState == 0, "party dismissed");

        // A second party, then Alice's logout leaves it (mode 3 for a reason other than 4).
        OpenParty(game, relayed, a, b, 1, 78);
        game.DisconnectPlayer(a.Pc, 1);
        Check(a.Pc.Party == null && !relayed.Any(m => m.Opcode == PartyOpcodes.ShardNotice && Payload(m)[0] == 3),
              "logout leaves the party (mode 3: no leave request)");
    }
}
