using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

// AITacticsMove.cpp (in AITactics.cpp) and the move helpers of AITactics_ExtRoutine.cpp: the
// commands, the free steps, the wander / home / pursuit checks and the chase.
public sealed partial class AiTactics
{
    /// <summary>The move check results the AI tests (AI_IsBlocked: refused or collided).</summary>
    private static bool IsBlocked(NavMoveResult result) => (result & NavMoveResult.Refused) != 0 || (result & NavMoveResult.Collided) != 0;

    /// <summary>
    /// AI_ResolveMove: the navigation check of a move from <paramref name="current"/> to
    /// <paramref name="next"/> (mode 1 for a player or COS owner).
    /// </summary>
    private NavMoveResult ResolveMove(NavPlace current, NavPlace next)
    {
        CharacterObject owner = Owner!;
        return Game.Map.Navigation.ResolveMove(owner.IsPlayer || owner.IsCos ? 1 : 0, 1, ref current, ref next);
    }

    // A place at the position (no cell, as the original's dw00 / dw04 cleared), normalised.
    private static NavPlace PlaceAt(RegionId region, Vector3 position)
    {
        RegionId.Normalize(ref position, ref region);
        return new NavPlace(region, position);
    }

    /// <summary>Vector3::Angle: the angle between two vectors (radians; 0 for a zero vector).</summary>
    public static float AngleBetween(Vector3 a, Vector3 b)
    {
        float fLengths = a.Length() * b.Length();
        if (fLengths <= 0f)
            return 0f;
        double dCos = Math.Clamp(Vector3.Dot(a, b) / fLengths, -1.0, 1.0);
        return (float)Math.Acos(dCos);
    }

    /// <summary>The owner's move destination as a place (AI_GetMoveDest: m_Move as a place).</summary>
    public NavPlace MoveDestination()
    {
        MoveInfo move = Owner!.Move;
        return new NavPlace(new RegionId(move.RegionID), new Vector3(move.X, move.Y, move.Z));
    }

    /// <summary>sub_540EE0 (SendTurnCmd): the 0x7023 command with the direction's angle as 0 .. 65535.</summary>
    public void SendTurnCmd(Vector3 dir)
    {
        float fRadian = (float)Math.Atan2(dir.Z, dir.X);
        float fDegree = (float)(fRadian * (180.0 / Math.PI));
        Msg msg = new(0x7023);
        msg.WriteUInt16(unchecked((ushort)(int)(fDegree / 360.0 * 65535.0)));
        PushCmd(msg);
    }

    /// <summary>
    /// sub_540F70 (SendMoveCmd): the 0x7021 command (by destination) to the place
    /// <paramref name="fDist"/> along the direction (a field place normalised to its region; the
    /// coordinates truncated).
    /// </summary>
    public void SendMoveCmd(Vector3 dir, float fDist)
    {
        CharacterObject owner = Owner!;
        RegionId region = owner.Place.Region;
        Vector3 pos = owner.Place.Position + new Vector3(dir.X * fDist, dir.Y * fDist, fDist * dir.Z);
        if (!region.IsDungeon)
            RegionId.Normalize(ref pos, ref region);
        MoveInfo move = default;
        move.Type = MoveType.ByDestination;
        move.RegionID = region.Value;
        move.X = (int)pos.X;
        move.Y = (int)pos.Y;
        move.Z = (int)pos.Z;
        Msg msg = new(0x7021);
        move.Write(msg, false);
        PushCmd(msg);
    }

