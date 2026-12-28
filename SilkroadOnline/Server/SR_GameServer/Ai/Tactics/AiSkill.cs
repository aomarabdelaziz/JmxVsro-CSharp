using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>
/// A skill used when its _RefAISkill condition holds (AI::CAIExecConditioner, AISkill.cpp): B20 0
/// the owner's HP percent is at most Dw24 (once); B20 1 every Dw24 ms (bit 0 of Dw28: also at
/// once).
/// </summary>
public sealed class AiExecConditioner(SkillData skill, RefAISkill aiSkill)
{
    /// <summary>+04 the skill.</summary>
    public SkillData Skill { get; } = skill;
    /// <summary>+08 the condition row.</summary>
    public RefAISkill AISkill { get; } = aiSkill;
    private bool _enabled = true;
    private uint _time;
    private bool _synced = true;

    /// <summary>sub_561170: the period is synced again at the next check.</summary>
    public void Unsync() => _synced = false;

    /// <summary>sub_561180: true when the condition holds now (an unknown kind asserts).</summary>
    public bool Check(AiTactics tactics)
    {
        if (!_enabled)
            return false;
        uint dwNow = tactics.Tick;
        byte byType = AISkill.B20;
        if (byType == 0)
            return CheckHP(tactics);
        if (byType != 1)
        {
            Diagnostics.AssertFail("CAIExecConditioner::Check: kind " + byType);
            return false;
        }
        if (_time == 0)
        {
            _time = dwNow;
            return false;
        }
        if (!_synced)
        {
            uint dwPhase = AISkill.Dw24 == 0 ? 0 : unchecked(dwNow - _time) % AISkill.Dw24;
            _synced = true;
            _time = unchecked(dwNow - dwPhase);
        }
        if (((AISkill.Dw28 & 1) == 0 || _time != 0) && unchecked(dwNow - AISkill.Dw24) < _time)
            return false;
        _time = dwNow;
        return true;
    }

    // sub_5611D0: the owner's HP percent at most Dw24: disabled (once only), true.
    private bool CheckHP(AiTactics tactics)
    {
        if (AISkill.Dw24 < tactics.OwnerHPPercent())
            return false;
        _enabled = false;
        return true;
    }
}

/// <summary>
/// The skills a tactics uses (AI::CAISkill with AI::CAISkill_Basic, AISkill.cpp 0x5610B0 ..): the
/// conditioned skills (a _RefAISkill row), the attack skills, the self skills ('S', sent when the
/// monster spawns) and the dead skills ('D'); the current skill and its delay (timer 5).
/// </summary>
/// <remarks>
/// The summoning uniques' kinds (CAISkill_Unique_Summon_A / B / C) derive from it
/// (<see cref="AiSkillSummonA"/>, <see cref="AiSkillSummonB"/>, <see cref="AiSkillSummonC"/>).
/// </remarks>
public class AiSkill
{
    /// <summary>+04 m_vecCond.</summary>
    protected readonly List<AiExecConditioner> _cond = [];
    /// <summary>+14 m_vecSkill.</summary>
    protected readonly List<SkillData> _skills = [];
    /// <summary>+24 m_vecSelfSkill.</summary>
    protected readonly List<SkillData> _selfSkills = [];
    /// <summary>+34 m_vecDeadSkill.</summary>
    protected readonly List<SkillData> _deadSkills = [];

    /// <summary>+44 the current skill (m_dwTarget of the original: a RefSkill*).</summary>
    public SkillData? Current;
    /// <summary>+48 the delay of the current skill (timer 5).</summary>
    public uint Delay;
    /// <summary>+4C bit 0: waits for timer 5.</summary>
    public byte WaitFlags;
    /// <summary>+58 the path mode (Slot09 / Slot10).</summary>
    public byte PathMode;

    /// <summary>The attack skills (+14).</summary>
    public IReadOnlyList<SkillData> Skills => _skills;
    /// <summary>The self skills (+24).</summary>
    public IReadOnlyList<SkillData> SelfSkills => _selfSkills;
    /// <summary>The dead skills (+34).</summary>
    public IReadOnlyList<SkillData> DeadSkills => _deadSkills;
    /// <summary>The conditioned skills (+04).</summary>
    public IReadOnlyList<AiExecConditioner> CondSkills => _cond;

