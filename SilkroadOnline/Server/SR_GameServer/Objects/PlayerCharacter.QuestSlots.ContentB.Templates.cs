using JmxVsro.GameServer.Quests;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The player slots the quest handler shapes of QuestTemplates.h call that no earlier phase ported
// (area ContentB, the templates).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC::SetCharacterState (slot 171, GObjPC.cpp:10316): by the kind (its BYTE). 13:
    /// SetStateByte12 (sub_4E0C20: state byte 0x12; a change stops the move first); 15: the make
    /// stuff state (<see cref="SetMakeStuffState"/>); an unknown kind asserts. True.
    /// </summary>
    /// <remarks>
    /// Only the kinds the quests use (13) and 15 are ported; 2, 3, 6 .. 12 note "Not ported yet".
    /// The original returns what the case leaves in eax.
    /// </remarks>
    public bool SetCharacterState(uint dwArg1, uint dwArg2)
    {
        switch ((byte)dwArg1)
        {
            case 13:
                SetStateByte12((byte)dwArg2);
                break;
            case 15:
                SetMakeStuffState((byte)dwArg2);
                break;
            case 2:
            case 3:
            case 6:
            case 7:
            case 8:
            case 9:
            case 10:
            case 11:
            case 12:
                QuestNotes.NotPorted("CGObjPC::SetCharacterState kind " + (byte)dwArg1);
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
