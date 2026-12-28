namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The link part of a skill block (CGCharSkillBlock, ZoeZoeRnd.h): the buffs a link puts on its
/// partner (the target side of 'lnks': 'lkdr' / 'lkdh' lists, the 'lkdd' / 'lkag' / 'abnb' slots,
/// set by ApplyTargetBuffParams) and the hits an 'abnb' buff returns to the attacker.
/// </summary>
public sealed partial class SkillBlock
{
    /// <summary>+200 m_pAbnormalReturnBuff: the 'abnb' buff (the attacker gets its abnormal states).</summary>
    public SkillAction? AbnormalReturnBuff;
    /// <summary>+20C m_pPartySplitBuff: the 'lkdd' buff (the party members split the damage).</summary>
    public SkillAction? PartySplitBuff;
    /// <summary>+210 m_pLink: the 'lkag' buff (a share of the threat goes to the link's caster).</summary>
    public SkillAction? ThreatLink;

    /// <summary>+28C m_listReturnedHit: the hits of 'abnb' buffs on this character, applied by the update.</summary>
    public List<SkillTargetHit> ReturnedHits { get; } = [];
    /// <summary>+2C8 m_listLink: the 'lkdr' buffs (a share of the damage goes to the link's caster).</summary>
    public List<SkillAction> Links { get; } = [];
    /// <summary>+2E0 m_listPartyLink: the 'lkdh' buffs (the link's caster recovers by the owner's damage).</summary>
    public List<SkillAction> PartyLinks { get; } = [];

    /// <summary>CGCharSkillBlock::AddLink (sub_59E300).</summary>
    public void AddLink(SkillAction action) => Links.Add(action);
    /// <summary>CGCharSkillBlock::RemoveLink (sub_59E350, list::remove: every entry of the action).</summary>
    public void RemoveLink(SkillAction action) => Links.RemoveAll(a => a == action);
    /// <summary>CGCharSkillBlock::AddPartyLink (sub_59E3E0).</summary>
    public void AddPartyLink(SkillAction action) => PartyLinks.Add(action);
    /// <summary>CGCharSkillBlock::RemovePartyLink (list::remove: every entry of the action).</summary>
    public void RemovePartyLink(SkillAction action) => PartyLinks.RemoveAll(a => a == action);
    /// <summary>CGCharSkillBlock::AddReturnedHit (sub_59EC90).</summary>
    public void AddReturnedHit(SkillTargetHit hit) => ReturnedHits.Add(hit);

    /// <summary>The link slots of ResetActionSlots (sub_59A5E0).</summary>
    private void ResetLinkSlots()
    {
        AbnormalReturnBuff = null;
        PartySplitBuff = null;
        ThreatLink = null;
    }
}
