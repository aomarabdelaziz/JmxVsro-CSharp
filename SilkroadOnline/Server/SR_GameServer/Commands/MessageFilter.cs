using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>The states of a character the message filter reads (CGMsgFilter::Filter's getters).</summary>
/// <param name="Life">The life state (state byte 0).</param>
/// <param name="Motion">The motion state (state byte 2).</param>
/// <param name="BodyMode">The body mode (state byte 3).</param>
/// <param name="Frozen">CGObjChar::IsFrozenState: abnormal state 0 active.</param>
/// <param name="Status14">CGObjChar::IsStatus14State: abnormal state 14 active.</param>
/// <param name="Status6">CGObjChar::IsStatus6State: abnormal state 6 active.</param>
/// <param name="IsPlayer">The character is a player; the player bytes below are read only then.</param>
/// <param name="Trade">The trade / stall state (state byte 6).</param>
/// <param name="State07">State byte 7.</param>
/// <param name="Teleport">The teleport state (state byte 0x10).</param>
/// <param name="World">The world state (state byte 0x11).</param>
/// <param name="State12">State byte 0x12.</param>
/// <param name="State14">State byte 0x14.</param>
public readonly record struct FilterState(
    byte Life, byte Motion, byte BodyMode, bool Frozen, bool Status14, bool Status6,
    bool IsPlayer, byte Trade, byte State07, byte Teleport, byte World, byte State12, byte State14)
{
    /// <summary>CGObjChar::GetRestrictState: 10 frozen, 9 status 14, 19 status 6, else 21 (none).</summary>
    public byte RestrictState => Frozen ? (byte)10 : Status14 ? (byte)9 : Status6 ? (byte)19 : (byte)21;
}

/// <summary>
/// The packets a character may send in its states (CGMsgFilter, GMsgFilterRule.cpp; the static
/// object 0xCC3FE0): 17 entries, one per kind of state, each a table of rules by the state value.
/// A rule of mode 1 lists the opcodes that are refused, a rule of mode 0 the only ones that pass;
/// a value without a rule lets everything pass. Built once; read only afterwards.
/// </summary>
public sealed class MessageFilter
{
    /// <summary>The entries of the original (ENTRY_COUNT).</summary>
    public const int EntryCount = 17;

    private readonly Rule?[]?[] _entries = new Rule?[]?[EntryCount];

    // A rule of one state value (CGMsgFilterRule; the opcode lists are short, so a linear scan is
    // what the original does and the fastest here too).
    // Not in the original (fix of the C++ OpenVSRO): the opcodes are compared without their
    // direction bits. The handlers look at the low 12 bits only, so a refused 0x7150 got through as
    // 0x5150.
    private sealed class Rule(bool bRefuseListed, ushort[] opcodes)
    {
        private const int OpcodeMask = 0xFFF;

        public bool Check(ushort wOpcode)
        {
            bool bListed = false;
            foreach (ushort wListed in opcodes)
            {
                if ((wListed & OpcodeMask) == (wOpcode & OpcodeMask))
                {
                    bListed = true;
                    break;
                }
            }
            return bRefuseListed != bListed;
        }
    }

    /// <summary>The filter of the original (sub_427C60 → sub_427D90).</summary>
    public static MessageFilter Default { get; } = CreateDefault();

    /// <summary>
    /// CGMsgFilterEntry::Check (sub_427B20): the rule of the value; a value outside the entry's
    /// table asserts (and passes); an entry without a table passes.
    /// </summary>
    public bool Check(int nEntry, ushort wOpcode, byte byValue)
    {
        Rule?[]? rules = _entries[nEntry];
        if (rules == null)
            return true;
        if (byValue >= rules.Length)
        {
            Diagnostics.AssertFail($"CGMsgFilterEntry::Check: entry {nEntry} value {byValue}");
            return true;
        }
        return rules[byValue]?.Check(wOpcode) ?? true;
    }

    /// <summary>
    /// CGMsgFilter::Filter (sub_4296A0) without its last step: true when the states let the opcode
    /// pass. In order: the life state (entry 0); when an abnormal state restricts the character, the
    /// frozen (entry 1 value 10), status 14 (value 9) and status 6 (value 19) rules; the motion
    /// state (entry 1); for a player the trade state (2), state byte 7 (3), the body mode (4), the
    /// teleport state (11), the world state (12), state byte 0x12 (13) and 0x14 (15). (Entry 9 is
    /// built but never read.) A refused packet goes to the character's OnCmd; the caller does that.
    /// </summary>
    public bool Pass(ushort wOpcode, in FilterState state)
    {
        bool bPass = Check(0, wOpcode, state.Life);
        if (bPass && state.RestrictState != 21)
        {
            if (state.Frozen && !Check(1, wOpcode, 10))
                bPass = false;
            else if (state.Status14 && !Check(1, wOpcode, 9))
                bPass = false;
            else if (state.Status6 && !Check(1, wOpcode, 19))
                bPass = false;
        }
        if (bPass)
            bPass = Check(1, wOpcode, state.Motion);
        if (!bPass)
            return false;
        if (!state.IsPlayer)
            return true;
        return Check(2, wOpcode, state.Trade)
            && Check(3, wOpcode, state.State07)
            && Check(4, wOpcode, state.BodyMode)
            && Check(11, wOpcode, state.Teleport)
            && Check(12, wOpcode, state.World)
            && Check(13, wOpcode, state.State12)
            && Check(15, wOpcode, state.State14);
    }

    // sub_427D90's table: per entry the size of its rule table, then the rules (mode 1 refuses the
    // listed opcodes, mode 0 lets only them pass) in the order they are made.
    private static MessageFilter CreateDefault()
    {
        ushort[] op0_2 = [0x3053, 0x7025, 0x3080, 0x7061, 0x7062, 0x7063, 0x7067, 0x7034, 0x7005, 0x7006, 0x704C, 0x7309, 0x7308, 0x730A, 0x715F, 0x34BF, 0x7121];
        ushort[] op1_1 = [0x7021, 0x7023, 0x7024];
        ushort[] op1_4 = [0x7021, 0x7023, 0x7024, 0x7070, 0x7046, 0x703E, 0x703F, 0x7074, 0x3091];
        ushort[] op1_8 = [0x7021, 0x7070, 0x704F, 0x7023];
        ushort[] op1_9 = [0x704C, 0x7025, 0x3053, 0x7005, 0x7006, 0x7045, 0x706A, 0x706B, 0x706C, 0x706D, 0x306E, 0x7069, 0x7074, 0x7070];
        ushort[] op1_10 = [0x7045, 0x704C, 0x7025, 0x3053, 0x7005, 0x7006, 0x706A, 0x706B, 0x706C, 0x706D, 0x306E, 0x7069, 0x7074, 0x7070];
        ushort[] op1_11 = [0x7021, 0x7070];
        ushort[] op1_14 = [0x7021, 0x7023, 0x7024, 0x7070];
        ushort[] op1_15 = [0x7021, 0x7023, 0x7024, 0x7070, 0x70CB];
        ushort[] op1_16 = [0x7021, 0x7023, 0x7024, 0x7070, 0x7074, 0x704F];
        ushort[] op1_17 = [0x7021, 0x7023, 0x7024, 0x704F, 0x70CB];
        ushort[] op2_1 = [0x7060, 0x7046, 0x7059, 0x704F, 0x7150, 0x7151, 0x7155, 0x7157];
        ushort[] op2_2 = [0x7021, 0x7023, 0x7024, 0x7070, 0x7046, 0x7045, 0x704C, 0x703E, 0x703F, 0x7074, 0x7059, 0x7081, 0x70B1, 0x70B3, 0x7060, 0x7062, 0x704F, 0x7150, 0x7151, 0x7155, 0x7157];
        ushort[] op2_6 = [0x7021, 0x7023, 0x7024, 0x7070, 0x7046, 0x7074, 0x7081, 0x70B1, 0x70B3, 0x7060, 0x704F];
        ushort[] op2_5 = [0x3053, 0x7025, 0x704B, 0x30D4, 0x704F, 0x7202, 0x7203, 0x70EA, 0x70D9, 0x7515];
        ushort[] op2_4 = [0x7021, 0x7023, 0x7024, 0x7070, 0x7046, 0x7045, 0x704C, 0x703E, 0x703F, 0x7074, 0x7059, 0x7081, 0x70B1, 0x70B3, 0x7060, 0x7062, 0x704F, 0x70B5, 0x7150, 0x7151, 0x7155, 0x7157];
        ushort[] op3_0 = [0x7061, 0x7062, 0x7063];
        ushort[] op3_1 = [0x7060, 0x7061, 0x7062, 0x7063];
        ushort[] op3_2 = [0x7060];
        ushort[] op9_1 = [0x7021, 0x7023, 0x7024, 0x7070];
        ushort[] op4_2 = [0x7070, 0x7074];
        ushort[] op11_1 = [0x7025, 0x704C, 0x705B, 0x7005, 0x34BF];
        ushort[] op12_4 = [0x7006, 0x7025, 0x704C];
        ushort[] op13_1 = [0x7010];
        ushort[] op15_1 = [0x7155, 0x7025, 0x706A, 0x706B, 0x706C, 0x706D, 0x306E, 0x7069];
        ushort[] op15_2 = [0x7150, 0x7151, 0x34A7, 0x7025, 0x706A, 0x706B, 0x706C, 0x706D, 0x306E, 0x7069, 0x716A];

        MessageFilter filter = new();
        filter.Size(0, 4);
        filter.Add(0, 0, 0, []);
        filter.Add(0, 1, 1, []);
        filter.Add(0, 0, 2, op0_2);
        filter.Add(0, 0, 3, []);
        filter.Size(1, 21);
        filter.Add(1, 1, 0, []);
        filter.Add(1, 1, 1, op1_1);
        filter.Add(1, 1, 2, []);
        filter.Add(1, 1, 3, []);
        filter.Add(1, 1, 4, op1_4);
        filter.Add(1, 1, 8, op1_8);
        filter.Add(1, 0, 9, op1_9);
        filter.Add(1, 0, 10, op1_10);
        filter.Add(1, 1, 11, op1_11);
        filter.Add(1, 1, 12, []);
        filter.Add(1, 0, 13, []);
        filter.Add(1, 1, 14, op1_14);
        filter.Add(1, 1, 15, op1_15);
        filter.Add(1, 0, 19, op1_10);
        filter.Add(1, 1, 16, op1_16);
        filter.Add(1, 1, 17, op1_17);
        filter.Add(1, 1, 18, op1_4);
        filter.Size(2, 10);
        filter.Add(2, 1, 0, []);
        filter.Add(2, 1, 1, op2_1);
        filter.Add(2, 1, 2, op2_2);
        filter.Add(2, 1, 6, op2_6);
        filter.Add(2, 0, 5, op2_5);
        filter.Add(2, 1, 4, op2_4);
        filter.Add(2, 1, 7, op2_2);
        filter.Add(2, 1, 9, op2_2);
        filter.Size(3, 5);
        filter.Add(3, 1, 0, op3_0);
        filter.Add(3, 1, 1, op3_1);
        filter.Add(3, 1, 2, op3_2);
        filter.Size(9, 2);
        filter.Add(9, 1, 1, op9_1);
        filter.Size(4, 8);
        filter.Add(4, 1, 2, op4_2);
        filter.Size(11, 4);
        filter.Add(11, 0, 1, op11_1);
        filter.Size(12, 7);
        filter.Add(12, 0, 4, op12_4);
        filter.Add(12, 0, 2, []);
        filter.Add(12, 0, 3, []);
        filter.Add(12, 0, 5, []);
        filter.Size(13, 2);
        filter.Add(13, 0, 1, op13_1);
        filter.Size(15, 3);
        filter.Add(15, 0, 1, op15_1);
        filter.Add(15, 0, 2, op15_2);
        return filter;
    }

    private void Size(int nEntry, int nSize) => _entries[nEntry] = new Rule?[nSize];

    // CGMsgFilterEntry::AddRule (sub_427B80): the slot must exist and be free (asserted); an opcode
    // listed twice asserts (CGMsgFilterRule::AddOpcode).
    private void Add(int nEntry, int nMode, int nValue, ushort[] opcodes)
    {
        Rule?[] rules = _entries[nEntry]!;
        if (nValue < 0 || nValue >= rules.Length || rules[nValue] != null)
        {
            Diagnostics.AssertFail($"CGMsgFilterEntry::AddRule: entry {nEntry} value {nValue}");
            return;
        }
        if (opcodes.Distinct().Count() != opcodes.Length)
            Diagnostics.AssertFail($"CGMsgFilterRule::AddOpcode: entry {nEntry} value {nValue}");
        rules[nValue] = new Rule(nMode == 1, opcodes);
    }
}
