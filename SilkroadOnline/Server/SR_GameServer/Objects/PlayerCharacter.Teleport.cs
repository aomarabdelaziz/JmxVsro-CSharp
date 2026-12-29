using System.Numerics;
using JmxVsro.GameServer.Items.Consumables;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>The teleport targets of the teleport job (AJ_TARGET_*, AsyncJobMgr.h; m_nTarget).</summary>
public static class TeleportTargetKind
{
    /// <summary>AJ_TARGET_TOWN: the character goes back to town (CGObjChar::ReturnToTown).</summary>
    public const byte Town = 0;
    /// <summary>AJ_TARGET_RECORD_48: a teleport record (<see cref="RefTeleport"/>, its world at +0x48).</summary>
    public const byte Record48 = 1;
    /// <summary>AJ_TARGET_RETURN_A: the teleport point of the record (TelRegion / TelPos / TelWorldID).</summary>
    public const byte ReturnA = 2;
    /// <summary>AJ_TARGET_RETURN_B: the death point of the record (DiedRegion / DiedPos / DiedWorldID).</summary>
    public const byte ReturnB = 3;
    /// <summary>AJ_TARGET_HOME: the place of the world context.</summary>
    public const byte Home = 4;
    /// <summary>AJ_TARGET_POINT: a point the job owns.</summary>
    public const byte Point = 5;
    /// <summary>AJ_TARGET_SLOT183: the player leaves the world (LeaveWorldReq).</summary>
    public const byte Slot183 = 6;
    /// <summary>AJ_TARGET_RECORD_2C: an optional teleport record (<see cref="RefOptionalTeleport"/>, its world at +0x2C).</summary>
    public const byte Record2C = 7;
}

/// <summary>
/// m_nTarget / m_pTarget of a teleport job: the target kind (<see cref="TeleportTargetKind"/>) and
/// its record (a <see cref="RefTeleport"/> for <see cref="TeleportTargetKind.Record48"/>, a
/// <see cref="RefOptionalTeleport"/> for <see cref="TeleportTargetKind.Record2C"/>, else null).
/// </summary>
public sealed record TeleportTarget(int Kind, object? Record);

/// <summary>The move the teleport job asks for (MoveTo of AJStateChanger::Update): world, region, position and layer (1 but for a point).</summary>
public readonly record struct TeleportMove(ushort WorldID, ushort RegionID, Vector3 Position, ushort LayerID = 1);

/// <summary>
/// AJ_TELEPORT_POINT: the target of <see cref="TeleportTargetKind.Point"/> (the world in the low
/// WORD of <paramref name="WorldRegion"/>, the layer in the high WORD), its region and position.
/// </summary>
public sealed record TeleportPoint(uint WorldRegion, ushort RegionID, Vector3 Position);

// The teleport state with its job (CGObjChar::SetTeleportState, AJStateChanger of kind
// AJ_STATE_TELEPORT) and the item cool times of the player, for the consumables.
public sealed partial class PlayerCharacter
{
    private TeleportMove? _pendingTeleport;
    private bool _pendingLeaveWorld;
    private static readonly HashSet<int> s_teleportNoted = [];

    /// <summary>+0x1F40 m_Block1F40: the cool times of the items the player used.</summary>
    public CoolTimeBlock CoolTimes { get; } = new();

    /// <summary>
    /// CGObjChar::SetTeleportState (sub_4E0B50): nothing when the state is <paramref name="byState"/>
    /// already. Otherwise the state message (kind 11) goes to the region and the byte changes; with
    /// <paramref name="byJobValue"/> below 4 a teleport job to <paramref name="target"/> runs after
    /// <paramref name="fDelay"/> seconds (0.1 s at least).
    /// </summary>
    public void SetTeleportState(TeleportTarget? target, byte byState, byte byJobValue, float fDelay)
    {
        if (byState == _state[PlayerStateByte.Teleport])
            return;
        SendStateChange(11, byState);
        _state[PlayerStateByte.Teleport] = byState;
        if (!(fDelay > 0.000001f))
            fDelay = 0.1f;
        if (byJobValue >= 4)
            return;
        if (!(fDelay > 0.0f))
            Diagnostics.AssertFail("CGObjChar::SetTeleportState: delay");
        AddStateChange(StateChangeKind.Teleport, byJobValue, fDelay);
        _stateChanges[^1].Teleport = target ?? new TeleportTarget(TeleportTargetKind.Town, null);
    }

