using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The damage slots of the characters (GObjPC_2.cpp: CGObjChar::TakeDamage slot 319, the default
// slot 317 and its common start ApplyDamage, OnDamageDealt slot 322).
public abstract partial class CharacterObject
{
    /// <summary>The damage notice: the game ID of the hit character and the damage.</summary>
    public const ushort MsgDamageNotice = 0x3058;

    /// <summary>The hit kinds of <see cref="TakeDamage"/>: 1 a skill hit, 2 an abnormal state (the notices are sent).</summary>
    public const ushort HitKindSkill = 1, HitKindState = 2;

    private static int s_nDeathNoted, s_nSiegeNoted;

    /// <summary>+m_dwLastAttackerID: the game ID of the last attacker of the character, 0 for none.</summary>
    public uint LastAttackerID { get; private set; }

    /// <summary>
    /// CGObjChar::TakeDamage (slot 319, 0x4A7500): the damage through the world's controller; the
    /// controller of the normal worlds and of the battle arena / flag worlds forwards it to
    /// <see cref="TakeDamageDefault"/>.
    /// </summary>
    /// <remarks>Not ported yet: the siege worlds' TakeDamageInSiege (slot 318, the fortress quest damage; Phase 7).</remarks>
    public void TakeDamage(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (game.IsSiegeWorld(WorldID) && Interlocked.Exchange(ref s_nSiegeNoted, 1) == 0)
            Diagnostics.Log(0x2000001, "Not ported yet: the damage of a siege world (CGObjChar::TakeDamageInSiege); the default damage is taken");
        TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
    }

    /// <summary>
    /// CGObjChar::TakeDamageDefault (slot 317, 0x52A240): nothing from the character itself or for
    /// a dead character; the damage is taken (<see cref="ApplyDamage"/>) and a hit that killed
    /// the character ends in its death.
    /// </summary>
    /// <remarks>
    /// Not ported yet (slice c step 4): the death (the kill events of the handlers, the party
    /// events 4 / 53 / 6, a unique's event 54, DieDefault and the world event 0x10401). The
    /// threat (<paramref name="nThreat"/>) is unused by the original's slot too.
    /// </remarks>
    protected virtual void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (attacker == this)
            return;
        if (LifeState == 2)
            return;
        if (!ApplyDamage(attacker, nDamage, wHitKind))
            return;
        if (Interlocked.Exchange(ref s_nDeathNoted, 1) == 0)
            Diagnostics.Log(0x2000001, "Not ported yet: the death of a character (CGObjChar::DieDefault, the kill events)");
    }

    /// <summary>
    /// ApplyDamage (GObjPC_2.cpp, the common start of slots 317 / 318): the HP go down by the
    /// damage (OffsetHPMP with the hit kind as the flags); the character is killed when it had HP
    /// and has none left. The attacker becomes the last attacker and learns of the damage
    /// (<see cref="OnDamageDealt"/>); a hit kind of 2 sends the damage notice 0x3058 to a player
    /// attacker and to a player that was hit.
    /// </summary>
    /// <remarks>The hit info of an abnormal state (its caster's JID, passed on to slot 322) comes with the abnormal-state fan-out.</remarks>
    protected bool ApplyDamage(CharacterObject? attacker, int nDamage, ushort wHitKind)
    {
        if (nDamage > 0)
            OffsetHPMP(-nDamage, 0, wHitKind);
        bool bHadHP = _lastHP != 0;
        LastAttackerID = 0;
        bool bKilled = bHadHP && CurHP <= 0;
        if (attacker != null)
        {
            if (wHitKind == HitKindState)
            {
                if (attacker is PlayerCharacter from)
                    SendDamageNotice(from, this, nDamage);
                if (this is PlayerCharacter self)
                    SendDamageNotice(self, this, nDamage);
            }
            LastAttackerID = attacker.GameID;
            attacker.OnDamageDealt(this, bKilled);
        }
        else if (wHitKind == HitKindState && this is PlayerCharacter self)
        {
            SendDamageNotice(self, this, nDamage);
        }
        return bKilled;
    }

    // SendDamageNotice: 0x3058 {game ID, damage} to the player.
    private static void SendDamageNotice(PlayerCharacter to, CharacterObject chr, int nDamage)
    {
        if (to.AllocClientMsg(MsgDamageNotice) is not { } msg)
            return;
        msg.WriteUInt32(chr.GameID).WriteInt32(nDamage);
        to.SendClientMsg(msg);
    }

    /// <summary>CGObjChar::OnDamageDealt (slot 322): the character's attack hit <paramref name="hit"/> (killed it with <paramref name="bKilled"/>). Nothing by default.</summary>
    public virtual void OnDamageDealt(CharacterObject hit, bool bKilled)
    {
    }
}
