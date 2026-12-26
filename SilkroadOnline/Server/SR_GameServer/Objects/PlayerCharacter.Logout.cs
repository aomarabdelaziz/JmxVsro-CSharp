using JmxVsro.GameServer.Skills;

namespace JmxVsro.GameServer.Objects;

// The logout of CGObjPC (GObjPC_MsgHandler.cpp, GObjPC_2.cpp): the countdown the 0x7005 request
// starts, its cancel and the 1 s tick that ends it.
public sealed partial class PlayerCharacter
{
    /// <summary>The logout countdown of a player in a safe state (seconds).</summary>
    public const uint LogoutSeconds = 5;
    /// <summary>The countdown of a player who is not safe (seconds; Logout without the save flag).</summary>
    public const uint LogoutSecondsUnsafe = 20;

    private bool _logoutDue;

    /// <summary>m_adw2018[5] (+0x202C): the seconds left of the logout countdown.</summary>
    public uint LogoutCountdown { get; private set; }

    /// <summary>
    /// The state of a player who may not log out at once (OnLogoutReq / Logout): state byte 0x0D
    /// set with a PK state of 1 or 2, or a job suit (job state other than 4). The free battle team
    /// (Phase 7) is not there yet.
    /// </summary>
    public bool IsLogoutUnsafe =>
        _state[PlayerStateByte.State0D] != 0 && (PKState is 1 or 2 || JobState != 4);

    /// <summary>The teleport state byte (GetTeleportState): not 0 while a teleport runs.</summary>
    public byte TeleportState => _state[PlayerStateByte.Teleport];

    /// <summary>
    /// CGObjChar::SetTeleportState (sub_4E0B50) with the state 0 and no next step: a change goes to
    /// the region (state message kind 11) and the byte is cleared.
    /// </summary>
    /// <remarks>The teleport jobs of the states 1 .. 3 come with the return scrolls and NPC teleports (Phases 3 / 4).</remarks>
    public void ClearTeleportState()
    {
        if (_state[PlayerStateByte.Teleport] == 0)
            return;
        SendStateChange(11, 0);
        _state[PlayerStateByte.Teleport] = 0;
    }

    /// <summary>
    /// CGObjPC::Logout (sub_50EF70): the actions stop (vf426), the world state becomes 4 and the
    /// countdown starts: 5 s, or 20 s without <paramref name="bSave"/> for a player who is not
    /// safe.
    /// </summary>
    /// <remarks>
    /// The 60 s of a player with a trade item and the closing of the trade and stall come with
    /// Phases 6 / 3.
    /// </remarks>
    public void Logout(SkillEngine skills, bool bSave)
    {
        StopActions(skills);
        WorldState = PlayerWorldState.LoggingOut;
        LogoutCountdown = LogoutSeconds;
        if (!bSave && IsLogoutUnsafe)
            LogoutCountdown = LogoutSecondsUnsafe;
    }

    /// <summary>
    /// The cancel of OnLogoutCancelReq (sub_50F130): false for a player who is not logging out;
    /// otherwise the world state is 1 again and the countdown 0.
    /// </summary>
    public bool CancelLogout()
    {
        if (WorldState != PlayerWorldState.LoggingOut)
            return false;
        WorldState = PlayerWorldState.InWorld;
        LogoutCountdown = 0;
        return true;
    }

    /// <summary>
    /// True once, after the 1 s tick ended the countdown: the game then tells the shard manager
    /// and disconnects the player (CGObjPC::vf415 does both in the tick itself).
    /// </summary>
    public bool TakeLogoutDue()
    {
        bool bDue = _logoutDue;
        _logoutDue = false;
        return bDue;
    }

    /// <summary>
    /// CGObjChar::StopActions (0x4AB7D0): a moving player stops with the notice, the automatic
    /// commands and the navigator stop, then the skill block: every action but the buffs with
    /// <paramref name="byValue"/> (StopAll), else the cast and the 'ao' / 'pw' buffs (Stop(0)).
    /// </summary>
    public void StopActions(SkillEngine skills, byte byValue = 0)
    {
        if (Movement.IsMoving)
            StopMove(Movement.MoveAngle, true);
        AutoCommands.Stop(true);
        Navigator.Stop(true);
        if (byValue != 0)
            skills.StopAll(this);
        else
            skills.Stop(this, false);
    }

    /// <summary>
    /// CGObjPC::OnTick1s (slot 364) through the world controller's slot 11 to CGObjPC::vf415: the
    /// logout countdown of world state 4; at 0 the logout is due.
    /// </summary>
    /// <remarks>
    /// The rest of vf415 comes with its phases: the self-defence attackers and the PK state
    /// (Phase 4), the counters +0x2180 / +0x203C / +0x2178, the potions, timed jobs, event 24 and
    /// the alchemy job (Phases 3 / 4), the berserk bonus of a party (Phase 5), the siege tick of
    /// vf416 (Phase 7).
    /// </remarks>
    private void OnTick1s()
    {
        TickMakeStuff();
        if (WorldState != PlayerWorldState.LoggingOut)
            return;
        if (LogoutCountdown > 0)
            --LogoutCountdown;
        if (LogoutCountdown == 0)
            _logoutDue = true;
    }
}
