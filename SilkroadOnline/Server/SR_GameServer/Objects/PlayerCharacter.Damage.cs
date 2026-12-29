using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The player's damage slots (GObjPC_2.cpp CGObjPC::TakeDamageDefault, GObjPC.cpp OnAttacked /
// OnDamageDealt / SetStateByte0D).
public sealed partial class PlayerCharacter
{
    /// <summary>The seconds a PK partner stays (PC_MAP2030_VALUE +04 after an attack).</summary>
    public const int PKPartnerSeconds = 20;

    // +2030 m_map2030: the PK partners by game ID and their seconds.
    private readonly SortedDictionary<uint, int> _pkPartners = [];

    /// <summary>
    /// +2030 m_map2030: the players this player attacked, or that attacked it while it was in PK
    /// state 1 (self-defence), with the seconds left (<see cref="PKPartnerSeconds"/> after each attack).
    /// </summary>
    public IReadOnlyDictionary<uint, int> PKPartners => _pkPartners;

    /// <summary>
    /// +203C m_dw203C: the seconds of the combat state that a value of 1 of state byte 0x0D starts
    /// (20); the 1 s tick counts it down (<see cref="TickPKPartners"/>).
    /// </summary>
    public int CombatSeconds { get; private set; }

    /// <summary>
    /// CGObjPC::TakeDamageDefault (slot 317, 0x52AA30): nothing from the player itself; an attacker
    /// (a COS stands for its owner, null when it has none) makes the player attacked
    /// (<see cref="OnAttacked"/>), then the character's damage with that attacker.
    /// </summary>
    protected internal override void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (attacker == this)
            return;
        if (attacker != null)
        {
            if (attacker.IsCos)
                attacker = Cos.CosObject.OwnerOf(attacker);
            OnAttacked(attacker);
        }
        base.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
    }

    /// <summary>
    /// CGObjPC::OnAttacked (sub_4E1DF0): the player is in combat (state byte 0x0D 1) and state byte
    /// 0x13 is cleared, unless the town guard attacks.
    /// </summary>
    /// <remarks>
    /// The town guard is <see cref="Game.TownGuard"/>, reached through the player's map. A player
    /// attacker of a player in PK state 1 becomes its partner. Then the job mode counter ends
    /// (ClearState2178, 0x30CF).
    /// </remarks>
    public void OnAttacked(CharacterObject? attacker)
    {
        bool bTownGuard = attacker != null && attacker == Map?.Worlds.Game?.TownGuard;
        if (!bTownGuard)
        {
            SetStateByte0D(1);
            if (_state[PlayerStateByte.State13] != 0)
                ClearStateByte13();
        }
        if (_state[PlayerStateByte.PK] == 1 && attacker is PlayerCharacter)
            RefreshPartner(attacker!.GameID);
        ClearJobModeCountdown();
    }

    /// <summary>
    /// CGObjPC::OnDamageDealt (slot 322): the player's attack hit a character: the
    /// player is in combat (state byte 0x0D 1) and state byte 0x13 is cleared.
    /// </summary>
    /// <remarks>
    /// A kill goes to <see cref="OnKill"/>; a player that was hit makes the PK partners
    /// (<see cref="OnAttackPC"/> with 1). A COS that was hit stands for its owner (nothing without one).
    /// </remarks>
    public override void OnDamageDealt(Game game, CharacterObject hit, bool bKilled) => OnDamageDealt(game, hit, bKilled, null);

    /// <summary>
    /// CGObjPC::OnDamageDealt (slot 322) with its third argument: <paramref name="hitInfo"/> the
    /// abnormal state of the damage with the PvP value of its start (the kind of a kill).
    /// </summary>
    public void OnDamageDealt(Game game, CharacterObject hit, bool bKilled, Abnormal.AbnormalStatus? hitInfo)
    {
        CharacterObject? target = hit;
        if (hit.IsCos)
            target = Cos.CosObject.OwnerOf(hit);
        if (target == null)
            return;
        if (bKilled)
            OnKill(game, target, hit, hitInfo);
        if (target is PlayerCharacter targetPC)
            OnAttackPC(targetPC, 1);
        SetStateByte0D(1);
        if (_state[PlayerStateByte.State13] != 0)
            ClearStateByte13();
    }

    /// <summary>
    /// CGObjPC::OnAttackPC (sub_4E25C0): a party member is dropped from the partners; an attack
    /// the relation groups do not allow anyway makes, with <paramref name="nFlag"/>, the other a
    /// partner (unless the controller's rule allows the attack and the other has no partners),
    /// and a player in PK state 0 gets PK state 1.
    /// </summary>
    public void OnAttackPC(PlayerCharacter? other, int nFlag)
    {
        if (other == null || other == this)
            return;
        if (PartyID != 0 && PartyID == other.PartyID)
        {
            EraseFromPKPartners(other.GameID);
            return;
        }
        byte byMaskA = GetRelationMask(out _);
        byte byMaskB = other.GetRelationMask(out _);
        int nRelation = GetCommonRelation(byMaskA, byMaskB, other);
        if (CanAttackInRelation(nRelation, other, 0))
            return;
        if (nFlag == 0)
            return;
        if (IsLawfulTarget(other) && other.SelfDefenceCount == 0)
            return;
        RefreshPartner(other.GameID);
        if (_state[PlayerStateByte.PK] == 0)
            SetPKState(1);
    }

    /// <summary>RefreshPartner (GObjPC.cpp): the partner gets <see cref="PKPartnerSeconds"/> again, or is added with them.</summary>
    public void RefreshPartner(uint dwGameID) => _pkPartners[dwGameID] = PKPartnerSeconds;

    /// <summary>CGObjPC::EraseFromMap2030 (sub_4E2570): the partner is dropped when there is one.</summary>
    public void EraseFromPKPartners(uint dwGameID) => _pkPartners.Remove(dwGameID);

    /// <summary>
    /// CGObjPC::SetPKState (sub_4E2940): the PK state (byte 0x0C); a change goes to the region
    /// (state message kind 7), the COS send their owner state (2), then the timed jobs (the PK
    /// state handlers).
    /// </summary>
    public void SetPKState(byte byValue)
    {
        if (_state[PlayerStateByte.PK] == byValue)
            return;
        _state[PlayerStateByte.PK] = byValue;
        SendStateChange(7, byValue);
        CosMgr.SendOwnerState(2);
        TimedJobMgr.OnPKStateChanged(byValue);
    }

    /// <summary>
    /// CGObjPC::SetStateByte0D (sub_4E2910): 1 starts the 20 s of the combat state; a changed byte
    /// goes to the region (state message kind 8).
    /// </summary>
    public void SetStateByte0D(byte byValue)
    {
        if (byValue == 1)
            CombatSeconds = 20;
        if (_state[PlayerStateByte.State0D] == byValue)
            return;
        _state[PlayerStateByte.State0D] = byValue;
        SendStateChange(8, byValue);
    }
}
