using JmxVsro.BSNet;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The stats of an equipment item (the CGItemEquip fields +0x194 .. +0x1DC): what the reference
/// ranges, the variance bits of the record and the plus give, after the magic parameters.
/// </summary>
/// <remarks>Only the fields of the item's kind are set (armour, weapon, shield or accessory); the others stay 0.</remarks>
public sealed class EquipStats
{
    /// <summary>m_nMaxDurability (+194).</summary>
    public int MaxDurability;
    /// <summary>
    /// m_dwRentState (+1E0): the rent state when the item was made (3 before that), changed only
    /// when the rent of a worn item ends (CGStorage::UpdateRentItems).
    /// </summary>
    public int RentState = 3;
    /// <summary>m_fPD (+198).</summary>
    public float PD;
    /// <summary>m_fER (+19C).</summary>
    public float ER;
    /// <summary>m_fPAR (+1A0).</summary>
    public float PAR;
    /// <summary>m_fBR (+1A4).</summary>
    public float BR;
    /// <summary>m_fMD (+1A8).</summary>
    public float MD;
    /// <summary>m_fMAR (+1AC).</summary>
    public float MAR;
    /// <summary>m_fPDStr (+1B0).</summary>
    public float PDStr;
    /// <summary>m_fMDInt (+1B4).</summary>
    public float MDInt;
    /// <summary>m_fPAttackMin (+1B8).</summary>
    public float PAttackMin;
    /// <summary>m_fPAttackMax (+1BC).</summary>
    public float PAttackMax;
    /// <summary>m_fMAttackMin (+1C0).</summary>
    public float MAttackMin;
    /// <summary>m_fMAttackMax (+1C4).</summary>
    public float MAttackMax;
    /// <summary>m_fPAStrMin (+1C8).</summary>
    public float PAStrMin;
    /// <summary>m_fPAStrMax (+1CC).</summary>
    public float PAStrMax;
    /// <summary>m_fMAIntMin (+1D0).</summary>
    public float MAIntMin;
    /// <summary>m_fMAIntMax (+1D4).</summary>
    public float MAIntMax;
    /// <summary>m_fHR (+1D8).</summary>
    public float HR;
    /// <summary>m_fCHR (+1DC).</summary>
    public float CHR;
}

/// <summary>The codes of the magic parameters (mfunc_desc +4) the item core reads (GItemEquip.cpp, GItem.cpp).</summary>
public static class MagParamCode
{
    /// <summary>'er': ER +n%.</summary>
    public const uint ER = 0x6572;
    /// <summary>'hr': HR +n%.</summary>
    public const uint HR = 0x6872;
    /// <summary>'dura': durability -n%.</summary>
    public const uint Dura = 0x64757261;
    /// <summary>'duru': durability +n%.</summary>
    public const uint Duru = 0x64757275;
    /// <summary>'nrep': durability +(the descriptor's value)%, not repairable.</summary>
    public const uint NRep = 0x6E726570;
    /// <summary>'rep': the repair count.</summary>
    public const uint Rep = 0x726570;
    /// <summary>'rein': the plus grows by the descriptor's value.</summary>
    public const uint Rein = 0x7265696E;
}

public partial class InventoryItem
{
    /// <summary>The binding option type whose values add to the plus (SumBindingOptionValues2).</summary>
    private const byte PlusBindingOptionType = 2;

    /// <summary>
    /// The stats of an equipment item (CGItemEquip +0x194 ..), made by
    /// <see cref="InitEquipStats"/>; null for any other item.
    /// </summary>
    public EquipStats? Stats { get; private set; }

    /// <summary>CGItem::GetMaxDurability: the low WORD of m_nMaxDurability (0 for an item that is no equipment).</summary>
    public ushort MaxDurability => (ushort)(Stats?.MaxDurability ?? 0);

    /// <summary>
    /// CGItemEquip::Initialize (vf212, 0x495C00), the stats part: job equipment has the maximum
    /// durability 1, any other equipment gets its stats (<see cref="UpdateStats"/>). Nothing for
    /// an item that is no equipment.
    /// </summary>
    /// <remarks>
    /// The broken flag of the original is <see cref="IsBroken"/>, read from the record. The rent
    /// state the item keeps (<see cref="EquipStats.RentState"/>, m_dwRentState) is taken with the
    /// local time of the machine (CDateTime::GetCurrent).
    /// </remarks>
    internal void InitEquipStats(ReferenceData refData)
    {
        if (!IsEquip)
            return;
        Stats = new EquipStats();
        if (IsJobEquip)
            Stats.MaxDurability = 1;
        else
            UpdateStats(refData, 0);
        Stats.RentState = GetRentState(DateTime.Now);
    }

    /// <summary>
    /// CGItemEquip::UpdateStats (sub_495CA0): the base stats with the plus and
    /// <paramref name="byExtra"/>, the magic parameters, then a durability above the maximum is
    /// cut to it (not for a devil spirit, TID3 14).
    /// </summary>
    public void UpdateStats(ReferenceData refData, byte byExtra)
    {
        if (Stats == null)
        {
            Diagnostics.AssertFail("CGItemEquip::UpdateStats: no equipment");
            return;
        }
        CalcBaseStats(refData, Stats, byExtra);
        ApplyMagParams(refData, Stats);
        if ((TypeID & 0x780) != 0x700 && (uint)Stats.MaxDurability < (uint)Record.Data)
            Record.Data = Stats.MaxDurability;
    }

