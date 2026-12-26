using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The player's damage slots (GObjPC_2.cpp CGObjPC::TakeDamageDefault, GObjPC.cpp OnAttacked /
// OnDamageDealt / SetStateByte0D).
public sealed partial class PlayerCharacter
{
    private static int s_nPKNoted, s_nKillNoted;

    /// <summary>
    /// +203C m_dw203C: the seconds of the combat state that a value of 1 of state byte 0x0D starts
    /// (20). The 1 s tick that counts it down comes with the PK states.
    /// </summary>
    public int CombatSeconds { get; private set; }

    /// <summary>
    /// CGObjPC::TakeDamageDefault (slot 317, 0x52AA30): nothing from the player itself; an attacker
    /// makes the player attacked (<see cref="OnAttacked"/>), then the character's damage.
    /// </summary>
    /// <remarks>Not ported yet: a COS attacker counts for its owner (Phase 6).</remarks>
    protected override void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (attacker == this)
            return;
        if (attacker != null)
            OnAttacked(attacker);
        base.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
    }

    /// <summary>
    /// CGObjPC::OnAttacked (sub_4E1DF0): the player is in combat (state byte 0x0D 1) and state byte
    /// 0x13 is cleared, unless the town guard attacks.
    /// </summary>
    /// <remarks>
    /// The town guard is a monster of the AI (none attacks yet). Not ported yet: the partner of a
    /// player attacker while the PK state is 1 (RefreshPartner, the PK states) and ClearState2178
    /// (0x30CF; its +2178 flag is set by a job state of the trade jobs, Phase 6).
    /// </remarks>
    public void OnAttacked(CharacterObject attacker)
    {
        SetStateByte0D(1);
        if (_state[PlayerStateByte.State13] != 0)
            ClearStateByte13();
        if (_state[PlayerStateByte.PK] == 1 && attacker is PlayerCharacter && Interlocked.Exchange(ref s_nPKNoted, 1) == 0)
            Diagnostics.Log(0x2000001, "Not ported yet: the PK partners of an attack (RefreshPartner / CGObjPC::OnAttackPC)");
    }

    /// <summary>
    /// CGObjPC::OnDamageDealt (slot 322): the player's attack hit a character: the
    /// player is in combat (state byte 0x0D 1) and state byte 0x13 is cleared.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the kill (OnKill, slice c step 4), the PK state of an attack on a player
    /// (OnAttackPC with 1), the owner of a COS that was hit (Phase 6).
    /// </remarks>
    public override void OnDamageDealt(CharacterObject hit, bool bKilled)
    {
        if (bKilled && Interlocked.Exchange(ref s_nKillNoted, 1) == 0)
            Diagnostics.Log(0x2000001, "Not ported yet: the kill of a player's attack (CGObjPC::OnKill)");
        if (hit is PlayerCharacter && Interlocked.Exchange(ref s_nPKNoted, 1) == 0)
            Diagnostics.Log(0x2000001, "Not ported yet: the PK partners of an attack (RefreshPartner / CGObjPC::OnAttackPC)");
        SetStateByte0D(1);
        if (_state[PlayerStateByte.State13] != 0)
            ClearStateByte13();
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
