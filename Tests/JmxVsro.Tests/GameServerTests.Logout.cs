using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.Tests;

// Phase 2 part 3 step (d): the logout request, its cancel and the countdown, on the local data.
internal static partial class GameServerTests
{
    public static void PlayerLogout()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, LocalMapRefData());
        Game game = new(services, () => 1000) { SelfServerIndex = 1 };
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        var (player, source, client) = EnterLocalPlayer(game, 800, "Leaver", 1000f);
        client.Sent.Clear();
        blocks.Sent.Clear();

        void Send(ushort wOpcode, params byte[] payload)
        {
            Msg msg = new(wOpcode);
            msg.WriteBytes(payload);
            msg.ReadPos = Msg.HeaderSize;
            source.Push(msg);
            game.PumpCommands(player);
        }
        List<(ushort Opcode, byte[] Payload)> Client()
        {
            var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            client.Sent.Clear();
            return list;
        }
        // Ticks of 1 s; true once the logout came due (the game then finishes it, as UpdateObjects does).
        bool Tick()
        {
            player.Update(1f, 1000);
            if (!player.TakeLogoutDue())
                return false;
            game.FinishLogout(player);
            return true;
        }

        // The cancel without a logout: {2, 0}.
        Send(0x7006);
        Check(Client().Single() is { Opcode: GameOpcodes.LogoutCancelAck } notOut && notOut.Payload.SequenceEqual(Bytes((byte)2, (ushort)0)), "cancel without a logout");

        // The request: 0xB005 {1, 5, mode}, world state 4; a move is refused by the filter then.
        Send(0x7005, 1);
        Check(Client().Single() is { Opcode: GameOpcodes.PlayerLogoutAck } ack && ack.Payload.SequenceEqual(Bytes((byte)1, (byte)5, (byte)1)), "0xB005 {1, 5, 1}");
        Check(player.WorldState == PlayerWorldState.LoggingOut && player.LogoutCountdown == 5, "counting down from 5");
        Send(0x7021, 0, 1, 0, 0);
        Check(blocks.Sent.Count == 0 && !player.Movement.IsMoving, "no move while logging out");

        // Two seconds, then the cancel: {1}, world state 1.
        Check(!Tick() && !Tick() && player.LogoutCountdown == 3, "two ticks");
        Send(0x7006);
        Check(Client().Single().Payload.SequenceEqual(Bytes((byte)1)) && player.WorldState == PlayerWorldState.InWorld && player.LogoutCountdown == 0, "cancelled");
        Check(!Tick() && !Tick() && !Tick() && !Tick() && !Tick() && !Tick(), "no countdown after the cancel");

        // Not safe (state 0x0D with PK state 1, or a job suit): 0x801; teleporting: 0x802.
        player.SetStateByte(PlayerStateByte.State0D, 1);
        player.SetStateByte(PlayerStateByte.PK, 1);
        Send(0x7005, 1);
        Check(Client().Single().Payload.SequenceEqual(Bytes((byte)2, LogoutCommands.ErrorState)) && player.WorldState == PlayerWorldState.InWorld, "unsafe: 0x801");
        player.SetStateByte(PlayerStateByte.PK, 0);
        player.SetStateByte(PlayerStateByte.Job, 1);
        Send(0x7005, 1);
        Check(Client().Single().Payload.SequenceEqual(Bytes((byte)2, LogoutCommands.ErrorState)), "job suit: 0x801");
        player.SetStateByte(PlayerStateByte.Job, 4);
        player.SetStateByte(PlayerStateByte.State0D, 0);
        player.SetStateByte(PlayerStateByte.Teleport, 1);
        Send(0x7005, 1);
        Check(Client().Single().Payload.SequenceEqual(Bytes((byte)2, LogoutCommands.ErrorTeleport)), "teleporting: 0x802");

        // The teleport cancel (0x705B): the state is cleared (0x30BF {ID, 11, 0}, no answer); with
        // no teleport running it answers {2, 6}.
        blocks.Sent.Clear();
        Send(0x705B);
        Check(player.TeleportState == 0 && Client().Count == 0 && blocks.Sent.Select(s => Multi(s.Msg)).Single() is { Opcode: PlayerCharacter.MsgStateChange } cleared
              && cleared.Payload.SequenceEqual(Concat(BitConverter.GetBytes(player.GameID), Bytes((byte)11, (byte)0))), "teleport cancelled");
        blocks.Sent.Clear();
        Send(0x705B);
        Check(Client().Single() is { Opcode: LogoutCommands.MsgTeleportCancelAck } noTeleport && noTeleport.Payload.SequenceEqual(Bytes((byte)2, (ushort)6)), "no teleport: {2, 6}");

        // A moving player stops with the notice; after 5 ticks the shard manager gets
        // 0x7808 {0x300A, JID} and the player is disconnected.
        Send(0x7021, 0, 1, 0, 0);
        blocks.Sent.Clear();
        Send(0x7005, 2);
        Check(Client().Single().Payload.SequenceEqual(Bytes((byte)1, (byte)5, (byte)2)) && !player.Movement.IsMoving
              && blocks.Sent.Select(s => Multi(s.Msg).Opcode).SequenceEqual([PlayerCharacter.MsgStopAck]), "the move stops with 0xB023");
        Check(!Tick() && !Tick() && !Tick() && !Tick() && relayed.Count == 0, "four ticks");
        Check(Tick() && relayed.Single() is { Opcode: GameOpcodes.ShardRelay } relay
              && relay.Data.AsSpan(Msg.HeaderSize, relay.WritePos - Msg.HeaderSize).SequenceEqual(Bytes((ushort)0x300A, 800u)), "0x7808 {0x300A, JID}");
        Check(player.WorldState == PlayerWorldState.LoggedOut, "disconnected");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
