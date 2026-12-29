using System.Numerics;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// CGCharAutoNavigator (GCharAutoCommandActor.cpp, CGObjChar +0x1BF4): walks its owner to a target
/// until the distance is between the minimum and the maximum range of the running automatic
/// command. The moves are queued as 0x7021 commands of the owner's command source (with 0x704F 3 to
/// run), one step every 100 ms.
/// </summary>
/// <remarks>
/// <para>Deviation: the navigator keeps the target object with its game ID, so that
/// <see cref="Stop"/> clears the target's chaser without the game; the original finds the ID again
/// (the same object while it is in the game).</para>
/// <para>A riding player's move is the 0x70C5 command of its vehicle (AllocMoveCmd: {the COS's game
/// ID, 1, the move}); a siege structure is approached at the player's structure place (Place2284).
/// The AI's pick up (<see cref="Ai.Tactics.AiStatePickItem"/>) drives the pet's own navigator.</para>
/// </remarks>
public sealed class AutoNavigator
{
    private readonly CharacterObject _owner;
    private GameObject? _target;
    // +14 m_dwLastUpdate.
    private uint _lastUpdate;

    internal AutoNavigator(CharacterObject owner) => _owner = owner;

    /// <summary>+08 m_dwTargetID: the game ID of the target, 0 for none.</summary>
    public uint TargetID { get; private set; }
    /// <summary>+0C m_wMinRange.</summary>
    public ushort MinRange { get; private set; }
    /// <summary>+0E m_wMaxRange.</summary>
    public ushort MaxRange { get; private set; }
    /// <summary>+18 m_dwChaserID: the game ID of the player that follows this character.</summary>
    public uint ChaserID { get; internal set; }

    /// <summary>CGCharAutoNavigator::SetRange (sub_4B0B40).</summary>
    public void SetRange(ushort wMinRange, ushort wMaxRange)
    {
        MinRange = wMinRange;
        MaxRange = wMaxRange;
    }

    /// <summary>CGCharAutoNavigator::ClearTarget (sub_4B0450): the target forgets its chaser; no target.</summary>
    private void ClearTarget()
    {
        if (TargetID == 0)
            return;
        if (_target is CharacterObject chased)
            chased.Navigator.ChaserID = 0;
        _target = null;
        TargetID = 0;
    }

    /// <summary>
    /// CGCharAutoNavigator::SetTarget (sub_4B0350): follows the target (a player target learns its
    /// chaser); false while a stone buff holds the owner or without the target (any object: the
    /// pick up follows a ground item). Equal ranges under
    /// 10 get 2 more of maximum.
    /// </summary>
    public bool SetTarget(Game game, uint dwTargetID, ushort wMinRange, ushort wMaxRange)
    {
        if (_owner.SkillBlock.StoneBuff != null)
            return false;
        if (game.FindObject(dwTargetID) is not { } target)
            return false;
        ClearTarget();
        if (target is PlayerCharacter chaser)
            chaser.Navigator.ChaserID = _owner.GameID;
        _target = target;
        TargetID = dwTargetID;
        MinRange = wMinRange;
        MaxRange = wMaxRange;
        if (wMaxRange == wMinRange && wMinRange < 10)
            MaxRange = unchecked((ushort)(wMaxRange + 2));
        _lastUpdate = 0;
        return true;
    }

    /// <summary>CGCharAutoNavigator::Stop (sub_4B03F0): a moving owner stops (with the notice when <paramref name="bStopMove"/>); no target.</summary>
    public void Stop(bool bStopMove)
    {
        if (_owner.Movement.IsMoving)
            _owner.StopMove(_owner.Movement.MoveAngle, bStopMove);
        ClearTarget();
    }

