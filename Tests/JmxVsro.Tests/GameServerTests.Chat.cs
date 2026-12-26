using System.Numerics;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// Phase 2 part 3 step (c): the chat and emotion requests, on the navigation mesh of the local data.
internal static partial class GameServerTests
{
    // A WORD-length string as the messages carry it.
    private static byte[] Str(string text) => Concat(Bytes((ushort)text.Length), Encoding.ASCII.GetBytes(text));

    // A player of the game in world 1 at (x, 1000) of region 25000, with its own client link.
    private static (PlayerCharacter Player, CommandSource Source, RecordingLink Client) EnterLocalPlayer(Game game, uint dwJID, string name, float fX)
    {
        PlayerCharacter player = new(dwJID, new InstancePC { CharID = (int)dwJID, CharName16 = name });
        Check(player.Initialize(game.Map, game.ObjectIds.Allocate(), PlayerRef, 1, 1), "initialise " + name);
        GameUserInfo info = UserInfo(dwJID, dwJID);
        info.AgentSession = TestAgentSession;
        CommandSource source = new(player, info, 0);
        RecordingLink client = new();
        player.AttachCommandSource(source, client);
        NavPlace start = new(new RegionId(25000), new Vector3(fX, 0f, 1000f));
        Check(player.EnterWorld(1, 1, start, start, 0f, 1), "enter world " + name);
        player.WorldState = PlayerWorldState.InWorld;
        game.IndexPlayerName(player);
        return (player, source, client);
    }

