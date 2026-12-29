using JmxVsro.BSNet;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects.Cos;

// The commands of the owner for its COS (CGObjCOS::OnOwnerCommand, 0x70C5).
public partial class CosObject
{
    /// <summary>The answer when the COS may not be controlled or the owner is held (CGObjCOS::OnOwnerCommand).</summary>
    public const ushort ErrorNoControl = 0x4407;
    /// <summary>The error of a silk pet that cannot pick an item up (case 8).</summary>
    public const ushort ErrorPickUp = 0x189C;

    // SendCommandError (GObjCOS.cpp): 0xB0C5 {2, the command, the error, this COS} to the owner.
    private void SendCommandError(byte byCommand, ushort wError)
    {
        if (Owner?.AllocClientMsg(MsgCommandAck) is not { } msg)
            return;
        msg.WriteByte(2).WriteByte(byCommand).WriteUInt16(wError).WriteUInt32(GameID);
        Owner.SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjCOS::OnOwnerCommand (sub_4D2200; the rest of 0x70C5 after the game ID): a COS that may
    /// not be controlled answers 0x4407 (the rest skipped). The command byte:
    /// <list type="bullet">
    /// <item>1 move: nothing while the owner's state byte 6 is set (1), 0x4407 in motion 15; an
    /// attackable COS with a target drops it (event 0x13); the move goes to the command source as
    /// 0x7021.</item>
    /// <item>2 attack: the target of the DWORD must be a character (3); in body mode 2 0xB0C5 0x3009;
    /// a COS or player target (a COS counts as its owner) the owner may not attack answers its error
    /// (3); event 0x19 with the target, the owner's buffs of flag 2 end.</item>
    /// <item>3 / 4 stop / turn (0x4407 in motion 15): 0x7023 / 0x7024 with the WORD angle.</item>
    /// <item>5 event 0x1A; 9 event 0x17; 11 event 0x1D.</item>
    /// <item>6 move to a place {region WORD, x, y, z}: 4 when the region is not near, else event 0x1B.</item>
    /// <item>8 pick up (a silk pet only, else 3): event 0x1C with the item; refused: 0xB0C5 {2, 8,
    /// 0x189C, this COS, the item}.</item>
    /// <item>10 the COS uses an item (slot 400).</item>
    /// </list>
    /// Another command asserts. 1 otherwise.
    /// </summary>
    public ushort OnOwnerCommand(Game game, Msg msg)
    {
        if (!CanControl || Owner == null || Tactics == null)
        {
            msg.SkipRemaining();
            return ErrorNoControl;
        }
        PlayerCharacter owner = Owner;
        byte byCommand = msg.ReadByte();
        switch (byCommand)
        {
            case 1:
            {
                if (owner.StallState != 0)
                {
                    msg.SkipRemaining();
                    return 1;
                }
                if (owner.MotionState == 15)
                {
                    msg.SkipRemaining();
                    return ErrorNoControl;
                }
                if (IsAttackableCos && Tactics.Targets[0].ID != 0)
                    Tactics.OnEvent(0x13, 0, 0);
                MoveInfo move = default;
                move.Read(msg, false);
                Msg cmd = new(MovementCommands.MsgMoveRequest);
                move.Write(cmd, false);
                if (!Tactics.PushCmd(cmd))
                    cmd.SkipRemaining();
                return 1;
            }
            case 2:
            {
                uint dwTargetID = msg.ReadUInt32();
                if (game.FindObject(dwTargetID) is not CharacterObject target || !target.IsChar)
                    return 3;
                if (BodyMode == 2)
                {
                    SendCommandError(2, 0x3009);
                    return 1;
                }
                if (target.IsCos || target.IsPlayer)
                {
                    CharacterObject? victim = target is CosObject cos ? cos.Owner : target;
                    if (!CheckAttackable(victim, 0, out ushort wError))
                    {
                        SendCommandError(2, wError);
                        return 3;
                    }
                }
                Tactics.OnEvent(0x19, dwTargetID, 0);
                game.SkillEngine.EndBuffsByFlags(owner, 2, null);
                return 1;
            }
            case 3:
            case 4:
            {
                if (owner.MotionState == 15)
                {
                    msg.SkipRemaining();
                    return ErrorNoControl;
                }
                ushort wValue = msg.ReadUInt16();
                // A command the source does not take is released as in case 1.
                Msg cmd = new(byCommand == 3 ? (ushort)0x7023 : (ushort)0x7024);
                cmd.WriteUInt16(wValue);
                if (!Tactics.PushCmd(cmd))
                    cmd.SkipRemaining();
                return 1;
            }
            case 5:
                Tactics.OnEvent(0x1A, 0, 0);
                return 1;
            case 6:
            {
                ushort wRegion = msg.ReadUInt16();
                float fX = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
                float fY = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
                float fZ = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
                NavPlace place = new(new RegionId(wRegion), new System.Numerics.Vector3(fX, fY, fZ));
                if (!RegionId.IsNear(Place.Region, place.Region))
                    return 4;
                game.Map.Navigation.ResolveCell(ref place);
                Tactics.OnEvent(0x1B, 0, 0, place);
                return 1;
            }
            case 8:
            {
                if (!IsSilkPet)
                {
                    msg.SkipRemaining();
                    return 3;
                }
                uint dwItemID = msg.ReadUInt32();
                if (Tactics.OnEvent(0x1C, dwItemID, 0) == 1)
                    return 1;
                if (owner.AllocClientMsg(MsgCommandAck) is { } answer)
                {
                    answer.WriteByte(2).WriteByte(8).WriteUInt16(ErrorPickUp).WriteUInt32(GameID).WriteUInt32(dwItemID);
                    owner.SendClientMsg(answer);
                }
                return 1;
            }
            case 9:
                Tactics.OnEvent(0x17, 0, 0);
                return 1;
            case 10:
                UseItem(game, msg);
                return 1;
            case 11:
                Tactics.OnEvent(0x1D, 0, 0);
                return 1;
            default:
                Diagnostics.AssertFail("CGObjCOS::OnOwnerCommand: command " + byCommand);
                return 1;
        }
    }
}
