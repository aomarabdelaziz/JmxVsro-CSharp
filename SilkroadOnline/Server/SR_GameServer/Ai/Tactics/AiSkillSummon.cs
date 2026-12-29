using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>
/// The parts AI::CAISkill_Unique_Summon_A and _B share (AISkill.cpp): the summon time (+6C),
/// Clear (0x562520) and Slot06 (0x562540), and the share of the damage taken (+B0).
/// </summary>
public abstract class AiSkillSummonBase : AiSkill
{
    /// <summary>+5C m_vecSummonSkill: the summon ('ssou') skills.</summary>
    protected readonly List<SkillData?> _summonSkills = [];

    /// <summary>+6C m_dwSummonTime: the AI tick of the last summon.</summary>
    public uint SummonTime { get; private set; }

    /// <summary>The summon skills (+5C).</summary>
    public IReadOnlyList<SkillData?> SummonSkills => _summonSkills;

    /// <summary>Clear (0x562520): the basic Clear, then no summon time.</summary>
    public override void Clear()
    {
        base.Clear();
        SummonTime = 0;
    }

    /// <summary>
    /// Slot06 (0x562540): a current summon skill sets the summon time and empties the damage sum of
    /// the tactics (+B0); then no current skill.
    /// </summary>
    public override void Slot06(AiTactics tactics)
    {
        if (Current == null)
            return;
        if (IsSummonSkill(Current))
        {
            SummonTime = tactics.Tick;
            tactics.DamageSum = 0;
        }
        Current = null;
    }

    /// <summary>Skill_GetSummon (+354): the skill has 'ssou'.</summary>
    protected static bool IsSummonSkill(SkillData skill) => skill.Params.Get(SkillSlot.Ssou) != 0;

    /// <summary>Summon_DamagePercent: the damage sum (+B0) as a percent of the owner's maximum HP (at least 1; 0 asserts).</summary>
    protected static float DamagePercent(AiTactics tactics, CharacterObject owner)
    {
        uint dwMaxHP = unchecked((uint)owner.MaxHP);
        if (dwMaxHP == 0)
            Diagnostics.AssertFail("Summon_DamagePercent: no max HP");
        if (dwMaxHP <= 1)
            dwMaxHP = 1;
        return (float)(tactics.DamageSum / (double)dwMaxHP * 100.0);
    }

    /// <summary>
    /// std::vector::at of the summon skills: null (asserted) out of range, where the original
    /// throws std::out_of_range.
    /// </summary>
    protected SkillData? SummonAt(int nIndex)
    {
        if (nIndex < 0 || nIndex >= _summonSkills.Count)
        {
            Diagnostics.AssertFail("CAISkill_Unique_Summon: summon skill " + nIndex);
            return null;
        }
        return _summonSkills[nIndex];
    }
}

/// <summary>
/// AI::CAISkill_Unique_Summon_A (AISkill.cpp, 0x561F20 ..; the tactics 0x21, 0x3F, 229, 26600,
/// 32900, 33000, 33100, 33200, 33300, 33500): a summon skill per HP grade slot (4).
/// </summary>
public sealed class AiSkillSummonA : AiSkillSummonBase
{
    /// <summary>ctor (0x561F20): four empty HP grade slots.</summary>
    public AiSkillSummonA()
    {
        _summonSkills.AddRange([null, null, null, null]);
    }

    /// <summary>
    /// AddSkill: with a _RefAISkill row a conditioned skill; a skill without 'ssou' an attack skill
    /// (also 'D' / 'S'); a summon skill takes the empty slot of its weight (+164) / 100: below 0.4
    /// slot 3, 0.6 slot 2, 0.8 slot 1, else 0 (the first one of a slot stays).
    /// </summary>
    public override void AddSkill(SkillData skill, RefAISkill? aiSkill)
    {
        if (aiSkill != null)
        {
            _cond.Add(new AiExecConditioner(skill, aiSkill));
            return;
        }
        if (!IsSummonSkill(skill))
        {
            _skills.Add(skill);
            return;
        }
        float fRatio = (float)(unchecked((ushort)skill.Ref.AIAttackChance) / 100.0);
        int nGrade;
        if (fRatio < 0.2)
            nGrade = 3;
        else if (fRatio < 0.4)
            nGrade = 3;
        else if (fRatio < 0.6)
            nGrade = 2;
        else if (fRatio < 0.8)
            nGrade = 1;
        else
            nGrade = 0;
        _summonSkills[nGrade] ??= skill;
    }

