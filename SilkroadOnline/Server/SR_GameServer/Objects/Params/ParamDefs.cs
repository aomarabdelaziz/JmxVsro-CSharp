namespace JmxVsro.GameServer.Objects.Params;

/// <summary>
/// The parameter IDs the port names. The original uses bare numbers; the others stay numbers at
/// their call sites (with what the call site says about them).
/// </summary>
public static class ParamID
{
    /// <summary>0: the level (CGObjChar::vf73).</summary>
    public const ushort Level = 0;
    /// <summary>1: the strength of a player.</summary>
    public const ushort Strength = 1;
    /// <summary>2: the intellect of a player.</summary>
    public const ushort Intellect = 2;
    /// <summary>3: the maximum HP (CGObjChar::vf68).</summary>
    public const ushort MaxHP = 3;
    /// <summary>4: the maximum MP (CGObjChar::vf69).</summary>
    public const ushort MaxMP = 4;
    /// <summary>0x17: the walk speed (Speed1 of the reference; PARAM_ID_17).</summary>
    public const ushort WalkSpeed = 0x17;
    /// <summary>0x18: the run speed (Speed2 of the reference; PARAM_ID_18).</summary>
    public const ushort RunSpeed = 0x18;
    /// <summary>25: the HP regeneration percent (CalcRegen).</summary>
    public const ushort RegenHP = 25;
    /// <summary>26: the MP regeneration percent (CalcRegen).</summary>
    public const ushort RegenMP = 26;
    /// <summary>33: the default attack range (CGObjChar::GetDefaultRange).</summary>
    public const ushort AttackRange = 33;
    /// <summary>140: the value of 0x3200 (CGObjChar::vf315) and of the state stream; the cast and cool time scale (percent).</summary>
    public const ushort Param140 = 140;
    /// <summary>141 (0x8D): a player's MP cost of a skill (percent).</summary>
    public const ushort SkillMPCostRate = 0x8D;
    /// <summary>183: the skill range reduction (percent; the auto command actor).</summary>
    public const ushort SkillRangeReduce = 183;
    /// <summary>196 (0xC4): the chance (percent) of the MP reduction of the skill block's +0x2F8 action.</summary>
    public const ushort SkillMPReduceChance = 0xC4;
    /// <summary>197 (0xC5): that reduction (percent of the cost).</summary>
    public const ushort SkillMPReduceRate = 0xC5;
    /// <summary>PARAM_ID_MAX: the IDs are below it.</summary>
    public const int Max = 0x200;
}

/// <summary>
/// The modifier categories of a parameter: how a category sums its modifiers and how the four
/// results make the value (CParamElementCategory::Calc, CParam::Calc).
/// </summary>
public enum ParamCategory : byte
{
    /// <summary>PARAM_CATEGORY_BASE: the sum replaces the base value.</summary>
    Base = 0,
    /// <summary>PARAM_CATEGORY_RATE: a percent added to the base value.</summary>
    Rate = 1,
    /// <summary>PARAM_CATEGORY_MULTIPLY: the product of (1 + value / 100).</summary>
    Multiply = 2,
    /// <summary>PARAM_CATEGORY_PERCENT: the product of value / 100, starting at 100.</summary>
    Percent = 3,
}

/// <summary>
/// A parameter definition (PARAM_DEF, 20 bytes): the clamp, the base value and the neutral value (a
/// modifier of that value is not set).
/// </summary>
public readonly record struct ParamDef(ushort ID, int Min, int Max, int Base, int Neutral);

/// <summary>
/// The parameter definitions (g_aParamDef, 0xC64110, in the original's order) and their lookup by ID
/// (g_mapParamDef, filled by sub_4B3960: a repeated ID keeps the first; there is none).
/// </summary>
public static class ParamDefs
{
    /// <summary>g_aParamDef without its 0xFFFF terminator.</summary>
    public static ReadOnlySpan<ParamDef> All => s_defs;