    /// <summary>CAISkill::Reset (vf01): Clear, then the skills forgotten.</summary>
    public void Reset()
    {
        Clear();
        _cond.Clear();
        _skills.Clear();
        _selfSkills.Clear();
        _deadSkills.Clear();
    }

    /// <summary>CAISkill_Basic::Clear (vf02): no current skill, no delay, no wait, path mode 0.</summary>
    public virtual void Clear()
    {
        Current = null;
        Delay = 0;
        WaitFlags = 0;
        PathMode = 0;
    }

    /// <summary>
    /// CAISkill::AddSkill (vf03): with a _RefAISkill row a conditioned skill; else by the AI type
    /// (+166): 'D' dead, 'S' self, otherwise attack.
    /// </summary>
    public virtual void AddSkill(SkillData skill, RefAISkill? aiSkill)
    {
        if (aiSkill != null)
        {
            _cond.Add(new AiExecConditioner(skill, aiSkill));
            return;
        }
        byte byType = skill.Ref.AISkillType;
        if (byType == (byte)'D')
            _deadSkills.Add(skill);
        else if (byType == (byte)'S')
            _selfSkills.Add(skill);
        else
            _skills.Add(skill);
    }

    /// <summary>
    /// CAISkill_Basic::SetSkill (vf05): the skill becomes the current one; its delay is the skill's
    /// reuse delay (+7C) plus rand % (2 * last delay / 10 clamped to 500 .. 2000, + 1).
    /// </summary>
    public void SetSkill(SkillData? skill)
    {
        if (skill == null)
            return;
        uint dwLast = Delay;
        Current = skill;
        uint dwRandom = 2 * dwLast / 10;
        if (dwRandom >= 500)
        {
            if (dwRandom >= 2000)
                dwRandom = 2000;
        }
        else
        {
            dwRandom = 500;
        }
        Delay = unchecked((uint)AiRandom.Rand() % (dwRandom + 1) + (uint)skill.Ref.ActionReuseDelay);
    }

    /// <summary>CAISkill_Basic::Slot06 (vf06): no current skill.</summary>
    public virtual void Slot06(AiTactics tactics) => Current = null;

    /// <summary>CAISkill::Slot11 (vf11): every conditioned skill syncs its period again.</summary>
    public void Slot11()
    {
        foreach (AiExecConditioner cond in _cond)
            cond.Unsync();
    }

    /// <summary>
    /// CAISkill::SendSkillCmds (sub_5616A0's neighbour, CAIState_SPAWN::Enter): every self skill as
    /// a 0x7070 command {skill ID, 0}.
    /// </summary>
    public void SendSkillCmds(AiTactics tactics)
    {
        foreach (SkillData skill in _selfSkills)
            tactics.PushSkillCmd(skill.ID, 0, 0);
    }

    /// <summary>
    /// CAISkill::UseDeadSkill (sub_5616A0): with a last attacker, the dead skills by their weights
    /// (+164; a weight of 0 is taken at once) against it (a skill with TargetGroup_Enemy_P, +9C)
    /// or without a target, engaged at once. A seal stone (MOB_RM_SEALSTONE) logs it.
    /// </summary>
    public void UseDeadSkill(Game game, CharacterObject owner)
    {
        string strCode = owner.Ref?.CodeName128 ?? string.Empty;
        string strFirst16 = strCode.Length > 16 ? strCode[..16] : strCode;
        bool bLog = false;
        uint dwAttacker = owner.LastAttackerID;
        if (string.Equals(strFirst16, "MOB_RM_SEALSTONE", StringComparison.OrdinalIgnoreCase))
        {
            bLog = true;
            Diagnostics.Log(0x3000000, $"EngagedDeadSkill [target:{strCode}][skillcount:{_deadSkills.Count}][attacker:{dwAttacker}]");
        }
        if (dwAttacker != 0)
        {
            float fTarget = (float)((float)(AiRandom.Rand() / 32767.0) * 100.0 + 0.0);
            float fSum = 0f;
            foreach (SkillData skill in _deadSkills)
            {
                ushort wWeight = unchecked((ushort)skill.Ref.AIAttackChance);
                fSum = (float)(fSum + (double)wWeight);
                if (wWeight != 0 && fSum < fTarget)
                    continue;
                SkillTargetBlock targets = new();
                if (skill.Ref.TargetGroupEnemyP != 0)
                    targets.Init(skill.ID, dwAttacker, SkillTargetFlags.Target);
                else
                    targets.Init(skill.ID, 0, 0);
                if (bLog)
                    Diagnostics.Log(0x3000000, $"EngagedDeadSkill->PreEngage [target:{strCode}][skillid:{skill.ID}][attacker:{dwAttacker}]");
                game.SkillEngine.PreEngage(owner, targets);
                break;
            }
        }
    }