    /// <summary>
    /// sub_541110 (SendWarpCmd): a moving owner turns first; a warp from the field into a dungeon
    /// is refused ("Trying to warp to dungeon!!!"); else the 0x7022 command with the place.
    /// </summary>
    /// <remarks>
    /// The original writes the raw GOBJ_PLACE (cell pointers included); the command here carries
    /// the region and the position (12 floats' worth of the original's 0x18 bytes are pointers).
    /// </remarks>
    public void SendWarpCmd(NavPlace place)
    {
        CharacterObject owner = Owner!;
        if (owner.Movement.IsMoving)
            SendTurnCmd(owner.Direction);
        if (!owner.Place.Region.IsDungeon && place.Region.IsDungeon)
        {
            Diagnostics.Log(0x2000001, "Trying to warp to dungeon!!!");
            return;
        }
        Msg msg = new(0x7022);
        msg.WriteUInt16(place.Region.Value).WriteSingle(place.Position.X).WriteSingle(place.Position.Y).WriteSingle(place.Position.Z);
        PushCmd(msg);
    }

    /// <summary>
    /// sub_541820 (UpdateRunMode): the run mode of action 10; when the owner's speed mode differs
    /// the 0x704F command (2 walk, 3 run).
    /// </summary>
    public void UpdateRunMode(float fParam)
    {
        byte byRunMode = 0;
        RunAction(_actions[10], new ActionArgs { Distance = fParam }, ref byRunMode);
        if (Owner!.Move.SpeedMode != byRunMode)
            PushByteCmd(0x704F, (byte)((byRunMode == 1 ? 1 : 0) + 2));
    }

    /// <summary>
    /// sub_541730 (MoveTo): an owner that can run, by more than 0.01: its place is kept (+19C, and
    /// +184 when it stands) and the move command goes out.
    /// </summary>
    public void MoveTo(Vector3 dir, float fDist)
    {
        CharacterObject owner = Owner!;
        if (owner.RunSpeed > 0.0f && fDist > (double)0.01f)
        {
            Place19C = owner.Place;
            if (!owner.Movement.IsMoving)
                SpawnPlace = Place19C;
            SendMoveCmd(dir, fDist);
        }
    }

    /// <summary>
    /// sub_541890 (FindFreeStep): the first free step (the owner's speed for 300 ms, at least 5 after
    /// a turn) from the place, turning by 30 degrees to the tactics' side after each blocked one;
    /// the direction becomes the last one tried. True after more than <paramref name="byTries"/>
    /// blocked steps.
    /// </summary>
    public bool FindFreeStep(ref Vector3 dir, NavPlace place, byte byTries)
    {
        float fStep = (float)(Owner!.Movement.Speed * 300.0 / 1000.0);
        Vector3 vDir = dir;
        float fAngle = (float)Math.Atan2(dir.Z, dir.X);
        uint dwTries = 0;
        bool bTurned = false;
        float fLength = fStep;
        for (;;)
        {
            NavPlace dest = PlaceAt(place.Region, place.Position + new Vector3(vDir.X * fLength, vDir.Y * fLength, fLength * vDir.Z));
            if (!IsBlocked(Game.Map.Navigation.ResolveMove(0, 1, ref place, ref dest)))
                break;
            ++dwTries;
            bTurned = true;
            if (TurnSign != 1 && TurnSign != -1)
                Diagnostics.AssertFail("AI::CTactics::FindFreeStep: turn sign");
            fAngle = (float)(TurnSign * (Math.PI / 6.0) + fAngle);
            float fCos = (float)Math.Cos(fAngle);
            float fSin = (float)Math.Sin(fAngle);
            vDir = new Vector3(fCos, 0f, fSin);
            if (fStep >= 5.0f)
            {
                fLength = fStep;
            }
            else
            {
                fStep = 5.0f;
                fLength = 5.0f;
            }
            if (dwTries > byTries)
            {
                dir = new Vector3(fCos, 0f, fSin);
                return true;
            }
        }
        if (bTurned)
            dir = vDir;
        return false;
    }

    /// <summary>sub_541AA0 (CheckDetour): 2 while the owner moves, else <see cref="FindDetour"/>.</summary>
    public int CheckDetour(ref Vector3 dir, NavPlace place, ref float fDist)
    {
        if (Owner!.Movement.IsMoving)
            return 2;
        return FindDetour(ref dir, place, ref fDist);
    }

