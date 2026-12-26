using System.Globalization;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// A reference skill as the skill system uses it: the row, its parsed parameters and the links
/// sub_5893E0 sets (RefSkill +0x59C .. +0x5A8).
/// </summary>
public sealed class SkillData
{
    internal SkillData(RefSkill skill)
    {
        Ref = skill;
        Params = SkillParams.Parse(skill);
        CastingTime = skill.ActionCastingTime + skill.ActionPreparingTime;
        IsHurting = ComputeIsHurting(Params);
        HasStateEffect = ComputeHasStateEffect(Params);
        PiercesShield = Params.Has(146 * 4) || Params.Has(256 * 4) || Params.Has(141 * 4) || Params.Has(142 * 4);
    }

    // The parameters sub_589F10 tests (DWORD indexes of the skill).
    private static readonly int[] s_stateParams =
    [
        195, 196, 197, 198, 199, 200, 268, 269, 270, 271, 272, 273, 275, 276, 277, 278, 279, 280,
        281, 282, 283, 284, 285,
    ];

    // RefSkill::HasStateEffect (sub_589F10): no parameter at index 140, and one of the state parameters.
    private static bool ComputeHasStateEffect(SkillParams p)
    {
        if (p.Has(140 * 4))
            return false;
        foreach (int nIndex in s_stateParams)
        {
            if (p.Has(nIndex * 4))
                return true;
        }
        return false;
    }

    /// <summary>RefSkill::HasStateEffect (sub_589F10): the skill gives abnormal states (computed once).</summary>
    public bool HasStateEffect { get; }

    /// <summary>RefSkill::PiercesShield (sub_589EE0): a parameter at index 146, 256, 141 or 142 (the shield takes no hit).</summary>
    public bool PiercesShield { get; }

    // The parameters sub_589D20 tests (DWORD indexes of the skill: the place is index * 4).
    private static readonly int[] s_attackParams =
    [
        140, 195, 196, 197, 198, 199, 200, 268, 269, 270, 271, 272, 273, 275, 276, 277, 278, 279,
        280, 281, 282, 283, 284, 256, 285, 146, 141, 142, 242, 243, 265, 183, 178, 296, 291, 184,
    ];

    // RefSkill::IsHurting (sub_589D20): no 'abnb' (index 263), and one of the attack parameters.
    private static bool ComputeIsHurting(SkillParams p)
    {
        if (p.Has(SkillSlot.Abnb))
            return false;
        foreach (int nIndex in s_attackParams)
        {
            if (p.Has(nIndex * 4))
                return true;
        }
        return false;
    }

    /// <summary>RefSkill::IsHurting (sub_589D20): the skill hurts its targets (computed once).</summary>
    public bool IsHurting { get; }

    /// <summary>The cool time group (the byte +0x8F: the high byte of Action_Overlap).</summary>
    public byte CoolTimeGroup => unchecked((byte)((uint)Ref.ActionOverlap >> 24));

    /// <summary>The reference row.</summary>
    public RefSkill Ref { get; }
    /// <summary>The ID of the row.</summary>
    public uint ID => unchecked((uint)Ref.ID);
    /// <summary>The parsed parameters.</summary>
    public SkillParams Params { get; }
    /// <summary>
    /// Action_CastingTime with Action_PreparingTime added (sub_5893E0 adds it in the row; the port
    /// keeps the row as loaded).
    /// </summary>
    public int CastingTime { get; }
    /// <summary>+59C the skill of the group one level lower.</summary>
    public SkillData? PrevLevel { get; internal set; }
    /// <summary>+5A0 the skill of the group one level higher.</summary>
    public SkillData? NextLevel { get; internal set; }
    /// <summary>+5A4 the skill of Basic_ChainCode.</summary>
    public SkillData? Chain { get; internal set; }
    /// <summary>+5A8 the skill whose Basic_ChainCode this one is.</summary>
    public SkillData? ChainedFrom { get; internal set; }
}

/// <summary>
/// The skill system's data (SkillGlobal.cpp): every reference skill with its parsed parameters and
/// links, the basic attack of each weapon kind, the fortress weapon skills, the harmony skills and
/// the reference ID of MOB_AUTOMOB, made by <see cref="Build"/> (sub_5893E0 SkillSystem_Initialize).
/// </summary>
/// <remarks>The skill action ID pool of sub_5893E0 belongs to the skill actors (Phase 4 slice c).</remarks>
public sealed class SkillTable
{
    /// <summary>The weapon kinds of g_adwBasicAttackSkillID (TypeID bits 11 .. 15).</summary>
    public const int WeaponKinds = 16;

    // The basic attacks of sub_5893E0, in its order: the weapon kind and the skill code.
    private static readonly (int Kind, string Code)[] s_basicAttacks =
    [
        (1, "SKILL_PUNCH_01"),
        (2, "SKILL_CH_SWORD_BASE_01"),
        (3, "SKILL_CH_SWORD_BASE_01"),
        (6, "SKILL_CH_BOW_BASE_01"),
        (4, "SKILL_CH_SPEAR_BASE_01"),
        (5, "SKILL_CH_SPEAR_BASE_01"),
        (7, "SKILL_EU_SWORD_BASE_01"),
        (8, "SKILL_EU_TSWORD_BASE_01"),
        (9, "SKILL_EU_AXE_BASE_01"),
        (12, "SKILL_EU_CROSSBOW_BASE_01"),
        (13, "SKILL_EU_DAGGER_BASE_01"),
        (14, "SKILL_EU_HARP_BASE_01"),
        (10, "SKILL_EU_WAND_WARLOCK_BASE_01"),
        (11, "SKILL_EU_STAFF_BASE_01"),
        (15, "SKILL_EU_WAND_CLERIC_BASE_01"),
        (ChFortressKind, "SKILL_CH_FORTRESSWEAPON"),
        (EuFortressKind, "SKILL_EU_FORTRESSWEAPON"),
    ];

