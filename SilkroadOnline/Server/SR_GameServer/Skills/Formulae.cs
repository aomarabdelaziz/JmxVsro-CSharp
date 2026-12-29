using System.Globalization;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Skills;

/// <summary>The attack flags of a skill's 'att' block (SKILL_ATTACK_*, GObjExtern.h).</summary>
public static class SkillAttackFlags
{
    /// <summary>Parameters 0x80 / 0x82 raise the damage.</summary>
    public const uint RateA = 0x01;
    /// <summary>Parameters 0x81 / 0x83 raise the damage.</summary>
    public const uint RateB = 0x02;
    /// <summary>A physical attack.</summary>
    public const uint Physical = 0x04;
    /// <summary>A magical attack.</summary>
    public const uint Magical = 0x08;
}

/// <summary>The damage flags of the damage formulas (their byFlags).</summary>
public static class DamageFlags
{
    /// <summary>A double critical (physical only).</summary>
    public const byte DoubleCritical = 0x02;
    /// <summary>A critical: x (parameter 0xBD + 2).</summary>
    public const byte Critical = 0x04;
    /// <summary>Adds the skill's 0x524 parameter value (physical only).</summary>
    public const byte AddPower = 0x08;
    /// <summary>The defence is ignored.</summary>
    public const byte IgnoreDefence = 0x20;
}

/// <summary>FORMULA_DEFENCE: the fixed defence of an object (the attack flags it takes, the defence, the rate).</summary>
public readonly record struct FormulaDefence(uint Flags, uint Defence, uint DefenceRate);

/// <summary>FORMULA_FIXED_DAMAGE: the fixed damage of an attack without a skill.</summary>
public readonly record struct FormulaFixedDamage(uint Physical, uint Magical);

/// <summary>
/// CFormulae (Formulae.cpp, the object 0xCC3F8C): the combat and experience formulas. Damage
/// results are 0 .. 16777215, attack points 0 .. 999999; the float and double steps are the
/// original's. A member of the game rather than the original's singleton.
/// </summary>
/// <remarks>
/// <para>The skill's parameter blocks (RefSkill::ParamValueAt) are <see cref="SkillParams"/>; the
/// attacker's active parameter values (CGCharSkillBlock::FindParam) are
/// <see cref="CharacterObject.TryGetSkillParamValue"/>, empty until the buffs and passives are
/// ported.</para>
/// <para>The "ResultDamage is under PhyAttackPoint's 5%" message of ShowFormulaDetail goes to
/// OutputChatMsg (slot 87), a nullsub for every character: nothing is sent. Where the original dereferences a missing parameter block (the target skill's 'att' in the
/// resistance, 0x400 in CalcAbsorb, a missing level row in CalcSkillExp) the port reads 0.</para>
/// </remarks>
public sealed class Formulae(ReferenceData refData)
{
    private const string SourceFile = @"D:\WORK2005\Source\SilkroadOnline\Server\SR_GameServer\Formulae.cpp";

    // The physical power parameters, the first the skill has (CalcPhyAttackPower).
    private static readonly int[] s_phyPowerParams = [0x51C, 0x510, 0x4D4, 0x4D8, 0x4DC];
    // The magical power parameters, all of them (CalcMagAttackPower).
    private static readonly int[] s_magPowerParams = [0x4EC, 0x4F0, 0x4F4, 0x4F8, 0x528, 0x530, 0x540, 0x560];

    // --- helpers ------------------------------------------------------------------------------

    // The attacker's active value of the parameter whose ID the skill's place holds; null without either.
    private static uint? FindSkillParam(CharacterObject chr, SkillData skill, int nSlot)
    {
        if (!skill.Params.Has(nSlot))
            return null;
        return chr.TryGetSkillParamValue(skill.Params.GetU(nSlot), out uint dwValue) ? dwValue : null;
    }

    // value x (1 + parameter / 100) for the parameter the skill's place points to.
    private static float ApplySkillParamRate(float fValue, CharacterObject chr, SkillData skill, int nSlot)
    {
        if (FindSkillParam(chr, skill, nSlot) is { } dwValue)
            fValue = (float)((dwValue / 100.0 + 1.0) * fValue);
        return fValue;
    }

    // rand() / 32767 as the binary stores it.
    private static float RandomRate() => (float)(Rand() / 32767.0);

    private static int Rand() => Random.Shared.Next(0x8000);

    // The end of every damage formula: 0 .. 16777215, truncated.
    private static int ClampDamage(float fDamage)
    {
        if (fDamage < 0.0)
            fDamage = 0f;
        else if (!(fDamage < 16777215.0))
            fDamage = 16777215f;
        return (int)fDamage;
    }

    private static float ClampAttackPoint(float fPoint)
    {
        if (fPoint < 0.0)
            return 0f;
        if (!(fPoint < 999999.0))
            return 999999f;
        return fPoint;
    }

    // The minimum damage of the float formulas (40E450, 40F1B0): 1 .. 10 % of the power.
    private static float LowDamageFloat(float fPower)
    {
        float fMax = (float)(fPower * 10.0 / 100.0);
        if (!(0.0 < fMax))
            fMax = 1f;
        float fRate = RandomRate();
        return (float)((fMax - 1.0) * fRate + 1.0);
    }

    // The minimum damage of the integer formulas (40E830, 40EBE0, 40F3D0).
    private static float LowDamageInt(float fPower)
    {
        int nMax = (int)(fPower * 10.0 / 100.0);
        if (nMax <= 0)
            nMax = 1;
        float fRate = RandomRate();
        return (float)(fRate * (double)(nMax - 1) + 1.0);
    }

    // The smallest of three random values 0 .. 100.
    private static float RandomSpread()
    {
        float fSpread = 100f;
        for (int i = 0; i < 3; ++i)
        {
            float fRandom = (float)(RandomRate() * 100.0 + 0.0);
            if (fRandom < fSpread)
                fSpread = fRandom;
        }
        return fSpread;
    }

    // The attack rate moved down or up by the spread.
    private static float SpreadRate(float fRate, float fSpread) =>
        Rand() % 2 + 1 == 1 ? (float)(fRate - fSpread) : (float)(fSpread + fRate);

    private static float ClampPercent(float fRate)
    {
        if (fRate < 0.0)
            fRate = 0f;
        else if (!(fRate < 100.0))
            fRate = 100f;
        return fRate;
    }

    // The parameter of the character as a multiplier (0 leaves the value).
    private static float ApplyParamFactor(float fValue, CharacterObject chr, ushort wParam)
    {
        float fFactor = chr.GetParam(wParam);
        if (fFactor != 0.0)
            fValue = (float)(fFactor * fValue);
        return fValue;
    }