    /// <summary>CAsyncJobMgr::FindJob(AJ_STATE_TELEPORT): the target of the first teleport job, null without one.</summary>
    public TeleportTarget? FindTeleportJob()
    {
        foreach (TimedStateChange change in _stateChanges)
        {
            if (change.Kind == StateChangeKind.Teleport)
                return change.Teleport;
        }
        return null;
    }

    /// <summary>
    /// The job part of CGObjPC::OnTeleportCancelReq (sub_513EA0): a teleport job whose target is
    /// <see cref="TeleportTargetKind.Slot183"/> is kept (false); otherwise the first teleport job
    /// goes (CAsyncJobMgr::RemoveJob(AJ_STATE_TELEPORT, AJ_STATE_TELEPORT, 0)) and the caller clears the state.
    /// </summary>
    public bool RemoveTeleportJobForCancel()
    {
        if (FindTeleportJob() is { Kind: TeleportTargetKind.Slot183 })
            return false;
        for (int i = 0; i < _stateChanges.Count; ++i)
        {
            if (_stateChanges[i].Kind == StateChangeKind.Teleport)
            {
                _stateChanges.RemoveAt(i);
                break;
            }
        }
        return true;
    }

    /// <summary>
    /// The move the teleport job asked for in the last update, once (the game runs it and then
    /// clears the teleport state, as AJStateChanger::Update does after MoveTo).
    /// </summary>
    public TeleportMove? TakePendingTeleport()
    {
        if (_pendingLeaveWorld)
        {
            _pendingLeaveWorld = false;
            return new TeleportMove(0, 0, default, 0);
        }
        TeleportMove? move = _pendingTeleport;
        _pendingTeleport = null;
        return move;
    }

