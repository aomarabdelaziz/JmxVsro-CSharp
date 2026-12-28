using JmxVsro.BSNet;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The free battle teams of a player (CGObjPC::OnFreeBattleTeamReq, StartState13Job,
// SetFreeBattleTeam; GObjPC_MsgHandler.cpp, GObjPC.cpp).
public sealed partial class PlayerCharacter
{
    /// <summary>MSG_FREE_BATTLE_ACK (0xB516): the refusals and the team set ({1, game ID, team}).</summary>
    public const ushort MsgFreeBattleAck = 0xB516;
    /// <summary>MSG_FREE_BATTLE_STATE (0x3041): the team change starts ({game ID, 2, 1, 10}).</summary>
    public const ushort MsgFreeBattleState = 0x3041;
    /// <summary>FREE_BATTLE_ERROR_JOIN: a join refused.</summary>
    public const ushort FreeBattleErrorJoin = 0x8006;
    /// <summary>FREE_BATTLE_ERROR_JOB_SUIT: a job suit is worn.</summary>
    public const ushort FreeBattleErrorJobSuit = 0x8007;
    /// <summary>FREE_BATTLE_ERROR_LEAVE: a leave refused.</summary>
    public const ushort FreeBattleErrorLeave = 0x8008;
    /// <summary>FREE_BATTLE_ERROR_STATE: any other refusal.</summary>
    public const ushort FreeBattleErrorState = 0x800A;
    /// <summary>FREE_BATTLE_MAX_TEAM: the highest team.</summary>
    public const byte FreeBattleMaxTeam = 5;

    private static int s_nFreeBattleSiegeNoted;

    /// <summary>
    /// CGObjPC::OnFreeBattleTeamReq (0x7516, 0x51B7B0): the BYTE team. A team above 5 is refused;
    /// while the state byte 0x13 is set team 0 clears it (anything else refused); the current team,
    /// a player not alive, casting, moving or in state 0x0D 1, a stall state 4 / 2 / 7, a running
    /// siege in a siege world, the flag world, an arena whose slot time is over, a ride or a cart
    /// are refused; a job suit answers 0x8007. Else the player stops, the type 14 job of the team
    /// starts (<see cref="StartState13Job"/>) and the region gets 0x3041 {game ID, 2, 1, 10}.
    /// </summary>
    /// <remarks>Not ported yet: the running siege of a siege world (CSiegeFortressMgr::IsSiegeRunning) is never running.</remarks>
    public void OnFreeBattleTeamRequest(Game game, Msg msg)
    {
        byte byTeam = msg.ReadByte();
        byte byCurrentTeam = FreeBattleTeam;
        if (byTeam > FreeBattleMaxTeam)
        {
            RefuseFreeBattle(byTeam, byCurrentTeam);
            return;
        }
        if (_state[PlayerStateByte.State13] != 0)
        {
            if (byTeam == 0)
                SetStateByte13(0);
            else
                RefuseFreeBattle(byTeam, byCurrentTeam);
            return;
        }
        if (byCurrentTeam == byTeam || LifeState != 1)
        {
            RefuseFreeBattle(byTeam, byCurrentTeam);
            return;
        }
        if (Inventory[8] is { IsJobSuit: true })
        {
            SendError(MsgFreeBattleAck, FreeBattleErrorJobSuit);
            return;
        }
        if (IsCasting || Movement.IsMoving || _state[PlayerStateByte.State0D] == 1)
        {
            RefuseFreeBattle(byTeam, byCurrentTeam);
            return;
        }
        byte byState = StallState;
        if (byState is 4 or 2 or 7)
        {
            RefuseFreeBattle(byTeam, byCurrentTeam);
            return;
        }
        if (game.IsSiegeWorld(WorldID))
        {
            if (Interlocked.Exchange(ref s_nFreeBattleSiegeNoted, 1) == 0)
                Diagnostics.Log(LogFlags.Notify, "Not ported yet: the running siege of the free battle request (CSiegeFortressMgr::IsSiegeRunning)");
        }
        uint dwWorldLayer = WorldID | (uint)LayerID << 16;
        if (game.Worlds.FlagWorlds.HasWorld(dwWorldLayer) || game.Worlds.BattleArenas.IsArenaSlotTimeOver(dwWorldLayer)
            || CosMgr.Ride != null || CosMgr.HasCart)
        {
            RefuseFreeBattle(byTeam, byCurrentTeam);
            return;
        }
        StopMove(Movement.MoveAngle, true);
        StartState13Job(byTeam);
        Msg state = new(MsgFreeBattleState);
        state.WriteUInt32(GameID).WriteByte(2).WriteByte(1).WriteByte(10);
        SendToBlock(state);
    }

    /// <summary>
    /// CGObjPC::RefuseFreeBattle (sub_51BA30): with a team a leave (team 0) answers 0x8008, without
    /// one a join answers 0x8006; anything else 0x800A (0xB516).
    /// </summary>
    public void RefuseFreeBattle(byte byTeam, byte byCurrentTeam)
    {
        if (byCurrentTeam != 0)
        {
            if (byTeam == 0)
            {
                SendError(MsgFreeBattleAck, FreeBattleErrorLeave);
                return;
            }
        }
        else if (byTeam != 0)
        {
            SendError(MsgFreeBattleAck, FreeBattleErrorJoin);
            return;
        }
        SendError(MsgFreeBattleAck, FreeBattleErrorState);
    }

    /// <summary>
    /// CGObjPC::StartState13Job (sub_4E0D50): unless the state byte 0x13 is 2 already, a type 14 job
    /// of 10 s with the target kind 2 and the team, and the byte 2.
    /// </summary>
    public void StartState13Job(byte byTeam)
    {
        if (_state[PlayerStateByte.State13] == 2)
            return;
        AddStateChange(StateChangeKind.State13, 0, State13Seconds, 2, byTeam);
        _state[PlayerStateByte.State13] = 2;
    }

    /// <summary>
    /// CGObjPC::SetFreeBattleTeam (sub_4F0E90): the team (kept below 6), then 0xB516 {1, game ID,
    /// team} to the region.
    /// </summary>
    public void SetFreeBattleTeam(byte byTeam)
    {
        if (byTeam < 6)
            FreeBattleTeam = byTeam;
        Msg msg = new(MsgFreeBattleAck);
        msg.WriteByte(1).WriteUInt32(GameID).WriteByte(byTeam);
        SendToBlock(msg);
    }
}
