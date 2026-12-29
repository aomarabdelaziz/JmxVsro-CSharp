namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>The kinds of a monster pair (MOB_LINK_*, GObjMob.h).</summary>
public static class MobLinkType
{
    /// <summary>MOB_LINK_SHARE_DEATH: the partner dies with the monster.</summary>
    public const byte ShareDeath = 0;
    /// <summary>MOB_LINK_UNLINK: the partner is only unlinked.</summary>
    public const byte Unlink = 1;
}

// GObjMob.cpp: the monster pair (a dungeon boss and the drop monster it summons, linked by the
// summon of ZoeZoeRnd.cpp: the boss 0, the summoned monster 1).
public sealed partial class MonsterObject
{
    /// <summary>+1D18 m_pLinkedMob: the partner of the pair, null without one.</summary>
    public MonsterObject? LinkedMob { get; private set; }
    /// <summary>+1D1C m_byLinkType (<see cref="MobLinkType"/>).</summary>
    public byte LinkType { get; private set; }

    /// <summary>sub_4C2700 (HasLinkedMob): a partner.</summary>
    public bool HasLinkedMob => LinkedMob != null;

    /// <summary>sub_4C2710 (LinkMob): the partner and the kind, unless there is a partner already.</summary>
    public void LinkMob(byte byType, MonsterObject partner)
    {
        if (LinkedMob != null)
            return;
        LinkedMob = partner;
        LinkType = byType;
    }

    /// <summary>sub_4C2730 (UnlinkMob): no partner.</summary>
    public void UnlinkMob() => LinkedMob = null;

    /// <summary>
    /// sub_4C2740 (BreakMobLink, CGObjChar::vf306 of a dead monster with a partner): a pair that
    /// shares the death unlinks the partner and kills it (its maximum HP as damage of the
    /// <paramref name="attacker"/>, hit kind 1); a pair of kind 1 only unlinks the partner; then no
    /// partner.
    /// </summary>
    public void BreakMobLink(Game game, CharacterObject? attacker)
    {
        MonsterObject? partner = LinkedMob;
        if (partner == null)
            return;
        if (LinkType == MobLinkType.ShareDeath)
        {
            partner.UnlinkMob();
            partner.TakeDamage(game, attacker, partner.MaxHP, 0, HitKindSkill);
            UnlinkMob();
            return;
        }
        if (LinkType == MobLinkType.Unlink)
            partner.UnlinkMob();
        UnlinkMob();
    }
}