    /// <summary>
    /// CGItem::GetOptLevel: the plus of the record; with <paramref name="bTotal"/> plus the values
    /// of the type-2 binding options, <paramref name="byExtra"/> and the value of a 'rein'
    /// parameter (all in a byte, as the original adds them).
    /// </summary>
    public byte GetOptLevel(ReferenceData refData, bool bTotal, byte byExtra)
    {
        if (!bTotal)
            return Record.OptLevel;
        byte byLevel = (byte)(SumBindingOptionValues2() + Record.OptLevel + byExtra);
        if (FindMagParam(refData, MagParamCode.Rein, out _, out _, out RefMagicOptFunc? desc, out _) == -1 || desc == null)
            return byLevel;
        return (byte)(byLevel + (byte)desc.Dword10);
    }

    /// <summary>CGItem::SumBindingOptionValues2: the values of the type-2 binding options (a byte).</summary>
    public byte SumBindingOptionValues2()
    {
        byte bySum = 0;
        var list = Record.FindBindingOptions(PlusBindingOptionType);
        if (list != null)
        {
            foreach (var option in list)
            {
                if (option != null)
                    bySum = (byte)(bySum + option.nOptValue);
            }
        }
        return bySum;
    }

    /// <summary>CInstanceItem::GetMagParamNumChecked: MagParamNum; above 12 is logged and asserted.</summary>
    public byte GetMagParamNum()
    {
        byte byNum = Record.MagParamNum;
        if (byNum > InstanceItem.MagParamCount)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byNum}) is out of range");
            Diagnostics.AssertFail("CGItem::GetMagParamNum");
        }
        return byNum;
    }

    /// <summary>
    /// CGItem::GetMagParamDesc: the descriptor of the magic parameter <paramref name="nIndex"/>
    /// (null out of range or for an unknown option), its value (the high DWORD) and the high WORD
    /// of the low DWORD.
    /// </summary>
    public RefMagicOptFunc? GetMagParamDesc(ReferenceData refData, int nIndex, out ushort wHigh, out uint dwValue, out uint dwMLevel)
    {
        wHigh = 0;
        dwValue = 0;
        dwMLevel = 0;
        if (nIndex < 0 || nIndex >= GetMagParamNum())
            return null;
        ulong nParam = (ulong)Record.GetMagParam(nIndex);
        dwValue = (uint)(nParam >> 32);
        wHigh = (ushort)((uint)nParam >> 16);
        return refData.MagicOpt.FindMagicOption((ushort)nParam, out dwMLevel);
    }

    /// <summary>
    /// CGItem::FindMagParam: the index of the first magic parameter whose option has the code
    /// <paramref name="dwCode"/>, with its descriptor, ID, high WORD and value; -1 (the outs 0) when
    /// there is none.
    /// </summary>
    public int FindMagParam(ReferenceData refData, uint dwCode, out ushort wHigh, out uint dwValue, out RefMagicOptFunc? desc, out ushort wID)
    {
        desc = null;
        byte byNum = GetMagParamNum();
        for (int i = 0; i < byNum; ++i)
        {
            ulong nParam = (ulong)Record.GetMagParam(i);
            dwValue = (uint)(nParam >> 32);
            wID = (ushort)nParam;
            wHigh = (ushort)((uint)nParam >> 16);
            RefMagicOptFunc? found = refData.MagicOpt.FindMagicOption(wID, out _);
            if (found != null && found.Code == dwCode)
            {
                desc = found;
                return i;
            }
        }
        wID = 0;
        wHigh = 0;
        dwValue = 0;
        return -1;
    }

    /// <summary>CGItemEquip::GetVariance (sub_495D10): the 5 bits <paramref name="nIndex"/> of the record's Variance / 31 (index 12 and above asserts).</summary>
    public float GetVariance(int nIndex)
    {
        if ((uint)nIndex >= 12)
            Diagnostics.AssertFail("CGItemEquip::GetVariance");
        long nVariance = Record.Variance;
        return (float)((ushort)((nVariance >> (5 * nIndex)) & 0x1F) / 31.0);
    }

    /// <summary>CGItemEquip::CalcStat: L + (U - L) * the variance + Inc * the plus (L above U asserts).</summary>
    private float CalcStat(RefObjItemRange range, float fInc, float fOptLevel, int nVariance)
    {
        float fPlus = fInc * fOptLevel;
        if (range.L > range.U)
            Diagnostics.AssertFail("CGItemEquip::CalcStat L > U");
        float fRoll = (range.U - range.L) * GetVariance(nVariance) + fPlus;
        return range.L + fRoll;
    }

    /// <summary>
    /// CGItemEquip::CalcBaseStats (sub_495D60): armour, weapon, shield or accessory stats (the
    /// durability truncated); an avatar item or devil spirit has none, any other item asserts.
    /// The minimum and maximum of a weapon's pair grow by the increment of the maximum.
    /// </summary>
    private void CalcBaseStats(ReferenceData refData, EquipStats s, byte byExtra)
    {
        RefObjItem? r = RefItem;
        if (r == null)
            return;
        float fOpt = GetOptLevel(refData, true, byExtra);
        if (IsArmor)
        {
            s.MaxDurability = (int)(long)CalcStat(r.Dur, r.Dur.Inc, fOpt, 0);
            s.PDStr = CalcStat(r.PDStr, r.PDStr.Inc, fOpt, 1);
            s.MDInt = CalcStat(r.MDInt, r.MDInt.Inc, fOpt, 2);
            s.PD = CalcStat(r.PD, r.PD.Inc, fOpt, 3);
            s.MD = CalcStat(r.MD, r.MD.Inc, fOpt, 4);
            s.ER = CalcStat(r.ER, r.ER.Inc, fOpt, 5);
        }
        else if (IsWeapon)
        {
            s.MaxDurability = (int)(long)CalcStat(r.Dur, r.Dur.Inc, fOpt, 0);
            s.PAStrMin = CalcStat(r.PAStrMin, r.PAStrMax.Inc, fOpt, 1);
            s.PAStrMax = CalcStat(r.PAStrMax, r.PAStrMax.Inc, fOpt, 1);
            s.MAIntMin = CalcStat(r.MAIntMin, r.MAIntMax.Inc, fOpt, 2);
            s.MAIntMax = CalcStat(r.MAIntMax, r.MAIntMax.Inc, fOpt, 2);
            s.HR = CalcStat(r.HR, r.HR.Inc, fOpt, 3);
            s.PAttackMin = CalcStat(r.PAttackMin, r.PAttackMax.Inc, fOpt, 4);
            s.PAttackMax = CalcStat(r.PAttackMax, r.PAttackMax.Inc, fOpt, 4);
            s.MAttackMin = CalcStat(r.MAttackMin, r.MAttackMax.Inc, fOpt, 5);
            s.MAttackMax = CalcStat(r.MAttackMax, r.MAttackMax.Inc, fOpt, 5);
            s.CHR = CalcStat(r.CHR, r.CHR.Inc, fOpt, 6);
        }
        else if (IsShield)
        {
            s.MaxDurability = (int)(long)CalcStat(r.Dur, r.Dur.Inc, fOpt, 0);
            s.PDStr = CalcStat(r.PDStr, r.PDStr.Inc, fOpt, 1);
            s.MDInt = CalcStat(r.MDInt, r.MDInt.Inc, fOpt, 2);
            s.BR = CalcStat(r.BR, r.BR.Inc, fOpt, 3);
            s.PD = CalcStat(r.PD, r.PD.Inc, fOpt, 4);
            s.MD = CalcStat(r.MD, r.MD.Inc, fOpt, 5);
        }
        else if (IsAccessory)
        {
            s.PAR = CalcStat(r.PAR, r.PAR.Inc, fOpt, 0);
            s.MAR = CalcStat(r.MAR, r.MAR.Inc, fOpt, 1);
        }
        else if (!IsAvatarItem && !IsDevilSpirit)
        {
            Diagnostics.AssertFail("CGItemEquip::CalcBaseStats: unknown equipment");
        }
    }

    /// <summary>
    /// CGItemEquip::ApplyMagParams (sub_496A70): 'er' / 'hr' raise ER / HR by n%; 'duru' and
    /// 'nrep' (the descriptor's value) add to, 'dura' takes from the durability percentage, which
    /// then scales the maximum durability (at least 1).
    /// </summary>
    private void ApplyMagParams(ReferenceData refData, EquipStats s)
    {
        int nDurPercent = 0;
        byte byNum = GetMagParamNum();
        for (int i = 0; i < byNum; ++i)
        {
            RefMagicOptFunc? desc = GetMagParamDesc(refData, i, out _, out uint dwValue, out _);
            if (desc == null)
                continue;
            int nValue = unchecked((int)dwValue);
            switch (desc.Code)
            {
                case MagParamCode.Duru:
                    nDurPercent += nValue;
                    break;
                case MagParamCode.NRep:
                    nDurPercent += unchecked((int)desc.Dword10);
                    break;
                case MagParamCode.ER:
                    s.ER = (float)(dwValue / 100.0 * s.ER + s.ER);
                    break;
                case MagParamCode.HR:
                    s.HR = (float)(dwValue / 100.0 * s.HR + s.HR);
                    break;
                case MagParamCode.Dura:
                    nDurPercent -= nValue;
                    break;
            }
        }

        if (nDurPercent != 0)
        {
            uint dwMax = (uint)s.MaxDurability;
            int nAdd = (int)(long)(nDurPercent / 100.0 * dwMax);
            s.MaxDurability = nAdd + (int)dwMax;
            if ((uint)s.MaxDurability < 1)
                s.MaxDurability = 1;
        }
    }
}
