using System.Numerics;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The slots of a mobile object the movers call back (the virtual calls of the original): the
/// character's StopMove (slot 300, with its notice and motion state) and MoveBy (slot 305).
/// </summary>
public interface IMovementOwner
{
    /// <summary>CGObjChar::StopMove (slot 300): stop facing the angle, the notice to the region when <paramref name="bNotify"/>.</summary>
    void StopMove(float fAngle, bool bNotify);

    /// <summary>CGObjMobile::MoveBy (slot 305): step the object by the offset; the result of MoveToPlace.</summary>
    int MoveBy(Vector3 step);
}

/// <summary>
/// The movement of an object that moves (the CGObjMobile part of a character, GObjMoverByCmd.cpp /
/// GObjMoverByDest.cpp): its move (<see cref="Info"/>, m_Move), its speeds and the two movers, by
/// command (a direction the client steers) and by destination (a point to walk to). The owner keeps
/// its place and direction; the movement turns it and steps it every frame.
/// </summary>
/// <remarks>
/// The original makes the movers members of every mobile object; here one component per object
/// holds them, so the players now and the monsters / COS of later phases share it.
/// </remarks>
public sealed class Movement
{
    /// <summary>The longest step of one frame (CGObjMover::CalcStep).</summary>
    public const float MaxStep = 160f;
    /// <summary>A destination this close is reached (CGObjMoverByDest::HasArrived).</summary>
    public const float ArriveDistance = 0.5f;
    /// <summary>A new destination this close to the current one is ignored while moving (CGObjMoverByDest::Start).</summary>
    public const float SameDestinationDistance = 5f;

    private readonly GameObject _owner;
    private readonly IMovementOwner _callbacks;
    private bool _commandMoving;        // CGObjMoverByCmd m_bMoving
    private bool _destinationMoving;    // CGObjMoverByDest m_bMoving
    private RegionId _startRegion;      // CGObjMoverByDest m_wStartRegionID
    private Vector3 _start;             // CGObjMoverByDest m_vStart

    /// <summary>The movement of <paramref name="owner"/>, whose slots <paramref name="callbacks"/> are.</summary>
    public Movement(GameObject owner, IMovementOwner callbacks)
    {
        _owner = owner;
        _callbacks = callbacks;
    }

    /// <summary>+0x154 m_Move: the move (type 0, running, no flags after the constructor).</summary>
    public MoveInfo Info = MoveInfo.Initial;

    /// <summary>m_fWalkSpeed (parameter 23).</summary>
    public float WalkSpeed { get; set; }
    /// <summary>m_fRunSpeed (parameter 24).</summary>
    public float RunSpeed { get; set; }
    /// <summary>m_fSpeed: the speed of the speed mode.</summary>
    public float Speed { get; private set; }

    /// <summary>CGObjMobile::IsMoving (slot 304): the mover of the move's type is moving.</summary>
    public bool IsMoving => Info.Type switch
    {
        MoveType.ByCommand => _commandMoving,
        MoveType.ByDestination => _destinationMoving,
        _ => AssertType(false),
    };

    /// <summary>CGObjMobile::GetMoveAngle (slot 300): the angle of the move by command, else the direction.</summary>
    public float MoveAngle => Info.Type switch
    {
        MoveType.ByCommand => Info.Angle,
        MoveType.ByDestination => _owner.Angle,
        _ => AssertType(0f),
    };

    /// <summary>CGObjMobile::SetDirection (slot 230): the owner faces the angle; a move by command keeps it.</summary>
    public void SetDirection(float fAngle)
    {
        _owner.SetDirection(fAngle);
        if (Info.Type == MoveType.ByCommand)
            Info.Angle = fAngle;
    }

    /// <summary>
    /// CGObjMobile::StartMove (slot 302): the mover of the new move's type takes it (an unknown
    /// type asserts); only an object alive (<paramref name="byLifeState"/> 1) moves.
    /// </summary>
    public bool StartMove(in MoveInfo move, byte byLifeState)
    {
        if (move.Type >= 2)
        {
            Diagnostics.AssertFail("CGObjMobile::StartMove: type " + move.Type);
            return false;
        }
        if (byLifeState != 1)
            return false;
        return move.Type == MoveType.ByCommand ? StartByCommand(move) : StartByDestination(move);
    }

