using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The links between the levels of the skills and the skills the game grants, as the skill
/// initialisation of SkillGlobal.cpp (sub_59B7F0) builds them over the reference skills: the next
/// level of a skill is the first skill of its group (in ID order) one level higher.
/// </summary>
/// <remarks>
/// The original stores the link in each RefSkill (m_pNextLevel, found by an all-pairs loop over
/// the skills of a group); the port keeps a map built once per server, by group and level, which
/// gives the same skill. The rest of the skill initialisation (the parameters and the links of
/// sub_5893E0) is <see cref="SkillData"/> (SkillTable.cs).
/// </remarks>
public sealed class SkillLevels
{
    private readonly Dictionary<(int Group, byte Level), RefSkill> _byGroupLevel = [];

    /// <summary>The links of the skills of <paramref name="refData"/>.</summary>
    public SkillLevels(ReferenceData refData)
    {
        foreach (RefSkill skill in refData.Skills.Values.OrderBy(s => s.ID))
        {
            if (skill.GroupID != 0)
                _byGroupLevel.TryAdd((skill.GroupID, skill.BasicLevel), skill);
        }
        ChFortressWeaponSkillID = FindID(refData, "SKILL_CH_FORTRESSWEAPON");
        EuFortressWeaponSkillID = FindID(refData, "SKILL_EU_FORTRESSWEAPON");
    }

    /// <summary>g_dwChFortressWeaponSkillID (SKILL_CH_FORTRESSWEAPON), 0 when unknown.</summary>
    public uint ChFortressWeaponSkillID { get; }
    /// <summary>g_dwEuFortressWeaponSkillID (SKILL_EU_FORTRESSWEAPON), 0 when unknown.</summary>
    public uint EuFortressWeaponSkillID { get; }

    /// <summary>FortressWeaponSkillID: the siege weapon skill of the country (0 Chinese, else European).</summary>
    public uint FortressWeaponSkillID(byte byCountry) => byCountry != 0 ? EuFortressWeaponSkillID : ChFortressWeaponSkillID;

    /// <summary>RefSkill::m_pNextLevel: the skill of the group one level higher, null at the top or without a group.</summary>
    public RefSkill? NextLevel(RefSkill skill) =>
        skill.GroupID != 0 && _byGroupLevel.TryGetValue((skill.GroupID, (byte)(skill.BasicLevel + 1)), out RefSkill? next) ? next : null;

    /// <summary>
    /// RefSkill::m_pPrevLevel (SkillGlobal.cpp:3070): the skill of the group one level lower (the
    /// first in ID order), null at level 1 or without a group.
    /// </summary>
    public RefSkill? PrevLevel(RefSkill skill) =>
        skill.GroupID != 0 && _byGroupLevel.TryGetValue((skill.GroupID, (byte)(skill.BasicLevel - 1)), out RefSkill? prev) ? prev : null;

    private static uint FindID(ReferenceData refData, string codeName) =>
        refData.FindSkillByCodeName(codeName) is { } skill ? unchecked((uint)skill.ID) : 0;
}
