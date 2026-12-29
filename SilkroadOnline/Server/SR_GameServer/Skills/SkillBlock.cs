namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The running part of a character's skill block (CGCharSkillBlock, ZoeZoeRnd.cpp; CGObjChar
/// +0xA30): the cast in progress, the action slots the handlers mark, the actions (casts, buffs and
/// passives) of the character, the overlap bits and the action IDs that ended since the last
/// update. The behaviour lives in <see cref="SkillEngine"/>, which has the game.
/// </summary>
/// <remarks>
/// A player's learned skills and masteries are <see cref="Objects.Player.PlayerSkills"/>; the active
/// parameter values (+0xA30's map m_mapParam) are the character's skill parameter values
/// (CharacterObject.Combat.cs). The buff slots, the breakable buffs, the parameter statuses and the
/// status resists are SkillBlock.Buffs.cs; the links (the link, party link and returned hit lists)
/// are SkillBlock.Links.cs.
/// </remarks>
public sealed partial class SkillBlock
{
    private readonly ulong[] _overlap = new ulong[4];

    /// <summary>+214 m_pCasting: the action being cast (it keeps the character in place).</summary>
    public SkillAction? Casting;
    /// <summary>m_pChainSkill: the skill of the linked action the chained skills keep.</summary>
    public SkillData? ChainSkill;
    /// <summary>m_pShieldBuff: the 'pw' protection wall.</summary>
    public SkillAction? ShieldBuff;
    /// <summary>m_pSummonAction: the 'summ' hawk.</summary>
    public SkillAction? SummonAction;
    /// <summary>+1E4 m_pLinkedAction: the attack buff of kind 3 a chain links to.</summary>
    public SkillAction? LinkedAction;
    /// <summary>m_pHitmBuff: the 'hitm' buff (only its caster may be targeted).</summary>
    public SkillAction? HitmBuff;
    /// <summary>m_pHideBuff: the 'hide' buff (body modes 6 / 7).</summary>
    public SkillAction? HideBuff;
    /// <summary>m_pTransformBuff: the 'msch' transformation.</summary>
    public SkillAction? TransformBuff;

    /// <summary>CGCharSkillBlock::Sub49A1B0: the 'msch' kind of the transform buff, 0 without one.</summary>
    public int TransformKind => TransformBuff?.Data.Skill.Params.Get(SkillSlot.Msch) ?? 0;
    /// <summary>+1F8 m_pAction1F8: refuses 'rpkt' skills.</summary>
    public SkillAction? Action1F8;
    /// <summary>m_pStoneBuff: the stone state (no cast).</summary>
    public SkillAction? StoneBuff;
    /// <summary>+2F8 m_pAction2F8: a player's chance of an MP reduction (parameters 0xC4 / 0xC5).</summary>
    public SkillAction? Action2F8;
    /// <summary>m_dwLastSkillID: the last skill a player aimed at a target.</summary>
    public uint LastSkillID;
    /// <summary>+1D0 m_dwFlags (bit 0, CGCharSkillBlock::UpdateFlags).</summary>
    public uint Flags;
    /// <summary>+1D4 m_dw1D4: a skill's move is resolved and not yet made (CalcMoveDest / EngageSkill).</summary>
    public bool MovePending;
    /// <summary>+2FC m_pBlockReturnBuff: the 'bldr' buff (a blocked hit is still computed). Set by ApplyCharParams.</summary>
    public SkillAction? BlockReturnBuff;

    /// <summary>m_Rnd: the biased rolls of the hits.</summary>
    public SkillRoll Rnd { get; } = new();

    /// <summary>CGCharSkillBlock::Roll (sub_5A1A20): the roll of <see cref="Rnd"/> for a positive chance.</summary>
    public bool Roll(int nChance, uint dwFlags) => nChance > 0 && Rnd.Roll(nChance, dwFlags);

    /// <summary>+268 m_listBuff: the actions (casts, buffs, passives) in order.</summary>
    public List<SkillAction> Actions { get; } = [];
    /// <summary>m_vecEndedActionID: the action IDs that ended (sent with 0xB072).</summary>
    public List<uint> EndedActionIDs { get; } = [];

    /// <summary>sub_59A5E0 (ResetActionSlots): every action slot cleared.</summary>
    public void ResetActionSlots()
    {
        Casting = null;
        ChainSkill = null;
        ShieldBuff = null;
        SummonAction = null;
        LinkedAction = null;
        HitmBuff = null;
        HideBuff = null;
        TransformBuff = null;
        Action1F8 = null;
        StoneBuff = null;
        Action2F8 = null;
        BlockReturnBuff = null;
        ResetBuffSlots();
        ResetLinkSlots();
    }

    /// <summary>sub_59DDF0 (IsFlag0Set): bit 0 of the flags.</summary>
    public bool IsFlag0Set => (Flags & 1) != 0;