    /// <summary>
    /// sub_541AE0 (FindDetour): when the step is blocked, the first free one of the 36 directions
    /// after the direction's (distance 15 .. 20; the distance becomes 20); 1 when all are blocked.
    /// </summary>
    public int FindDetour(ref Vector3 dir, NavPlace place, ref float fDist)
    {
        float fLength = fDist;
        NavPlace dest = PlaceAt(place.Region, place.Position + new Vector3(dir.X * fLength, dir.Y * fLength, fLength * dir.Z));
        if (!IsBlocked(Game.Map.Navigation.ResolveMove(0, 1, ref place, ref dest)))
            return 0;
        float fRadius = fDist;
        if (fRadius >= 15.0f)
        {
            if (fRadius >= 20.0f)
                fRadius = 20.0f;
        }
        else
        {
            fRadius = 15.0f;
        }
        int nIndex = GameAI.GetDirectionIndex(dir);
        Vector3 found;
        for (int i = 1; ; )
        {
            found = _ai.GetDirection((i + nIndex) % 36);
            NavPlace step = PlaceAt(place.Region, place.Position + new Vector3(found.X * fRadius, found.Y * fRadius, fRadius * found.Z));
            if (!IsBlocked(ResolveMove(place, step)))
                break;
            if (++i >= 36)
            {
                fDist = 20.0f;
                return 1;
            }
        }
        dir = found;
        fDist = 20.0f;
        return 0;
    }

    /// <summary>sub_541ED0 (IsAhead): the place lies ahead of the owner (the X / Z dot product of the offsets to it and to +19C is above 0).</summary>
    public bool IsAhead(NavPlace place)
    {
        NavPlace owner = Owner!.Place;
        RegionId.TryOffset(owner.Position, owner.Region, place.Position, place.Region, out Vector3 toPlace);
        RegionId.TryOffset(owner.Position, owner.Region, Place19C.Position, Place19C.Region, out Vector3 toLast);
        float fDot = toLast.Z * toPlace.Z + toLast.X * toPlace.X;
        return fDot > 0.0;
    }

    /// <summary>sub_541F60 (IsNear): the place is less than 5 away.</summary>
    public bool IsNear(NavPlace place)
    {
        NavPlace owner = Owner!.Place;
        RegionId.TryOffset(owner.Position, owner.Region, place.Position, place.Region, out Vector3 offset);
        return Math.Sqrt(offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z) < 5.0;
    }

    /// <summary>
    /// sub_545860 (GetWanderDirection): a random distance (85 +- 0 .. 39) and direction (the
    /// owner's heading plus a turn of 45 .. 135 degrees to a random side, towards the leader);
    /// reversed when the first 30 of the way are blocked. False when the owner cannot move or stands
    /// on no cell.
    /// </summary>
    public bool GetWanderDirection(out Vector3 dir, out float fDist)
    {
        dir = default;
        fDist = 0f;
        CharacterObject owner = Owner!;
        if (owner.RunSpeed <= 0.000001 || owner.Place.Cell == null)
            return false;
        NavPlace place = owner.Place;
        int nSign = AiRandom.Rand() % 2;
        int nDistance = AiRandom.Rand() % 40;
        fDist = (float)((nSign != 0 ? 1 : -1) * nDistance + 85.0);
        float fBase = (float)Math.Atan2(owner.Direction.Z, owner.Direction.X);
        int nDegree = AiRandom.Abs() % 91 + 45;
        int nTurn = AiRandom.Rand() % 2 != 0 ? 1 : -1;
        float fTurn = (float)(nDegree * nTurn * (Math.PI / 180.0));
        float fAngle = fBase + fTurn;
        Vector3 ownerDir = owner.Direction;
        dir = Normalize(new Vector3(ownerDir.X + (float)Math.Cos(fAngle), (float)(ownerDir.Y + 0.0), ownerDir.Z + (float)Math.Sin(fAngle)));
        if (LeaderID != 0 && FindChar(LeaderID) is { } leader)
        {
            Vector3 offset = Normalize(RegionId.OffsetXZ(place.Position, place.Region, leader.Place.Position, leader.Place.Region));
            dir += offset;
        }
        dir = Normalize(dir);
        NavPlace dest = PlaceAt(place.Region, place.Position + new Vector3(dir.X * 30.0f, dir.Y * 30.0f, 30.0f * dir.Z));
        if (IsBlocked(ResolveMove(place, dest)))
            dir = new Vector3((float)(dir.X * -1.0), (float)(dir.Y * -1.0), (float)(-1.0 * dir.Z));
        return true;
    }

