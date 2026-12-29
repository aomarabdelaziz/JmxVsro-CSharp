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

    /// <summary>The countdown of a player whose cart holds trade goods (IHaveTradeItem).</summary>
    public const uint LogoutSecondsTradeItem = 60;

    private bool _logoutDue;

    /// <summary>m_adw2018[5] (+0x202C): the seconds left of the logout countdown.</summary>
    public uint LogoutCountdown { get; private set; }

    /// <summary>
    /// The state of a player who may not log out at once (OnLogoutReq / Logout): state byte 0x0D
    /// set with a PK state of 1 or 2, or a job suit (job state other than 4). The 0x7005 request
    /// refuses more (LogoutCommands.IsLogoutRefused).
    /// </summary>
    public bool IsLogoutUnsafe =>
        _state[PlayerStateByte.State0D] != 0 && (PKState is 1 or 2 || JobState != 4);

    /// <summary>The teleport state byte (GetTeleportState): not 0 while a teleport runs.</summary>
    public byte TeleportState => _state[PlayerStateByte.Teleport];

    /// <summary>
    /// CGObjChar::SetTeleportState (sub_4E0B50) with the state 0 and no next step: a change goes to
    /// the region (state message kind 11) and the byte is cleared.
    /// </summary>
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
    /// safe, and 60 s whenever a cart holds trade goods (IHaveTradeItem).
    /// </summary>
    /// <remarks>
    /// The original ends with CloseTradeAndStall; that needs the game, so the caller does it
    /// (<see cref="Game.CloseTradeAndStall"/>, LogoutCommands).
    /// </remarks>
    public void Logout(SkillEngine skills, bool bSave)
    {
        StopActions(skills);
        WorldState = PlayerWorldState.LoggingOut;
        LogoutCountdown = LogoutSeconds;
        if (!bSave && IsLogoutUnsafe)
            LogoutCountdown = LogoutSecondsUnsafe;
        if (CosMgr.CartHasTradeItem)
            LogoutCountdown = LogoutSecondsTradeItem;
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

    /// <summary>CGObjPC::OnTick1s (slot 364, 0x4EB780): the world context controller's slot 11.</summary>
    private void OnTick1s(Game? game) => Controller.Tick1s(game, this);

    /// <summary>
    /// CGObjPC::vf415 (the world context controller's slot 11 of the normal worlds): the
    /// PK partners and the combat seconds (<see cref="TickPKPartners"/>), the logout countdown of
    /// world state 4 (at 0 the logout is due), the timed jobs (one second), the quest event 24
    /// (RaiseEvent2 with the player, GObjPC_2.cpp:2232), the alchemy job
    /// (<see cref="TickMakeStuff"/>), then the berserk bonus of a party (<see cref="TickPartyBerserk"/>).
    /// </summary>
    /// <remarks>
    /// The summon delay +0x2180 and the job mode counter +0x2178 tick in <see cref="TickPKPartners"/>.
    /// The siege worlds tick with vf416 (<see cref="Tick1sInSiege"/>).
    /// </remarks>
    internal void Tick1sDefault(Game? game)
    {
        TickPKPartners(game);
        if (WorldState == PlayerWorldState.LoggingOut)
        {
            if (LogoutCountdown > 0)
                --LogoutCountdown;
            if (LogoutCountdown == 0)
                _logoutDue = true;
        }
        Potions.Tick(this);
        if (game != null)
            TimedJobMgr.Update(game, 1.0f);
        RaiseEvent2(24, 0, this);
        TickMakeStuff();
        TickPartyBerserk(game);
    }

    /// <summary>
    /// The end of CGObjPC::vf415: in a party that shares both, the berserk bonus (state byte 5)
    /// is on while another member within 200 (X / Z, the same world) is, like this player, in body
    /// mode 1 with a Hwan level; a change sets body mode 1 with the new flag. Without a party a
    /// bonus that is on goes off (body mode 1, flag 0).
    /// </summary>
    /// <remarks>The Hwan level is the record's (m_byHwanLevel follows it: CGObjChar::UpdateHwanLevel, the load).</remarks>
    private void TickPartyBerserk(Game? game)
    {
        if (Party is { } party)
        {
            if ((party.Type & Social.Parties.Party.TypeShareExp) == 0 || (party.Type & Social.Parties.Party.TypeShareItems) == 0)
                return;
            byte byNear = 0;
            foreach (Social.Parties.PartyMember member in party.Members)
            {
                PlayerCharacter? other = game?.FindPlayerByJID(member.JID);
                if (other != this && other != null && BodyMode == 1 && Record.HwanLevel != 0
                    && other.Record.HwanLevel != 0 && other.BodyMode == 1 && IsInBerserkRange(other))
                {
                    byNear = 1;
                }
            }
            if (_state[StateHwanBonus] != byNear)
                SetBodyMode(1, 0xFF, 0.0f, byNear);
            return;
        }
        if (_state[StateHwanBonus] == 1)
            SetBodyMode(1, 0xFF, 0.0f, 0);
    }

    // CGObj::IsInRange(this, 200) of the member: the same world, the X / Z offset from the member within 200.
    private bool IsInBerserkRange(PlayerCharacter member)
    {
        if (Social.Parties.PlayerParty.WorldKey(member) != Social.Parties.PlayerParty.WorldKey(this))
            return false;
        System.Numerics.Vector3 offset = NavMesh.RegionId.OffsetXZ(member.Place.Position, member.Place.Region, Place.Position, Place.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        return !(200.0f < (float)Math.Sqrt(fSquare));
    }
}