    /// <summary>sub_561890: bit 0 of the wait flags is set when the skill's 'fitp' (+578) is set; returns that.</summary>
    public bool SetCurrentSkill(SkillData skill)
    {
        bool bWait = skill.Params.Get(SkillSlot.Fitp) != 0;
        WaitFlags = bWait ? (byte)1 : (byte)0;
        return bWait;
    }

    /// <summary>vf12 (0x561A50): the first conditioned skill whose condition holds becomes the current one.</summary>
    protected virtual bool ChooseCondSkill(AiTactics tactics, out SkillData? skill)
    {
        skill = null;
        foreach (AiExecConditioner cond in _cond)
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
    /// CAISkill_Basic::ChooseSkill (vf07): a conditioned skill whose condition holds, else an attack
    /// skill by the weights (+164; a skill reaching the target weighs half of the range left more,
    /// from the owner's battle radius); true when there is a current skill.
    /// </summary>
    public virtual bool ChooseSkill(AiTactics tactics, CharacterObject? target, out SkillData? skill)
    {
        skill = null;
        if (target == null)
            return false;
        if (_skills.Count == 0 && _cond.Count == 0)
            return false;
        CharacterObject? owner = tactics.Owner;
        if (owner == null)
            return false;
        if (ChooseCondSkill(tactics, out skill))
            return true;
        float fDist = AiTactics.PlaceDistance(owner, target);
        List<(SkillData Skill, uint Sum)> weights = new(_skills.Count);
        uint dwSum = 0;
        foreach (SkillData each in _skills)
        {
            ushort wWeight = unchecked((ushort)each.Ref.AIAttackChance);
            if (wWeight == 0)
                continue;
            uint dwWeight = wWeight;
            float fReach = (float)(target.BCRadius + ((double)unchecked((ushort)each.Ref.ActionRange) + tactics.BCRadius));
            float fLeft = fReach - fDist;
            if (fLeft > 0.0)
                dwWeight = unchecked(dwWeight + (uint)(int)(fLeft * 5.0 / 10.0));
            dwSum = unchecked(dwSum + dwWeight);
            weights.Add((each, dwSum));
        }
        uint dwPick = (uint)AiRandom.Abs() % unchecked(dwSum + 1);
        foreach ((SkillData each, uint dwEntry) in weights)
        {
            if (dwEntry >= dwPick)
            {
                skill = each;
                break;
            }
        }
        SetSkill(skill);
        return Current != null;
    }

    /// <summary>
    /// CAISkill_Basic::CanUseSkill (vf08): a summon ('ssou', +354) or transform ('msch', +4A4) skill
    /// always; else the range check, or, in the path mode while only the owner moves, the ahead
    /// check of the owner's move destination.
    /// </summary>
    public virtual bool CanUseSkill(AiTactics tactics, CharacterObject target, SkillData? skill)
    {
        if (skill != null && (skill.Params.Get(SkillSlot.Ssou) != 0 || skill.Params.Get(SkillSlot.Msch) != 0))
            return true;
        CharacterObject owner = tactics.Owner!;
        bool bTargetMoves = target.Movement.IsMoving;
        bool bOwnerMoves = owner.Movement.IsMoving;
        bool bAhead = PathMode != 0 && !bTargetMoves && bOwnerMoves;
        if (!bAhead)
            return (int)AiTactics.PlaceDistance(owner, target) <= (int)tactics.BattleRange;
        // sub_561E90: the owner moves and its move destination lies ahead of it.
        return tactics.IsAhead(tactics.MoveDestination());
    }
}
