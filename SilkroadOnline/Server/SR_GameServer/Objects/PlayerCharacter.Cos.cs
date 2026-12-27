using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The COS of a player (GObjPC.cpp: IsRiding, MountCOS / DismountCOS, SendRideState, vf329 / vf330,
// vf392, ReleaseCOS; GObjChar.cpp: UpdateSpeed of a rider; the answers of the COS jobs, type 5).
public sealed partial class PlayerCharacter
{
    /// <summary>The COS errors of the summon (GObjPC.cpp).</summary>
    public static class CosError
    {
        /// <summary>COS_ERROR_SUMMON_FAILED: the job could not be made or posted.</summary>
        public const ushort SummonFailed = 0x1811;
        /// <summary>COS_ERROR_BUSY: the state byte 0x0D is set.</summary>
        public const ushort Busy = 0x1878;
        /// <summary>COS_ERROR_NOT_ALIVE: the player is not alive.</summary>
        public const ushort NotAlive = 0x1889;
        /// <summary>COS_ERROR_RIDING: the player rides and the COS is a vehicle.</summary>
        public const ushort Riding = 0x1896;
        /// <summary>COS_ERROR_TOO_FAR: the COS is not within 100 in a near region.</summary>
        public const ushort TooFar = 0x1897;
    }

    /// <summary>COS_STORE_DISTANCE: the distance within which a called COS is stored again (vf330).</summary>
    public const double CosStoreDistance = 100.0;

    /// <summary>The ride state of a player to its region (0xB0CB).</summary>
    public const ushort MsgRideState = 0xB0CB;
    /// <summary>The refused step of a player away from its cart or monster (0x30E7 {reason}).</summary>
    public const ushort MsgMoveRefused = 0x30E7;

    /// <summary>CGObjPC::RidingFlag: the byte 0x0E of the state block (1 while the player rides).</summary>
    internal byte RidingFlag
    {
        get => _state[PlayerStateByte.Riding];
        set => _state[PlayerStateByte.Riding] = value;
    }

    /// <summary>The talk state (the state byte 6: 6 in an NPC's menu; OnCOSSellReq).</summary>
    internal byte TalkState => _state[PlayerStateByte.Stall];

    /// <summary>CGObjPC::IsRiding (slot 336, 0x4DDCA0): a ride and the riding byte 1.</summary>
    public override bool IsRiding => CosMgr.Ride != null && _state[PlayerStateByte.Riding] == 1;

    /// <summary>
    /// CGObjChar::UpdateSpeed (slot 314) of a player: a riding player takes the walk / run speeds of
    /// its ride (asserted without one) and sends none; otherwise the character's.
    /// </summary>
    /// <remarks>The fixed speeds of a transformation come with the buffs (as in the character's).</remarks>
    public override void UpdateSpeed()
    {
        if (!IsRiding)
        {
            base.UpdateSpeed();
            return;
        }
        if (CosMgr.Ride is not { } ride)
        {
            Diagnostics.AssertFail("CGObjChar::UpdateSpeed: no ride");
            return;
        }
        Movement.WalkSpeed = ride.Movement.WalkSpeed;
        Movement.RunSpeed = ride.Movement.RunSpeed;
        Movement.SetCurrentSpeed(Move.SpeedMode);
    }

    /// <summary>
    /// CGObjPC::MoveBy (slot 305, 0x4EF300): a riding player does not move by itself (1); otherwise
    /// the COS manager must allow the step (<see cref="CanMoveBy"/>, 0 when it refuses).
    /// </summary>
    public override int MoveBy(Vector3 step)
    {
        if (IsRiding)
            return 1;
        if (!CanMoveBy(step))
            return 0;
        return base.MoveBy(step);
    }

    /// <summary>
    /// CGObjPC::vf392 (0x4F1230): the COS manager checks the step (<see cref="CosManager.CanMoveBy"/>);
    /// when it refuses, 0x30E7 {reason} to the client and the player stops at its angle (with the
    /// notice). True when the step is allowed.
    /// </summary>
    public bool CanMoveBy(Vector3 step)
    {
        if (CosMgr.CanMoveBy(step, out byte byError))
            return true;
        if (AllocClientMsg(MsgMoveRefused) is { } msg)
        {
            msg.WriteByte(byError);
            SendClientMsg(msg);
        }
        StopMove(Movement.MoveAngle, true);
        return false;
    }

    /// <summary>
    /// CGObjPC::SendRideState (GObjPC.cpp:1781): 0xB0CB {1, the player, riding, the COS} to the region.
    /// </summary>
    public void SendRideState(byte byRiding, CharacterObject ride)
    {
        Msg msg = new(MsgRideState);
        msg.WriteByte(1).WriteUInt32(GameID).WriteByte(byRiding).WriteUInt32(ride.GameID);
        SendToBlock(msg);
    }

    /// <summary>
    /// CGObjPC::MountCOS (sub_4EC640): the player mounts the COS of the game ID
    /// (<see cref="CosManager.Mount"/>): a transformation buff of 'msch' 1 ends, the actions stop
    /// (slot 426), the riding byte becomes 1, the speeds follow the ride, the ride takes the owner's
    /// speed mode, 0xB0CB to the region. False when the manager refuses or (asserted, 2) there is no ride.
    /// </summary>
    public bool MountCos(Game game, uint dwGameID, out ushort wResult)
    {
        if (!CosMgr.Mount(dwGameID, out wResult))
            return false;
        if (CosMgr.Ride is not { } ride)
        {
            Diagnostics.AssertFail("CGObjPC::MountCOS: no ride");
            wResult = 2;
            return false;
        }
        if (SkillBlock.TransformBuff is { } buff && buff.Data.Skill.Params.Get(SkillSlot.Msch) == 1)
            buff.End(0);
        game.SkillEngine.StopActions(this);
        _state[PlayerStateByte.Riding] = 1;
        UpdateSpeed();
        ride.FollowOwnerSpeedMode();
        wResult = 1;
        SendRideState(1, ride);
        return true;
    }

    /// <summary>
    /// CGObjPC::DismountCOS (sub_4EC750): the player gets off (3 without a ride; the manager's error
    /// when it refuses, <see cref="CosManager.Dismount"/>); a vehicle is also released (kind 1);
    /// 0xB0CB to the region.
    /// </summary>
    public bool DismountCos(Game game, out ushort wResult)
    {
        if (CosMgr.Ride is not { } ride)
        {
            wResult = 3;
            return false;
        }
        if (!CosMgr.Dismount(out wResult))
            return false;
        if (ride.IsVehicle)
            CosMgr.ReleaseCosByID(game, ride.GameID, false, 1);
        SendRideState(0, ride);
        return true;
    }

    /// <summary>
    /// CGObjPC::ReleaseCOS (GObjPC_MsgHandler.cpp:3350): the COS of the game ID is released
    /// (<see cref="CosManager.ReleaseCosByID"/>); a failure logs "PC::RelaseCOS() Failed!!!" and
    /// disconnects the player (4).
    /// </summary>
    public void ReleaseCos(Game game, byte byKind, bool bKeepCos, uint dwCosGameID)
    {
        if (!CosMgr.ReleaseCosByID(game, dwCosGameID, bKeepCos, byKind))
        {
            Diagnostics.Log(0x1000000, "PC::RelaseCOS() Failed!!!");
            game.DisconnectPlayer(this, 4);
        }
    }

    /// <summary>CGObjPC::CanSummonCOS (GObjPC.cpp:7245): <see cref="CosManager.CanSummon"/>.</summary>
    public ushort CanSummonCos(Game game, RefObjChar refChar) => CosMgr.CanSummon(game, refChar);

    /// <summary>
    /// CGObjPC::vf329 (0x4E8F20, SummonNewCOS): a new COS of the reference for the item by a COS job
    /// of kind 0; <paramref name="wResult"/> 1, or 0x1811 when the job cannot be made or posted.
    /// </summary>
    public bool SummonNewCos(Game game, RefObjChar refChar, CosSummonerItem item, out ushort wResult)
    {
        CosJob job = new(game);
        if (!job.InitAddNew(this, refChar, item) || !game.PostTimedJob(job))
        {
            wResult = CosError.SummonFailed;
            return false;
        }
        wResult = 1;
        return true;
    }

    /// <summary>
    /// CGObjPC::vf330 (0x4E8FC0, SummonCOS): the COS of the item's data: not while the state byte
    /// 0x0D is set (0x1878) or the player is not alive (0x1889); a COS not out is loaded (a job of
    /// kind 3; 1). One that is out is stored again unless the player rides and it is a vehicle
    /// (0x1896) or it is not within 100 in a near region (0x1897); 1, or 2 when it cannot be stored.
    /// </summary>
    public bool SummonCos(Game game, CosData data, CosSummonerItem item, out ushort wResult)
    {
        if (_state[PlayerStateByte.State0D] != 0)
        {
            wResult = CosError.Busy;
            return false;
        }
        if (LifeState != 1)
        {
            wResult = CosError.NotAlive;
            return false;
        }
        uint dwCosID = unchecked((uint)data.Record.ID);
        if (CosMgr.FindDataByCosID(dwCosID) is not { } entry)
        {
            CosMgr.PostLoadJob(game, dwCosID, item);
            wResult = 1;
            return true;
        }
        CosObject cos = entry.Cos;
        if (_state[PlayerStateByte.Riding] == 1 && cos.CanBeVehicle)
        {
            wResult = CosError.Riding;
            return false;
        }
        if (!NavMesh.RegionId.IsNear(Place.Region, cos.Place.Region))
        {
            wResult = CosError.TooFar;
            return false;
        }
        Vector3 offset = NavMesh.RegionId.OffsetXZ(Place.Position, Place.Region, cos.Place.Position, cos.Place.Region);
        if (!(offset.Length() < CosStoreDistance))
        {
            wResult = CosError.TooFar;
            return false;
        }
        if (CosMgr.StoreCos(game, entry))
        {
            wResult = 1;
            return true;
        }
        wResult = 2;
        return false;
    }

    /// <summary>
    /// CGObjPC::OnAsyncQueryResult for a COS job (type 5). Succeeded (OnCOSJob, GObjPC.cpp:927): the
    /// COS manager takes the answer (<see cref="CosManager.OnCosJob"/>); 1 frees the player again
    /// (QUERY_DONE), another result logs "COS AQ succeeded but OnAQCompleted() error occurred
    /// [operation[%d] error[%d]]" and disconnects the player (4). Failed: "AQ Failed! Log out!!
    /// [AQType: 5]" and the player is disconnected (4).
    /// </summary>
    public void OnCosJobResult(Game game, CosJob job, bool bSucceeded)
    {
        if (!bSucceeded)
        {
            Diagnostics.Log(0x1000000, $"AQ Failed! Log out!! [AQType: {CosJob.QueryType}]");
            game.DisconnectPlayer(this, 4);
            return;
        }
        ushort wResult = CosMgr.OnCosJob(game, job);
        if (wResult == 1)
        {
            job.OnUnpost();
            return;
        }
        Diagnostics.Log(0x1000000, $"COS AQ succeeded but OnAQCompleted() error occurred [operation[{(int)job.Kind}] error[{wResult}]]");
        game.DisconnectPlayer(this, 4);
    }
}