    /// <summary>
    /// sub_545C50 (SetHomingPlace): +16C becomes a place between the home (the nest's place or the
    /// home place) and <paramref name="place"/>, a third of the home radius plus a random part from
    /// the home (a siege object of type 4: the home itself); the result of the move check from the
    /// home.
    /// </summary>
    public NavMoveResult SetHomingPlace(NavPlace place)
    {
        Nest? nest = Nest;
        NavPlace home = nest != null ? nest.Place : HomePlace;
        Vector3 offset = Normalize(RegionId.OffsetXZ(home.Position, home.Region, place.Position, place.Region));
        float fRadius = nest != null ? (int)nest.Ref.Radius : HomeRadius;
        int nRandom = AiRandom.Rand() % (1 - (int)(fRadius / -3.0));
        Place16C = home;
        float fStep = (float)(nRandom + (double)(float)(fRadius / 3.0));
        Vector3 pos = Place16C.Position + new Vector3(offset.X * fStep, offset.Y * fStep, fStep * offset.Z);
        RegionId region = Place16C.Region;
        RegionId.Normalize(ref pos, ref region);
        Place16C = new NavPlace(region, pos);
        return ResolveMove(home, Place16C);
    }

    /// <summary>
    /// sub_545E50 (IsInPursuitRange): true without a pursuit range (B79 0 / 2, Dw7C 0); without a
    /// nest within the range; with one the range shrinks by what the owner is beyond 1.5 home radii
    /// from home (false when the home region is not near).
    /// </summary>
    public bool IsInPursuitRange(float fDist)
    {
        float fRange = PursuitRange;
        if (Ref!.B79 == 0 || Ref.B79 == 2)
            return true;
        if (fRange == 0.0f)
            return true;
        if (Nest == null)
            return fDist < fRange;
        NavPlace home = HomePlace;
        NavPlace owner = Owner!.Place;
        if (!RegionId.IsNear(owner.Region, home.Region))
            return false;
        float fHomeDist = RegionId.OffsetXZ(owner.Position, owner.Region, home.Position, home.Region).Length();
        float fLimit = (float)(HomeRadius * 1.5);
        float fOver = fHomeDist - fLimit;
        if (fOver > 0.0f)
            fRange -= fOver;
        return !(fRange < fDist);
    }

    /// <summary>
    /// sub_545F70 (IsInHomeRadius): the place is within the home radius (the nest's radius; B80 1:
    /// x 1.5; B80 above 1: always). Without a nest and without a reference radius (Dw84) always.
    /// </summary>
    public bool IsInHomeRadius(NavPlace place)
    {
        NavPlace home;
        float fRadius;
        Nest? nest = Nest;
        if (nest != null)
        {
            home = nest.Place;
            fRadius = (int)nest.Ref.Radius;
        }
        else if ((int)Ref!.Dw84 <= 0)
        {
            return true;
        }
        else
        {
            fRadius = HomeRadius;
            home = HomePlace;
        }
        float fLimit;
        byte byKind = Ref!.B80;
        if (byKind == 0)
            fLimit = fRadius;
        else if (byKind == 1)
            fLimit = (float)(fRadius * 1.5);
        else
            return true;
        Vector3 offset = RegionId.OffsetXZ(place.Position, place.Region, home.Position, home.Region);
        return Math.Sqrt(offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z) < fLimit;
    }

