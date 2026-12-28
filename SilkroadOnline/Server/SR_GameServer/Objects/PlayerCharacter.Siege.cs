namespace JmxVsro.GameServer.Objects;

// The siege death and tick of a player (GObjPC_2.cpp CGObjPC::DieInSiege slot 307 0x52CDB0,
// CGObjPC::vf416 0x52D9B0).
public sealed partial class PlayerCharacter
{
    /// <summary>The seconds a dead player of a siege world waits during a siege (DieInSiege sets them).</summary>
    public const int SiegeResurrectSeconds = 180;

    /// <summary>
    /// +0x1CD4 m_dw1CD4: the ticks of the siege tick (<see cref="Tick1sInSiege"/>) left before a
    /// dead player returns to town; the resurrection is refused above 165 (0 by the constructor).
    /// </summary>
    public int SiegeResurrectWait { get; internal set; }

    /// <summary>
    /// CGObjPC::DieInSiege (slot 307, 0x52CDB0): a living player dies: the death point always (no
    /// test of the scroll worlds), the reset of the death, the commands and the skill block stop,
    /// the abnormal states end at the next update, the combat state ends, the trade states are
    /// left, the character's death; the record is saved, the death notice is sent and the wait of
    /// 180 ticks begins.
    /// </summary>
    /// <remarks>Not ported yet: the ride and the teleport of a riding player (LeaveRideAndTeleport).</remarks>
    public override void DieInSiege(Game game)
    {
        if (LifeState != 1)
            return;
        SaveDeathPoint(game);
        ResetOnDie();
        if (IsRiding)
            NoteOnce(ref s_nRideNoted, "the ride of a dying player (LeaveRideAndTeleport)");
        AutoCommands.Stop(true);
        game.SkillEngine.Stop(this, true);
        Abnormal.ClearPending = true;
        SetStateByte0D(0);
        game.LeaveTradeStates(this);
        base.DieDefault(game);
        game.BackupPlayer(this, -1);
        SendDeathNotice();
        SiegeResurrectWait = SiegeResurrectSeconds;
    }

    /// <summary>
    /// CGObjPC::vf416 (0x52D9B0): the 1 s tick of a siege world: the normal tick (slot 415), then
    /// during a siege a dead player counts down its wait and returns to town at 0 (log 21 {2, 0}).
    /// </summary>
    /// <remarks>Without a game (the tests' tick) only the normal tick runs.</remarks>
    internal void Tick1sInSiege(Game? game)
    {
        Tick1sDefault(game);
        if (game == null || !game.Siege.IsSiegeRunning || LifeState != 2)
            return;
        --SiegeResurrectWait;
        if (SiegeResurrectWait <= 0)
        {
            ReturnToTown(game, 0);
            game.Services.Log.LogChar(null, this, 21, 2, 0);
        }
    }
}