    /// <summary>
    /// CGObjMobile::StopMove (the base of slot 300): both movers stop facing the angle. Callers that
    /// stop a character go through its StopMove (<see cref="IMovementOwner.StopMove"/>).
    /// </summary>
    public void StopMovers(float fAngle)
    {
        if (Info.Type >= 2)
            Diagnostics.AssertFail("CGObjMobile::StopMove: type " + Info.Type);
        // CGObjMoverByDest::Stop: the destination becomes the place (truncated).
        Vector3 pos = _owner.Place.Position;
        Info.X = (int)pos.X;
        Info.Y = (int)pos.Y;
        Info.Z = (int)pos.Z;
        SetDirection(fAngle);
        _destinationMoving = false;
        // CGObjMoverByCmd::Stop: the move flags cleared.
        Info.Flags &= 0xF0;
        SetDirection(fAngle);
        _commandMoving = false;
    }

    /// <summary>
    /// CGObjMobile::StopTurn (slot 297): the mover of the move's type faces the angle; by command the
    /// turn flags are cleared (by destination the mover has no turn of its own).
    /// </summary>
    public void StopTurn(float fAngle)
    {
        switch (Info.Type)
        {
            case MoveType.ByCommand:
                SetDirection(fAngle);
                Info.Flags &= 0x0F;
                break;
            case MoveType.ByDestination:
                // CGObjMoverByDest::StopTurn (pure in the base; the destination mover's is empty).
                break;
            default:
                AssertType(false);
                break;
        }
    }

    /// <summary>CGObjMobile::SetSpeedMode (slot 303): the move's speed mode and the current speed (0 walk, 1 run).</summary>
    public void SetSpeedMode(byte byMode)
    {
        if (Info.Type >= 2)
            Diagnostics.AssertFail("CGObjMobile::SetSpeedMode: type " + Info.Type);
        Info.SpeedMode = byMode;
        SetCurrentSpeed(byMode);
    }

    /// <summary>CGObjMobile::SetCurrentSpeed: the current speed of the mode (0 walk, 1 run; others assert).</summary>
    public void SetCurrentSpeed(byte byMode)
    {
        if (byMode == 0)
            Speed = WalkSpeed;
        else if (byMode == 1)
            Speed = RunSpeed;
        else
            Diagnostics.AssertFail("CGObjMobile::SetCurrentSpeed: mode " + byMode);
    }

    /// <summary>
    /// CGObjMover::Refresh of the move's type (CGObjMobile::ReadMoveState): the speed mode again;
    /// by command the owner faces the move's angle, by destination it turns to the destination.
    /// </summary>
    public void Refresh()
    {
        SetSpeedMode(Info.SpeedMode);
        if (Info.Type == MoveType.ByCommand)
            SetDirection(Info.Angle);
        else
            TurnToDestination();
    }

    /// <summary>
    /// The mover part of CGObjMobile::Update (slot 211): the step of the move's mover, then the
    /// owner moves by it (slot 305). A destination reached stops the owner (slot 300, no notice).
    /// </summary>
    public void Update(float fElapsed)
    {
        if (Info.Type == MoveType.None)
            return;
        Vector3 step;
        bool bStep = Info.Type == MoveType.ByCommand ? StepByCommand(fElapsed, out step) : StepByDestination(fElapsed, out step);
        if (!bStep)
            return;
        _callbacks.MoveBy(step);
    }

    // -- by command (CGObjMoverByCmd) --------------------------------------------------------------

    // vf04: the move copied, the owner faces its angle; moving when flag bit 0.
    private bool StartByCommand(in MoveInfo move)
    {
        Info.Type = move.Type;
        Info.Angle = move.Angle;
        Info.Flags = move.Flags;
        SetDirection(Info.Angle);
        if ((Info.Flags & 1) != 0)
            _commandMoving = true;
        return true;
    }