    /// <summary>
    /// ChooseSkill: nothing without attack skills; below 10 percent of damage taken the basic
    /// choice; else the summon skill of the HP grade (0 / 1 slot 3, 2 slot 2, 3 slot 1, 4 slot 0),
    /// the basic choice when that slot is empty.
    /// </summary>
    public override bool ChooseSkill(AiTactics tactics, CharacterObject? target, out SkillData? skill)
    {
        skill = null;
        if (target == null || _skills.Count == 0)
            return false;
        CharacterObject? owner = tactics.Owner;
        if (owner == null)
            return false;
        if (DamagePercent(tactics, owner) < 10.0f)
            return base.ChooseSkill(tactics, target, out skill);
        switch (tactics.GetHPGrade())
        {
            case 0:
            case 1:
                skill = SummonAt(3);
                break;
            case 2:
                skill = SummonAt(2);
                break;
            case 3:
                skill = SummonAt(1);
                break;
            case 4:
                skill = SummonAt(0);
                break;
            default:
                Diagnostics.AssertFail("CAISkill_Unique_Summon_A::ChooseSkill: HP grade");
                break;
        }
        if (skill == null)
            return base.ChooseSkill(tactics, target, out skill);
        SetSkill(skill);
        return true;
    }
}

/// <summary>
/// AI::CAISkill_Unique_Summon_B (AISkill.cpp, 0x562330 ..; the tactics 0x71, 0x9A, 0xB9): the
/// summon skills in their order, two sets of three picked at random.
/// </summary>
public sealed class AiSkillSummonB : AiSkillSummonBase
{
    /// <summary>AddSkill: with a _RefAISkill row a conditioned skill; else a summon skill or an attack skill.</summary>
    public override void AddSkill(SkillData skill, RefAISkill? aiSkill)
    {
        if (aiSkill != null)
        {
            _cond.Add(new AiExecConditioner(skill, aiSkill));
            return;
        }
        if (IsSummonSkill(skill))
            _summonSkills.Add(skill);
        else
            _skills.Add(skill);
    }

    /// <summary>
    /// ChooseSkill: nothing without attack skills; below 10 percent of damage taken the basic
    /// choice; else the base (rand % 1000 &lt; 500: 0, else 4) and the summon skill of the HP grade
    /// (0 / 1 base + 2, 2 base + 1, 3 base, 4 skill 3), true.
    /// </summary>
    /// <remarks>A summon skill out of range is null (asserted; the original's at() throws), and the current skill stays.</remarks>
    public override bool ChooseSkill(AiTactics tactics, CharacterObject? target, out SkillData? skill)
    {
        skill = null;
        if (target == null || _skills.Count == 0)
            return false;
        CharacterObject? owner = tactics.Owner;
        if (owner == null)
            return false;
        if (DamagePercent(tactics, owner) < 10.0f)
            return base.ChooseSkill(tactics, target, out skill);
        int nBase = AiRandom.Rand() % 1000 < 500 ? 0 : 4;
        switch (tactics.GetHPGrade())
        {
            case 0:
            case 1:
                skill = SummonAt(nBase + 2);
                break;
            case 2:
                skill = SummonAt(nBase + 1);
                break;
            case 3:
                skill = SummonAt(nBase);
                break;
            case 4:
                skill = SummonAt(3);
                break;
            default:
                Diagnostics.AssertFail("CAISkill_Unique_Summon_B::ChooseSkill: HP grade");
                break;
        }
        SetSkill(skill);
        return true;
    }
}

/// <summary>
/// AI::CAISkill_Unique_Summon_C (AISkill.cpp, 0x5626D0 ..; the tactics 38670, 38690): the 'X' and
/// 'Y' skills of a summoned monster (its summon value 5 / 6) in their own lists.
/// </summary>
public sealed class AiSkillSummonC : AiSkill
{
    private readonly List<AiExecConditioner> _condX = [];
    private readonly List<AiExecConditioner> _condY = [];
    private readonly List<SkillData> _skillsX = [];
    private readonly List<SkillData> _skillsY = [];

