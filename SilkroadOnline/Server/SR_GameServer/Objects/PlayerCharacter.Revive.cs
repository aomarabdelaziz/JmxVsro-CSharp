using System.Numerics;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The return and the resurrection of a player (GObjPC.cpp: CGObjChar::ReturnToTown sub_4DF290,
// CGObjPC::GetReturnPoint; GObjChar.cpp CGObjChar::SetBodyMode; GObjPC_MsgHandler.cpp
// ResurrectWithRecovery).
public sealed partial class PlayerCharacter
{
    // State byte 5: the berserk bonus of the Hwan body mode.
    private const int StateHwanBonus = 0x05;
    // The parameter of the berserk bonus (Set(189, 0, 3, 0.3f)).
    private const ushort ParamHwanBonus = 189;
    // The share of the maximum HP / MP a resurrection gives (0.4f as a double).
    private const double ResurrectRecoveryRate = 0.4000000059604645;
    // The flags of the revive's Recover calls (8, as the original passes).
    private const ushort RecoverFlagsRevive = 8;

    private static int s_nSiegeReturnNoted;

    /// <summary>
    /// CGObjChar::ReturnToTown (sub_4DF290): a moving player stops; the last attacker, the lost
    /// experience and the PvP value of the death are cleared; in PK state 1 the partners drop the
    /// player and the state becomes 0, in state 2 the partners go. Mode 1 revives the player where
    /// it is (life state 1, motion 0, body mode 2 for 6 s or 11 s in a siege world, 1 HP); any other
    /// moves it to its return point (<see cref="GetReturnPoint"/>) when the region exists and the
    /// world can be returned to (a server move, mode 2).
    /// </summary>
    /// <remarks>
    /// Every abnormal state ends first (CGCharAbnormalStatusMgr::ClearAll); a revive in place
    /// engages the passive skills again (EngagePassiveSkills).
    /// </remarks>
    public void ReturnToTown(Game game, int nMode)
    {
        if (Movement.IsMoving)
            StopMove(Movement.MoveAngle, true);
        LastAttackerID = 0;
        LostExp = 0;
        DeathPvPValue = 0;

        if (_state[PlayerStateByte.PK] == 1)
        {
            if (_pkPartners.Count != 0)
            {
                foreach (uint dwGameID in _pkPartners.Keys)
                {
                    if (game.FindObject(dwGameID) is PlayerCharacter other)
                        other.EraseFromPKPartners(GameID);
                }
                _pkPartners.Clear();
            }
            SetPKState(0);
        }
        if (_state[PlayerStateByte.PK] == PKStatePenalty && _pkPartners.Count != 0)
            _pkPartners.Clear();

        if (nMode == 1)
        {
            Abnormal.ClearAll(game);
            SetLifeState(1);
            SetMotionState(MotionStates.Standing);
            float fTime = game.IsSiegeWorld(WorldID) ? 11.0f : 6.0f;
            SetBodyMode(2, 0, fTime, 0);
            Recover(1, 0, RecoverFlagsRevive);
            game.SkillEngine.EngagePassiveSkills(this);
            return;
        }

        Abnormal.ClearAll(game);

        GetReturnPoint(game, out ushort wRegion, out Vector3 pos, out ushort wWorld);
        if (wRegion == 0)
            return;
        if (game.Services.RefData.FindRegion(wRegion) == null)
            return;
        if (!game.Worlds.CanReturnTo(wWorld))
            return;
        game.MovePlayer(this, wWorld, 1, wRegion, pos, 2);
    }

    /// <summary>
    /// CGObjPC::GetReturnPoint (sub_4E08A0): during a siege in a siege world the world's
    /// (<see cref="World.Siege.SiegeGameWorld.GetReturnPoint"/>, slot 36), else the saved place;
    /// otherwise the point of the appointed teleport gate's teleport; a gate without one logs
    /// "someone designated unknown teleport gate: %d" and gives the saved place (an unknown gate
    /// asserts first).
    /// </summary>
    public void GetReturnPoint(Game game, out ushort wRegion, out Vector3 pos, out ushort wWorld)
    {
        if (game.Siege.IsSiegeRunning && game.IsSiegeWorld(WorldID))
        {
            if (game.Worlds.FindWorld(WorldID) is World.Siege.SiegeGameWorld siegeWorld
                && siegeWorld.GetReturnPoint(game, this, out wWorld, out wRegion, out pos))
            {
                return;
            }
            wRegion = unchecked((ushort)Record.LatestRegion);
            pos = new Vector3(Record.PosX, Record.PosY, Record.PosZ);
            wWorld = unchecked((ushort)Record.WorldID);
            return;
        }
        int nGate = Record.AppointedTeleport;
        var refObj = game.Services.RefData.FindRefObj(nGate);
        if (refObj != null)
        {
            if (refObj.Teleport is { } teleport)
            {
                // AJ_POINT_RECORD::Get48 (GetTeleportPoint).
                wRegion = teleport.GenRegion?.RegionID ?? 0;
                pos = new Vector3(teleport.GenPosX, teleport.GenPosY, teleport.GenPosZ);
                wWorld = teleport.GenWorldID;
                return;
            }
        }
        else
        {
            Diagnostics.AssertFail("CGObjPC::GetReturnPoint: gate " + nGate);
        }
        Diagnostics.Log(0x2000000, $"someone designated unknown teleport gate: {nGate}");
        wRegion = unchecked((ushort)Record.LatestRegion);
        pos = new Vector3(Record.PosX, Record.PosY, Record.PosZ);
        wWorld = unchecked((ushort)Record.WorldID);
    }

    /// <summary>
    /// ResurrectWithRecovery (GObjPC_MsgHandler.cpp): the revive where the player is
    /// (<see cref="ReturnToTown"/> mode 1) with 40 % of the maximum HP / MP (truncated).
    /// </summary>
    public void ResurrectWithRecovery(Game game)
    {
        ReturnToTown(game, 1);
        int nHP = (int)(GetParam(ParamID.MaxHP) * ResurrectRecoveryRate);
        int nMP = (int)(GetParam(ParamID.MaxMP) * ResurrectRecoveryRate);
        Recover(nHP, nMP, RecoverFlagsRevive);
    }

    /// <summary>
    /// CGObjChar::SetBodyMode (GObjChar.cpp:1141) of a player: the body mode (byte 3) and the
    /// berserk bonus flag (byte 5, parameter 189 x 0.3 while mode 1 has it); a change of either
    /// goes to the region (state kind 4). With a <paramref name="byNext"/> mode and a time the
    /// mode changes again after <paramref name="fTime"/> seconds (unless the body mode is 4 then).
    /// Into mode 1 the bonuses of the Hwan level apply, out of it they go
    /// (<see cref="ApplyHwanBonuses"/>); then the event 27 of kind 1 {player}.
    /// </summary>
    public void SetBodyMode(byte byMode, byte byNext, float fTime, byte byFlag)
    {
        byte byOld = _state[PlayerStateByte.BodyMode];
        if (byOld != byMode)
        {
            if (byMode == 1)
                ApplyHwanBonuses();
            else if (byOld == 1)
                RemoveHwanBonuses();
        }
        if (byMode == 1 && byFlag == 1)
            Params.Set(ParamHwanBonus, ParamCategory.Base, 3, 0.3f);
        if (_state[StateHwanBonus] == 1 && byFlag != 1)
            Params.Remove(ParamHwanBonus, 3);
        if (byMode != byOld || _state[StateHwanBonus] != byFlag)
        {
            _state[StateHwanBonus] = byFlag;
            SendStateChange(4, byMode);
        }
        _state[PlayerStateByte.BodyMode] = byMode;
        FireObjectEvent(Events.GameEvents.KindNotify, Events.GameEvents.LifeMode);
        if (byNext != 0xFF && fTime > 0f)
        {
            if (byNext >= 8)
                Diagnostics.AssertFail("CGObjChar::SetBodyMode: next mode " + byNext);
            AddStateChange(StateChangeKind.BodyMode, byNext, fTime);
        }
    }
}