    /// <summary>
    /// AJStateChanger::Update for AJ_STATE_TELEPORT (AsyncJobMgr.cpp:174): true while it waits (a
    /// player held by a database job waits another second); otherwise the target's place: the town
    /// (ReturnToTown), a teleport record, the return points A / B, an optional teleport. A place with a
    /// region becomes the pending move (<see cref="TakePendingTeleport"/>), the game moves the player
    /// and clears the state; a place without a region clears the state at once.
    /// </summary>
    /// <remarks>
    /// Deviation: the original calls MoveTo inside the job; the port's player has no game, so the
    /// game runs the move right after the player's update (before the other updates of the frame).
    /// The town target returns the player to town (<see cref="ReturnToTown"/>, mode 0) and leaves the
    /// state as the original's ReturnToTown path does (no SetTeleportState after it). Target 4 moves to the
    /// player's own place; target 6 asks the game to leave the instance world (a pending move of
    /// region 0, which the game runs as CGameWorldMgr::LeaveWorld).
    /// </remarks>
    private bool UpdateTeleportJob(TimedStateChange change, Game? game)
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1)
        {
            change.Timer = 1.0f;
            return true;
        }
        TeleportTarget target = change.Teleport ?? new TeleportTarget(TeleportTargetKind.Town, null);
        ushort wRegion = 0, wWorld = 0;
        Vector3 pos = default;
        switch (target.Kind)
        {
            case TeleportTargetKind.Town:
                // AJ_TARGET_TOWN: CGObjChar::ReturnToTown (0); the state stays as the original leaves it.
                if (game != null)
                    ReturnToTown(game, 0);
                return false;
            case TeleportTargetKind.Record48:
                if (target.Record is not RefTeleport teleport)
                    return false;
                wRegion = teleport.GenRegion?.RegionID ?? 0;
                pos = new Vector3(teleport.GenPosX, teleport.GenPosY, teleport.GenPosZ);
                wWorld = teleport.GenWorldID;
                break;
            case TeleportTargetKind.ReturnA:
                if (!GetReturnPointA(out wRegion, out pos, out wWorld))
                    return false;
                break;
            case TeleportTargetKind.ReturnB:
                if (!GetReturnPointB(out wRegion, out pos, out wWorld))
                    return false;
                break;
            case TeleportTargetKind.Home:
                // AJ_TARGET_HOME: the player's own place (the world context's region and position) in its world / layer.
                if (Place.Region.Value != 0)
                    _pendingTeleport = new TeleportMove(WorldID, Place.Region.Value, Place.Position, LayerID);
                else
                    ClearTeleportState();
                return false;
            case TeleportTargetKind.Slot183:
                // AJ_TARGET_SLOT183: CGObj::LeaveWorldReq (CGameWorldMgr::LeaveWorld), then the state is cleared.
                _pendingLeaveWorld = true;
                return false;
            case TeleportTargetKind.Point:
                if (target.Record is not TeleportPoint point)
                    return false;
                if (point.RegionID != 0)
                    _pendingTeleport = new TeleportMove((ushort)point.WorldRegion, point.RegionID, point.Position, (ushort)(point.WorldRegion >> 16));
                else
                    ClearTeleportState();
                return false;
            case TeleportTargetKind.Record2C:
                if (target.Record is not RefOptionalTeleport optional)
                    return false;
                // AJ_POINT_RECORD::Get2C reads the position as shorts.
                wRegion = optional.Region?.RegionID ?? 0;
                pos = new Vector3(unchecked((short)optional.PosX), unchecked((short)optional.PosY), unchecked((short)optional.PosZ));
                wWorld = optional.WorldID;
                break;
            default:
                Diagnostics.AssertFail("AJStateChanger::Update: teleport target " + target.Kind);
                break;
        }
        if (wRegion != 0)
            _pendingTeleport = new TeleportMove(wWorld, wRegion, pos);
        else
            ClearTeleportState();
        return false;
    }

    private static void NoteTeleport(int nKind, string text)
    {
        lock (s_teleportNoted)
        {
            if (!s_teleportNoted.Add(nKind))
                return;
        }
        Diagnostics.Log(LogFlags.Notify, text);
    }

    /// <summary>
    /// CGObjChar::GetReturnPointA (sub_4E0130): the teleport point of the record (TelRegion /
    /// TelPos / TelWorldID); false (region and position 0) without one.
    /// </summary>
    public bool GetReturnPointA(out ushort wRegion, out Vector3 pos, out ushort wWorld)
    {
        wRegion = 0;
        pos = default;
        wWorld = 0;
        if (Record.TelRegion == 0)
            return false;
        wRegion = unchecked((ushort)Record.TelRegion);
        pos = new Vector3(Record.TelPosX, Record.TelPosY, Record.TelPosZ);
        wWorld = unchecked((ushort)Record.TelWorldID);
        return true;
    }

    /// <summary>
    /// CGObjChar::GetReturnPointB (sub_4E01C0): the death point of the record (DiedRegion /
    /// DiedPos / DiedWorldID); false (region and position 0) without one.
    /// </summary>
    public bool GetReturnPointB(out ushort wRegion, out Vector3 pos, out ushort wWorld)
    {
        wRegion = 0;
        pos = default;
        wWorld = 0;
        if (Record.DiedRegion == 0)
            return false;
        wRegion = unchecked((ushort)Record.DiedRegion);
        pos = new Vector3(Record.DiedPosX, Record.DiedPosY, Record.DiedPosZ);
        wWorld = unchecked((ushort)Record.DiedWorldID);
        return true;
    }

    /// <summary>
    /// CGObjPC::SaveCurPosAsLastTelPosition (vf153, 0x4E0250): in a world one can return to (the
    /// record's WorldID), the saved place becomes the teleport point (group 11).
    /// </summary>
    public void SaveCurPosAsLastTelPosition(GameWorldManager worlds)
    {
        if (!worlds.CanReturnTo(unchecked((ushort)Record.WorldID)))
            return;
        Record.TelRegion = Record.LatestRegion;
        Record.TelPosX = Record.PosX;
        Record.TelPosY = Record.PosY;
        Record.TelPosZ = Record.PosZ;
        Record.TelWorldID = Record.WorldID;
    }
}
