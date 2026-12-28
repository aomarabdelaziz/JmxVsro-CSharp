using JmxVsro.GameServer.Items.Enchant;

namespace JmxVsro.GameServer.Objects;

public sealed partial class PlayerCharacter
{
    /// <summary>CHAR_STATE_MAKESTUFF: the character state of a running alchemy request (slot 171, case 15).</summary>
    public const int CharStateMakeStuff = 15;

    /// <summary>+0x2210 m_MakeStuff: the alchemy job of the player.</summary>
    public MakeStuffState MakeStuff { get; } = new();

    /// <summary>
    /// The game that runs the tick step of <see cref="MakeStuff"/>; set by the request that starts
    /// the job (the original's player reaches its game through a global).
    /// </summary>
    internal Game? MakeStuffGame { get; set; }

    /// <summary>
    /// CGObjPC::SetCharacterState (slot 171, GObjPC.cpp:10316) case 15: a value 1 or 2 stops the
    /// player (with the stop message); the value goes to state byte 0x14.
    /// </summary>
    public void SetMakeStuffState(byte byValue)
    {
        if (byValue is 1 or 2)
            StopMove(Movement.MoveAngle, true);
        _state[PlayerStateByte.State14] = byValue;
    }

    /// <summary>
    /// The alchemy part of CGObjPC::vf415 (GObjPC_2.cpp:2232): a dead player loses the job
    /// (state 0, the abort answer, reset); at the third tick the step of the kind runs; the tick
    /// counter of a job that is still running grows.
    /// </summary>
    /// <remarks>
    /// The original runs it after the logout countdown, the potions, the timed jobs and event 24 of
    /// vf415; the countdown here only sets a flag, the others are not ported yet, so the order seen
    /// from outside is the same.
    /// </remarks>
    internal void TickMakeStuff()
    {
        MakeStuffState state = MakeStuff;
        if (state.Active != 1)
            return;
        if (LifeState == 2)
        {
            SetMakeStuffState(0);
            MakeStuffSteps.SendMakeStuffAbort(this, state.Kind);
            state.Reset();
        }
        if (state.Ticks == 3)
        {
            switch (state.Kind)
            {
                case MakeStuffKind.ResolveMaterial:
                case MakeStuffKind.Compound:
                    Commands.MakeStuffCommands.ContinueMakeStuff(MakeStuffGame, this);
                    break;
                case 3:
                case 4:
                case 5:
                case 6:
                case 7:
                case 8:
                    MakeStuffSteps.ExecuteMakeStuff(MakeStuffGame, this);
                    break;
                case MakeStuffKind.SocketInsert:
                    MakeStuffSteps.ExecuteSocketInsert(MakeStuffGame, this);
                    break;
                default:
                    Util.Diagnostics.AssertFail("CGObjPC::vf415: make-stuff kind " + state.Kind);
                    break;
            }
        }
        if (state.Active == 1)
            state.Ticks++;
    }
}
