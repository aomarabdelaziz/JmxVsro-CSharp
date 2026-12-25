using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.GameServer.Objects;

/// <summary>The state bytes every character has (the first bytes of CGObj +0x30's block).</summary>
public static class CharStateByte
{
    /// <summary>0: the life state (1 alive, 2 dead, 3 leaving).</summary>
    public const int Life = 0x00;
    /// <summary>2: the motion state (CGObjChar::vf63).</summary>
    public const int Motion = 0x02;
    /// <summary>3: the body mode (CGObjChar::vf64).</summary>
    public const int BodyMode = 0x03;
    /// <summary>4: a database job holds the character (CGObjChar::vf342).</summary>
    public const int AsyncQuery = 0x04;
    /// <summary>The block of an NPC (CGObjNPC +0x1CCD m_abLifeState[6]).</summary>
    public const int NpcCount = 6;
}

/// <summary>
/// A character (CGObjChar, GObjChar.cpp, with the CGObjMobile part the port keeps here): the base
/// of the players, the NPCs, the monsters and the COS. It has the state block (life, motion, body
/// mode, ...), the parameters (<see cref="ParamKeeper"/>) and HP / MP (CharacterObject.Vitals.cs).
/// </summary>
/// <remarks>
/// The state block is a byte array of the kind's size (a player 0x15 bytes, an NPC 6), where the
/// original points CGObj +0x30 at a block of the derived class. The skill block, the abnormal
/// states, the relations and the scheduler come with their Phase 4 slices.
/// </remarks>
public abstract partial class CharacterObject : GameObject, IParamOwner
{
    /// <summary>The state block (CGObj +0x30 m_pLifeState), by <see cref="CharStateByte"/> and the kind's own indexes.</summary>
    protected readonly byte[] _state;

    /// <summary>A character with a state block of <paramref name="nStateBytes"/> bytes.</summary>
    protected CharacterObject(int nStateBytes)
    {
        _state = new byte[nStateBytes];
        Params.Init(this);
    }

    /// <summary>+1EC m_Param: the parameters.</summary>
    public ParamKeeper Params { get; } = new();

    /// <summary>+A2D m_byRegenHP: the character regenerates HP (1 after slot 0).</summary>
    public bool RegenHP { get; set; } = true;
    /// <summary>+A2C m_byRegenMP: the character regenerates MP (1 after slot 0).</summary>
    public bool RegenMP { get; set; } = true;

    /// <summary>The life state byte (CGObj::GetLifeState): 1 alive, 2 dead, 3 leaving the game.</summary>
    public byte LifeState => _state[CharStateByte.Life];
    /// <summary>CGObjChar::vf63: the motion state byte (0 standing, 2 walking, 3 running, 4 sitting, ...).</summary>
    public byte MotionState => _state[CharStateByte.Motion];
    /// <summary>CGObjChar::vf64: the body mode byte.</summary>
    public byte BodyMode => _state[CharStateByte.BodyMode];
    /// <summary>The async query byte is 1: a database job holds the character.</summary>
    public bool AsyncQueryPending => _state[CharStateByte.AsyncQuery] == 1;

    /// <summary>CGObjChar::vf65 (0x4AA5C0): the value of the parameter.</summary>
    public float GetParam(ushort wID) => Params.GetValue(wID);

    /// <summary>CGObjChar::vf66: the HP of the record.</summary>
    public abstract int CurHP { get; }
    /// <summary>CGObjChar::vf67: the MP of the record.</summary>
    public abstract int CurMP { get; }
    /// <summary>CGObjChar::vf68 (0x4A6830): parameter 3.</summary>
    public int MaxHP => (int)GetParam(ParamID.MaxHP);
    /// <summary>CGObjChar::vf69 (0x4A6850): parameter 4.</summary>
    public int MaxMP => (int)GetParam(ParamID.MaxMP);
    /// <summary>CGObjChar::vf73 (0x4A6870): parameter 0.</summary>
    public byte Level => (byte)GetParam(ParamID.Level);

    /// <summary>
    /// CGObjChar::vf345 (0x4A83F0): the parameters of the reference (with the update of slot 346's
    /// argument 1), the keeper updated, then the speeds.
    /// </summary>
    public void InitParams()
    {
        LoadRefParams(1);
        Params.Update();
        UpdateSpeed();
    }

    /// <summary>
    /// slot 346: the parameters of the kind from its record and reference object; with
    /// <paramref name="dwArg1"/> 1 the keeper is updated and the speeds sent.
    /// </summary>
    protected abstract void LoadRefParams(uint dwArg1);

    /// <summary>CGObjChar::vf314 (0x4AA410): the walk / run speeds from the parameters (0x30D0).</summary>
    public abstract void UpdateSpeed();

    /// <summary>slot 334: the stats to a player (a nullsub for the others).</summary>
    public virtual void SendCharStats()
    {
    }
}
