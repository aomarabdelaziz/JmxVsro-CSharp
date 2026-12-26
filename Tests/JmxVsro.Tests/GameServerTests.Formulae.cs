using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 slice (c) step 1: the combat and experience formulas (Formulae.cpp).
internal static partial class GameServerTests
{
    private const uint FormulaKey = 0x7778;

    // The parameter set to the value through a Base modifier of the test key (the base sum replaces the base).
    private static readonly HashSet<(CharacterObject, ushort)> s_formulaParams = [];

    private static void SetP(CharacterObject chr, ushort wID, float fValue)
    {
        // Remove only a modifier the helper set (removing from a parameter the keeper lacks asserts).
        if (s_formulaParams.Add((chr, wID)) == false)
            chr.Params.Remove(wID, FormulaKey);
        float fRest = chr.GetParam(wID);
        if (fRest == fValue)
            return;
        chr.Params.Set(wID, ParamCategory.Base, FormulaKey, fValue);
        float fGot = chr.GetParam(wID);
        if (fGot != fValue)
            chr.Params.Set(wID, ParamCategory.Base, FormulaKey, fValue + (fValue - fGot));
        Check(chr.GetParam(wID) == fValue, $"parameter {wID} = {fValue}: {chr.GetParam(wID)}");
    }

    private static float Factor(CharacterObject chr, ushort wID) => chr.GetParam(wID) is var f && f != 0f ? f : 1f;

    public static void FormulaeStatic()
    {
        Check(Formulae.GetLevelBand(10, 20) == 2 && Formulae.GetLevelBand(25, 10) == 1 && Formulae.GetLevelBand(12, 10) == 0 && Formulae.GetLevelBand(7, 10) == 0, "level bands");
        Check(Formulae.GetLevelGrade(14, 10) == 0 && Formulae.GetLevelGrade(11, 10) == 1 && Formulae.GetLevelGrade(10, 10) == 2
              && Formulae.GetLevelGrade(5, 10) == 3 && Formulae.GetLevelGrade(3, 10) == 4, "level grades");
        Check(Formulae.GetCountCost(0, 2) == 194 && Formulae.GetCountCost(1, 3) == 750 && Formulae.GetCountCost(5, 1) == 750 && Formulae.GetCountCost(4, 2) == 2000, "count costs");
        Check(Formulae.GetReachedRate(5, 5) == 1f && Formulae.GetReachedRate(4, 5) == 0.5f, "reached rate");

        // The skill level sums: ReqLearn_SP of the levels above the given one, 80 % without full.
        SkillData s1 = new(new RefSkill { ID = 1, BasicLevel = 1, ReqLearnSP = 100 });
        SkillData s2 = new(new RefSkill { ID = 2, BasicLevel = 2, ReqLearnSP = 200 }) { PrevLevel = s1 };
        SkillData s3 = new(new RefSkill { ID = 3, BasicLevel = 3, ReqLearnSP = 300 }) { PrevLevel = s2 };
        Check(Formulae.SumSkillLevelValue(s3, 0, true) == 600 && Formulae.SumSkillLevelValue(s3, 1, true) == 500
              && Formulae.SumSkillLevelValue(s3, 1, false) == 400 && Formulae.SumSkillLevelValue(s3, 3, true) == 0
              && Formulae.SumSkillLevelValue(null, 1, true) == 0, "skill SP sums");
    }