    /// <summary>The 'X' / 'Y' attack skills (+7C / +8C).</summary>
    public IReadOnlyList<SkillData> SkillsX => _skillsX;
    public IReadOnlyList<SkillData> SkillsY => _skillsY;

    /// <summary>AddSkill (vf03, 0x5628B0): the 'X' / 'Y' skills (conditioned or not) to their own lists; 'D', 'S' and the rest as the basic kind.</summary>
    public override void AddSkill(SkillData skill, RefAISkill? aiSkill)
    {
        byte byType = skill.Ref.AISkillType;
        if (aiSkill != null)
        {
            List<AiExecConditioner> list = byType == (byte)'X' ? _condX : byType == (byte)'Y' ? _condY : _cond;
            list.Add(new AiExecConditioner(skill, aiSkill));
            return;
        }
        switch (byType)
        {
            case (byte)'D':
                _deadSkills.Add(skill);
                break;
            case (byte)'S':
                _selfSkills.Add(skill);
                break;
            case (byte)'X':
                _skillsX.Add(skill);
                break;
            case (byte)'Y':
                _skillsY.Add(skill);
                break;
            default:
                _skills.Add(skill);
                break;
        }
    }

    // SummonC_Select: the list of the owner's summon value (5 'X', 6 'Y'; CGObjMob::GetSummonedValue).
    private static T Select<T>(CharacterObject owner, T x, T y, T other)
    {
        byte byValue = owner is MonsterObject { SpecialKind: 2 } mob && (mob.Flags & NpcFlags.Special) != 0 ? mob.SummonValue : (byte)0;
        return byValue == 5 ? x : byValue == 6 ? y : other;
    }

    /// <summary>ChooseCondSkill (vf12, 0x562A00): the conditioned skills of the summoned value.</summary>
    protected override bool ChooseCondSkill(AiTactics tactics, out SkillData? skill)
    {
        skill = null;
        CharacterObject? owner = tactics.Owner;
        if (owner == null)
            return false;
        foreach (AiExecConditioner cond in Select(owner, _condX, _condY, _cond))
        {
            if (cond.Check(tactics))
            {
                skill = cond.Skill;
                SetSkill(cond.Skill);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// ChooseSkill (vf07, 0x562AC0): nothing without attack skills; a conditioned skill, else a
    /// random skill of the summoned value's list with a weight whose range reaches the target.
    /// </summary>
    public override bool ChooseSkill(AiTactics tactics, CharacterObject? target, out SkillData? skill)
    {
        skill = null;
        if (target == null || _skills.Count == 0)
            return false;
        CharacterObject? owner = tactics.Owner;
        if (owner == null)
            return false;
        if (ChooseCondSkill(tactics, out skill))
            return true;
        float fDist = AiTactics.PlaceDistance(owner, target);
        List<SkillData> reach = [];
        foreach (SkillData each in Select(owner, _skillsX, _skillsY, _skills))
        {
            if (unchecked((ushort)each.Ref.AIAttackChance) == 0)
                continue;
            float fReach = (float)(target.BCRadius + ((double)unchecked((ushort)each.Ref.ActionRange) + tactics.BCRadius));
            if (fReach - fDist > 0.0)
                reach.Add(each);
        }
        if (reach.Count != 0)
        {
            skill = reach[AiRandom.Abs() % reach.Count];
            SetSkill(skill);
        }
        return Current != null;
    }

    /// <summary>CanUseSkill (vf08, 0x562D00): true while the current skill has 'ssou' or 'msch', else the basic check.</summary>
    public override bool CanUseSkill(AiTactics tactics, CharacterObject target, SkillData? skill)
    {
        if (Current != null && (Current.Params.Get(SkillSlot.Ssou) != 0 || Current.Params.Get(SkillSlot.Msch) != 0))
            return true;
        return base.CanUseSkill(tactics, target, skill);
    }
}
