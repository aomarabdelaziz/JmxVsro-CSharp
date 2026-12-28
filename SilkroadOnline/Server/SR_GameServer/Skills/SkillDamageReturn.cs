namespace JmxVsro.GameServer.Skills;

/// <summary>
/// Skill::sDamageReturnData (sTargetHitResult.h, 0x30 bytes): damage a hit passes on. A target hit
/// result holds them (+0x70 'dmgr' / 'bldr' back to the attacker), and the receiver's skill block
/// queues them until its update (m_listDamageReturn) applies them.
/// </summary>
public sealed class SkillDamageReturn
{
    /// <summary>dwTargetID: the character that takes the damage.</summary>
    public uint TargetID;
    /// <summary>dwSkillID: the attacking skill.</summary>
    public uint SkillID;
    /// <summary>dwDamage: the sum of <see cref="Damages"/>.</summary>
    public uint Damage;
    /// <summary>dwSourceID: the character that passes the damage on (0: none, e.g. a stone).</summary>
    public uint SourceID;
    /// <summary>listDamage: each amount, in order.</summary>
    public List<uint> Damages { get; } = [];

    /// <summary>NewDamageReturn: a block for the attacking skill, the receiver and the source.</summary>
    public static SkillDamageReturn Create(SkillData skill, uint dwTargetID, uint dwSourceID) =>
        new() { SkillID = unchecked((uint)skill.Ref.ID), TargetID = dwTargetID, SourceID = dwSourceID };

    /// <summary>AddReturnedDamage: one amount more.</summary>
    public void Add(uint dwDamage)
    {
        Damage = unchecked(Damage + dwDamage);
        Damages.Add(dwDamage);
    }
}
