using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

// AITactics_ExtRoutine.cpp: the actions of a pet (Slot18: Act_5488B0, Act_548A30, Act_549040,
// Act_549F80) and of a mercenary (Slot19: Act_548A30, Act_549F80) following its owner.
public sealed partial class AiTactics
{
    /// <summary>
    /// Act_5488B0 (slot 8 of a pet): with a leader, when timer 7 is due: a living leader more than
    /// 66 away is given up (result 0, 2) unless the pet is in BATTLE; 0 otherwise.
    /// </summary>
    private int Act_5488B0(ref byte byResult)
    {
        if (LeaderID == 0 || !TimeManager.CheckTimer(7, Tick))
            return 0;
        CharacterObject? leader = FindChar(LeaderID);
        if (leader == null || leader.LifeState != 1 || CurrentState!.GetStateID() == AiStateID.Battle)
            return 0;
        if (!(PlaceDistance(Owner!, leader) > 66.0f))
            return 0;
        byResult = 0;
        return 2;
    }

    /// <summary>
    /// Act_548A30 (slot 10 of a pet / mercenary): always run. In BATTLE or PICKITEM an owner slower
    /// than its reference run speed gets parameter 24 at 100 percent. Otherwise the speed of the
    /// master (its current speed within 80, from 80 its run speed, x 1.25 while it runs) as a
    /// percent of the reference run speed goes to parameter 24 when the run speed differs from it.
    /// </summary>
    /// <param name="fDist">The distance to the master (UpdateRunMode's float, dwParam1).</param>
    /// <param name="byRun">The run mode (dwParam2): 1.</param>
    /// <remarks>
    /// A master that is gone asserts and nothing changes (the original reads through NULL). A
    /// reference run speed of 0 gives an infinite percent as in the original.
    /// </remarks>
    private int Act_548A30(float fDist, ref byte byRun)
    {
        int nState = CurrentState!.GetStateID();
        CharacterObject owner = Owner!;
        if (nState == AiStateID.Battle || nState == AiStateID.PickItem)
        {
            byRun = 1;
            if ((float)(int)(owner.Ref?.Speed2 ?? 0) > owner.Movement.Speed)
            {
                owner.Params.Set(ParamID.RunSpeed, ParamCategory.Percent, 0, 100.0f);
                owner.UpdateSpeed();
            }
            return 0;
        }

        byRun = 1;
        if ((owner as CosObject)?.Owner is not { } master)
        {
            Util.Diagnostics.AssertFail("AI::CTactics::Act_548A30: no master");
            return 0;
        }
        float fRefSpeed = (int)(owner.Ref?.Speed2 ?? 0);
        float fSpeed;
        if (80.0f > fDist)
        {
            fSpeed = master.Movement.Speed;
        }
        else
        {
            fSpeed = master.RunSpeed;
            if (master.Move.SpeedMode == 1)
                fSpeed = (float)(fSpeed * 1.25);
        }
        float fPercent = (float)(fSpeed * 100.0 / fRefSpeed);
        if ((int)fPercent == 100000)
            return 0;
        float fValue = owner.Params.GetValue(ParamID.RunSpeed);
        float fWanted = (float)(fPercent * fRefSpeed / 100.0);
        float fDiff = Math.Abs(fValue - fWanted);
        if (fDiff < 0.000001f)
            return 0;
        owner.Params.Set(ParamID.RunSpeed, ParamCategory.Percent, 0, fPercent);
        owner.UpdateSpeed();
        return 0;
    }

    /// <summary>
    /// Act_549F80 (slot 13 of a pet / mercenary): 2 when the owner cannot run; when timer 3 is due:
    /// an owner whose region is not near its master's leaves its place (<see cref="Positioner"/>)
    /// and warps to the master (2); within 60 of the master it leaves its place (2); else the run
    /// mode, a place around the master is taken and the owner runs to its slot (the squad place of
    /// the slot around <paramref name="target"/>; 1 when it is not near), the master's own way
    /// added when the master moves to a destination farther than the slot.
    /// </summary>
    /// <remarks>A master that is gone asserts and the action ends (2; the original reads through NULL).</remarks>
    private int Act_549F80(CharacterObject target)
    {
        CharacterObject owner = Owner!;
        if (!(owner.RunSpeed > 0.0f))
            return 2;
        if (!TimeManager.CheckTimer(3, Tick))
            return 0;
        if ((owner as CosObject)?.Owner is not { } master)
        {
            Util.Diagnostics.AssertFail("AI::CTactics::Act_549F80: no master");
            return 2;
        }
        Positioner positioner = master.CosMgr.Positioner;
        NavPlace masterPlace = master.Place;
        NavPlace ownerPlace = owner.Place;
        if (!RegionId.IsNear(ownerPlace.Region, masterPlace.Region))
        {
            positioner.Leave(DwE4, this);
            SendWarpCmd(masterPlace);
            return 2;
        }
        Vector3 offset = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, masterPlace.Position, masterPlace.Region);
        float fMasterDist = (float)Math.Sqrt(offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z);
        if (!(fMasterDist > 60.0))
        {
            positioner.Leave(DwE4, this);
            return 2;
        }
        UpdateRunMode(fMasterDist);
        positioner.Take(DwE4, this, masterPlace);
        NavPlace dest = GetSquadPlace(unchecked((int)DwE4), target);
        if (!RegionId.IsNear(ownerPlace.Region, dest.Region))
        {
            positioner.Leave(DwE4, this);
            return 1;
        }
        Vector3 dir = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, dest.Position, dest.Region);
        float fLen = dir.Length();
        if (master.Move.Type == MoveType.ByDestination)
        {
            MoveInfo move = master.Move;
            Vector3 masterWay = RegionId.OffsetXZ(masterPlace.Position, masterPlace.Region,
                new Vector3(move.X, move.Y, move.Z), new RegionId(move.RegionID));
            float fMasterWay = masterWay.Length();
            if (fLen > fMasterWay)
                fLen += fMasterWay;
        }
        dir = Normalize(dir);
        float fAngle = (float)(AngleBetween(owner.Direction, dir) * (180.0 / Math.PI));
        return FinishChase(dir, fLen, fAngle, ownerPlace, true, false, false);
    }
}