    private static float ApplyCritical(float fValue, CharacterObject attacker, byte byFlags, bool bDouble)
    {
        float fCritical = 1f;
        if ((byFlags & DamageFlags.Critical) != 0)
            fCritical = (float)(attacker.GetParam(0xBD) + 2.0);
        if (bDouble && (byFlags & DamageFlags.DoubleCritical) != 0)
            fCritical = fCritical + fCritical;
        return fCritical * fValue;
    }

    // CLAMP(fValue, 0, fMax) of the experience formulas, with the macro's log.
    private static float ClampToMaxHP(float fValue, float fMax, int nLine)
    {
        if (0.0 > fMax)
        {
            NetEngineLogClamp(0.0, fMax, nLine);
            fValue = 0f;
        }
        else if (0.0 > fValue)
        {
            return 0f;
        }
        if (!(fValue < fMax))
            fValue = fMax;
        return fValue;
    }

    private static void NetEngineLogClamp(double dMin, double dMax, int nLine) =>
        JmxVsro.BSNet.NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
            $"CLAMP() ==> min({dMin:F3}) exceeded max({dMax:F3}) value), File: {SourceFile}, Line: {nLine}"));

    private static float ClampDamageShare(float fShare)
    {
        if (fShare < 0.000001f)
            fShare = 0.000001f;
        else if (!(1.0 > fShare))
            fShare = 1f;
        return fShare;
    }

    // The cost of one level: floor((grade / 10 + 1) x base + 0.5).
    private static int LevelCost(int nGrade, double dBase) => (int)Math.Floor((nGrade / 10.0 + 1.0) * dBase + 0.5);

    // The grade of a skill level: the mastery level of its first required mastery.
    private static int GetSkillGrade(RefSkill skill) =>
        skill.ReqCommonMastery1 != 0 ? skill.ReqCommonMasteryLevel1 : skill.ReqCommonMastery2 != 0 ? skill.ReqCommonMasteryLevel2 : 0;

    // The 'att' block of the skill: flags, percent, min, max.
    private static uint AttFlags(SkillData skill) => skill.Params.GetU(SkillSlot.Att, 0);

    private static bool IsMob(CharacterObject chr) => chr is MonsterObject;

    // CGObjChar::GetMobRarity: the monster's class (the low nibble of its kind).
    private static byte MobRarity(CharacterObject chr) => chr is MonsterObject mob ? mob.Class : (byte)0;

    // --- attack points --------------------------------------------------------------------------

    /// <summary>sub_40DA20: a monster's attack rate (type 0: 1, type 1: 1.2, another asserts; x1.5 for class 6).</summary>
    public float GetMobAttackRate(MonsterObject mob)
    {
        float fRate = 1f;
        switch (mob.Type)
        {
            case 0:
                break;
            case 1:
                fRate = 1.2f;
                break;
            default:
                Diagnostics.AssertFail("CFormulae::GetMobAttackRate: type " + mob.Type);
                break;
        }
        if (mob.Class == 6)
            fRate = (float)(fRate * 1.5);
        return fRate;
    }

    /// <summary>sub_40DB50: the minimum (parameter 13) or maximum (14) physical attack point plus the skill's range.</summary>
    public float GetPhyAttackPoint(CharacterObject chr, bool bMax, SkillData skill)
    {
        float fPoint = chr.GetParam((ushort)((bMax ? 1 : 0) + 13));
        if (skill.Params.Has(SkillSlot.Att) && (AttFlags(skill) & SkillAttackFlags.Physical) != 0)
            fPoint = (float)(skill.Params.GetU(SkillSlot.Att, bMax ? 3 : 2) + (double)fPoint);
        if (chr is MonsterObject mob)
            fPoint = GetMobAttackRate(mob) * fPoint;
        return ClampAttackPoint(fPoint);
    }

    /// <summary>
    /// sub_40DC10: the magical attack point (parameters 15 / 16) plus the skill's range; without a
    /// magical attack block the point is 0 (the physical one keeps the parameter).
    /// </summary>
    public float GetMagAttackPoint(CharacterObject chr, bool bMax, SkillData skill)
    {
        float fParam = chr.GetParam((ushort)((bMax ? 1 : 0) + 15));
        float fPoint = 0f;
        if (skill.Params.Has(SkillSlot.Att) && (AttFlags(skill) & SkillAttackFlags.Magical) != 0)
            fPoint = (float)(skill.Params.GetU(SkillSlot.Att, bMax ? 3 : 2) + (double)fParam + 0.0);
        if (chr is MonsterObject mob)
            fPoint = GetMobAttackRate(mob) * fPoint;
        return ClampAttackPoint(fPoint);
    }

    /// <summary>
    /// sub_40DCE0: the physical attack power: a place between the attack points (with the bonus) by the
    /// spread attack rate plus the skill's 0x520 (else 0x4E0) value; then the first power parameter the
    /// skill has.
    /// </summary>
    public float CalcPhyAttackPower(SkillData skill, CharacterObject attacker, CharacterObject target, byte byBonus)
    {
        float fMin = GetPhyAttackPoint(attacker, false, skill);
        double dBonus = byBonus / 100.0 + 1.0;
        fMin = (float)(dBonus * fMin);
        float fMax = (float)(GetPhyAttackPoint(attacker, true, skill) * dBonus);
        if (!(fMin <= fMax))
            Diagnostics.AssertFail("CFormulae::CalcPhyAttackPower: min > max");

        float fRate = GetAttackRate(target, attacker);
        float fSpread = RandomSpread();
        fRate = SpreadRate(fRate, fSpread);

        uint? dwValue = null;
        if (skill.Params.Has(0x520))
            dwValue = FindSkillParam(attacker, skill, 0x520);
        else if (skill.Params.Has(0x4E0))
            dwValue = FindSkillParam(attacker, skill, 0x4E0);
        if (dwValue is { } value)
            fRate = (float)(value + (double)fRate);
        fRate = ClampPercent(fRate);

        float fPower = (float)(fMin + (fMax - fMin) * fRate / 100.0);
        foreach (int nSlot in s_phyPowerParams)
        {
            if (skill.Params.Has(nSlot))
                return ApplySkillParamRate(fPower, attacker, skill, nSlot);
        }
        return fPower;
    }

    /// <summary>
    /// sub_40DFF0: the magical attack power: as the physical one with both rate parameters (0x520 and
    /// 0x4E0) and every power parameter.
    /// </summary>
    public float CalcMagAttackPower(SkillData skill, CharacterObject attacker, CharacterObject target, byte byBonus)
    {
        float fMin = GetMagAttackPoint(attacker, false, skill);
        double dBonus = byBonus / 100.0 + 1.0;
        fMin = (float)(dBonus * fMin);
        float fMax = (float)(GetMagAttackPoint(attacker, true, skill) * dBonus);
        if (!(fMin <= fMax))
            Diagnostics.AssertFail("CFormulae::CalcMagAttackPower: min > max");

        float fRate = GetAttackRate(target, attacker);
        float fSpread = RandomSpread();
        fRate = SpreadRate(fRate, fSpread);

        if (FindSkillParam(attacker, skill, 0x520) is { } dwRate1)
            fRate = (float)(dwRate1 + (double)fRate);
        if (FindSkillParam(attacker, skill, 0x4E0) is { } dwRate2)
            fRate = (float)(dwRate2 + (double)fRate);
        fRate = ClampPercent(fRate);

        float fPower = (float)(fMin + (fMax - fMin) * fRate / 100.0);
        foreach (int nSlot in s_magPowerParams)
            fPower = ApplySkillParamRate(fPower, attacker, skill, nSlot);
        return fPower;
    }

    // --- damage ---------------------------------------------------------------------------------

    /// <summary>
    /// sub_40E450: the physical damage of the skill against a character: the power (plus 0x524 with
    /// <see cref="DamageFlags.AddPower"/>) over the defence rate (parameter 7) less the defence (5), the
    /// skill's percent, the rate parameter 0x80 / 0x81, the unique bonus (0x103), the resistance of
    /// <paramref name="targetSkill"/>'s flags, the critical (double allowed), the level advantage, the
    /// strength rate, at least 1 .. 10 % of the power below 5 %, the factors 0xB2 / 0xB4. 0 unless both
    /// are alive and the skill attacks physically.
    /// </summary>
    public int CalcPhyDamage(SkillData skill, CharacterObject target, byte byFlags, CharacterObject attacker, byte byBonus, SkillData targetSkill)
    {
        if (!skill.Params.Has(SkillSlot.Att) || attacker.LifeState != 1 || target.LifeState != 1
            || (AttFlags(skill) & SkillAttackFlags.Physical) == 0)
            return 0;

        float fPower = CalcPhyAttackPower(skill, attacker, target, byBonus);
        if (skill.Params.Has(0x524) && (byFlags & DamageFlags.AddPower) != 0 && FindSkillParam(attacker, skill, 0x524) is { } dwAdd)
            fPower = (float)(dwAdd + (double)fPower);

        float fDamage;
        if ((byFlags & DamageFlags.IgnoreDefence) != 0)
        {
            fDamage = fPower;
        }
        else
        {
            float fDefence = target.GetParam(5);
            float fDefenceRate = (float)(target.GetParam(7) / 100.0);
            fDamage = (float)(fPower / (fDefenceRate + 1.0) - fDefence);
        }
        if (fDamage < 0.0)
            fDamage = 0f;

        float fParamRate = 0f;
        fDamage = (float)(skill.Params.GetU(SkillSlot.Att, 1) * (double)fDamage / 100.0);
        uint dwFlags = AttFlags(skill);
        if ((dwFlags & SkillAttackFlags.RateA) != 0)
            fParamRate = attacker.GetParam(0x80);
        else if ((dwFlags & SkillAttackFlags.RateB) != 0)
            fParamRate = attacker.GetParam(0x81);

        float fUnique = 0f;
        if (IsMob(target) && MobRarity(target) == 3)
            fUnique = (float)(attacker.GetParam(0x103) / 100.0 * fDamage);

        float fResist = GetResistRate(dwFlags, AttFlags(targetSkill), target);
        fDamage = (float)((fParamRate / 100.0 + 1.0) * fDamage);
        fDamage = fDamage + fUnique;
        if (fResist != 0.0)
            fDamage = fResist * fDamage;

        fDamage = ApplyCritical(fDamage, attacker, byFlags, true);

        if (attacker.Level > target.Level)
            fDamage = (float)((GetLevelAdvantage(attacker, target) + 1.0) * fDamage);

        fDamage = GetStrRate(attacker) * fDamage;

        if (fPower * (double)0.05f > fDamage)
            fDamage = LowDamageFloat(fPower);

        fDamage = ApplyParamFactor(fDamage, attacker, 0xB2);
        fDamage = ApplyParamFactor(fDamage, target, 0xB4);
        return ClampDamage(fDamage);
    }

    /// <summary>
    /// sub_40E830: the magical damage (defence 6 / rate 8, rate parameters 0x82 / 0x83, a single
    /// critical, the intelligence rate, the integer minimum, the factors 0xB3 / 0xB5).
    /// </summary>
    public int CalcMagDamage(SkillData skill, CharacterObject target, byte byFlags, CharacterObject attacker, byte byBonus, SkillData targetSkill)
    {
        if (!skill.Params.Has(SkillSlot.Att) || attacker.LifeState != 1 || target.LifeState != 1
            || (AttFlags(skill) & SkillAttackFlags.Magical) == 0)
            return 0;

        float fPower = CalcMagAttackPower(skill, attacker, target, byBonus);

        float fDamage;
        if ((byFlags & DamageFlags.IgnoreDefence) != 0)
        {
            fDamage = fPower;
        }
        else
        {
            float fDefence = target.GetParam(6);
            float fDefenceRate = (float)(target.GetParam(8) / 100.0);
            fDamage = (float)(fPower / (fDefenceRate + 1.0) - fDefence);
        }
        if (fDamage < 0.0)
            fDamage = 0f;

        float fParamRate = 0f;
        fDamage = (float)(skill.Params.GetU(SkillSlot.Att, 1) * (double)fDamage / 100.0);
        uint dwFlags = AttFlags(skill);
        if ((dwFlags & SkillAttackFlags.RateA) != 0)
            fParamRate = attacker.GetParam(0x82);
        else if ((dwFlags & SkillAttackFlags.RateB) != 0)
            fParamRate = attacker.GetParam(0x83);

        float fUnique = 0f;
        if (IsMob(target) && MobRarity(target) == 3)
            fUnique = (float)(attacker.GetParam(0x103) / 100.0 * fDamage);

        float fResist = GetResistRate(dwFlags, AttFlags(targetSkill), target);
        fDamage = (float)((fParamRate / 100.0 + 1.0) * fDamage);
        fDamage = fDamage + fUnique;
        if (fResist != 0.0)
            fDamage = fResist * fDamage;

        fDamage = ApplyCritical(fDamage, attacker, byFlags, false);

        if (attacker.Level > target.Level)
            fDamage = (float)((GetLevelAdvantage(attacker, target) + 1.0) * fDamage);

        fDamage = GetIntRate(attacker) * fDamage;

        if (fPower * (double)0.05f > fDamage)
            fDamage = LowDamageInt(fPower);

        fDamage = ApplyParamFactor(fDamage, attacker, 0xB3);
        fDamage = ApplyParamFactor(fDamage, target, 0xB5);
        return ClampDamage(fDamage);
    }

    /// <summary>
    /// sub_40EBE0: the physical damage against an object with a fixed defence (no resistance, unique
    /// bonus or level advantage; the critical after the minimum). 0 unless the defence takes physical attacks.
    /// </summary>
    public int CalcPhyDamageToObject(SkillData skill, CharacterObject attacker, CharacterObject target, uint dwFlags, byte byBonus, FormulaDefence defence)
    {
        byte byFlags = (byte)dwFlags;
        if (!skill.Params.Has(SkillSlot.Att) || attacker.LifeState != 1 || target.LifeState != 1
            || (AttFlags(skill) & SkillAttackFlags.Physical) == 0 || (defence.Flags & SkillAttackFlags.Physical) == 0)
            return 0;

        float fPower = CalcPhyAttackPower(skill, attacker, target, byBonus);
        if (skill.Params.Has(0x524) && (byFlags & DamageFlags.AddPower) != 0 && FindSkillParam(attacker, skill, 0x524) is { } dwAdd)
            fPower = (float)(dwAdd + (double)fPower);

        float fDamage;
        if ((byFlags & DamageFlags.IgnoreDefence) != 0)
        {
            fDamage = fPower;
        }
        else
        {
            float fDefenceRate = (float)(defence.DefenceRate / 100.0);
            fDamage = (float)(fPower / (fDefenceRate + 1.0) - defence.Defence);
        }
        if (fDamage < 0.0)
            fDamage = 0f;

        float fParamRate = 0f;
        fDamage = (float)(skill.Params.GetU(SkillSlot.Att, 1) * (double)fDamage / 100.0);
        uint dwAtt = AttFlags(skill);
        if ((dwAtt & SkillAttackFlags.RateA) != 0)
            fParamRate = attacker.GetParam(0x80);
        else if ((dwAtt & SkillAttackFlags.RateB) != 0)
            fParamRate = attacker.GetParam(0x81);
        fDamage = (float)((fParamRate / 100.0 + 1.0) * fDamage);

        fDamage = GetStrRate(attacker) * fDamage;

        if (fPower * (double)0.05f > fDamage)
            fDamage = LowDamageInt(fPower);

        fDamage = ApplyCritical(fDamage, attacker, byFlags, false);
        fDamage = ApplyParamFactor(fDamage, attacker, 0xB2);
        fDamage = ApplyParamFactor(fDamage, target, 0xB4);
        return ClampDamage(fDamage);
    }

    /// <summary>sub_40EEF0: the magical damage against an object with a fixed defence (the minimum an integer 1 .. 10 % of the power).</summary>
    public int CalcMagDamageToObject(SkillData skill, CharacterObject attacker, CharacterObject target, uint dwFlags, byte byBonus, FormulaDefence defence)
    {
        byte byFlags = (byte)dwFlags;
        if (!skill.Params.Has(SkillSlot.Att) || attacker.LifeState != 1 || target.LifeState != 1
            || (AttFlags(skill) & SkillAttackFlags.Magical) == 0 || (defence.Flags & SkillAttackFlags.Magical) == 0)
            return 0;

        float fPower = CalcMagAttackPower(skill, attacker, target, byBonus);

        float fDamage;
        if ((byFlags & DamageFlags.IgnoreDefence) != 0)
        {
            fDamage = fPower;
        }
        else
        {
            float fDefenceRate = (float)(defence.DefenceRate / 100.0);
            fDamage = (float)(fPower / (fDefenceRate + 1.0) - defence.Defence);
        }
        if (fDamage < 0.0)
            fDamage = 0f;

        float fParamRate = 0f;
        fDamage = (float)(skill.Params.GetU(SkillSlot.Att, 1) * (double)fDamage / 100.0);
        uint dwAtt = AttFlags(skill);
        if ((dwAtt & SkillAttackFlags.RateA) != 0)
            fParamRate = attacker.GetParam(0x82);
        else if ((dwAtt & SkillAttackFlags.RateB) != 0)
            fParamRate = attacker.GetParam(0x83);
        fDamage = (float)((fParamRate / 100.0 + 1.0) * fDamage);

        fDamage = GetIntRate(attacker) * fDamage;

        if (fPower * (double)0.05f > fDamage)
        {
            int nMax = (int)(fPower * 10.0 / 100.0);
            if (nMax <= 0)
                nMax = 1;
            fDamage = Rand() % nMax + 1;
        }

        fDamage = ApplyCritical(fDamage, attacker, byFlags, false);
        fDamage = ApplyParamFactor(fDamage, attacker, 0xB3);
        fDamage = ApplyParamFactor(fDamage, target, 0xB5);
        return ClampDamage(fDamage);
    }

    /// <summary>sub_40F1B0: a fixed physical damage (no skill): the bonus, the defence, the resistance, the minimum, the factor 0xB4.</summary>
    public int CalcPhyFixedDamage(CharacterObject target, CharacterObject attacker, FormulaFixedDamage damage, byte byBonus)
    {
        if (damage.Physical == 0 || attacker.LifeState != 1 || target.LifeState != 1)
            return 0;

        float fPower = (float)((byBonus / 100.0 + 1.0) * damage.Physical);
        float fDefence = target.GetParam(5);
        double dPower = fPower;
        float fDefenceRate = (float)(target.GetParam(7) / 100.0);
        float fDamage = (float)(dPower / (fDefenceRate + 1.0) - fDefence);
        if (0.0 > fDamage)
            fDamage = 0f;

        float fResist = GetResistRate(SkillAttackFlags.Physical | SkillAttackFlags.RateA, SkillAttackFlags.Physical | SkillAttackFlags.RateA, target);
        if (fResist != 0.0)
            fDamage = fResist * fDamage;

        // The original computes the target's strength rate here and does not use it.
        if (fPower * (double)0.05f > fDamage)
            fDamage = LowDamageFloat(fPower);

        fDamage = ApplyParamFactor(fDamage, target, 0xB4);
        return ClampDamage(fDamage);
    }

    /// <summary>sub_40F3D0: a fixed magical damage (defence 6 / 8, the integer minimum, the factor 0xB5).</summary>
    public int CalcMagFixedDamage(CharacterObject target, CharacterObject attacker, FormulaFixedDamage damage, byte byBonus)
    {
        if (damage.Magical == 0 || attacker.LifeState != 1 || target.LifeState != 1)
            return 0;

        float fPower = (float)((byBonus / 100.0 + 1.0) * damage.Magical);
        float fDefence = target.GetParam(6);
        double dPower = fPower;
        float fDefenceRate = (float)(target.GetParam(8) / 100.0);
        float fDamage = (float)(dPower / (fDefenceRate + 1.0) - fDefence);
        if (0.0 > fDamage)
            fDamage = 0f;

        float fResist = GetResistRate(SkillAttackFlags.Magical | SkillAttackFlags.RateA, SkillAttackFlags.Magical | SkillAttackFlags.RateA, target);
        if (fResist != 0.0)
            fDamage = fResist * fDamage;

        if (fPower * (double)0.05f > fDamage)
            fDamage = LowDamageInt(fPower);

        fDamage = ApplyParamFactor(fDamage, target, 0xB5);
        return ClampDamage(fDamage);
    }

    // --- other skill values ---------------------------------------------------------------------

    /// <summary>
    /// sub_40F5F0: <paramref name="nBase"/> plus the attacker's value of the parameter, lowered by 2.5 %
    /// per level the target is above the attacker (at least 10 %; the CLAMP of line 1078).
    /// </summary>
    public int CalcLevelReducedValue(uint? dwParamID, CharacterObject target, int nBase, CharacterObject attacker)
    {
        int nValue = nBase;
        if (dwParamID is { } dwID && attacker.TryGetSkillParamValue(dwID, out uint dwValue))
            nValue = unchecked(nValue + (int)dwValue);

        int nDiff = target.Level - attacker.Level;
        if (nDiff <= 0)
            return nValue;

        float fValue = nValue;
        int nResult = (int)((1.0 - nDiff * 2.5 / 100.0) * fValue);
        int nMin = 10 * nValue / 100;
        if (nMin > nValue)
        {
            NetEngineLogClamp(fValue * 10.0 / 100.0, fValue, 1078);
            nResult = nMin;
        }
        if (nResult < nMin)
            return nMin;
        return nResult < nValue ? nResult : nValue;
    }

    /// <summary>sub_40F6F0: the percent of the maximum HP.</summary>
    public int GetMaxHPPercent(CharacterObject chr, uint dwPercent) => (int)(chr.MaxHP * (dwPercent / 100.0));

    /// <summary>
    /// sub_40F750: the HP the attacker takes from the target (the skill's 0x400 value, the 0x534
    /// parameter, the 0x404 percent of the weapon's magical attack; lowered by the level gap, at least
    /// 10 %; all of the target's HP when either is above it, else the percent of it) and gets back
    /// (Recover, flags 0x40).
    /// </summary>
    public int CalcAbsorb(SkillData skill, CharacterObject target, CharacterObject attacker, byte byPercent)
    {
        int nValue = skill.Params.Get(0x400);
        if (FindSkillParam(attacker, skill, 0x534) is { } dwAdd)
            nValue = unchecked(nValue + (int)dwAdd);
        if (skill.Params.Has(0x404))
            nValue += CalcWeaponMagValue(attacker, skill.Params.GetU(0x404));

        int nDiff = target.Level - attacker.Level;
        int nReduced = nValue;
        if (nDiff > 0)
            nReduced = (int)((1.0 - nDiff * 2.5 / 100.0) * nValue);
        int nMin = (int)(nValue * (double)0.1f);

        int nResult;
        if (nReduced > target.CurHP || nMin > target.CurHP)
        {
            nResult = target.CurHP;
        }
        else
        {
            if (nReduced < nMin)
                nReduced = nMin;
            nResult = (int)(byPercent * nReduced / 100.0);
        }
        attacker.Recover(nResult, 0, 0x40);
        return nResult;
    }

    /// <summary>sub_40F890: a random value from 5 x level up to 10 x level (a zero range divides by zero in the original).</summary>
    public int RandomByLevel(CharacterObject chr)
    {
        int nMin = 5 * chr.Level;
        int nMax = 10 * chr.Level;
        return nMax == nMin ? nMin : Rand() % (nMax - nMin) + nMin;
    }

    /// <summary>sub_40F8D0: a random value of parameters 0xBF .. 0xBE.</summary>
    public int RandomParamRangeA(CharacterObject chr) => RandomRange((int)chr.GetParam(0xBF), (int)chr.GetParam(0xBE));

    /// <summary>sub_40F930: a random value of parameters 0xC1 .. 0xC0.</summary>
    public int RandomParamRangeB(CharacterObject chr) => RandomRange((int)chr.GetParam(0xC1), (int)chr.GetParam(0xC0));

    private static int RandomRange(int nMin, int nMax)
    {
        int nRange = nMax - nMin;
        if (nRange <= 0)
            return nRange == 0 ? nMin : 0;
        return Rand() % (nRange + 1) + nMin;
    }

    /// <summary>sub_40F990: the value of the type (2 .. 16) from the parameter ranges; 1 for other types.</summary>
    public int CalcValueByType(CharacterObject chr, ushort wType)
    {
        float fValue = 1f;
        float fStep;
        switch (wType)
        {
            case 2:
                fValue = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.3f);
                break;
            case 3:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.9f);
                fValue = (float)(fStep * (double)0.3f);
                break;
            case 4:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.9f);
                fValue = (float)(fStep * (double)0.58f);
                break;
            case 5:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.9f);
                fStep = (float)((double)0.9f * fStep);
                fValue = (float)(fStep * (double)0.58f);
                break;
            case 6:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.3f);
                fValue = (float)(fStep * (double)0.42f);
                break;
            case 7:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.66f);
                fValue = (float)((double)0.66f * fStep);
                break;
            case 8:
                fValue = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.66f);
                break;
            case 9:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.66f);
                fValue = (float)(fStep * (double)0.38f);
                break;
            case 10:
            case 11:
            case 15:
                fStep = (float)(unchecked((uint)RandomParamRangeB(chr)) * 0.5);
                fStep = (float)(0.5 * fStep);
                fValue = (float)(fStep * (double)0.83f);
                break;
            case 12:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.47f);
                fValue = (float)(fStep * (double)0.3f);
                break;
            case 13:
                fStep = (float)(unchecked((uint)RandomParamRangeA(chr)) * (double)0.66f);
                fValue = (float)(fStep * 0.25);
                break;
            case 14:
                fStep = (float)(unchecked((uint)RandomParamRangeB(chr)) * 0.5);
                fValue = (float)(0.5 * fStep);
                break;
            case 16:
                fValue = unchecked((uint)RandomParamRangeA(chr));
                break;
        }
        return (int)fValue;
    }

    /// <summary>sub_40FCB0: 2a / (a + level) x b, 0 .. 75.</summary>
    public byte CalcLevelShareRate(CharacterObject chr, uint dwA, uint dwB)
    {
        double dTwice = dwA + (double)dwA;
        uint dwSum = unchecked(chr.Level + dwA);
        float fRate = (float)(dTwice / dwSum * dwB);
        if (fRate < 0.0)
            fRate = 0f;
        else if (!(fRate < 75f))
            fRate = 75f;
        return (byte)(int)fRate;
    }

    // --- rates ----------------------------------------------------------------------------------

    /// <summary>sub_40FD60: 3 % per level a is above b, 0 .. 0.3.</summary>
    public float GetLevelAdvantage(CharacterObject a, CharacterObject b)
    {
        float fAdvantage = (float)((a.Level - b.Level) * (double)0.03f);
        if (fAdvantage < 0.0)
            return 0f;
        return fAdvantage < 0.3f ? fAdvantage : 0.3f;
    }

    /// <summary>sub_40FDD0: the attack rate (percent, 10 .. 90): parameter 11 of the attacker over 9 of the target, halved, plus the level advantage.</summary>
    public float GetAttackRate(CharacterObject target, CharacterObject attacker)
    {
        double dHit = attacker.GetParam(11);
        float fRate = (float)(dHit / target.GetParam(9) * 0.5);
        fRate = (float)(GetLevelAdvantage(attacker, target) + (double)fRate);
        fRate = (float)(fRate * 100.0);
        if (fRate < 10f)
            return 10f;
        return fRate < 90f ? fRate : 90f;
    }

    /// <summary>sub_40FE60: the band of a - b (0: -3 .. 10, 1: above 10, 2: below -3).</summary>
    public static int GetLevelBand(byte byA, byte byB)
    {
        int nDiff = byA - byB;
        if (nDiff < -3)
            return 2;
        return nDiff > 10 ? 1 : 0;
    }

    /// <summary>sub_40FE90: the grade of a - b (0: 4 and more, 1: 1 .. 3, 2: -3 .. 0, 3: -6 .. -4, 4: below -6).</summary>
    public static int GetLevelGrade(byte byA, byte byB)
    {
        int nDiff = byA - byB;
        if (nDiff >= 4)
            return 0;
        if (nDiff >= 1)
            return 1;
        if (nDiff >= -3)
            return 2;
        return (nDiff < -6 ? 1 : 0) + 3;
    }

    /// <summary>
    /// sub_40FED0: the experience rate of the level gap (0.1 .. 1): 1 within -3 .. 10; 2 % less per level
    /// the source is more than 10 above; 0.9 for 4 .. 6 below, else 15 % less per level more than 3 below.
    /// </summary>
    public float GetExpLevelRate(CharacterObject receiver, CharacterObject source)
    {
        int nReceiver = receiver.Level;
        int nSource = source.Level;
        float fRate = 1f;
        switch (GetLevelBand((byte)nSource, (byte)nReceiver))
        {
            case 0:
                break;
            case 1:
                if (nSource <= nReceiver + 10)
                    Diagnostics.AssertFail("CFormulae::GetExpLevelRate: band 1");
                fRate = (float)(1.0 - (float)((nSource - nReceiver - 10) * (double)0.02f));
                break;
            case 2:
                if (nSource >= nReceiver - 3)
                    Diagnostics.AssertFail("CFormulae::GetExpLevelRate: band 2");
                fRate = nSource - nReceiver > -7 ? 0.9f : (float)(1.0 - (float)((nReceiver - nSource - 3) * (double)0.15f));
                break;
        }
        if (fRate < 0.1f)
            return 0.1f;
        return fRate < 1.0 ? fRate : 1f;
    }

    /// <summary>
    /// sub_40FFE0: the level bonus of the experience (1 .. 4): the party bonus of a player in a
    /// party that shares the experience (a source 9 / 7 / 5 levels above: 0.9 / 0.6 / 0.3 for a
    /// receiver of country 1, else 0.45 / 0.3 / 0.15), plus 3 % per level the source is above
    /// receiver - 3 (at most 13 steps); 1 when the receiver is 3 levels above.
    /// </summary>
    public float GetExpBonusRate(CharacterObject source, CharacterObject receiver)
    {
        int nReceiver = receiver.Level;
        int nSource = source.Level;
        float fBonus = 0f;
        if (receiver is PlayerCharacter { Party: { } party } && (party.Type & Social.Parties.Party.TypeShareExp) != 0)
        {
            int nDiff = nSource - nReceiver;
            if (receiver.Ref?.Country == 1)
                fBonus = nDiff >= 9 ? 0.9f : nDiff >= 7 ? 0.6f : nDiff >= 5 ? 0.3f : 0f;
            else
                fBonus = nDiff >= 9 ? 0.45f : nDiff >= 7 ? 0.3f : nDiff >= 5 ? 0.15f : 0f;
        }
        fBonus = (float)(fBonus + 1.0);
        if (nSource + 3 <= nReceiver)
            return 1f;
        int nSteps = nSource - nReceiver + 3;
        if (nSteps > 13)
            nSteps = 13;
        fBonus = (float)(nSteps * (double)0.03f + fBonus);
        if (fBonus < 1f)
            return 1f;
        return fBonus < 4f ? fBonus : 4f;
    }

    // --- experience -----------------------------------------------------------------------------

    /// <summary>
    /// sub_410110: the experience <paramref name="receiver"/> (a player or a gold pet) gets for
    /// <paramref name="fDamage"/> of the source's HP: ExpToGive x the kind factor (<paramref name="fFull"/>)
    /// x the share of the HP x the level rate (x the player's experience rate) x the bonus; at least 1.
    /// 0 without damage or for another receiver. The damage is clamped to the maximum HP (line 1479).
    /// </summary>
    public ulong CalcExp(CharacterObject source, out float fFull, CharacterObject receiver, float fDamage)
    {
        fFull = 0f;
        if (0.0 == fDamage)
            return 0;
        if (!receiver.IsPlayer && !receiver.IsGoldPet)
            return 0;

        float fMaxHP = source.MaxHP;
        fDamage = ClampToMaxHP(fDamage, fMaxHP, 1479);

        double dExp;
        double dBase = unchecked((uint)source.GetRefObjDword250());
        float fFullExp = (float)(source.ExpKindFactor * dBase);
        fDamage = fDamage / fMaxHP;
        float fLevelRate = GetExpLevelRate(receiver, source);
        if (receiver is PlayerCharacter pc)
        {
            float fExpRate = pc.ExpRate;
            float fBonus = GetExpBonusRate(source, receiver);
            fDamage = ClampDamageShare(fDamage);
            fFull = fFullExp;
            dExp = (double)fFullExp * fDamage * fLevelRate * fExpRate * fBonus;
        }
        else
        {
            float fBonus = GetExpBonusRate(source, receiver);
            fDamage = ClampDamageShare(fDamage);
            fFull = fFullExp;
            dExp = (double)fFullExp * fDamage * fLevelRate * fBonus;
        }
        long nExp = (long)dExp;
        return nExp > 0 ? (ulong)nExp : 1;
    }

    /// <summary>sub_410370: 3 x the level value of a player (0 for other characters).</summary>
    public int GetPCLevelValue(CharacterObject chr) => chr.IsPlayer ? 3 * GetLevelValue(chr.Level) : 0;

    /// <summary>
    /// sub_4103E0: the level value of b scaled by b / a (0.5 .. 1.5), halved for a's job state 1; at least 1.
    /// </summary>
    public int CalcLevelValueRate(CharacterObject a, CharacterObject b)
    {
        int nValueB = GetLevelValue(b.Level);
        float fValueB = nValueB;
        int nValueA = GetLevelValue(a.Level);
        float fRate = (float)(fValueB / (double)nValueA);
        if (fRate < 0.5f)
            fRate = 0.5f;
        else if (!(fRate < 1.5f))
            fRate = 1.5f;
        float fValue = fValueB * fRate;
        if (a.GetJobState() == 1)
            fValue = (float)(fValue * 0.5);
        if (!(0.0 < fValue))
            fValue = 1f;
        return (int)fValue;
    }

    /// <summary>
    /// sub_410520: the value by the job state (1: 0.8 with a trade scale level of 1, else 0.5; 2:
    /// 0.4; 3: 1; another: 0); at least 1.
    /// </summary>
    public int CalcValueByKind(CharacterObject chr, long nValue)
    {
        float fRate;
        switch (chr.GetJobState())
        {
            case 1:
                // CGObjChar::Sub5237A0(1): CGObjPC::GetTradeScaleLevel of a player, else 0.
                fRate = chr is Objects.PlayerCharacter pc && pc.Map?.Worlds.Game is { } game && pc.GetTradeScaleLevel(game) == 1
                    ? (float)0.8 : (float)0.5;
                break;
            case 2:
                fRate = 0.4f;
                break;
            case 3:
                fRate = 1f;
                break;
            default:
                return 0;
        }
        float fResult = (float)(nValue * (double)fRate);
        if (!(0.0 < fResult))
            fResult = 1f;
        int nResult = (int)fResult;
        if (nResult >= 0x7FFFFFFF)
            Diagnostics.AssertFail("CFormulae::CalcValueByKind");
        return nResult;
    }

    /// <summary>sub_4105D0: the experience between two players: GUST_Mob_Exp of the lower level x the level rate x b's rate x the bonus.</summary>
    public int CalcPCExp(CharacterObject a, CharacterObject b)
    {
        if (!a.IsPlayer || b is not PlayerCharacter pcB)
            return 0;
        int nLevel = Math.Min((int)a.Level, b.Level);
        RefLevel? levelData = refData.GetLevelData(nLevel);
        if (levelData == null)
            return 0;
        float fExp = unchecked((uint)levelData.GUST_Mob_Exp);
        float fLevelRate = GetExpLevelRate(b, a);
        float fExpRate = pcB.ExpRate;
        float fBonus = GetExpBonusRate(a, b);
        float fResult = (float)((double)fLevelRate * fExp * fExpRate * fBonus);
        if (0.0 == fResult)
            fResult = 1f;
        return (int)fResult;
    }

    /// <summary>
    /// sub_4106B0: the skill experience a player gets for <paramref name="fDamage"/> of the source's
    /// HP: ExpToGive x the kind factor x 100 / the receiver's GUST_Mob_Exp x the share x the level rate x
    /// the SP rate x the bonus; at least 1 (the CLAMP of line 1690).
    /// </summary>
    public int CalcSkillExp(CharacterObject receiver, CharacterObject source, float fDamage)
    {
        if (0.0 == fDamage)
            return 0;
        if (receiver is not PlayerCharacter pc)
            return 0;

        float fMaxHP = source.MaxHP;
        fDamage = ClampToMaxHP(fDamage, fMaxHP, 1690);
        fDamage = fDamage / fMaxHP;
        float fLevelRate = GetExpLevelRate(receiver, source);
        float fSpRate = pc.SpRate;
        float fBonus = GetExpBonusRate(source, receiver);
        fDamage = ClampDamageShare(fDamage);

        RefLevel? levelData = refData.GetLevelData(receiver.Level);
        double dRate = source.ExpKindFactor * 100.0;
        double dDivisor = unchecked((uint)(levelData?.GUST_Mob_Exp ?? 0));
        float fResult = (float)(unchecked((uint)source.GetRefObjDword250()) * dRate / dDivisor
                                * fDamage * fLevelRate * fSpRate * fBonus);
        return !(fResult < 1.0) ? (int)fResult : 1;
    }

    /// <summary>
    /// sub_410880: the weight of the level gap (8, less 0.25 per level beyond 5 the attacker b is
    /// above a, 0.25 .. 8; x100), a unique / class 8 monster 10000000 (kind 5), a giant x5, class 6 x2;
    /// scaled by b's parameter 0xB8.
    /// </summary>
    public ushort CalcLevelWeight(CharacterObject a, CharacterObject b, out uint dwKind)
    {
        dwKind = 1;
        float fWeight = 8f;
        if (GetLevelBand(a.Level, b.Level) == 2)
        {
            int nDiff = b.Level - a.Level - 5;
            fWeight = (float)(8.0 - nDiff * 0.25);
            if (fWeight < 0.25f)
                fWeight = 0.25f;
            else if (!(fWeight < 8f))
                fWeight = 8f;
        }

        int nWeight = (int)(fWeight * 100.0);
        if (IsMob(a))
        {
            switch (MobRarity(a))
            {
                case 3:
                case 8:
                    dwKind = 5;
                    nWeight = 10000000;
                    break;
                case 4:
                    nWeight *= 5;
                    break;
                case 6:
                    nWeight *= 2;
                    break;
            }
        }

        int nParam = (int)b.GetParam(0xB8);
        if (nParam != 0)
            return unchecked((ushort)(nParam * nWeight / 100));
        return unchecked((ushort)nWeight);
    }

    /// <summary>sub_410A00: a player's strength rate (parameter 1) for its highest level, 0 .. 1.2; 1 for other characters.</summary>
    public float GetStrRate(CharacterObject chr)
    {
        if (!chr.IsPlayer)
            return 1f;
        float fLevel = chr.GetMaxLevel();
        double dLevel = fLevel - 1.0;
        double dStr = chr.GetParam(1) + 16.0;
        float fRate = (float)((dStr + (dLevel + dLevel)) / ((dLevel * 7.0 + 56.0) * (double)0.85714287f));
        if (fRate < 0.0)
            return 0f;
        return fRate < 1.2f ? fRate : 1.2f;
    }

    /// <summary>sub_410AB0: a player's intelligence rate (parameter 2) for its highest level, 0 .. 1.2; 1 for other characters.</summary>
    public float GetIntRate(CharacterObject chr)
    {
        if (!chr.IsPlayer)
            return 1f;
        float fLevel = chr.GetMaxLevel();
        double dInt = chr.GetParam(2);
        float fRate = (float)(dInt / (((fLevel - 1.0) * 5.0 + 40.0) * (double)0.8f));
        if (fRate < 0.0)
            return 0f;
        return fRate < 1.2f ? fRate : 1.2f;
    }

    /// <summary>sub_410B40: the cost of a count of the type (97 / 250 / 750 / 500 / 1000 / 750 each; another type asserts, 0).</summary>
    public static int GetCountCost(byte byType, ushort wCount)
    {
        switch (byType)
        {
            case 0:
                return 97 * wCount;
            case 1:
                return 250 * wCount;
            case 2:
            case 5:
                return 750 * wCount;
            case 3:
                return 500 * wCount;
            case 4:
                return 1000 * wCount;
            default:
                Diagnostics.AssertFail("CFormulae::GetCountCost " + byType);
                return 0;
        }
    }

    /// <summary>sub_410BB0: the target's resistance (parameters 0xAE .. 0xB1) of the attack kind and the target flags' rate.</summary>
    public float GetResistRate(uint dwAttackFlags, uint dwTargetFlags, CharacterObject target)
    {
        if (dwAttackFlags == 0 && dwTargetFlags == 0)
            return 0f;
        if ((dwAttackFlags & SkillAttackFlags.Physical) != 0)
        {
            if ((dwTargetFlags & SkillAttackFlags.RateA) != 0)
                return target.GetParam(0xAE);
            if ((dwTargetFlags & SkillAttackFlags.RateB) != 0)
                return target.GetParam(0xAF);
        }
        else if ((dwAttackFlags & SkillAttackFlags.Magical) != 0)
        {
            if ((dwTargetFlags & SkillAttackFlags.RateA) != 0)
                return target.GetParam(0xB0);
            if ((dwTargetFlags & SkillAttackFlags.RateB) != 0)
                return target.GetParam(0xB1);
        }
        return 0f;
    }

    /// <summary>sub_410C20: the parameter of the attack flags (0x88 .. 0x8B).</summary>
    public float GetAttackTypeRate(uint dwFlags, CharacterObject chr)
    {
        if (dwFlags == 0)
            return 0f;
        if ((dwFlags & SkillAttackFlags.Physical) != 0)
        {
            if ((dwFlags & SkillAttackFlags.RateA) != 0)
                return chr.GetParam(0x88);
            if ((dwFlags & SkillAttackFlags.RateB) != 0)
                return chr.GetParam(0x89);
        }
        else if ((dwFlags & SkillAttackFlags.Magical) != 0)
        {
            if ((dwFlags & SkillAttackFlags.RateA) != 0)
                return chr.GetParam(0x8A);
            if ((dwFlags & SkillAttackFlags.RateB) != 0)
                return chr.GetParam(0x8B);
        }
        return 0f;
    }

    /// <summary>
    /// sub_410C80: the cost of the levels of the skill above <paramref name="byLevel"/> (every level for
    /// 0; 0 when the chain ends before it): per level floor((grade / 10 + 1) x GoldMin(max level) / 0.8 x 80 + 0.5).
    /// </summary>
    public int SumSkillLevelCost(SkillData? skill, byte byLevel, CharacterObject chr)
    {
        int nSum = 0;
        int nValue = refData.MagicOpt.GetDropGoldMin(chr.GetMaxLevel());
        double dBase = nValue / 0.8 * 80.0;
        if (byLevel > 0)
        {
            for (SkillData? p = skill; p != null; p = p.PrevLevel)
            {
                if (p.Ref.BasicLevel <= byLevel)
                    return nSum;
                nSum += LevelCost(GetSkillGrade(p.Ref), dBase);
            }
            return 0;
        }
        for (SkillData? p = skill; p != null; p = p.PrevLevel)
            nSum += LevelCost(GetSkillGrade(p.Ref), dBase);
        return nSum;
    }

    /// <summary>sub_410DF0: the cost of the levels <paramref name="byTo"/> .. <paramref name="byFrom"/> - 1.</summary>
    public int SumLevelCost(CharacterObject chr, byte byFrom, byte byTo)
    {
        int nSum = 0;
        int nValue = refData.MagicOpt.GetDropGoldMin(chr.GetMaxLevel());
        if (byFrom > byTo)
        {
            double dBase = nValue / 0.8 * 80.0;
            for (int nLevel = byFrom - 1, nCount = byFrom - byTo; nCount > 0; --nLevel, --nCount)
                nSum += LevelCost(nLevel, dBase);
        }
        return nSum;
    }

    /// <summary>
    /// sub_410EA0: the ReqLearn_SP of the levels of the skill above <paramref name="byLevel"/> (every level
    /// for 0; 0 when the chain ends before it); 80 % without <paramref name="bFull"/>.
    /// </summary>
    public static int SumSkillLevelValue(SkillData? skill, byte byLevel, bool bFull)
    {
        int nSum = 0;
        if (byLevel > 0)
        {
            if (skill == null)
                return 0;
            for (SkillData? p = skill; ; )
            {
                if (p.Ref.BasicLevel <= byLevel)
                    break;
                nSum += p.Ref.ReqLearnSP;
                p = p.PrevLevel;
                if (p == null)
                    return 0;
            }
        }
        else
        {
            for (SkillData? p = skill; p != null; p = p.PrevLevel)
                nSum += p.Ref.ReqLearnSP;
        }
        if (!bFull)
            nSum += -20 * nSum / 100;
        return nSum;
    }

    /// <summary>
    /// sub_410F10: Exp_M (+0x10) of the level rows of the levels <paramref name="byTo"/> .. <paramref name="byFrom"/> - 1
    /// (from level 1 on; a level past the table adds nothing); 80 % without <paramref name="bFull"/>.
    /// </summary>
    public int SumLevelDataValue(byte byFrom, byte byTo, bool bFull)
    {
        int nSum = 0;
        for (int nLevel = byFrom; nLevel > byTo && nLevel > 1; --nLevel)
        {
            if (refData.GetLevelData(nLevel - 1) is { } levelData)
                nSum += levelData.Exp_M;
        }
        if (!bFull)
            nSum += -20 * nSum / 100;
        return nSum;
    }

    /// <summary>sub_410FD0: 1 when a >= b, otherwise 0.5.</summary>
    public static float GetReachedRate(int nA, int nB) => nA >= nB ? 1f : 0.5f;

    /// <summary>sub_411000: the percent of the weapon's (slot 6) average physical attack for the strength rate; 0 without a weapon.</summary>
    public int CalcWeaponPhyValue(CharacterObject chr, uint dwPercent)
    {
        if (chr.GetInventoryItem(6) is not { Stats: { } stats })
            return 0;
        float fRate = GetStrRate(chr);
        float fAverage = (float)((stats.PAttackMax + (double)stats.PAttackMin) * 0.5);
        return (int)((double)fAverage * fRate * (dwPercent / 100.0));
    }

    /// <summary>sub_411080: the percent of the weapon's average magical attack for the intelligence rate.</summary>
    public int CalcWeaponMagValue(CharacterObject chr, uint dwPercent)
    {
        if (chr.GetInventoryItem(6) is not { Stats: { } stats })
            return 0;
        float fRate = GetIntRate(chr);
        float fAverage = (float)((stats.MAttackMax + (double)stats.MAttackMin) * 0.5);
        return (int)((double)fAverage * fRate * (dwPercent / 100.0));
    }

    /// <summary>sub_4111F0: 10 x GoldMin of the level / 8.</summary>
    public int GetLevelValue(int nLevel)
    {
        int nValue = refData.MagicOpt.GetDropGoldMin(unchecked((uint)nLevel));
        return (int)(10 * nValue * 0.125);
    }
}
