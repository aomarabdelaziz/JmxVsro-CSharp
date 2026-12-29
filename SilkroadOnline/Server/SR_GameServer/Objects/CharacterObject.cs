using System.Numerics;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Util;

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
/// states, the relations and the scheduler live in the other CharacterObject partials.
/// </remarks>
public abstract partial class CharacterObject : GameObject, IParamOwner, IMovementOwner
{
    /// <summary>The state block (CGObj +0x30 m_pLifeState), by <see cref="CharStateByte"/> and the kind's own indexes.</summary>
    protected readonly byte[] _state;

    /// <summary>A character with a state block of <paramref name="nStateBytes"/> bytes.</summary>
    protected CharacterObject(int nStateBytes)
    {
        _state = new byte[nStateBytes];
        Params.Init(this);
        Movement = new Movement(this, this);
    }

    /// <summary>The stop of a character to its region: game ID, then the position (CGObjChar::StopMove).</summary>
    public const ushort MsgStopAck = 0xB023;
    /// <summary>The speeds of a character to its region: game ID, walk, run (CGObjChar::UpdateSpeed).</summary>
    public const ushort MsgSpeed = 0x30D0;

    /// <summary>The movement of the character (the CGObjMobile part: the move, the speeds, the movers).</summary>
    public Movement Movement { get; }
    /// <summary>+m_Move: how the character moves.</summary>
    public ref MoveInfo Move => ref Movement.Info;
    /// <summary>m_fWalkSpeed (parameter 23).</summary>
    public float WalkSpeed => Movement.WalkSpeed;
    /// <summary>m_fRunSpeed (parameter 24).</summary>
    public float RunSpeed => Movement.RunSpeed;
    /// <summary>Parameter 140 (100 for a player or an NPC; buffs change it).</summary>
    public float Param140 => GetParam(ParamID.Param140);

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

    /// <summary>
    /// CGObjChar::UpdateSpeed (slot 314, 0x4AA410): the walk / run speeds are parameters 23 / 24,
    /// the current speed follows the move's speed mode and 0x30D0 {game ID, walk, run} goes to the
    /// region. A player with a reference look takes its fixed speeds
    /// (<see cref="TryGetFixedSpeeds"/>); a riding player overrides this.
    /// </summary>
    public virtual void UpdateSpeed()
    {
        if (TryGetFixedSpeeds(out float fWalk, out float fRun))
        {
            Movement.WalkSpeed = fWalk;
            Movement.RunSpeed = fRun;
        }
        else
        {
            Movement.WalkSpeed = GetParam(ParamID.WalkSpeed);
            Movement.RunSpeed = GetParam(ParamID.RunSpeed);
        }
        Movement.SetCurrentSpeed(Move.SpeedMode);
        Msg msg = new(MsgSpeed);
        msg.WriteUInt32(GameID).WriteSingle(Movement.WalkSpeed).WriteSingle(Movement.RunSpeed);
        SendToBlock(msg);
    }

    /// <summary>The fixed walk / run speeds of a player's reference look (PC_TRANSFORM bFixedSpeed 1); false for everyone else.</summary>
    protected virtual bool TryGetFixedSpeeds(out float fWalk, out float fRun)
    {
        fWalk = fRun = 0f;
        return false;
    }

    /// <summary>
    /// slot 333 (CGObjNPC::vf333, 0x4C0D90): the look this character gives a player that takes it
    /// (GOBJNPC_INFO333): cleared, with only the reference object.
    /// </summary>
    internal virtual void WriteTransformLook(PcTransform look)
    {
        look.Clear();
        look.RefObj = Ref;
    }

    /// <summary>CGObjChar::StopMove (slot 300): stop facing the angle, the notice to the region when <paramref name="bNotify"/>.</summary>
    public abstract void StopMove(float fAngle, bool bNotify);

    /// <summary>CGObjMobile::MoveBy (slot 305): the place moved by the step, with reason 0.</summary>
    /// <remarks>A player (<see cref="PlayerCharacter.MoveBy"/>) and a COS (<see cref="Objects.Cos.CosObject.MoveBy"/>) override it.</remarks>
    public virtual int MoveBy(Vector3 step)
    {
        NavPlace place = Place;
        place.Position += step;
        return MoveToPlace(place, 0);
    }

    /// <summary>
    /// CGObj::WritePosition: the region, the position and the angle (GOBJ_POS_ANGLE: 0 .. 2 pi as a
    /// WORD).
    /// </summary>
    public void WritePosition(Msg msg)
    {
        float fAngle = Angle;
        if (fAngle < 0f)
            fAngle = (float)(fAngle + 2.0 * Math.PI);
        msg.WriteUInt16(Place.Region.Value)
           .WriteSingle(Place.Position.X).WriteSingle(Place.Position.Y).WriteSingle(Place.Position.Z)
           .WriteUInt16(MoveInfo.PackAngle(fAngle));
    }

    /// <summary>
    /// The state chain of slot 293 up to the character: CGObj::WriteStateToStream (0x484FB0, the
    /// game ID, region, position and packed angle), CGObjMobile (the move), CGObjChar (0x4A6E00:
    /// the state bytes 0 .. 3, the walk / run speeds, parameter 140, the buffs).
    /// </summary>
    protected void WriteCharState(ByteStream stream, int nMode)
    {
        float fAngle = Angle;
        if (fAngle < 0f)
            fAngle = (float)(fAngle + 2.0 * Math.PI);
        stream.WriteDword(GameID).WriteWord(Place.Region.Value)
              .Write(Place.Position.X).Write(Place.Position.Y).Write(Place.Position.Z)
              .WriteWord(MoveInfo.PackAngle(fAngle));
        Move.Write(stream);
        stream.WriteByte(_state[0]).WriteByte(_state[1]).WriteByte(_state[2]).WriteByte(_state[3])
              .Write(WalkSpeed).Write(RunSpeed).Write(Param140);
        WriteBuffs(stream, nMode);
    }

    /// <summary>The buffs of the state stream (CGCharSkillBlock::WriteToStream).</summary>
    protected virtual void WriteBuffs(ByteStream stream, int nMode) => SkillBlock.WriteToStream(stream, nMode);

    /// <summary>slot 334: the stats to a player (a nullsub for the others).</summary>
    public virtual void SendCharStats()
    {
    }
}
