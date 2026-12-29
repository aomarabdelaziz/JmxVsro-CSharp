using System.Buffers.Binary;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The player slots the quest handler shapes of QuestTemplates.h call that no earlier phase ported
// (area ContentB, the templates).
public sealed partial class PlayerCharacter
{
    /// <summary>The state DWORD of SetCharacterState kind 6 (m_pLifeState + 8, bytes 8 .. 11).</summary>
    private const int StateDword08 = 0x08;

    /// <summary>
    /// CGObjPC::SetCharacterState (slot 171, 0x4F0AD0, GObjPC.cpp:10316): one of the state values of
    /// the player by the kind (its BYTE), the value <paramref name="dwArg2"/>: 2 the stall byte
    /// (0x06), 3 state byte 0x07, 6 the DWORD at state byte 8 (bytes 8 .. 11, little-endian), 7
    /// <see cref="SetPKState"/>, 8 <see cref="SetStateByte0D"/>, 9 the ride byte (0x0E), 10
    /// <see cref="SetJobState"/>, 11 <see cref="SetTeleportState"/>(no target, the value, 0xFF, 0),
    /// 12 the world byte (0x11), 13 <see cref="SetStateByte12"/>, 15 the make stuff state (a value
    /// 1 or 2 stops the move first; byte 0x14). Another kind (4, 5, 14 too) asserts. True.
    /// </summary>
    /// <remarks>
    /// The plain cases write the byte as the original does, without a message. The original
    /// returns what the case leaves in eax.
    /// </remarks>
    public bool SetCharacterState(uint dwArg1, uint dwArg2)
    {
        switch ((byte)dwArg1)
        {
            case 2:
                _state[PlayerStateByte.Stall] = (byte)dwArg2;
                break;
            case 3:
                _state[PlayerStateByte.State07] = (byte)dwArg2;
                break;
            case 6:
                BinaryPrimitives.WriteUInt32LittleEndian(_state.AsSpan(StateDword08), dwArg2);
                break;
            case 7:
                SetPKState((byte)dwArg2);
                break;
            case 8:
                SetStateByte0D((byte)dwArg2);
                break;
            case 9:
                _state[PlayerStateByte.Riding] = (byte)dwArg2;
                break;
            case 10:
                SetJobState((byte)dwArg2);
                break;
            case 11:
                SetTeleportState(null, (byte)dwArg2, 0xFF, 0.0f);
                break;
            case 12:
                _state[PlayerStateByte.World] = (byte)dwArg2;
                break;
            case 13:
                SetStateByte12((byte)dwArg2);
                break;
            case 15:
                // The original tests the DWORD, then stores its BYTE (SetStateByte14).
                if (dwArg2 is 1 or 2)
                    StopMove(Movement.MoveAngle, true);
                _state[PlayerStateByte.State14] = (byte)dwArg2;
                break;
            default:
                Diagnostics.AssertFail("CGObjPC::SetCharacterState: kind " + (byte)dwArg1);
                break;
        }
        return true;
    }

    /// <summary>CGObjPC::SetStateByte12 (sub_4E0C20): state byte 0x12; a change stops the move first.</summary>
    public void SetStateByte12(byte byValue)
    {
        if (_state[PlayerStateByte.State12] == byValue)
            return;
        StopMove(Movement.MoveAngle, true);
        _state[PlayerStateByte.State12] = byValue;
    }
}