    /// <summary>
    /// CGCharAutoNavigator::Update (sub_4B0490): every 100 ms while the target is in the game and the
    /// owner alive; more than 1000 away stops. Closer than the radii (less 4) with a larger minimum
    /// range: one radius back. Farther than the maximum range: towards the target until the minimum
    /// range (not when already heading there within 15 degrees), running. A step out of the world's
    /// regions stops.
    /// </summary>
    public void Update(Game game)
    {
        if (TargetID == 0)
            return;
        if (game.FindObject(TargetID) is not { } targetObj)
        {
            Stop(true);
            return;
        }
        uint dwNow = game.TickCount;
        if (unchecked(dwNow - _lastUpdate) < 100)
            return;
        if (_owner.LifeState == 2)
        {
            Stop(true);
            return;
        }
        _lastUpdate = dwNow;

        // A structure is approached at the player's structure place (+0x2284).
        NavPlace dest = _owner is PlayerCharacter pc ? pc.ChasePlaceOf(targetObj) : targetObj.Place;
        NavPlace own = _owner.Place;
        Vector3 offset = RegionId.Offset(own.Position, own.Region, dest.Position, dest.Region);
        float fDist = offset.Length();
        if (fDist > 1000.0)
        {
            Stop(true);
            return;
        }

        int nRadius = _owner.BCRadius;
        if (targetObj is CharacterObject targetChar)
            nRadius += targetChar.BCRadius;

        Vector3 pos;
        RegionId region;
        if ((float)(nRadius - 4) > fDist && nRadius < MinRange)
        {
            // Too close: one radius back, away from the target (Y left as it is).
            offset = Normalize(offset);
            float fBack = nRadius;
            pos = new Vector3(own.Position.X - offset.X * fBack, (float)(own.Position.Y - 0.0 * fBack), own.Position.Z - fBack * offset.Z);
            region = own.Region;
            RegionId.Normalize(ref pos, ref region);
            if (game.Map.FindRegion(_owner.WorldID, region) == null)
            {
                Stop(true);
                return;
            }
            PushMove(region, pos, true);
            return;
        }

        if (!(MaxRange < fDist))
            return;

        // Too far: towards the target until the minimum range.
        offset = Normalize(offset);
        if (_owner.Movement.IsMoving)
        {
            // Already heading there (15 degrees at most).
            Vector3 dir = _owner.Direction;
            float fDot = (float)(offset.X * dir.X + dir.Y * 0.0 + dir.Z * offset.Z);
            if (Math.Acos(fDot) < Math.PI / 12.0)
                return;
        }
        float fStep = fDist > MinRange ? fDist - MinRange : fDist;
        pos = new Vector3(own.Position.X + offset.X * fStep, (float)(own.Position.Y + 0.0 * fStep), own.Position.Z + fStep * offset.Z);
        region = own.Region;
        RegionId.Normalize(ref pos, ref region);
        if (game.Map.FindRegion(_owner.WorldID, region) == null)
        {
            Stop(true);
            return;
        }
        if (!PushMove(region, pos, false))
            return;
        if (_owner.MotionState == 3)
            return;
        Msg run = new(MovementCommands.MsgMotionRequest);
        run.WriteByte(3);
        AutoCommandActor.PushCommand(_owner, run);
    }

    // Vector3::Normalize of the engine: a zero vector stays zero.
    private static Vector3 Normalize(Vector3 v)
    {
        float fLength = v.Length();
        return fLength > 0f ? v / fLength : v;
    }

    // The move by destination (FillMove: the speed mode and the angle are not written), queued by
    // AllocMoveCmd: 0x70C5 {the ridden COS's game ID, 1} for a riding player (bAssertCos: a missing
    // vehicle is asserted, the step back only), 0x7021 otherwise.
    private bool PushMove(RegionId region, Vector3 pos, bool bAssertCos)
    {
        MoveInfo move = new()
        {
            Type = MoveType.ByDestination,
            RegionID = region.Value,
            X = (int)pos.X,
            Y = (int)pos.Y,
            Z = (int)pos.Z,
        };
        Msg msg;
        if (_owner is PlayerCharacter pc && pc.IsRiding)
        {
            msg = new(Commands.CosCommands.Opcodes.CommandReq);
            Objects.Cos.CosObject? ride = pc.CosMgr.Ride;
            if (bAssertCos && ride == null)
                Diagnostics.AssertFail("AllocMoveCmd: no vehicle");
            msg.WriteUInt32(ride?.GameID ?? 0).WriteByte(1);
        }
        else
        {
            msg = new(MovementCommands.MsgMoveRequest);
        }
        move.Write(msg, false);
        return AutoCommandActor.PushCommand(_owner, msg);
    }
}
