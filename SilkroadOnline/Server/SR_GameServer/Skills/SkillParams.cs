using System.Globalization;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The parsed parameters of a reference skill (RefSkill::m_apParamValue, sub_587630
/// RefSkill::ParseParams): the coded parameters Param2 .. Param50 of the row and, for each known
/// code, the place (<see cref="SkillSlot"/>) of its values.
/// </summary>
/// <remarks>
/// The original stores a pointer into the row at each place and reads the values through it;
/// the port stores the index of the first value. The values are a copy of Param1 .. Param50 (the
/// flag codes change their first value as in the original) padded with zeros, where the original
/// would read the fields after the row: a code near Param50 reads 0 past it.
/// </remarks>
public sealed class SkillParams
{
    /// <summary>The first place (SKILLDATA_PTR_FIRST).</summary>
    public const int FirstSlot = 0x230;
    /// <summary>The bytes of the places (SKILLDATA_PTR_SIZE).</summary>
    public const int SlotBytes = 0x37C;
    /// <summary>The 'setv' places (five, from +0x388).</summary>
    public const int SetvFirst = 0x388;
    /// <summary>The 'reqi' places (five, from +0x3A0).</summary>
    public const int ReqiFirst = 0x3A0;

    // Param1 .. Param50 and the padding a code near the end reads.
    private const int ValueCount = 50 + 8;

    private readonly int[] _values = new int[ValueCount];
    // The index of the first value of each place + 1; 0: the skill has no such parameter.
    private readonly byte[] _slots = new byte[SlotBytes / 4];

    private SkillParams()
    {
    }

    /// <summary>The value <paramref name="nIndex"/> of Param1 .. Param50 (0-based) as parsed.</summary>
    public int Param(int nIndex) => _values[nIndex];

    /// <summary>The place of the 'setv' <paramref name="nIndex"/> (0 .. 4).</summary>
    public static int SetvSlot(int nIndex) => SetvFirst + nIndex * 4;

    /// <summary>The place of the 'reqi' <paramref name="nIndex"/> (0 .. 4).</summary>
    public static int ReqiSlot(int nIndex) => ReqiFirst + nIndex * 4;

    /// <summary>The skill has the parameter of the place (its pointer is not NULL).</summary>
    public bool Has(int nSlot) => _slots[SlotIndex(nSlot)] != 0;

    /// <summary>
    /// The value <paramref name="nValue"/> of the place's parameter (pointer[nValue]); 0 when the
    /// skill has no such parameter (the callers test <see cref="Has"/> first, as the original
    /// tests the pointer).
    /// </summary>
    public int Get(int nSlot, int nValue = 0)
    {
        int n = _slots[SlotIndex(nSlot)];
        if (n == 0)
            return 0;
        int nAt = n - 1 + nValue;
        return nAt < _values.Length ? _values[nAt] : 0;
    }

    /// <summary>The value as a DWORD.</summary>
    public uint GetU(int nSlot, int nValue = 0) => unchecked((uint)Get(nSlot, nValue));

    private static int SlotIndex(int nSlot)
    {
        int nIndex = (nSlot - FirstSlot) >> 2;
        if ((uint)nIndex >= SlotBytes / 4)
            throw new ArgumentOutOfRangeException(nameof(nSlot), nSlot, "not a skill parameter place");
        return nIndex;
    }

    /// <summary>The multi-character constant of MSVC ('att' = 0x617474).</summary>
    public static uint Code(string strCode)
    {
        uint dwCode = 0;
        foreach (char ch in strCode)
            dwCode = (dwCode << 8) | (byte)ch;
        return dwCode;
    }

    /// <summary>
    /// sub_587630 (RefSkill::ParseParams): the codes of Param2 .. Param50 in turn, until the count
    /// of DWORDs reaches 50 or 'ssou' ends it: a zero is skipped; 'getv' places its second value by
    /// the getv table; 'efr' one of three places by its first value (7 DWORDs); 'reqi' / 'setv' the
    /// first free of their five places (3 / 4 DWORDs; none free asserts and ends the parse); a
    /// known code its place and its count (a flag code's first value 4 / 8 / 12 gets the bits 3,
    /// 1 / 2 / 3 the bits 12); an unknown code (or getv value) is logged, asserted and skipped.
    /// </summary>
    public static SkillParams Parse(RefSkill skill)
    {
        SkillParams p = new();
        IReadOnlyList<int> param = skill.Param;
        for (int i = 0; i < param.Count && i < 50; i++)
            p._values[i] = param[i];

        int nCount = 1;
        int nPos = 1;   // Param2
        do
        {
            uint dwCode = unchecked((uint)p._values[nPos]);
            if (dwCode == 0)
            {
                ++nPos;
                ++nCount;
            }
            else if (dwCode == CodeGetv)
            {
                if (!s_getv.TryGetValue(unchecked((uint)p._values[nPos + 1]), out int nSlot))
                {
                    Diagnostics.Log(LogFlags.Fatal, string.Create(CultureInfo.InvariantCulture,
                        $"unknown get param!!! [RefSkill ID: {skill.ID}, ParamValue: {p._values[nPos + 1]}]"));
                    Diagnostics.AssertFail("RefSkill::ParseParams: getv");
                    ++nCount;
                    ++nPos;
                    continue;
                }
                p.Place(nSlot, nPos + 1);
                nCount += 2;
                nPos += 2;
            }
            else if (dwCode == CodeEfr)
            {
                ++nPos;
                ++nCount;
                switch (p._values[nPos])
                {
                    case 1: p.Place(SkillSlot.Efr1, nPos); break;
                    case 2: p.Place(SkillSlot.Efr2, nPos); break;
                    case 3: p.Place(SkillSlot.Efr3, nPos); break;
                }
                nCount += 6;
                nPos += 6;
            }
            else if (dwCode == CodeReqi || dwCode == CodeSetv)
            {
                ++nPos;
                ++nCount;
                int nFirst = dwCode == CodeReqi ? ReqiFirst : SetvFirst;
                int nFree = -1;
                for (int i = 0; i < 5; i++)
                {
                    if (!p.Has(nFirst + i * 4))
                    {
                        nFree = nFirst + i * 4;
                        break;
                    }
                }
                if (nFree < 0)
                {
                    Diagnostics.AssertFail("RefSkill::ParseParams: reqi / setv full");
                    return p;
                }
                p.Place(nFree, nPos);
                int nSkip = dwCode == CodeReqi ? 2 : 3;
                nCount += nSkip;
                nPos += nSkip;
            }
            else if (dwCode == CodeSsou)
            {
                p.Place(SkillSlot.Ssou, nPos + 1);
                return p;
            }
            else
            {
                if (!s_defs.TryGetValue(dwCode, out ParamDef def))
                {
                    Diagnostics.Log(LogFlags.Fatal, string.Create(CultureInfo.InvariantCulture,
                        $"unknown skill param!!! [RefSkill ID: {skill.ID}, ParamValue: {unchecked((int)dwCode)}]"));
                    Diagnostics.AssertFail("RefSkill::ParseParams: code");
                    ++nCount;
                    ++nPos;
                    continue;
                }
                p.Place(def.Slot, nPos + 1);
                if (def.Flags)
                {
                    ref int value = ref p._values[nPos + 1];
                    if (value is 4 or 8 or 12)
                        value |= 1 | 2;
                    else if (value is 1 or 2 or 3)
                        value |= 4 | 8;
                }
                nCount += def.Count;
                nPos += def.Count;
            }
        }
        while (nCount < 50 && nPos < 50);
        return p;
    }

    private void Place(int nSlot, int nValueIndex) => _slots[SlotIndex(nSlot)] = (byte)(nValueIndex + 1);

    private static readonly uint CodeGetv = Code("getv");
    private static readonly uint CodeEfr = Code("efr");
    private static readonly uint CodeReqi = Code("reqi");
    private static readonly uint CodeSetv = Code("setv");
    private static readonly uint CodeSsou = Code("ssou");

    // A code of sub_587630 with a fixed place: its place, the DWORDs it takes (the code included)
    // and whether its first value gets the flag bits (SKILLPARAM_FLAGS).
    private readonly record struct ParamDef(string Name, int Slot, int Count, bool Flags);

    private readonly record struct GetvDef(string Name, int Slot);

    // s_aParamDef (the compare tree of the original).
    private static readonly ParamDef[] s_paramDefs =
    [
        new("ao", SkillSlot.Ao, 1, false),
        new("ar", SkillSlot.Ar, 3, false),
        new("bl", SkillSlot.Bl, 6, false),
        new("br", SkillSlot.Br, 3, true),
        new("bu", SkillSlot.Bu, 4, false),
        new("ca", SkillSlot.Ca, 4, false),
        new("ck", SkillSlot.Ck, 2, false),
        new("cr", SkillSlot.Cr, 3, false),
        new("da", SkillSlot.Da, 2, false),
        new("dn", SkillSlot.Dn, 5, false),
        new("ds", SkillSlot.Ds, 5, false),
        new("er", SkillSlot.Er, 3, false),
        new("es", SkillSlot.Es, 4, false),
        new("fb", SkillSlot.Fb, 3, false),
        new("fe", SkillSlot.Fe, 4, false),
        new("fz", SkillSlot.Fz, 3, false),
        new("hr", SkillSlot.Hr, 3, false),
        new("kb", SkillSlot.Kb, 3, false),
        new("ko", SkillSlot.Ko, 3, false),
        new("mc", SkillSlot.Mc, 3, false),
        new("my", SkillSlot.My, 5, false),
        new("ps", SkillSlot.Ps, 4, false),
        new("pw", SkillSlot.Pw, 5, true),
        new("rt", SkillSlot.Rt, 4, false),
        new("ru", SkillSlot.Ru, 2, false),
        new("se", SkillSlot.Se, 4, false),
        new("sl", SkillSlot.Sl, 4, false),
        new("st", SkillSlot.St, 4, false),
        new("tb", SkillSlot.Tb, 5, false),
        new("zb", SkillSlot.Zb, 3, false),
        new("att", SkillSlot.Att, 6, true),
        new("dar", SkillSlot.Dar, 3, true),
        new("dru", SkillSlot.Dru, 3, false),
        new("dtt", SkillSlot.Dtt, 3, false),
        new("gdr", SkillSlot.Gdr, 2, false),
        new("hpi", SkillSlot.Hpi, 3, false),
        new("mom", SkillSlot.Mom, 5, false),
        new("mpi", SkillSlot.Mpi, 3, false),
        new("msr", SkillSlot.Msr, 3, false),
        new("nmf", SkillSlot.Nmf, 1, false),
        new("nmh", SkillSlot.Nmh, 1, false),
        new("pao", SkillSlot.Pao, 2, false),
        new("skc", SkillSlot.Skc, 4, true),
        new("spi", SkillSlot.Spi, 2, false),
        new("abir", SkillSlot.Abir, 3, false),
        new("abnb", SkillSlot.Abnb, 2, false),
        new("alcu", SkillSlot.Alcu, 2, false),
        new("apau", SkillSlot.Apau, 3, false),
        new("apru", SkillSlot.Apru, 3, false),
        new("atca", SkillSlot.Atca, 3, false),
        new("bbuf", SkillSlot.Bbuf, 1, false),
        new("bgra", SkillSlot.Bgra, 3, false),
        new("bldr", SkillSlot.Bldr, 4, false),
        new("cbuf", SkillSlot.Cbuf, 1, false),
        new("chcr", SkillSlot.Chcr, 2, false),
        new("cmcr", SkillSlot.Cmcr, 2, false),
        new("cnsm", SkillSlot.Cnsm, 4, false),
        new("cshp", SkillSlot.Cshp, 7, false),
        new("csit", SkillSlot.Csit, 5, false),
        new("csmd", SkillSlot.Csmd, 5, false),
        new("csmp", SkillSlot.Csmp, 7, false),
        new("cspd", SkillSlot.Cspd, 5, false),
        new("cssr", SkillSlot.Cssr, 5, false),
        new("cura", SkillSlot.Cura, 2, false),
        new("curl", SkillSlot.Curl, 4, false),
        new("curt", SkillSlot.Curt, 3, false),
        new("dcmp", SkillSlot.Dcmp, 2, false),
        new("dcri", SkillSlot.Dcri, 2, false),
        new("defp", SkillSlot.Defp, 4, false),
        new("defr", SkillSlot.Defr, 3, false),
        new("dgmp", SkillSlot.Dgmp, 2, false),
        new("dmgr", SkillSlot.Dmgr, 5, false),
        new("dmgt", SkillSlot.Dmgt, 3, false),
        new("dru2", SkillSlot.Dru2, 3, true),
        new("dtnt", SkillSlot.Dtnt, 3, false),
        new("dttp", SkillSlot.Dttp, 3, false),
        new("dura", SkillSlot.Dura, 2, false),
        new("efta", SkillSlot.Efta, 1, false),
        new("eshp", SkillSlot.Eshp, 1, false),
        new("esht", SkillSlot.Esht, 3, false),
        new("expi", SkillSlot.Expi, 3, false),
        new("expu", SkillSlot.Expu, 3, false),
        new("fitp", SkillSlot.Fitp, 1, false),
        new("heal", SkillSlot.Heal, 5, false),
        new("hide", SkillSlot.Hide, 4, false),
        new("hitm", SkillSlot.Hitm, 1, false),
        new("hntp", SkillSlot.Hntp, 1, false),
        new("hst2", SkillSlot.Hst2, 2, false),
        new("hst3", SkillSlot.Hst3, 2, false),
        new("hste", SkillSlot.Hste, 2, false),
        new("hwir", SkillSlot.Hwir, 2, false),
        new("hwit", SkillSlot.Hwit, 2, false),
        new("inti", SkillSlot.Inti, 3, false),
        new("irgc", SkillSlot.Irgc, 3, false),
        new("lfst", SkillSlot.Lfst, 2, false),
        new("lkag", SkillSlot.Lkag, 3, false),
        new("lkcp", SkillSlot.Lkcp, 2, false),
        new("lkdd", SkillSlot.Lkdd, 2, false),
        new("lkdh", SkillSlot.Lkdh, 4, false),
        new("lkdr", SkillSlot.Lkdr, 4, true),
        new("lks2", SkillSlot.Lks2, 1, false),
        new("lnks", SkillSlot.Lnks, 5, false),
        new("luck", SkillSlot.Luck, 2, false),
        new("mcap", SkillSlot.Mcap, 3, false),
        new("mscc", SkillSlot.Mscc, 2, false),
        new("msch", SkillSlot.Msch, 3, false),
        new("msid", SkillSlot.Msid, 2, false),
        new("mstc", SkillSlot.Mstc, 2, false),
        new("mwdt", SkillSlot.Mwdt, 2, false),
        new("mwhh", SkillSlot.Mwhh, 2, false),
        new("mwhs", SkillSlot.Mwhs, 2, false),
        new("mwmh", SkillSlot.Mwmh, 2, false),
        new("mwtt", SkillSlot.Mwtt, 2, false),
        new("nbuf", SkillSlot.Nbuf, 1, false),
        new("odar", SkillSlot.Odar, 3, true),
        new("onff", SkillSlot.Onff, 3, false),
        new("ovl2", SkillSlot.Ovl2, 2, false),
        new("pcdu", SkillSlot.Pcdu, 3, false),
        new("pchr", SkillSlot.Pchr, 2, false),
        new("pdm2", SkillSlot.Pdm2, 2, false),
        new("pdmg", SkillSlot.Pdmg, 2, false),
        new("php1", SkillSlot.Php1, 1, false),
        new("pmdg", SkillSlot.Pmdg, 5, false),
        new("pmdp", SkillSlot.Pmdp, 5, false),
        new("pmhp", SkillSlot.Pmhp, 5, false),
        new("pmmp", SkillSlot.Pmmp, 5, false),
        new("pmp1", SkillSlot.Pmp1, 1, false),
        new("pola", SkillSlot.Pola, 3, false),
        new("puls", SkillSlot.Puls, 2, false),
        new("pwdt", SkillSlot.Pwdt, 2, false),
        new("pwtt", SkillSlot.Pwtt, 2, false),
        new("qest", SkillSlot.Qest, 5, false),
        new("rcur", SkillSlot.Rcur, 2, false),
        new("real", SkillSlot.Real, 4, false),
        new("reat", SkillSlot.Reat, 3, false),
        new("reqa", SkillSlot.Reqa, 2, false),
        new("reqc", SkillSlot.Reqc, 2, false),
        new("reqn", SkillSlot.Reqn, 1, false),
        new("resu", SkillSlot.Resu, 3, false),
        new("rhru", SkillSlot.Rhru, 3, false),
        new("rmut", SkillSlot.Rmut, 2, false),
        new("rpkt", SkillSlot.Rpkt, 1, false),
        new("saps", SkillSlot.Saps, 3, false),
        new("scls", SkillSlot.Scls, 2, false),
        new("slcc", SkillSlot.Slcc, 1, false),
        new("spda", SkillSlot.Spda, 3, false),
        new("stns", SkillSlot.Stns, 4, false),
        new("stri", SkillSlot.Stri, 3, false),
        new("summ", SkillSlot.Summ, 6, false),
        new("tant", SkillSlot.Tant, 3, false),
        new("tcmd", SkillSlot.Tcmd, 3, false),
        new("tctc", SkillSlot.Tctc, 1, false),
        new("tel2", SkillSlot.Tel2, 3, false),
        new("tel3", SkillSlot.Tel3, 3, false),
        new("tele", SkillSlot.Tele, 3, false),
        new("terd", SkillSlot.Terd, 2, false),
        new("thld", SkillSlot.Thld, 2, false),
        new("thrd", SkillSlot.Thrd, 2, false),
        new("tkss", SkillSlot.Tkss, 2, false),
        new("tnt2", SkillSlot.Tnt2, 3, false),
        new("tpad", SkillSlot.Tpad, 2, false),
        new("tpdd", SkillSlot.Tpdd, 2, false),
        new("tran", SkillSlot.Tran, 3, false),
        new("trap", SkillSlot.Trap, 1, false),
    ];

    // s_aGetvDef: the second value of 'getv'.
    private static readonly GetvDef[] s_getvDefs =
    [
        new("BDMD", SkillSlot.GetBDMD),
        new("BLAT", SkillSlot.GetBLAT),
        new("BSHP", SkillSlot.GetBSHP),
        new("CBAT", SkillSlot.GetCBAT),
        new("CBRA", SkillSlot.GetCBRA),
        new("COAT", SkillSlot.GetCOAT),
        new("DGAA", SkillSlot.GetDGAA),
        new("DGAT", SkillSlot.GetDGAT),
        new("DGHR", SkillSlot.GetDGHR),
        new("DSCR", SkillSlot.GetDSCR),
        new("DSER", SkillSlot.GetDSER),
        new("DTAT", SkillSlot.GetDTAT),
        new("DTDR", SkillSlot.GetDTDR),
        new("E1SA", SkillSlot.GetE1SA),
        new("E2AA", SkillSlot.GetE2AA),
        new("E2AH", SkillSlot.GetE2AH),
        new("E2SA", SkillSlot.GetE2SA),
        new("EAAT", SkillSlot.GetEAAT),
        new("FIAT", SkillSlot.GetFIAT),
        new("HLAT", SkillSlot.GetHLAT),
        new("HLBP", SkillSlot.GetHLBP),
        new("HLFS", SkillSlot.GetHLFS),
        new("HLMD", SkillSlot.GetHLMD),
        new("HLMI", SkillSlot.GetHLMI),
        new("HLRU", SkillSlot.GetHLRU),
        new("HLSM", SkillSlot.GetHLSM),
        new("LIAT", SkillSlot.GetLIAT),
        new("MAAT", SkillSlot.GetMAAT),
        new("MUAT", SkillSlot.GetMUAT),
        new("MUCR", SkillSlot.GetMUCR),
        new("MUER", SkillSlot.GetMUER),
        new("RPBU", SkillSlot.GetRPBU),
        new("RPDU", SkillSlot.GetRPDU),
        new("RPTU", SkillSlot.GetRPTU),
        new("SAAA", SkillSlot.GetSAAA),
        new("STDU", SkillSlot.GetSTDU),
        new("STSP", SkillSlot.GetSTSP),
        new("TRAA", SkillSlot.GetTRAA),
        new("WIMD", SkillSlot.GetWIMD),
        new("WIRU", SkillSlot.GetWIRU),
    ];

    private static readonly Dictionary<uint, ParamDef> s_defs = s_paramDefs.ToDictionary(d => Code(d.Name));
    private static readonly Dictionary<uint, int> s_getv = s_getvDefs.ToDictionary(d => Code(d.Name), d => d.Slot);
}