    /// <summary>
    /// sub_55E090 (GetSquadPlace): the place of the squad slot around the target (0.8 x
    /// <see cref="Slot25"/> along the slot's direction), moved towards the target in steps of 0.7
    /// until it is within the radius and on a cell (50 steps at most), then snapped to whole units
    /// (one unit towards the target where it had a fraction). Below 0: the target's place.
    /// </summary>
    public NavPlace GetSquadPlace(int nSlot, CharacterObject target)
    {
        if (nSlot < 0)
            return target.Place;
        float fRadius = (float)(Slot25() * 0.800000011920929);
        Vector3 dir = _ai.SquadManager.GetPlaceDirection(nSlot);
        Vector3 targetPos = target.Place.Position;
        RegionId targetRegion = target.Place.Region;
        NavPlace place = PlaceAt(targetRegion, targetPos + new Vector3(dir.X * fRadius, dir.Y * fRadius, fRadius * dir.Z));
        for (uint dwTry = 0; ; )
        {
            bool bValid = Game.Map.Navigation.ResolveCell(ref place);
            Vector3 offset = RegionId.Offset(place.Position, place.Region, targetPos, targetRegion);
            float fDist = (float)Math.Sqrt(offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z);
            if (!(fDist > fRadius) && bValid)
                break;
            offset = Normalize(offset);
            Vector3 pos = place.Position + new Vector3((float)(offset.X * 0.699999988079071), (float)(offset.Y * 0.699999988079071), (float)(0.699999988079071 * offset.Z));
            RegionId region = place.Region;
            RegionId.Normalize(ref pos, ref region);
            place.Region = region;
            place.Position = pos;
            if (++dwTry >= 50)
                return place;
        }
        Vector3 last = RegionId.Offset(place.Position, place.Region, targetPos, targetRegion);
        float fFloorZ = (float)Math.Floor(place.Position.Z);
        float fFracZ = place.Position.Z - fFloorZ;
        float fFloorX = (float)Math.Floor(place.Position.X);
        float fFracX = Math.Abs(place.Position.X - fFloorX);
        const float fEpsilon = 0.0099999998f;
        float fAdjustX = fEpsilon < fFracX ? (fEpsilon < last.X ? 1.0f : -1.0f) : 0.0f;
        float fAdjustZ = Math.Abs(fFracZ) > fEpsilon ? (fEpsilon < last.Z ? 1.0f : -1.0f) : 0.0f;
        place.Position = new Vector3(fFloorX + fAdjustX, place.Position.Y, fFloorZ + fAdjustZ);
        return place;
    }

