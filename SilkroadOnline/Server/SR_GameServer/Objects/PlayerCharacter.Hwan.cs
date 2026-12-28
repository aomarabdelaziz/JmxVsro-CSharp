using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.GameServer.Objects;

// The Hwan (berserk) gauge of a player (GObjPC.cpp: CGObjPC::AddHwanCount).
public sealed partial class PlayerCharacter
{
    /// <summary>HWAN_COUNT_MAX: the full berserk gauge (RemainHwanCount).</summary>
    public const byte HwanCountMax = 5;

    /// <summary>
    /// CGObjPC::AddHwanCount (GObjPC.cpp:5098): nothing for 0, nor a gain in body mode 1 (the
    /// berserk mode); the count is clamped to 0 .. <see cref="HwanCountMax"/>, and a change goes
    /// to the record and the client (stat update 4 with <paramref name="nArg"/>).
    /// </summary>
    public void AddHwanCount(int nValue, int nArg)
    {
        if (nValue == 0)
            return;
        if (nValue > 0 && BodyMode == 1)
            return;
        int nOld = Record.RemainHwanCount;
        int nCount = nOld + nValue;
        if (nCount < 0)
            nCount = 0;
        else if (nCount >= HwanCountMax)
            nCount = HwanCountMax;
        if (nCount == nOld)
            return;
        Record.RemainHwanCount = (byte)nCount;
        SendStatUpdate(4, unchecked((uint)nArg));
    }
}

// The bonuses of the Hwan level in the berserk body mode (GObjChar.cpp: ApplyHwanBonus 1106,
// RemoveHwanBonus 1124, the hwan part of SetBodyMode 1141).
public sealed partial class PlayerCharacter
{
    /// <summary>HWAN_BONUS_DAMAGE ('DABR'): the parameters 174 .. 177 decreased by the value.</summary>
    public const uint HwanBonusDamage = 0x44414252;
    /// <summary>HWAN_BONUS_SPEED ('SPDU'): the speed parameters 23 / 24.</summary>
    public const uint HwanBonusSpeed = 0x53504455;

    // The parameter key of the Hwan bonuses (3).
    private const uint HwanBonusKey = 3;

    // g_pGameReferenceData of the Hwan bonuses and the item magic parameters: the reference data of
    // the load (null before it).
    private ServerCommon.Reference.ReferenceData? _refData;

    /// <summary>
    /// The Hwan bonuses of the record's level (CReferenceData::GetHwanBonus; m_byHwanLevel follows
    /// the record) into body mode 1.
    /// </summary>
    private void ApplyHwanBonuses()
    {
        if (_refData?.GetHwanBonus(Record.HwanLevel) is not { } bonuses)
            return;
        foreach ((uint dwKind, byte byValue) in bonuses)
            ApplyHwanBonus(dwKind, byValue);
    }

    /// <summary>The Hwan bonuses of the record's level out of body mode 1.</summary>
    private void RemoveHwanBonuses()
    {
        if (_refData?.GetHwanBonus(Record.HwanLevel) is not { } bonuses)
            return;
        foreach ((uint dwKind, _) in bonuses)
            RemoveHwanBonus(dwKind);
    }

    /// <summary>
    /// CGObjChar::ApplyHwanBonus (GObjChar.cpp:1106): the damage kind sets -value on the
    /// parameters 174 .. 177 (multiply, key 3), the speed kind the value on 23 / 24 (percent, key
    /// 0); then the speed is updated.
    /// </summary>
    private void ApplyHwanBonus(uint dwKind, float fValue)
    {
        if (dwKind == HwanBonusDamage)
        {
            for (ushort wID = 174; wID <= 177; ++wID)
                Params.Set(wID, ParamCategory.Multiply, HwanBonusKey, -fValue);
        }
        else if (dwKind == HwanBonusSpeed)
        {
            Params.Set(23, ParamCategory.Percent, 0, fValue);
            Params.Set(24, ParamCategory.Percent, 0, fValue);
        }
        UpdateSpeed();
    }

    /// <summary>
    /// CGObjChar::RemoveHwanBonus (GObjChar.cpp:1124): the damage parameters lose key 3; the speed
    /// ones go back to 100 (percent, key 0) and the speed is updated.
    /// </summary>
    private void RemoveHwanBonus(uint dwKind)
    {
        if (dwKind == HwanBonusDamage)
        {
            for (ushort wID = 174; wID <= 177; ++wID)
                Params.Remove(wID, HwanBonusKey);
        }
        else if (dwKind == HwanBonusSpeed)
        {
            Params.Set(23, ParamCategory.Percent, 0, 100.0f);
            Params.Set(24, ParamCategory.Percent, 0, 100.0f);
            UpdateSpeed();
        }
    }
}
