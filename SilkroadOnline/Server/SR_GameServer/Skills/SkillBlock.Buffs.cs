namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The buff part of a skill block (CGCharSkillBlock): the action slots of the buffs, the breakable
/// buffs, the parameter statuses and the status resistances (m_aStatusResist).
/// </summary>
public sealed partial class SkillBlock
{
    /// <summary>+1F4 m_pSpeedBuff: the 'hste' / 'hst2' speed buff.</summary>
    public SkillAction? SpeedBuff;
    /// <summary>m_pManaShieldBuff: the 'dgmp' buff.</summary>
    public SkillAction? ManaShieldBuff;
    /// <summary>+204 m_pDamageReturnBuff: the 'dmgr' buff without activity (a passive).</summary>
    public SkillAction? DamageReturnBuff;
    /// <summary>+208 m_pDamageReturnBuff2: the 'dmgr' buff with an activity.</summary>
    public SkillAction? DamageReturnBuff2;
    /// <summary>+218 m_pAction218: the SKILL_BATTLE_ARENA_FLAG_GET_01 buff.</summary>
    public SkillAction? Action218;
    /// <summary>+21C m_pAction21C: the 'dtt' buff (it sees through a hide).</summary>
    public SkillAction? Action21C;
    /// <summary>+220 m_pAction220: the 'dttp' buff held as target.</summary>
    public SkillAction? Action220;

    /// <summary>+280 m_listDamageReturn: the damage returns waiting for the block's update.</summary>
    public List<SkillDamageReturn> DamageReturns { get; } = [];
    /// <summary>+2D4 m_listBreakable: the caster's buffs of 'skc' [0] a hit may break.</summary>
    public List<SkillAction> Breakable { get; } = [];
    /// <summary>m_listParamStatus: the parameter statuses (sAfterEngageSkillActor) of the engaged skills.</summary>
    public List<SkillParamStatus> ParamStatuses { get; } = [];

    /// <summary>
    /// The tick of the block's last update (SkillEngine.Update): the "now" of the remaining time
    /// <see cref="WriteToStream"/> writes (the original reads GetTickCount there; the stream has no
    /// game, so the time is at most one update (0.3 s) old).
    /// </summary>
    public uint LastUpdateTick;

    /// <summary>
    /// CGCharSkillBlock::UpdateFlags (sub at ZoeZoeRnd.cpp): with the parameter block, a byte 1 of
    /// the value sets bit 0 of the block flags and of the buff's flags while the block's bit is
    /// clear; without it the bits of the value leave the block flags when any of them is set.
    /// </summary>
    public void UpdateFlags(uint dwValue, SkillActionData? data)
    {
        if (data != null)
        {
            for (int nShift = 0; nShift < 32; nShift += 8)
            {
                byte by = unchecked((byte)(dwValue >> nShift));
                if (by == 1 && (Flags & 1) == 0)
                {
                    data.BlockFlags |= 1;
                    Flags |= 1;
                }
            }
        }
        else if ((Flags & dwValue) != 0)
        {
            Flags ^= dwValue;
        }
    }

    // IsStreamedBuff: a buff (kind 3) in stage 2 that is not the caster's side of a link.
    private static bool IsStreamedBuff(SkillAction action)
    {
        SkillData skill = action.Data.Skill;
        return SkillEngine.KindOf(skill) == 3 && action.Stage == 2
            && (!skill.Params.Has(SkillSlot.Lnks) || action.Data.Holder != SkillHolder.Caster);
    }

    /// <summary>
    /// CGCharSkillBlock::WriteToStream (sub_59CDC0): the count of the streamed buffs, then per buff
    /// the skill ID, the action ID, [mode 1: the time left of a timed target block], ['efta': the holder].
    /// </summary>
    public void WriteToStream(JmxVsro.ServerCommon.Util.ByteStream stream, int nMode)
    {
        byte byCount = 0;
        foreach (SkillAction action in Actions)
        {
            if (IsStreamedBuff(action))
                ++byCount;
        }
        stream.WriteByte(byCount);
        if (byCount == 0)
            return;
        foreach (SkillAction action in Actions)
        {
            if (!IsStreamedBuff(action))
                continue;
            stream.WriteDword(action.Targets.SkillID);
            stream.WriteDword(action.Data.ActionID);
            if (nMode == 1)
                stream.WriteDword(unchecked(action.Targets.Duration + action.StartTick - LastUpdateTick));
            if (action.Data.Skill.Params.Has(SkillSlot.Efta))
                stream.WriteByte(action.Data.Holder);
        }
    }

    /// <summary>The buff slots of ResetActionSlots (sub_59A5E0) the base part does not clear.</summary>
    private void ResetBuffSlots()
    {
        SpeedBuff = null;
        ManaShieldBuff = null;
        DamageReturnBuff = null;
        DamageReturnBuff2 = null;
        Action218 = null;
        Action21C = null;
        Action220 = null;
    }

    /// <summary>The status resistances.</summary>
    public const int StatusResistCount = 17;

    // s_adwStatusResistMask: the 'real' [0] bit of each resistance.
    private static readonly uint[] s_adwStatusResistMask =
    [
        0x40, 0x80, 0x100, 0x200, 0x400, 0x800, 0x2000, 0x4000, 0x8000, 0x10000, 0x20000, 0x40000,
        0x80000, 0x100000, 0x200000, 0x400000, 0x1000000,
    ];

    // Deviation (memory): the original has all 17 in every character. Here one is made when something
    // is first added to it; one not made reads as empty.
    private SkillStatusResist?[]? _statusResist;

    private SkillStatusResist OwnResist(int nIndex) =>
        (_statusResist ??= new SkillStatusResist?[StatusResistCount])[nIndex] ??= new SkillStatusResist();

    /// <summary>CGCharSkillBlock::GetStatusResist (sub_59DE50): the level, value and item sum of a resistance.</summary>
    public void GetStatusResist(int nIndex, out int nLevel, out int nValue, out int nItemSum)
    {
        if (_statusResist?[nIndex] is { } resist)
            resist.Query(out nItemSum, out nLevel, out nValue);
        else
            nLevel = nValue = nItemSum = 0;
    }

    /// <summary>CGCharSkillBlock::AddItemResist: the resistance of a source (an NPC's reference, an item).</summary>
    public void AddItemResist(int nIndex, uint dwValue, object source) => OwnResist(nIndex).AddItem(source, dwValue);

    /// <summary>CGCharSkillBlock::RemoveItemResists (ZoeZoeRnd.cpp:5020): the resistances of the source leave all 17 entries.</summary>
    public void RemoveItemResists(object source)
    {
        foreach (SkillStatusResist? resist in _statusResist ?? [])
            resist?.RemoveItem(source);
    }

    /// <summary>
    /// CGCharSkillBlock::UpdateStatusResist (sub_59DF20): every resistance whose bit the mask has
    /// adds or removes the pair.
    /// </summary>
    public void UpdateStatusResist(uint dwMask, uint dwActionID, uint dwLevel, uint dwValue, bool bRemove)
    {
        for (int i = 0; i < StatusResistCount; ++i)
        {
            if ((dwMask & s_adwStatusResistMask[i]) == 0)
                continue;
            if (bRemove)
                _statusResist?[i]?.Update(dwActionID, dwLevel, dwValue, true);
            else
                OwnResist(i).Update(dwActionID, dwLevel, dwValue, false);
        }
    }
}