    public static void FormulaeCombat()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, _, _, _) = TradeGame(() => 0);
        ReferenceData refData = services.RefData;
        refData.AddRefObj(new RefObjChar { ID = MobRef, CodeName128 = "MOB_CH_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 20, MaxHP = 1000, ExpToGive = 100 });
        refData.AddRefObj(new RefObjChar { ID = AutoMobRef, CodeName128 = "MOB_AUTOMOB", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0), Lvl = 1, MaxHP = 10 });
        for (int i = 1; i <= 40; i++)
            refData.AddLevel(new RefLevel { Lvl = (byte)i, Exp_M = i * 100, GUST_Mob_Exp = i * 10 });
        refData.MagicOpt.DropGoldMap[20] = new RefDropGold { GoldMin = 80, GoldMax = 90 };
        refData.MagicOpt.DropGoldMap[30] = new RefDropGold { GoldMin = 200, GoldMax = 300 };
        TradePlayer player = TradeEnter(game, services, 823, "Fighter", 1000f, 0);
        PlayerCharacter pc = player.Pc;
        NavPlace place = pc.Place;
        RefObjChar mobRef = (RefObjChar)refData.FindRefObj(MobRef)!;
        RefTactics tactics = new() { TacticsID = 9000, Dw04 = MobRef };
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        Formulae f = game.Formulae;
        SetP(pc, ParamID.Level, 20);
        Check(pc.Level == 20 && mob.Level == 20 && pc.LifeState == 1 && mob.LifeState == 1, "both level 20 and alive");

        // The player's rates: no mastery, level 20: exp 1 - 2 = 0.1 at least, SP 1 + 2 = 1.9 at most.
        pc.UpdateExpRates();
        pc.UpdateLevelData(refData);
        Check(pc.ExpRate == 0.1f && pc.SpRate == 1.9f && pc.GetRefObjDword250() == 200, "exp / SP rates, GUST_Mob_Exp of level 20");

        // Rates.
        SetP(pc, 11, 100);
        SetP(mob, 9, 100);
        Check(f.GetLevelAdvantage(pc, mob) == 0f && f.GetAttackRate(mob, pc) == 50f, "attack rate 50 at the same level");
        SetP(pc, ParamID.Level, 25);
        Check(f.GetLevelAdvantage(pc, mob) == (float)(5 * (double)0.03f) && f.GetLevelAdvantage(mob, pc) == 0f, "3 % per level");
        Check(f.GetAttackRate(mob, pc) == (float)((float)((double)(float)(5 * (double)0.03f) + (float)(100.0 / 100 * 0.5)) * 100.0), "attack rate with the advantage");
        SetP(pc, ParamID.Level, 35);
        Check(f.GetLevelAdvantage(pc, mob) == 0.3f, "at most 0.3");
        SetP(pc, ParamID.Level, 20);
        SetP(pc, 11, 1);
        Check(f.GetAttackRate(mob, pc) == 10f, "at least 10");

        // The physical damage of the monster against the player: equal attack points make the power exact.
        SkillData phy = new(SkillWithParams(5000, 0, C("att"), 4, 100, 0, 0));
        Check((phy.Params.GetU(SkillSlot.Att) & SkillAttackFlags.Physical) != 0, "a physical skill");
        SetP(mob, 13, 100);
        SetP(mob, 14, 100);
        SetP(pc, 5, 20);
        SetP(pc, 7, 0);
        Check(f.GetPhyAttackPoint(mob, false, phy) == 100f && f.CalcPhyAttackPower(phy, mob, pc, 0) == 100f, "power 100");
        float fResist = pc.GetParam(0xAE);
        float fExpected = 80f * (1f + mob.GetParam(0x80) / 100f);
        if (fResist != 0f)
            fExpected *= fResist;
        int nExpected = (int)(fExpected * Factor(mob, 0xB2) * Factor(pc, 0xB4));
        Check(f.CalcPhyDamage(phy, pc, 0, mob, 0, phy) == nExpected, $"(100 - 20) damage: {f.CalcPhyDamage(phy, pc, 0, mob, 0, phy)} / {nExpected}");
        Check(f.CalcPhyAttackPower(phy, mob, pc, 50) == 150f, "a 50 % bonus");
        SetP(mob, 0xBD, 1);
        int nCritical = f.CalcPhyDamage(phy, pc, DamageFlags.Critical, mob, 0, phy);
        int nDouble = f.CalcPhyDamage(phy, pc, DamageFlags.Critical | DamageFlags.DoubleCritical, mob, 0, phy);
        Check(nCritical == (int)(fExpected * 3f * Factor(mob, 0xB2) * Factor(pc, 0xB4)) && nDouble == (int)(fExpected * 6f * Factor(mob, 0xB2) * Factor(pc, 0xB4)), "critical x3, double x6");
        // The defence ignored.
        int nIgnore = f.CalcPhyDamage(phy, pc, DamageFlags.IgnoreDefence, mob, 0, phy);
        Check(nIgnore > f.CalcPhyDamage(phy, pc, 0, mob, 0, phy), "no defence: more damage");
        // A defence above the power: 1 .. 10 % of it.
        SetP(pc, 5, 1000);
        for (int i = 0; i < 20; i++)
        {
            int nLow = f.CalcPhyDamage(phy, pc, 0, mob, 0, phy);
            Check(nLow >= (int)(1 * Factor(mob, 0xB2) * Factor(pc, 0xB4)) && nLow <= (int)(10 * Factor(mob, 0xB2) * Factor(pc, 0xB4)), "the minimum damage: " + nLow);
        }
        SetP(pc, 5, 20);
        // Not alive or not physical: 0.
        SkillData mag = new(SkillWithParams(5001, 0, C("att"), 8, 100, 0, 0));
        Check(f.CalcPhyDamage(mag, pc, 0, mob, 0, mag) == 0, "a magical skill does no physical damage");

        // The magical damage: the point is the parameter only with a magical block.
        SetP(mob, 15, 50);
        SetP(mob, 16, 50);
        SetP(pc, 6, 10);
        SetP(pc, 8, 0);
        Check(f.GetMagAttackPoint(mob, true, mag) == 50f && f.GetMagAttackPoint(mob, true, phy) == 0f, "magical points");
        float fMagExpected = 40f * (1f + mob.GetParam(0x82) / 100f);
        if (pc.GetParam(0xB0) != 0f)
            fMagExpected *= pc.GetParam(0xB0);
        Check(f.CalcMagDamage(mag, pc, 0, mob, 0, mag) == (int)(fMagExpected * Factor(mob, 0xB3) * Factor(pc, 0xB5)), "(50 - 10) magical damage");

        // Against an object with a fixed defence: power / (1 + rate) - defence.
        Check(f.CalcPhyDamageToObject(phy, mob, pc, 0, 0, new FormulaDefence(SkillAttackFlags.Physical, 10, 100))
              == (int)(40f * (1f + mob.GetParam(0x80) / 100f) * Factor(mob, 0xB2) * Factor(pc, 0xB4)), "100 / 2 - 10");
        Check(f.CalcPhyDamageToObject(phy, mob, pc, 0, 0, new FormulaDefence(SkillAttackFlags.Magical, 10, 100)) == 0, "a defence without physical attacks");

        // A fixed damage: 200 - 20, the resistance, the factor 0xB4.
        float fFixed = 180f;
        if (pc.GetParam(0xAE) != 0f)
            fFixed *= pc.GetParam(0xAE);
        Check(f.CalcPhyFixedDamage(pc, mob, new FormulaFixedDamage(200, 0), 0) == (int)(fFixed * Factor(pc, 0xB4))
              && f.CalcPhyFixedDamage(pc, mob, new FormulaFixedDamage(0, 0), 0) == 0, "a fixed damage");

        // The level-reduced value: 2.5 % per level the target is above, the skill block's value added.
        SetP(mob, ParamID.Level, 30);
        Check(f.CalcLevelReducedValue(null, mob, 100, pc) == 75 && f.CalcLevelReducedValue(null, pc, 100, mob) == 100, "-25 % for 10 levels");
        pc.SetSkillParamValue(55, 20);
        Check(f.CalcLevelReducedValue(55, mob, 100, pc) == 90 && f.CalcLevelReducedValue(56, mob, 100, pc) == 75, "the active value adds");
        pc.SetSkillParamValue(55, null);
        SetP(mob, ParamID.Level, 20);

        // The experience kind factors.
        MonsterObject giant = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 4)!;
        MonsterObject party = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0x11)!;
        Check(mob.ExpKindFactor == 1f && giant.ExpKindFactor == 15f && party.ExpKindFactor == 15f && pc.ExpKindFactor == 1f, "kind factors");

        // The experience of half the monster's HP: ExpToGive x share x level rate x exp rate x bonus.
        float fBonus = f.GetExpBonusRate(mob, pc);
        Check(fBonus == (float)(3 * (double)0.03f + 1.0) && f.GetExpLevelRate(pc, mob) == 1f, "bonus 1.09, level rate 1");
        ulong qwExp = f.CalcExp(mob, out float fFull, pc, 500f);
        Check(fFull == 100f && qwExp == (ulong)(long)((double)100f * 0.5f * 1f * pc.ExpRate * fBonus), $"experience {qwExp}");
        Check(f.CalcExp(mob, out _, pc, 0f) == 0 && f.CalcExp(pc, out _, mob, 500f) == 0, "no damage / not a player: 0");
        Check(f.CalcExp(mob, out _, pc, 5000f) == f.CalcExp(mob, out _, pc, 1000f), "damage cut to the maximum HP");
        ulong qwGiant = f.CalcExp(giant, out float fGiantFull, pc, giant.MaxHP);
        Check(fGiantFull == 1500f && qwGiant > 0, "a giant: x15");

        // The skill experience: ExpToGive x 100 / GUST_Mob_Exp of the receiver's level x share x rates.
        int nSkillExp = f.CalcSkillExp(pc, mob, 500f);
        Check(nSkillExp == (int)(float)(100u * 100.0 / 200u * 0.5f * 1f * pc.SpRate * fBonus), $"skill experience {nSkillExp}");

        // The level-gap rate of the experience.
        SetP(mob, ParamID.Level, 35);
        Check(f.GetExpLevelRate(pc, mob) == (float)(1.0 - (float)(5 * (double)0.02f)), "15 above: 2 % less per level beyond 10");
        SetP(mob, ParamID.Level, 15);
        Check(f.GetExpLevelRate(pc, mob) == 0.9f, "5 below: 0.9");
        SetP(mob, ParamID.Level, 10);
        Check(f.GetExpLevelRate(pc, mob) == (float)(1.0 - (float)(7 * (double)0.15f)) || f.GetExpLevelRate(pc, mob) == 0.1f, "10 below");
        Check(f.GetExpBonusRate(mob, pc) == 1f, "3 or more below: no bonus");
        SetP(mob, ParamID.Level, 20);

        // The level weight and the level values (GoldMin 80 of level 20: 10 x 80 / 8 = 100).
        Check(f.CalcLevelWeight(mob, pc, out uint dwKind) == (pc.GetParam(0xB8) is var w && w != 0 ? (ushort)((int)w * 800 / 100) : (ushort)800) && dwKind == 1, "weight 8 x 100");
        Check(f.GetLevelValue(20) == 100 && f.GetPCLevelValue(pc) == 300 && f.GetPCLevelValue(mob) == 0, "level values");
        Check(f.SumLevelDataValue(5, 2, true) == 400 + 300 + 200 && f.SumLevelDataValue(5, 2, false) == 720 && f.SumLevelDataValue(2, 5, true) == 0, "Exp_M sums");

        // The strength rate of a player (1 for a monster), 0 .. 1.2.
        Check(f.GetStrRate(mob) == 1f && f.GetIntRate(mob) == 1f && f.GetStrRate(pc) >= 0f && f.GetStrRate(pc) <= 1.2f, "strength rates");
        Check(f.RandomByLevel(pc) is >= 100 and < 200, "5 x .. 10 x level");
        Check(diag.Asserts.Count == 0, "asserts: " + string.Join(" | ", diag.Asserts));
    }
}
