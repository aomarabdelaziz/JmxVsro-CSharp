using JmxVsro.GameServer.Objects.Abnormal;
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

    private static int s_nSiegeNoted;

    /// <summary>+m_dwLastAttackerID: the game ID of the last attacker of the character, 0 for none.</summary>
    public uint LastAttackerID { get; protected set; }

    /// <summary>
    /// CGObjChar::TakeDamage (slot 319, 0x4A7500): the damage through the world's controller; the
    /// controller of the normal worlds and of the battle arena / flag worlds forwards it to
    /// <see cref="TakeDamageDefault"/>.
    /// </summary>
    /// <remarks>Not ported yet: the siege worlds' TakeDamageInSiege (slot 318, the fortress quest damage; Phase 7).</remarks>
    /// <param name="hitInfo">The fifth argument of the original: the abnormal state whose tick (hit
    /// kind 2) or end (status 24) deals the damage, else null. It reaches the attacker's
    /// <see cref="OnDamageDealt"/> (see <see cref="ApplyDamage"/>).</param>
    public void TakeDamage(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind, AbnormalStatus? hitInfo = null)
    {
        if (game.IsSiegeWorld(WorldID) && Interlocked.Exchange(ref s_nSiegeNoted, 1) == 0)
            Diagnostics.Log(0x2000001, "Not ported yet: the damage of a siege world (CGObjChar::TakeDamageInSiege); the default damage is taken");
        // The slots keep their signature: the hit info is held for ApplyDamage during the call.
        AbnormalStatus? saved = _hitInfo;
        _hitInfo = hitInfo;
        try
        {
            TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
        }
        finally
        {
            _hitInfo = saved;
        }
    }

    // The hit info of the TakeDamage call in progress (the original's fifth argument of slots 317 / 319).
    private AbnormalStatus? _hitInfo;

    /// <summary>
    /// CGObjChar::TakeDamageDefault (slot 317, 0x52A240): nothing from the character itself or for
    /// a dead character; the damage is taken (<see cref="ApplyDamage"/>) and a hit that killed
    /// the character ends in its death (<see cref="Die"/>).
    /// </summary>
    /// <remarks>The threat (<paramref name="nThreat"/>) is unused by the original's slot too.</remarks>
    protected virtual void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (attacker == this)
            return;
        if (LifeState == 2)
            return;
        if (!ApplyDamage(game, attacker, nDamage, wHitKind))
            return;
        Die(game, attacker);
    }

    /// <summary>
    /// ApplyDamage (GObjPC_2.cpp, the common start of slots 317 / 318): the HP go down by the
    /// damage (OffsetHPMP with the hit kind as the flags); the character is killed when it had HP
    /// and has none left. The attacker becomes the last attacker and learns of the damage
    /// (<see cref="OnDamageDealt"/>); a hit kind of 2 sends the damage notice 0x3058 to a player
    /// attacker and to a player that was hit.
    /// </summary>
    /// <remarks>
    /// The hit info of the call (<see cref="TakeDamage"/>'s state) goes to slot 322; with hit kind 2
    /// and a player attacker only when it is that player's state with a PvP value (its JID +0x58,
    /// its PvP value +0x5C).
    /// </remarks>
    protected bool ApplyDamage(Game game, CharacterObject? attacker, int nDamage, ushort wHitKind)
    {
        AbnormalStatus? hitInfo = _hitInfo;
        if (nDamage > 0)
            OffsetHPMP(-nDamage, 0, wHitKind);
        bool bHadHP = _lastHP != 0;
        LastAttackerID = 0;
        bool bKilled = bHadHP && CurHP <= 0;
        if (attacker != null)
        {
            if (hitInfo != null && wHitKind == HitKindState)
            {
                if (attacker is PlayerCharacter from)
                {
                    SendDamageNotice(from, this, nDamage);
                    if (from.JID != hitInfo.Dw58 || hitInfo.PvPValue == 0)
                        hitInfo = null;
                }
                if (this is PlayerCharacter self)
                    SendDamageNotice(self, this, nDamage);
            }
            LastAttackerID = attacker.GameID;
            // The hit info reaches a player's slot (the other slots do not read it).
            if (attacker is PlayerCharacter pc)
                pc.OnDamageDealt(game, this, bKilled, hitInfo);
            else
                attacker.OnDamageDealt(game, this, bKilled);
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

    /// <summary>
    /// CGObjChar::OnDamageDealt (slot 322): the character's attack hit <paramref name="hit"/> (killed
    /// it with <paramref name="bKilled"/>). Nothing by default. A player's slot also takes the
    /// abnormal state of the damage (PlayerCharacter.OnDamageDealt with the hit info).
    /// </summary>
    public virtual void OnDamageDealt(Game game, CharacterObject hit, bool bKilled)
    {
    }
}