    private static readonly ParamDef[] s_defs =
    [
        new(0, 1, 140, 0, 0),
        new(1, 0, 9999999, 0, 0),
        new(2, 0, 9999999, 0, 0),
        new(3, 0, 2100000000, 0, 0),
        new(4, 0, 2100000000, 0, 0),
        new(5, 0, 9999999, 0, 0),
        new(6, 0, 9999999, 0, 0),
        new(7, 0, 10000, 0, 0),
        new(8, 0, 10000, 0, 0),
        new(9, 0, 65535, 0, 0),
        new(11, 0, 65535, 0, 0),
        new(10, 0, 100, 0, 0),
        new(12, 0, 100, 0, 0),
        new(13, 0, 9999999, 0, 0),
        new(14, 0, 9999999, 0, 0),
        new(15, 0, 9999999, 0, 0),
        new(16, 0, 9999999, 0, 0),
        new(17, 0, 9999999, 0, 0),
        new(18, 0, 9999999, 0, 0),
        new(19, 0, 9999999, 0, 0),
        new(20, 0, 9999999, 0, 0),
        new(21, 0, 9999999, 0, 0),
        new(22, 0, 9999999, 0, 0),
        new(23, 0, 9999999, 0, -1),
        new(24, 0, 9999999, 0, -1),
        new(25, 0, 100, 0, 0),
        new(26, 0, 100, 0, 0),
        new(27, 0, 100, 0, 0),
        new(28, 0, 100, 0, 0),
        new(29, 0, 100, 0, 0),
        new(30, 0, 100, 0, 0),
        new(31, 0, 100, 0, 0),
        new(32, 0, 100, 0, 0),
        new(33, 0, 9999999, 0, 0),
        new(34, 0, 1000, 100, 0),
        new(35, 0, 1000, 100, 0),
        new(36, 0, 1000, 100, 0),
        new(37, 0, 1000, 100, 0),
        new(38, 0, 1000, 0, 0),
        new(39, 0, 1000, 0, 0),
        new(40, 0, 1000, 0, 0),
        new(41, 0, 1000, 0, 0),
        new(42, 0, 1000, 0, 0),
        new(43, 0, 1000, 0, 0),
        new(44, 0, 1000, 0, 0),
        new(45, 0, 1000, 0, 0),
        new(46, 0, 1000, 0, 0),
        new(47, 0, 1000, 0, 0),
        new(48, 0, 1000, 0, 0),
        new(49, 0, 1000, 0, 0),
        new(58, 0, 1000, 0, -1),
        new(59, 0, 1000, 0, -1),
        new(50, 0, 1000, 100, -1),
        new(51, 0, 1000, 100, -1),
        new(52, 0, 9999999, 0, 0),
        new(53, 0, 9999999, 0, 0),
        new(54, 0, 9999999, 0, 0),
        new(55, 0, 9999999, 0, 0),
        new(56, 0, 100, 0, -1),
        new(57, 0, 100, 0, -1),
        new(128, 0, 1000, 0, 0),
        new(129, 0, 1000, 0, 0),
        new(130, 0, 1000, 0, 0),
        new(131, 0, 1000, 0, 0),
        new(132, 0, 100, 0, 0),
        new(133, 0, 100, 0, 0),
        new(134, 0, 100, 0, 0),
        new(135, 0, 100, 0, 0),
        new(136, 0, 100, 0, 0),
        new(137, 0, 100, 0, 0),
        new(138, 0, 100, 0, 0),
        new(139, 0, 100, 0, 0),
        new(140, 0, 1000, 100, 0),
        new(141, 0, 100, 0, 0),
        new(143, 0, 100, 0, 0),
        new(144, 0, 100, 0, 0),
        new(170, 0, 100, 0, 0),
        new(171, 0, 100, 0, 0),
        new(145, 0, 9999999, 0, 0),
        new(146, 0, 9999999, 0, 0),
        new(147, 0, 9999999, 0, 0),
        new(148, 0, 9999999, 0, 0),
        new(149, 0, 9999999, 0, 0),
        new(150, 0, 9999999, 0, 0),
        new(169, 0, 100, 0, -1),
        new(256, 0, 1000, 0, -1),
        new(257, 0, 1000, 0, -1),
        new(60, 0, 9999999, 0, 0),
        new(258, 0, 1000, 0, -1),
        new(172, 0, 100, 0, 0),
        new(173, 0, 100, 0, 0),
        new(174, 0, 100, 0, 0),
        new(175, 0, 100, 0, 0),
        new(176, 0, 100, 0, 0),
        new(177, 0, 100, 0, 0),
        new(178, 0, 100, 0, 0),
        new(179, 0, 100, 0, 0),
        new(180, 0, 100, 0, 0),
        new(181, 0, 100, 0, 0),
        new(182, 0, 100, 0, 0),
        new(189, 0, 100, 0, 0),
        new(190, 0, 999999, 0, 0),
        new(191, 0, 999999, 0, 0),
        new(192, 0, 999999, 0, 0),
        new(193, 0, 999999, 0, 0),
        new(183, 0, 100, 0, 0),
        new(184, 0, 1000, 0, 0),
        new(185, 0, 9999999, 0, 0),
        new(186, 0, 1000, 0, 0),
        new(202, 0, 1000, 0, 0),
        new(187, 0, 100, 0, 0),
        new(188, 0, 100, 0, 0),
        new(259, 0, 100, 0, 0),
        new(194, 0, 100, 0, 0),
        new(195, 0, 100, 0, 0),
        new(196, 0, 100, 0, 0),
        new(197, 0, 100, 0, 0),
        new(198, 0, 100, 0, 0),
        new(199, 0, 100, 0, 0),
        new(200, 0, 100, 0, 0),
    ];

    // g_mapParamDef as a direct table: the index of the definition + 1 by ID, 0 for none.
    private static readonly short[] s_byID = BuildIndex();

    private static short[] BuildIndex()
    {
        short[] index = new short[ParamID.Max];
        for (int i = 0; i < s_defs.Length; i++)
        {
            if (index[s_defs[i].ID] == 0)
                index[s_defs[i].ID] = (short)(i + 1);
        }
        return index;
    }

    /// <summary>The definition of the ID (g_mapParamDef.find); false for an unknown ID.</summary>
    public static bool TryGet(ushort wID, out ParamDef def)
    {
        int n = wID < ParamID.Max ? s_byID[wID] : 0;
        def = n != 0 ? s_defs[n - 1] : default;
        return n != 0;
    }
}
