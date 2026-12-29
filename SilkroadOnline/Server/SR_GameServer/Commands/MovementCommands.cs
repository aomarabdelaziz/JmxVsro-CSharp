using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The move requests of a character (CGObjChar slots 377 .. 381, GObjChar_2.cpp): move, stop, turn
/// and motion.
/// </summary>
public static class MovementCommands
{
    /// <summary>The answer of a move to the region: game ID, the move, the source position (CGObjChar::OnMoveRequest).</summary>
    public const ushort MsgMoveAck = 0xB021;
    /// <summary>The move request (also pushed by the auto navigator).</summary>
    public const ushort MsgMoveRequest = 0x7021;
    /// <summary>The motion request (also pushed by the auto navigator to run).</summary>
    public const ushort MsgMotionRequest = 0x704F;
    /// <summary>The answer of a turn to the region: game ID, angle WORD (CGObjChar::OnTurnRequest).</summary>
    public const ushort MsgTurnAck = 0xB024;

    /// <summary>Registers the handlers of this file in the character's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterCharacter(0x7021, OnMoveRequest);
        table.RegisterCharacter(0x7022, OnMoveToPlaceRequest);
        table.RegisterCharacter(0x7023, OnStopRequest);
        table.RegisterCharacter(0x7024, OnTurnRequest);
        table.RegisterCharacter(0x704F, OnMotionRequest);
    }

    /// <summary>
    /// CGObjChar::OnMoveRequest (slot 377, 0x4B0EA0; 0x7021): the move (by command or by
    /// destination, GOBJ_MOVE_INFO without the speed mode). Refused silently while riding or trading
    /// (state byte 6 other than 0 / 1; the rest skipped), for another move type (skipped), while a
    /// cast or sitting down / standing up holds the player, or when the mover does not take it.
    /// A taken move clears state byte 13, goes to the region as 0xB021 {game ID, the move, 1, the
    /// source position}, keeps the place and sets the motion state of the speed mode.
    /// </summary>
    /// <remarks>
    /// The source position always goes with the answer, as in the C++ rewrite (PR #27): the original
    /// left it out for some moves by destination and the clients drifted. A stone buff drops the
    /// request unread, as in the original; a cast or the abnormal states 0xC1 / 0x4000 refuse it;
    /// a taken move ends the buffs of flag 1.
    /// </remarks>
    public static void OnMoveRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Block == null)
            Diagnostics.AssertFail("CGObjChar::OnMoveRequest: no region link");
        if (player.SkillBlock.StoneBuff != null)
            return;
        byte byTrade = player.State[PlayerStateByte.Stall];
        if (player.State[PlayerStateByte.Riding] == 1 || byTrade is not (0 or 1))
        {
            msg.SkipRemaining();
            return;
        }
        MoveInfo move = default;
        move.Read(msg, false);
        if (move.Type is not (MoveType.ByCommand or MoveType.ByDestination))
        {
            msg.SkipRemaining();
            return;
        }
        if (player.MotionState is MotionStates.Casting8 or MotionStates.Casting16 or MotionStates.Changing)
            return;
        if (player.IsCasting)
            return;
        if ((player.AbnormalMask & 0xC1) != 0 || (player.AbnormalMask & 0x4000) != 0)
            return;
        if (!player.Movement.StartMove(move, player.LifeState))
            return;
        player.ClearStateByte13();
        game.SkillEngine.EndBuffsByFlags(player, 1, null);

        Msg answer = new(MsgMoveAck);
        answer.WriteUInt32(player.GameID);
        player.Move.Write(answer, false);
        answer.WriteByte(1);
        // The source position (x10; WORDs in a field region, the height as it is).
        ushort wRegion = player.Place.Region.Value;
        System.Numerics.Vector3 pos = player.Place.Position;
        answer.WriteUInt16(wRegion);
        if ((wRegion & 0x8000) != 0)
            answer.WriteInt32((int)(pos.X * 10.0)).WriteSingle(pos.Y).WriteInt32((int)(pos.Z * 10.0));
        else
            answer.WriteUInt16(unchecked((ushort)(int)(pos.X * 10.0))).WriteSingle(pos.Y).WriteUInt16(unchecked((ushort)(int)(pos.Z * 10.0)));
        player.SendToBlock(answer);
        player.SaveLastPlace();
        player.SetMotionState(player.Move.SpeedMode != 0 ? MotionStates.Running : MotionStates.Walking);
    }

    /// <summary>
    /// CGObjChar::OnMoveToPlaceRequest (slot 378, 0x4B1210; 0x7022): the original reads a raw
    /// GOBJ_PLACE (cell pointers included) and moves the character there with the teleport reason.
    /// </summary>
    /// <remarks>
    /// Deviation: the request is skipped. Taken from a client it lets any client teleport anywhere,
    /// with cell pointers the server would dereference; the client of the game does not send it
    /// (the server's own teleports use the place reason 7 directly).
    /// </remarks>
    public static void OnMoveToPlaceRequest(Game game, PlayerCharacter player, Msg msg) => msg.SkipRemaining();

    /// <summary>
    /// CGObjChar::OnStopRequest (slot 379, 0x4B12A0; 0x7023): WORD angle; the player stops facing
    /// it with the notice. Skipped while riding or moving by destination.
    /// </summary>
    public static void OnStopRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Block == null)
            Diagnostics.AssertFail("CGObjChar::OnStopRequest: no region link");
        if (player.State[PlayerStateByte.Riding] == 1 || player.Move.Type == MoveType.ByDestination)
        {
            msg.SkipRemaining();
            return;
        }
        ushort wAngle = msg.ReadUInt16();
        player.StopMove(MoveInfo.UnpackAngle(wAngle), true);
        msg.SkipRemaining();
    }

    /// <summary>
    /// CGObjChar::OnTurnRequest (slot 380, 0x4B1360; 0x7024): WORD angle; the turn stops at it and
    /// the region gets 0xB024 {game ID, angle}. Ignored while riding (the packet stays unread, as in
    /// the original); skipped while moving by destination.
    /// </summary>
    public static void OnTurnRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Block == null)
            Diagnostics.AssertFail("CGObjChar::OnTurnRequest: no region link");
        if (player.State[PlayerStateByte.Riding] == 1)
            return;
        if (player.Move.Type == MoveType.ByDestination && player.Movement.IsMoving)
        {
            msg.SkipRemaining();
            return;
        }
        ushort wAngle = msg.ReadUInt16();
        player.Movement.StopTurn(MoveInfo.UnpackAngle(wAngle));
        Msg answer = new(MsgTurnAck);
        answer.WriteUInt32(player.GameID).WriteUInt16(wAngle);
        player.SendToBlock(answer);
    }

    /// <summary>CGObjChar::OnMotionRequest (slot 381, 0x4B1450; 0x704F): BYTE motion (<see cref="PlayerCharacter.ChangeMotion"/>).</summary>
    public static void OnMotionRequest(Game game, PlayerCharacter player, Msg msg) => player.ChangeMotion(msg.ReadByte());
}