    // The two fortress weapon IDs of the table above (g_dwChFortressWeaponSkillID / Eu).
    private const int ChFortressKind = -1, EuFortressKind = -2;

    private readonly Dictionary<uint, SkillData> _skills = [];
    private readonly uint[] _basicAttack = new uint[WeaponKinds];

    /// <summary>The skill of the ID (the m_mapSkill find of FindRefSkill), null for none.</summary>
    public SkillData? Find(uint dwSkillID) => _skills.GetValueOrDefault(dwSkillID);

    /// <summary>Every skill by ID.</summary>
    public IReadOnlyDictionary<uint, SkillData> Skills => _skills;

    /// <summary>g_adwBasicAttackSkillID: the basic attack of the weapon kind (0 for none).</summary>
    public uint BasicAttackSkillID(int nKind) => (uint)nKind < WeaponKinds ? _basicAttack[nKind] : 0;

    /// <summary>g_dwChFortressWeaponSkillID.</summary>
    public uint ChFortressWeaponSkillID { get; private set; }
    /// <summary>g_dwEuFortressWeaponSkillID.</summary>
    public uint EuFortressWeaponSkillID { get; private set; }
    /// <summary>g_listHarmonySkill: the skills "SKILL_OP_HARMONY_A_01" (sub_589390).</summary>
    public List<SkillData> HarmonySkills { get; } = [];
    /// <summary>g_dwAutoMobRefObjID: the reference ID of MOB_AUTOMOB (0 without one).</summary>
    public uint AutoMobRefObjID { get; private set; }

    /// <summary>
    /// sub_5893E0 (SkillSystem_Initialize): every skill in ID order: a missing ReqCast weapon is
    /// logged and asserted, the parameters parsed, the harmony skill noted, a 'bu' second value
    /// outside 1 .. 140 asserted. Then for the skills of a group: the basic attacks (the first skill
    /// of each code), the chain both ways and the next / previous level of the group (the first in
    /// ID order). Last the reference ID of MOB_AUTOMOB (none asserts).
    /// </summary>
    public static SkillTable Build(ReferenceData refData)
    {
        SkillTable table = new();
        List<SkillData> groups = [];
        foreach (RefSkill skill in refData.Skills.Values.OrderBy(s => unchecked((uint)s.ID)))
        {
            if (skill.ReqCastWeapon1 == 0 || skill.ReqCastWeapon2 == 0)
            {
                Diagnostics.Log(LogFlags.Fatal, string.Create(CultureInfo.InvariantCulture, $"ReqWeapon Error [RefSkill ID: {skill.ID}]"));
                Diagnostics.AssertFail("SkillSystem_Initialize: ReqWeapon");
            }
            SkillData data = new(skill);
            table._skills[data.ID] = data;
            if (skill.BasicCode == "SKILL_OP_HARMONY_A_01")
                table.HarmonySkills.Add(data);
            if (data.Params.Has(SkillSlot.Bu))
            {
                uint dwValue = data.Params.GetU(SkillSlot.Bu, 2);
                if (dwValue == 0 || dwValue > 0x8C)
                    Diagnostics.AssertFail("SkillSystem_Initialize: bu");
            }
            if (skill.GroupID != 0)
                groups.Add(data);
        }

        // The original compares every pair of grouped skills; the skills of each group in ID order
        // give the same first matches.
        Dictionary<int, List<SkillData>> byGroup = [];
        foreach (SkillData data in groups)
        {
            if (!byGroup.TryGetValue(data.Ref.GroupID, out List<SkillData>? list))
                byGroup[data.Ref.GroupID] = list = [];
            list.Add(data);
        }

        foreach (SkillData data in groups)
        {
            RefSkill row = data.Ref;
            foreach ((int nKind, string strCode) in s_basicAttacks)
            {
                if (row.BasicCode != strCode)
                    continue;
                if (nKind == ChFortressKind)
                    table.ChFortressWeaponSkillID = table.ChFortressWeaponSkillID != 0 ? table.ChFortressWeaponSkillID : data.ID;
                else if (nKind == EuFortressKind)
                    table.EuFortressWeaponSkillID = table.EuFortressWeaponSkillID != 0 ? table.EuFortressWeaponSkillID : data.ID;
                else if (table._basicAttack[nKind] == 0)
                    table._basicAttack[nKind] = data.ID;
            }
            if (row.BasicChainCode != 0)
            {
                SkillData? chain = table.Find(unchecked((uint)row.BasicChainCode));
                data.Chain = chain;
                if (chain != null)
                    chain.ChainedFrom = data;
            }
            foreach (SkillData other in byGroup[row.GroupID])
            {
                RefSkill otherRow = other.Ref;
                if (data.NextLevel == null && otherRow.BasicLevel == row.BasicLevel + 1)
                    data.NextLevel = other;
                if (data.PrevLevel == null && otherRow.BasicLevel + 1 == row.BasicLevel)
                    data.PrevLevel = other;
            }
        }

        if (refData.FindRefObjByCodeName("MOB_AUTOMOB") is { } autoMob)
            table.AutoMobRefObjID = unchecked((uint)autoMob.ID);
        else
            Diagnostics.AssertFail("SkillSystem_Initialize: pAutoMob");
        return table;
    }
}
