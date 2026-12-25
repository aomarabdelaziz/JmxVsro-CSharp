using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// Phase 2 part 3 step (b): the movers, the move / stop / turn / motion requests and the player
// update, on the navigation mesh of the local data.
internal static partial class GameServerTests
{
    // A 0x220A multicast: the opcode, the payload and the clients.
    private static (ushort Opcode, byte[] Payload, uint[] Clients) Multi(Msg msg)
    {
        Check(msg.Opcode == AgentMulticast.MsgMultiClient, "a 0x220A");
        byte[] data = msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();
        ushort wOpcode = BitConverter.ToUInt16(data, data.Length - 2);
        int nCount = BitConverter.ToUInt16(data, data.Length - 4);
        int nPayload = data.Length - 4 - 4 * nCount;
        uint[] clients = [.. Enumerable.Range(0, nCount).Select(i => BitConverter.ToUInt32(data, nPayload + 4 * i))];
        return (wOpcode, data[..nPayload], clients);
    }

    public static void PlayerMovement()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, LocalMapRefData());
        Game game = services.Game;
        game.SelfServerIndex = 1;
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);

        PlayerCharacter player = new(600, new InstancePC { CharID = 60, CharName16 = "Walker" });
        Check(player.Initialize(game.Map, game.ObjectIds.Allocate(), PlayerRef, 1, 1), "initialise");
        // The speeds are parameters 23 / 24 (CGObjChar::UpdateSpeed reads them).
        player.Params.Set(JmxVsro.GameServer.Objects.Params.ParamID.WalkSpeed, JmxVsro.GameServer.Objects.Params.ParamCategory.Base, 0, 16f);
        player.Params.Set(JmxVsro.GameServer.Objects.Params.ParamID.RunSpeed, JmxVsro.GameServer.Objects.Params.ParamCategory.Base, 0, 50f);
        player.Movement.WalkSpeed = 16f;
        player.Movement.RunSpeed = 50f;
        player.Movement.SetSpeedMode(1);
        GameUserInfo info = UserInfo(600, 60);
        info.AgentSession = TestAgentSession;
        CommandSource source = new(player, info, 0);
        player.AttachCommandSource(source, new RecordingLink());
        NavPlace start = new(new RegionId(25000), new Vector3(1000f, 0f, 1000f));
        Check(player.EnterWorld(1, 1, start, start, 0f, 1), "enter world: " + string.Join(" | ", diag.Logs) + " / " + string.Join(" | ", diag.Asserts));
        player.WorldState = PlayerWorldState.InWorld;
        player.SaveLastPlace();
        Check(player.LifeState == 1 && player.MotionState == MotionStates.Standing, "alive and standing after the spawn");
        blocks.Sent.Clear();

        void Send(ushort wOpcode, params byte[] payload)
        {
            Msg msg = new(wOpcode);
            msg.WriteBytes(payload);
            msg.ReadPos = Msg.HeaderSize;
            source.Push(msg);
            game.PumpCommands(player);
        }
        List<(ushort Opcode, byte[] Payload)> Sent()
        {
            var list = blocks.Sent.Select(s => Multi(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            blocks.Sent.Clear();
            return list;
        }
        byte[] Id() => BitConverter.GetBytes(player.GameID);

        // A move by command east (angle 0, flag 1: moving): 0xB021 with the source position, running.
        Vector3 from = player.Place.Position;
        Send(0x7021, 0, 1, 0, 0);
        var moved = Sent();
        byte[] source10 = Concat(Bytes((ushort)25000, (ushort)(int)(from.X * 10.0)), BitConverter.GetBytes(from.Y), Bytes((ushort)(int)(from.Z * 10.0)));
        Check(moved.Count == 1 && moved[0].Opcode == MovementCommands.MsgMoveAck
              && moved[0].Payload.SequenceEqual(Concat(Id(), Bytes((byte)0, (byte)1, (ushort)0, (byte)1), source10)), "0xB021 {ID, move, 1, source}");
        Check(player.Movement.IsMoving && player.MotionState == MotionStates.Running && player.Direction.X == 1f, "running east");

        // 0.2 s at 50: 10 east.
        player.Update(0.2f, 0);
        Check(Math.Abs(player.Place.Position.X - (from.X + 10f)) < 0.01f && player.Movement.IsMoving, "stepped 10 east: " + player.Place.Position);

        // Stop facing 90 degrees: 0xB023 {ID, position}, standing, the place kept.
        Send(0x7023, 0x00, 0x40);
        var stopped = Sent();
        Check(stopped.Count == 1 && stopped[0].Opcode == PlayerCharacter.MsgStopAck && stopped[0].Payload.AsSpan(0, 4).SequenceEqual(Id())
              && BitConverter.ToUInt16(stopped[0].Payload, 4) == 25000, "0xB023 {ID, region, ...}");
        Check(!player.Movement.IsMoving && player.MotionState == MotionStates.Standing && Math.Abs(player.Angle - Math.PI / 2) < 0.001
              && player.LastPlace.Position == player.Place.Position, "stopped facing north, the place kept");

        // A turn: 0xB024 {ID, angle}.
        Send(0x7024, 0x00, 0x80);
        var turned = Sent();
        Check(turned.Single().Opcode == MovementCommands.MsgTurnAck && turned[0].Payload.SequenceEqual(Concat(Id(), Bytes((ushort)0x8000))), "0xB024");

        // Walk: the speed mode, 0x30D0 {ID, walk, run}, then 0x30BF {ID, 1, 2}.
        Send(0x704F, 2);
        var walk = Sent();
        Check(walk.Count == 2 && walk[0].Opcode == PlayerCharacter.MsgSpeed && walk[0].Payload.SequenceEqual(Concat(Id(), BitConverter.GetBytes(16f), BitConverter.GetBytes(50f)))
              && walk[1].Opcode == PlayerCharacter.MsgStateChange && walk[1].Payload.SequenceEqual(Concat(Id(), Bytes((byte)1, (byte)2))), "walk: 0x30D0, 0x30BF");
        Check(player.Move.SpeedMode == 0 && player.Movement.Speed == 16f, "walking speed");

        // Sit down: 1.5 s through motion 0x12, then 4; a move is refused while sitting.
        Send(0x704F, 4);
        Check(Sent().Single().Payload.SequenceEqual(Concat(Id(), Bytes((byte)1, (byte)4))) && player.MotionState == MotionStates.Changing, "sitting down");
        player.UpdateStateChanges(1000);
        Check(player.MotionState == MotionStates.Changing, "still changing after 1 s");
        player.UpdateStateChanges(1600);
        Check(player.MotionState == MotionStates.Sitting, "sitting after 1.5 s");
        Send(0x7021, 0, 1, 0, 0);
        Check(!player.Movement.IsMoving && Sent().Count == 0, "a move is refused while sitting");
        Send(0x704F, 4);
        player.UpdateStateChanges(3200);
        Check(player.MotionState == MotionStates.Standing && Sent().Count == 1, "stood up");

        // A move by destination 20 east (walking): it arrives without a stop notice.
        Vector3 here = player.Place.Position;
        short wX = (short)(here.X + 20f), wZ = (short)here.Z;
        Send(0x7021, Concat(Bytes((byte)1, (ushort)25000, (ushort)wX, (ushort)0, (ushort)wZ)));
        Check(Sent().Single().Opcode == MovementCommands.MsgMoveAck && player.Move.Type == MoveType.ByDestination && player.MotionState == MotionStates.Walking, "walking to the destination");
        for (int i = 0; i < 20 && player.Movement.IsMoving; ++i)
            player.Update(0.25f, 0);
        Check(!player.Movement.IsMoving && Math.Abs(player.Place.Position.X - wX) <= Movement.ArriveDistance && player.MotionState == MotionStates.Standing, "arrived: " + player.Place.Position);
        Check(Sent().Count == 0, "no stop notice on arrival");

        // 0x7022 (a place from the client) is skipped.
        Vector3 before = player.Place.Position;
        Send(0x7022, new byte[0x18]);
        Check(player.Place.Position == before && diag.Logs.All(l => !l.Contains("not completely used")), "0x7022 skipped");

        // The 5 s check: away from the last place, the position goes to the region (0x3028).
        NavPlace jump = player.Place;
        jump.Position.X += 30f;
        Check(game.Map.Navigation.ResolveCell(ref jump) && player.MoveToPlace(jump, PlaceReason.Teleport) != 0, "teleported 30 east");
        blocks.Sent.Clear();
        player.CheckLastPlace();
        var position = Sent();
        Check(position.Count == 1 && position[0].Opcode == PlayerCharacter.MsgPosition && position[0].Payload.AsSpan(position[0].Payload.Length - 4).SequenceEqual(Id())
              && player.LastPlace.Position == player.Place.Position, "0x3028 after the jump");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
