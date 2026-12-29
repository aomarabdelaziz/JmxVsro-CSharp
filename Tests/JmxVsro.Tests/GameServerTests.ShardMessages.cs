using System.Numerics;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.Tests;

// The shard manager's relays and notices of CGame::OnUnhandledMsg (Game.ShardMessages.cs).
internal static partial class GameServerTests
{
    public static void ShardMessages()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, LocalMapRefData());
        Game game = new(services, () => dwTick) { SelfServerIndex = 1 };
        List<Msg> shard = [];
        game.ShardManagerSender = msg => { shard.Add(msg); return true; };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        var (pc, _, client) = EnterLocalPlayer(game, 900, "Relayed", 1000f);
        game.IndexPlayerJID(pc);
        client.Sent.Clear();

        static Msg In(ushort wOpcode, byte[] payload)
        {
            Msg msg = new(wOpcode);
            msg.WriteBytes(payload);
            msg.ReadPos = Msg.HeaderSize;
            return msg;
        }
        List<(ushort Opcode, byte[] Payload)> Client()
        {
            var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            client.Sent.Clear();
            return list;
        }

        // 0x7C00: a relayed request goes to the client as its own opcode with the rest.
        game.OnUnhandledMsg(In(0x7C00, Concat(Bytes((ushort)0x7302, 900u), Str("Friend"), [7])));
        Check(Client().Single() is { Opcode: 0x7302 } friend && friend.Payload.SequenceEqual(Concat(Str("Friend"), [7])), "0x7C00 relay");
        game.OnUnhandledMsg(In(0x7C00, Concat(Bytes((ushort)0x7302, 999u), Str("x"))));
        Check(client.Sent.Count == 0, "0x7C00 for no player: nothing");

        // 0x7C00 0x7D1B: the instance entry check answers 0xBD1B through 0xBC00 (1: the player's own world).
        shard.Clear();
        game.OnUnhandledMsg(In(0x7C00, Concat(Bytes((ushort)0x7D1B, 900u, 11u, 12u, 1u | (1u << 16)), [3])));
        Check(shard.Single() is { Opcode: 0xBC00 } bc && bc.PayloadSpan.ToArray().SequenceEqual(
            Concat(Bytes(11u, 12u, (ushort)0xBD1B, 900u), [1, pc.Level], Bytes((ushort)0))), "0xBD1B: in the world already");

        // 0x3C01: the failure answer of the request.
        game.OnUnhandledMsg(In(0x3C01, Bytes(900u, (ushort)0x7060, (ushort)0x1C04)));
        Check(Client().Single() is { Opcode: 0xB060 } failed && failed.Payload.SequenceEqual(Concat([2], Bytes((ushort)0x1C04))), "0x3C01 failure");

        // 0x3122: the play time with the meter rate hours.
        services.MeterRate.FirstHour = 3;
        services.MeterRate.SecondHour = 5;
        game.OnUnhandledMsg(In(0x3122, Bytes(900u, (ushort)120)));
        Check(Client().Single() is { Opcode: 0x3122 } play && play.Payload.SequenceEqual(Concat(Bytes((ushort)120), [3, 5])), "0x3122 play time");

        // 0xB11B: 0xB11A with the payload while the ID is the player's.
        game.OnUnhandledMsg(In(0xB11B, Concat(Bytes(900u, pc.GameID), [9, 8])));
        Check(Client().Single() is { Opcode: 0xB11A } b11a && b11a.Payload.SequenceEqual(new byte[] { 9, 8 }), "0xB11B relay");
        game.OnUnhandledMsg(In(0xB11B, Concat(Bytes(900u, pc.GameID + 1), [9])));
        Check(client.Sent.Count == 0 && diag.Logs.Any(l => l.Contains("PC is not same")), "0xB11B other ID");

        // 0x3C90: the exp ratio event.
        game.OnUnhandledMsg(In(0x3C90, [1]));
        Check(game.Config.ExpRatio == 1.2f && game.Config.ExpRatioParty == 1.2f, "0x3C90 start");
        game.OnUnhandledMsg(In(0x3C90, [2]));
        Check(game.Config.ExpRatio == 1.0f && diag.Logs.Any(l => l.Contains("CHANGE_EXP_RATIO_EVENT_STOP")), "0x3C90 stop");

        // 0x38E9: the special goods sale flag.
        game.OnUnhandledMsg(In(0x38E9, Bytes((ushort)0x0C09)));
        Check(game.Siege.ShardInfo.B05 == 1, "0x38E9 sale on");
        game.OnUnhandledMsg(In(0x38E9, Bytes((ushort)0x0C0A)));
        Check(game.Siege.ShardInfo.B05 == 0, "0x38E9 sale off");

        // 0x3CC3: a suspected user is registered, then unregistered.
        game.OnUnhandledMsg(In(0x3CC3, Bytes(0u, 0u, 1u, 900u)));
        Check(game.SuspectUsers.IsRegistered(900) && diag.Logs.Any(l => l.Contains("Suspected User has been registered JID : 900")), "registered");
        game.OnUnhandledMsg(In(0x3CC3, Bytes(0u, 1u, 1u, 900u)));
        Check(!game.SuspectUsers.IsRegistered(900), "unregistered");

        // 0x3C04: the punishment sets and clears an extra value of the player's source.
        game.OnUnhandledMsg(In(0x3C04, Concat(Bytes(900u), [1, 3], Bytes(1u, 2u, 3u, 4u))));
        Span<uint> values = stackalloc uint[4];
        Check(pc.UserInfo!.TryGetExtra(3, values) && values[3] == 4, "0x3C04 set");
        game.OnUnhandledMsg(In(0x3C04, Concat(Bytes(900u), [2, 3])));
        Check(!pc.UserInfo.TryGetExtra(3, values), "0x3C04 clear");

        // 0xB808: a whisper of the shard's messenger and the GM text answer.
        game.OnUnhandledMsg(In(0xB808, Concat(Bytes((ushort)0x7025), [2], Bytes(900u), Str("Far"), Str("hello"))));
        Check(Client().Single() is { Opcode: 0x3026 } whisper && whisper.Payload.SequenceEqual(Concat([2], Str("Far"), Str("hello"))), "0xB808 whisper");
        game.OnUnhandledMsg(In(0xB808, Concat(Bytes((ushort)0xB010, 900u, (ushort)1), Str("found"))));
        Check(Client().Single() is { Opcode: 0xB010 } gmAck && gmAck.Payload.SequenceEqual(Concat([1], Bytes((ushort)1), Str("found"))), "0xB808 GM answer");
        game.OnUnhandledMsg(In(0xB808, Concat(Bytes((ushort)0xB025), [2], Bytes((ushort)0x1C01, 900u), [4])));
        Check(Client().Single() is { Opcode: 0xB025 } chatAck && chatAck.Payload.SequenceEqual(Concat([2], Bytes((ushort)0x1C01), [2, 4])), "0xB808 chat answer");

        // 0x780B: find player (answered with the text) and an unknown name (no answer).
        shard.Clear();
        game.OnUnhandledMsg(In(0x780B, Concat(Bytes(5u, 77u, (ushort)1), Str("Relayed"))));
        Check(shard.Single() is { Opcode: 0xB80B } find && Encoding.ASCII.GetString(find.PayloadSpan[12..]).Contains("Pos of Relayed"), "0x780B find player");
        shard.Clear();
        game.OnUnhandledMsg(In(0x780B, Concat(Bytes(5u, 77u, (ushort)8), Str("Nobody"))));
        Check(shard.Count == 0, "0x780B unknown player: no answer");
        game.OnUnhandledMsg(In(0x780B, Concat(Bytes(5u, 77u, (ushort)10), [30])));
        Check(game.Time.Hour == 23, "0x780B SetTime: 23 at most");
    }
}