    // vf03
    private bool StepByCommand(float fElapsed, out Vector3 step)
    {
        step = default;
        if (!_commandMoving)
            return false;
        step = CalcStep(fElapsed);
        return true;
    }

    // -- by destination (CGObjMoverByDest) ---------------------------------------------------------

    // vf04: a destination within one region of the owner's (by X and Z index); a destination within
    // 5 of the current one while moving is ignored. The start point is kept for the arrival test.
    private bool StartByDestination(in MoveInfo move)
    {
        RegionId ownerRegion = _owner.Place.Region;
        if (Math.Abs((move.RegionID & 0xFF) - (ownerRegion.Value & 0xFF)) >= 2
            || Math.Abs((move.RegionID >> 8) - (ownerRegion.Value >> 8)) >= 2)
        {
            return false;
        }
        float fDX = move.X - (float)Info.X;
        float fDZ = move.Z - (float)Info.Z;
        if ((float)Math.Sqrt(fDZ * fDZ + fDX * fDX) <= SameDestinationDistance && IsMoving)
            return false;
        Info.Type = move.Type;
        Info.RegionID = move.RegionID;
        Info.X = move.X;
        Info.Y = move.Y;
        Info.Z = move.Z;
        _startRegion = ownerRegion;
        _start = _owner.Place.Position;
        TurnToDestination();
        _destinationMoving = true;
        return true;
    }

    // vf03: a destination reached stops the move; otherwise the owner turns to it and steps, the
    // step cut to the offset to the destination.
    private bool StepByDestination(float fElapsed, out Vector3 step)
    {
        step = default;
        if (!_destinationMoving)
            return false;
        if (HasArrived())
        {
            _callbacks.StopMove(MoveAngle, false);
            return false;
        }
        TurnToDestination();
        step = CalcStep(fElapsed);
        Vector3 offset = RegionId.OffsetXZ(_owner.Place.Position, _owner.Place.Region,
                                           new Vector3(Info.X, Info.Y, Info.Z), new RegionId(Info.RegionID));
        if (step.Length() > offset.Length())
            step = offset;
        return true;
    }

    // vf10 (the destination mover's turn): the owner faces the destination.
    private void TurnToDestination()
    {
        Vector3 offset = RegionId.OffsetXZ(_owner.Place.Position, _owner.Place.Region,
                                           new Vector3(Info.X, 0f, Info.Z), new RegionId(Info.RegionID));
        SetDirection((float)Math.Atan2(offset.Z, offset.X));
    }

    // vf09: within 0.5 of the destination, or past it (the ways to the destination and back to the
    // start point face the same way).
    private bool HasArrived()
    {
        NavPlace place = _owner.Place;
        RegionId destRegion = new(Info.RegionID);
        Vector3 offset = RegionId.OffsetXZ(place.Position, place.Region, new Vector3(Info.X, Info.Y, Info.Z), destRegion);
        if (offset.Length() <= ArriveDistance)
            return true;
        Vector3 toDest = RegionId.OffsetXZ(place.Position, place.Region, new Vector3(Info.X, 0f, Info.Z), destRegion);
        Vector3 toStart = RegionId.OffsetXZ(place.Position, place.Region, _start, _startRegion);
        return toStart.Z * toDest.Z + toStart.X * toDest.X > 0f;
    }

    // -- common ------------------------------------------------------------------------------------

    // CGObjMover::CalcStep: along the owner's direction at its speed, at most 160; X / Z below 0.01
    // become 0.
    private Vector3 CalcStep(float fElapsed)
    {
        float fLength = Math.Min(Math.Abs(Speed * fElapsed), MaxStep);
        Vector3 dir = _owner.Direction;
        float fX = dir.X * fLength;
        float fZ = fLength * dir.Z;
        if (Math.Abs(fX) < 0.01f)
            fX = 0f;
        if (Math.Abs(fZ) < 0.01f)
            fZ = 0f;
        return new Vector3(fX, 0f, fZ);
    }

    private T AssertType<T>(T value)
    {
        Diagnostics.AssertFail("CGObjMobile: move type " + Info.Type);
        return value;
    }
}