    /// <summary>
    /// AI_FinishChase: straight along the way when it is short (30 or less with the short check),
    /// when the owner turns by 5 degrees or more, or when its heading leaves the way by more than
    /// 100; nothing while it moves to a place within 30; else along its heading.
    /// </summary>
    private int FinishChase(Vector3 dir, float fLen, float fAngle, NavPlace ownerPlace, bool bShortCheck, bool bXZ, bool b3D)
    {
        if ((bShortCheck && !(fLen > 30.0)) || !(5.0f > fAngle))
        {
            MoveTo(dir, fLen);
            return 0;
        }
        CharacterObject owner = Owner!;
        Vector3 diff = owner.Direction * fLen - dir * fLen;
        float fDiff = bXZ ? (float)Math.Sqrt(diff.Y * diff.Y + diff.X * diff.X + diff.Z * diff.Z) : diff.Length();
        if (fDiff > 100.0)
        {
            MoveTo(dir, fLen);
            return 0;
        }
        if (owner.Movement.IsMoving)
        {
            NavPlace dest = MoveDestination();
            if (bXZ || RegionId.IsNear(ownerPlace.Region, dest.Region))
            {
                Vector3 offset = b3D
                    ? RegionId.Offset(ownerPlace.Position, ownerPlace.Region, dest.Position, dest.Region)
                    : RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, dest.Position, dest.Region);
                if (offset.Length() > 30.0)
                    return 0;
            }
        }
        MoveTo(owner.Direction, fLen);
        return 0;
    }

    /// <summary>
    /// AI_ChaseToSquadPlace (sub_548BE0, action 11): 2 when the owner cannot run; every 100 ms
    /// (timer 3) the squad place again and the way to it (a moving target: as far as the target
    /// along the way); 1 when it is not near. A place within 30 that the navigation refuses gives
    /// the squad place up; a standing owner walks around obstacles; the path mode of the skill.
    /// </summary>
    private int ChaseToSquadPlace(CharacterObject target, bool bDetour)
    {
        CharacterObject owner = Owner!;
        if (!(0.0f < owner.RunSpeed))
            return 2;
        if (!TimeManager.CheckTimer(3, Tick))
            return 0;
        Squad?.ChangePlace(this);
        NavPlace ownerPlace = owner.Place;
        NavPlace dest = GetSquadPlace(SquadSlot, target);
        if (!RegionId.IsNear(ownerPlace.Region, dest.Region))
            return 1;
        Vector3 dir = RegionId.Offset(ownerPlace.Position, ownerPlace.Region, dest.Position, dest.Region);
        float fLen;
        if (target.Movement.IsMoving)
        {
            fLen = PlaceDistance(owner, target);
            dir = Normalize(dir);
            dest = PlaceAt(ownerPlace.Region, ownerPlace.Position + new Vector3(dir.X * fLen, dir.Y * fLen, fLen * dir.Z));
            if (!RegionId.IsNear(ownerPlace.Region, dest.Region))
                return 1;
        }
        else
        {
            fLen = dir.Length();
            dir = Normalize(dir);
        }
        if (SquadSlot != -1 && fLen < 30.0)
        {
            if (IsBlocked(ResolveMove(ownerPlace, dest)))
            {
                Squad?.ReleasePlace(SquadSlot, this);
                SquadSlot = -1;
            }
        }
        if (bDetour && !owner.Movement.IsMoving)
            CheckDetour(ref dir, ownerPlace, ref fLen);
        _skill.PathMode = 1;
        float fAngle = (float)(AngleBetween(owner.Direction, dir) * (180.0 / Math.PI));
        return FinishChase(dir, fLen, fAngle, ownerPlace, true, false, true);
    }

    /// <summary>
    /// sub_5460D0 (AI_GetFleeWay): the way away from the target, pulled towards the leader (or the
    /// nest, half of it within the home radius); a random way when it is 0 on X and Z. The distance
    /// is 3 times the reference run speed + 5. False when the regions are not near or the target is
    /// more than 2.5 home ranges away.
    /// </summary>
    private bool GetFleeWay(NavPlace ownerPlace, NavPlace targetPlace, out Vector3 dir, out float fDist)
    {
        dir = default;
        fDist = 0f;
        if (!RegionId.IsNear(ownerPlace.Region, targetPlace.Region))
            return false;
        Vector3 away = RegionId.OffsetXZ(targetPlace.Position, targetPlace.Region, ownerPlace.Position, ownerPlace.Region);
        float fAway = (float)Math.Sqrt(away.Y * away.Y + away.X * away.X + away.Z * away.Z);
        Vector3 pull = Vector3.Zero;
        if (LeaderID != 0)
        {
            if (CheckValidTarget(FindChar(LeaderID)) is { } leader)
                pull = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, leader.Place.Position, leader.Place.Region);
        }
        else if (Nest is { } nest)
        {
            NavPlace home = nest.Place;
            pull = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, home.Position, home.Region);
            if (IsInHomeRadius(ownerPlace))
                pull = new Vector3((float)(pull.X * 0.5), (float)(pull.Y * 0.5), (float)(0.5 * pull.Z));
        }
        dir = pull + away;
        if (!(0.000001f < Math.Abs(dir.X)) && !(0.000001f < Math.Abs(dir.Z)))
            dir = new Vector3(AiRandom.Rand(), dir.Y, AiRandom.Rand());
        dir = Normalize(dir);
        fDist = (float)(3 * (int)(Owner!.Ref?.Speed2 ?? 0) + 5.0);
        return !(HomeRange * 2.5 < fAway);
    }
}