    /// <summary>CGCharSkillBlock::AddAction (sub_59E220, PushAction): the action joins the list.</summary>
    public void AddAction(SkillAction action) => Actions.Add(action);

    /// <summary>
    /// CGCharSkillBlock::FindBuff (sub_59EF90): the first action of the skill in stage 1 or 2 (with
    /// an action ID: that one), null without one.
    /// </summary>
    public SkillAction? FindBuff(uint dwSkillID, uint dwActionID)
    {
        foreach (SkillAction action in Actions)
        {
            if (action.Targets.SkillID != dwSkillID)
                continue;
            if (action.Stage is 1 or 2 && (dwActionID == 0 || action.Data.ActionID == dwActionID))
                return action;
        }
        return null;
    }

    /// <summary>CGCharSkillBlock::SetOverlapBits (sub_59DC00): the bits of the overlap bytes set or cleared.</summary>
    public void SetOverlapBits(uint dwOverlap, bool bClear)
    {
        for (int nShift = 0; nShift < 24; nShift += 8)
        {
            byte byOverlap = unchecked((byte)(dwOverlap >> nShift));
            if (byOverlap == 0)
                continue;
            ulong qwBit = 1UL << (byOverlap & 0x3F);
            if (bClear)
                _overlap[byOverlap >> 6] &= ~qwBit;
            else
                _overlap[byOverlap >> 6] |= qwBit;
        }
    }

    /// <summary>
    /// CGCharSkillBlock::HasOverlap (sub_59DB40): an overlap byte (not 0, 29 or 35) whose bit is set,
    /// or that the casting skill's Action_Overlap / 'ovl2' bytes name.
    /// </summary>
    public bool HasOverlap(uint dwOverlap)
    {
        uint dwCastOverlap = 0, dwCastOverlap2 = 0;
        if (Casting?.Data.Skill is { } casting)
        {
            dwCastOverlap = unchecked((uint)casting.Ref.ActionOverlap);
            if (casting.Params.Has(SkillSlot.Ovl2))
                dwCastOverlap2 = casting.Params.GetU(SkillSlot.Ovl2);
        }
        for (int nShift = 0; nShift < 24; nShift += 8)
        {
            byte byOverlap = unchecked((byte)(dwOverlap >> nShift));
            if (byOverlap is 0 or 29 or 35)
                continue;
            if ((_overlap[byOverlap >> 6] & (1UL << (byOverlap & 0x3F))) != 0)
                return true;
            if (dwCastOverlap == 0 && dwCastOverlap2 == 0)
                continue;
            for (int n = 0; n < 24; n += 8)
            {
                if (unchecked((byte)(dwCastOverlap >> n)) == byOverlap || unchecked((byte)(dwCastOverlap2 >> n)) == byOverlap)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// CGCharSkillBlock::IsIncompatibleWith (sub_59E130): whether this block lets
    /// <paramref name="chr"/> through. False without a character; true without a hide buff;
    /// otherwise true when the 'dttp' buff held as target (+220) or the character's 'dtt' buff
    /// (+21C) beats the 'hide' (<see cref="BeatsHide"/>).
    /// </summary>
    /// <remarks>
    /// The original asserts a slot whose skill lacks the parameter and then reads through null; the
    /// port counts such a slot as not beating the hide.
    /// </remarks>
    public bool IsIncompatibleWith(Objects.CharacterObject? chr)
    {
        if (chr == null)
            return false;
        if (HideBuff is not { } hide)
            return true;
        SkillParams? hideParams = SlotParamsWith(hide, SkillSlot.Hide);
        if (Action220 is { } action220 && BeatsHide(SlotParamsWith(action220, SkillSlot.Dttp), SkillSlot.Dttp, hideParams))
            return true;
        if (chr.SkillBlock.Action21C is not { } detect)
            return false;
        return BeatsHide(SlotParamsWith(detect, SkillSlot.Dtt), SkillSlot.Dtt, hideParams);
    }

    // BeatsHide: the mask (value 0) and level (value 1) of a 'dtt' / 'dttp' parameter see through
    // the 'hide' when they share a bit and the level is not lower.
    private static bool BeatsHide(SkillParams? detect, int nDetectSlot, SkillParams? hide) =>
        detect != null && hide != null
        && (detect.GetU(nDetectSlot, 0) & hide.GetU(SkillSlot.Hide, 0)) != 0
        && detect.GetU(nDetectSlot, 1) >= hide.GetU(SkillSlot.Hide, 1);

    // SlotSkillWith: the parameters of an action slot's skill when it has the parameter; null
    // (asserted) otherwise.
    private static SkillParams? SlotParamsWith(SkillAction action, int nSlot)
    {
        SkillParams p = action.Data.Skill.Params;
        if (p.Has(nSlot))
            return p;
        Util.Diagnostics.AssertFail("CGCharSkillBlock::IsIncompatibleWith: the slot's skill lacks its parameter");
        return null;
    }
}