    public static void PlayerChat()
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
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);

        var (talker, source, talkerClient) = EnterLocalPlayer(game, 700, "Talker", 1000f);
        var (listener, _, listenerClient) = EnterLocalPlayer(game, 701, "Listener", 1005f);
        blocks.Sent.Clear();
        talkerClient.Sent.Clear();
        listenerClient.Sent.Clear();

        void Send(ushort wOpcode, params byte[] payload)
        {
            Msg msg = new(wOpcode);
            msg.WriteBytes(payload);
            msg.ReadPos = Msg.HeaderSize;
            source.Push(msg);
            game.PumpCommands(talker);
        }
        List<(ushort Opcode, byte[] Payload)> Region()
        {
            var list = blocks.Sent.Select(s => Multi(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            blocks.Sent.Clear();
            return list;
        }
        List<(ushort Opcode, byte[] Payload)> Client(RecordingLink link)
        {
            var list = link.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            link.Sent.Clear();
            return list;
        }
        byte[] Id() => BitConverter.GetBytes(talker.GameID);
        byte[] Ok(byte byType, byte byIndex) => Bytes((byte)1, byType, byIndex);
        byte[] Error(ushort wError, byte byType, byte byIndex) => Bytes((byte)2, wError, byType, byIndex);

        // The region chat: 0x3026 {1, ID, text} to the block, 0xB025 {1, 1, index} to the talker.
        Send(0x7025, Concat(Bytes((byte)1, (byte)5), Str("hi")));
        var region = Region();
        Check(region.Single().Opcode == GameOpcodes.ChatNotice && region[0].Payload.SequenceEqual(Concat(Bytes((byte)1), Id(), Str("hi"))), "0x3026 to the region");
        Check(Client(talkerClient).Single() is { Opcode: GameOpcodes.ChatAck } ack && ack.Payload.SequenceEqual(Ok(1, 5)), "0xB025 success");

        // A long text is cut to 0x80 bytes and gets "...".
        Send(0x7025, Concat(Bytes((byte)1, (byte)6), Str(new string('a', 200))));
        Check(Region().Single().Payload.AsSpan(5).SequenceEqual(Str(new string('a', 0x80) + "...")), "cut to 0x80 + ...");
        Client(talkerClient);

        // The limiter: the fourth message within 4 s is refused (0x302D {10}, nothing else); then
        // the chat is blocked for 10 s (0xB025 0x200D), and goes again after.
        Send(0x7025, Concat(Bytes((byte)1, (byte)7), Str("3rd")));
        Region();
        Client(talkerClient);
        Send(0x7025, Concat(Bytes((byte)1, (byte)8), Str("4th")));
        Check(Region().Count == 0 && Client(talkerClient).Single() is { Opcode: PlayerCharacter.MsgChatLimit } limit && limit.Payload.SequenceEqual(Bytes((byte)10)), "4th in 4 s: 0x302D");
        dwTick = 5000;
        Send(0x7025, Concat(Bytes((byte)1, (byte)9), Str("blocked")));
        Check(Region().Count == 0 && Client(talkerClient).Single().Payload.SequenceEqual(Error(0x200D, 1, 9)), "blocked: 0x200D");
        dwTick = 11001;
        Send(0x7025, Concat(Bytes((byte)1, (byte)10), Str("again")));
        Check(Region().Count == 1 && Client(talkerClient).Single().Payload.SequenceEqual(Ok(1, 10)), "after 10 s");

        // A whisper to a player of this server: 0x3026 {2, name, text} to its client.
        Send(0x7025, Concat(Bytes((byte)2, (byte)11), Str("Listener"), Str("psst")));
        Check(Client(listenerClient).Single() is { Opcode: GameOpcodes.ChatNotice } whisper && whisper.Payload.SequenceEqual(Concat(Bytes((byte)2), Str("Talker"), Str("psst"))), "whisper delivered");
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Ok(2, 11)) && Region().Count == 0, "whisper: success");

        // Blocked by the listener: nothing delivered, success all the same.
        listener.BlockedWhisperers.Add("Talker");
        Send(0x7025, Concat(Bytes((byte)2, (byte)12), Str("Listener"), Str("psst")));
        Check(Client(listenerClient).Count == 0 && Client(talkerClient).Single().Payload.SequenceEqual(Ok(2, 12)), "blocked whisper: success, not delivered");

        // Not on this server: relayed to the shard manager, no answer.
        Send(0x7025, Concat(Bytes((byte)2, (byte)13), Str("Faraway"), Str("yo")));
        Check(Client(talkerClient).Count == 0 && relayed.Single() is { Opcode: GameOpcodes.ShardRelay } relay
              && relay.Data.AsSpan(Msg.HeaderSize, relay.WritePos - Msg.HeaderSize).SequenceEqual(
                  Concat(Bytes((ushort)0x7025, (byte)2, 700u, (byte)13), Str("Faraway"), Str("Talker"), Str("yo"))), "whisper relayed");
        relayed.Clear();

        // No target, no text, the party, a guild, the stall, the camp, a notice from a player.
        Send(0x7025, Concat(Bytes((byte)2, (byte)14), Str(""), Str("x")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(3, 2, 14)), "no target: 3");
        Send(0x7025, Concat(Bytes((byte)2, (byte)15), Str("Listener"), Str("")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(0x2007, 2, 15)), "no text: 0x2007");
        Send(0x7025, Concat(Bytes((byte)4, (byte)16), Str("party")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(0x200A, 4, 16)), "no party: 0x200A");
        Send(0x7025, Concat(Bytes((byte)5, (byte)17), Str("guild")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(0x200B, 5, 17)), "no guild: 0x200B");
        Send(0x7025, Concat(Bytes((byte)11, (byte)18), Str("ally")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(0x200B, 11, 18)), "alliance without a guild: 0x200B");
        Send(0x7025, Concat(Bytes((byte)9, (byte)19), Str("stall")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(5, 9, 19)), "no stall: 5");
        Send(0x7025, Concat(Bytes((byte)16, (byte)20), Str("camp")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(0x200F, 16, 20)), "no camp: 0x200F");
        Send(0x7025, Concat(Bytes((byte)7, (byte)21), Str("notice")));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Error(0x2008, 7, 21)) && relayed.Count == 0, "notice from a player: 0x2008");

        // Type 10 answers success; type 17 nothing.
        Send(0x7025, Bytes((byte)10, (byte)22, (byte)0xAA));
        Check(Client(talkerClient).Single().Payload.SequenceEqual(Ok(10, 22)), "type 10: success");
        Send(0x7025, Bytes((byte)17, (byte)23, (byte)0xAA));
        Check(Client(talkerClient).Count == 0, "type 17: dropped");

        // An emotion: 0x3091 {ID, emotion} to the region.
        Send(0x7091, 7);
        Check(Region().Single() is { Opcode: GameOpcodes.EmotionNotice } emotion && emotion.Payload.SequenceEqual(Concat(Id(), Bytes((byte)7))), "0x3091");

        // A chat block of the command source (extra 4): 0x3405 {0, packed time}, the request skipped.
        source.Info.SetExtra(4, [2026u | (12u << 16), 4u | (25u << 16), 13u | (30u << 16), 15u]);
        Send(0x7025, Concat(Bytes((byte)1, (byte)24), Str("muted")));
        uint dwPacked = PlayerCharacter.PackSystemTime([2026u | (12u << 16), 4u | (25u << 16), 13u | (30u << 16), 15u]);
        Check(dwPacked == ((((((15u << 6) | 30u) << 5 | 13u) << 5 | 25u) << 4 | 12u) << 6 | ((2026u - 16) & 0x3F)), "packed time");
        Check(Region().Count == 0 && Client(talkerClient).Single() is { Opcode: PlayerCharacter.MsgChatBlocked } muted
              && muted.Payload.SequenceEqual(Concat(Bytes((byte)0), BitConverter.GetBytes(dwPacked))), "0x3405 when muted");
        source.Info.ClearExtra(4);

        // An unknown type cuts the player off.
        Send(0x7025, Bytes((byte)6, (byte)25));
        Check(talker.WorldState == PlayerWorldState.LoggedOut, "type 6: cut off");
        // The two bare players (no loaded character data) spawn to each other without a trijob.
        var asserts = diag.Asserts.Where(a => a != "PC_TRIJOB_BLOCK::WriteToStream: no trijob").ToList();
        Check(asserts.Count == 0, "no asserts: " + string.Join(" | ", asserts));
    }
}
