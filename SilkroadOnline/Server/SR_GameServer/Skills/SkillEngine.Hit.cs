using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

// The hit of a skill (ZoeZoeRnd.cpp: sSkillActorData::HitTargets sub_58E5F0 with its helpers, and
// sSkillActorData::ApplyHitResult sub_593800).
public sealed partial class SkillEngine
{
    // The parameters that make a skill without 'att' / 'ck' still hit (s_anNoAttackHitParam), in
    // the order the original tests them.
    private static readonly int[] s_noAttackHitParams =
    [
        SkillSlot.Fz, SkillSlot.Fb, SkillSlot.Es, SkillSlot.Bu, SkillSlot.Ps, SkillSlot.Zb,
        SkillSlot.Se, SkillSlot.Rt, SkillSlot.Sl, SkillSlot.Fe, SkillSlot.My, SkillSlot.Bl,
        SkillSlot.Dn, SkillSlot.St, SkillSlot.Ds, SkillSlot.Ca, SkillSlot.Cssr, SkillSlot.Csit,
        SkillSlot.Cspd, SkillSlot.Pdmg, SkillSlot.Pdm2, SkillSlot.Cshp, SkillSlot.Csmp, SkillSlot.Lfst,
        SkillSlot.Tb, SkillSlot.Csmd, SkillSlot.Dtnt, SkillSlot.Tant, SkillSlot.Dttp, SkillSlot.Tnt2,
    ];

    /// <summary>The roll flags of a hit (HitRollFlags): the roll kind in the top byte, the skill ID below.</summary>
    private static uint HitRollFlags(uint dwKind, SkillData skill) => (skill.ID & 0xFFFFFF) | (dwKind << 24);

    /// <summary>HasNoAttackHit: a skill without 'att' / 'ck' still hits with a state, absorb or threat parameter, or 'efr1' [1] 6.</summary>
    public static bool HasNoAttackHit(SkillData skill)
    {
        foreach (int nSlot in s_noAttackHitParams)
        {
            if (skill.Params.Has(nSlot))
                return true;
        }
        return skill.Params.Has(SkillSlot.Efr1) && skill.Params.Get(SkillSlot.Efr1, 1) == 6;
    }

    /// <summary>
    /// GetDamageKind (a player caster): 1 under an 'msch' 1 transformation, 3 a siege structure or
    /// siege object of type 2, 4 with a weapon of type 0x8000, 2 a monster target with a fixed
    /// damage, else 0.
    /// </summary>
    private byte GetDamageKind(CharacterObject caster, CharacterObject target)
    {
        if (caster.SkillBlock.TransformKind == 1)
            return 1;
        if (target.IsSiegeStruct || target.IsSiegeObjectOfType(2))
            return 3;
        if ((caster.WeaponTypeID & 0xF800) == 0x8000)
            return 4;
        if (target.IsMonster && _game.SpecialSpawns.HasRefObj(RefObjIDOf(target)))
            return 2;
        return 0;
    }

    // CGObj::GetRefObjID: the ID of the reference object (0 without one).
    private static uint RefObjIDOf(CharacterObject chr) => chr.Ref is { } refObj ? unchecked((uint)refObj.ID) : 0;

    // The fixed damage of a monster target (FixedDamageOf).
    private uint FixedDamageOf(CharacterObject target) => _game.SpecialSpawns.GetFixedDamage(RefObjIDOf(target));

    /// <summary>
    /// CGCharSkillBlock::GetSkillMasteryLevel of the caster: a player's (PlayerCharacter); a
    /// character without masteries has level 0 for a required mastery and 1 without one.
    /// </summary>
    private static byte GetSkillMasteryLevel(CharacterObject chr, SkillData skill)
    {
        if (chr is PlayerCharacter player)
            return player.GetSkillMasteryLevel(skill);
        if (!skill.Params.Has(SkillSlot.GetMAAT))
            return 0;
        byte byLevel1 = skill.Ref.ReqCommonMastery1 != 0 ? (byte)0 : (byte)1;
        byte byLevel2 = skill.Ref.ReqCommonMastery2 != 0 ? (byte)0 : (byte)1;
        return byLevel1 <= byLevel2 ? byLevel2 : byLevel1;
    }

    // (DWORD)(dwValue x dwPercent / 100) with the original's 64-bit truncation (PercentOf).
    private static uint PercentOf(uint dwValue, uint dwPercent) =>
        unchecked((uint)(long)(unchecked(dwValue * dwPercent) / 100.0));

    /// <summary>
    /// CGObjChar::CanKnockDown (sub_58E540): the reference allows it (Knockdown bit 1) and the
    /// character is not knocked down already; a player neither riding, changing / sitting (18 / 4)
    /// nor behind a shield; a vehicle or cart whose owner is not riding. A ride state 1 without the
    /// ride asserts.
    /// </summary>
    public static bool CanKnockDown(CharacterObject chr)
    {
        if (chr.Ref is not RefObjChar refChar || (refChar.Knockdown & 1) == 0 || chr.MotionState == 8)
            return false;
        if (chr is Objects.Cos.CosObject { Owner: { RideState: 1 } rider } cos && (cos.IsVehicle || cos.IsCart))
        {
            if (rider.CosMgr.Ride == null)
                Diagnostics.AssertFail("CGObjChar::CanKnockDown: no ride");
            return false;
        }
        if (chr is PlayerCharacter pc)
        {
            if (pc.RideState == 1)
            {
                if (pc.CosMgr.Ride == null)
                    Diagnostics.AssertFail("CGObjChar::CanKnockDown: no ride");
                return false;
            }
            if (pc.MotionState is 18 or 4)
                return false;
            if (pc.SkillBlock.ShieldBuff != null)
                return false;
        }
        return true;
    }

    /// <summary>
    /// CGObjChar::StopActions (0x4AB7D0): a player's (<see cref="PlayerCharacter.StopActions"/>);
    /// another character stops a move with the notice, then every action but the buffs with
    /// <paramref name="byValue"/> (StopAll), else its cast and the 'ao' / 'pw' buffs (Stop(0)).
    /// </summary>
    public void StopActions(CharacterObject chr, byte byValue = 0)
    {
        if (chr is PlayerCharacter pc)
        {
            pc.StopActions(this, byValue);
            return;
        }
        if (chr.Movement.IsMoving)
            chr.StopMove(chr.Movement.MoveAngle, true);
        if (byValue != 0)
            StopAll(chr);
        else
            Stop(chr, false);
    }

    // ------------------------------------------------------------------------------------------
    // HitTargets

    /// <summary>
    /// sSkillActorData::HitTargets (sub_58E5F0): the hits of the skill on every target of the
    /// block ('mc' of them per target). A skill hits with 'att' or 'ck' (or the state, absorb and
    /// threat parameters: no damage formulae). Per target: the damage kind of a player caster, the
    /// block rate (parameter 10 and the attack type rate, lowered by the caster's parameter 56),
    /// the critical rate (the caster's parameter 12 for a physical attack, 'cr', lowered by the
    /// target's parameter 57), 'tcmd' (the target's MP), a shield's own result. Per hit: normal or
    /// critical, the block ('bldr' still computes it), 'ck' (an instant kill), the damage, the
    /// knock down ('ko') or back ('kb') without a shield, the threat of a monster target and the
    /// death mark once the damage reaches the target's HP.
    /// </summary>
    /// <remarks>
    /// The defender's buffs answer every hit (ApplyDefenderBuffs). A COS caster hits a monster of a
    /// fixed damage with it, as a monster does. A siege struct or a type 2 siege object takes damage kind 3.
    /// </remarks>
    private void HitTargets(CharacterObject chr, SkillAction action)
    {
        SkillActionData data = action.Data;
        SkillData skill = data.Skill;
        SkillParams p = skill.Params;
        SkillTargetBlock block = action.Targets;
        bool bNoAttack = false;
        if (!p.Has(SkillSlot.Att) && !p.Has(SkillSlot.Ck))
        {
            if (!HasNoAttackHit(skill))
                return;
            bNoAttack = true;
        }

        SkillHitResult result = data.HitResult ??= new SkillHitResult();
        result.Targets.Clear();
        result.HitCount = 1;
        if (p.Has(SkillSlot.Mc) && p.Get(SkillSlot.Mc, 0) == 2)
            result.HitCount = unchecked((byte)p.Get(SkillSlot.Mc, 1));
        result.Hit = 0;
        if (result.HitCount == 0)
            Diagnostics.AssertFail("sSkillActorData::HitTargets: no hits");
        data.ResultFlags |= 1;

        // The attack rate: parameter 12 of a physical attacker, raised by 'cr'.
        byte byAttackRate = 0;
        if (p.Has(SkillSlot.Att) && (p.GetU(SkillSlot.Att, 0) & 4) != 0)
        {
            byAttackRate = unchecked((byte)(int)chr.GetParam(12));
            if (p.Has(SkillSlot.Cr))
            {
                byte byBonus = unchecked((byte)(int)(p.GetU(SkillSlot.Cr, 1) / 100.0 * byAttackRate));
                byAttackRate = unchecked((byte)(byAttackRate + (byte)(byBonus + (byte)p.GetU(SkillSlot.Cr, 0))));
            }
        }

        Formulae formulae = _game.Formulae;
        foreach (SkillTarget entry in block.Targets)
        {
            if (FindChar(entry.GameID) is not { } target)
                continue;
            if (p.Has(SkillSlot.Dtnt) && !target.IsMonster)
                continue;

            SkillTargetHit hit = result.NewTarget();
            if (chr is PlayerCharacter)
                hit.DamageKind = GetDamageKind(chr, target);
            hit.TargetID = entry.GameID;
            hit.States = 0;
            hit.Knockdown = p.Has(SkillSlot.Ko) ? unchecked((byte)p.GetU(SkillSlot.Ko, 1)) : (byte)0;
            hit.AttackRate = byAttackRate;

            // The block rate: parameter 10 of the target (+ its rate for the attack type), lowered
            // by the caster's parameter 56.
            if (!p.Has(SkillSlot.Ck))
            {
                hit.BlockRate = unchecked((byte)(int)target.GetParam(10));
                if (p.Has(SkillSlot.Att))
                    hit.BlockRate += unchecked((byte)(int)formulae.GetAttackTypeRate((byte)p.GetU(SkillSlot.Att, 0), target));
                hit.BlockRate = unchecked((byte)(int)(hit.BlockRate / (chr.GetParam(56) / 100.0 + 1.0)));
            }
            // The target's modifier, without changing the caster rate for later targets.
            byte byTargetRate = unchecked((byte)(int)(byAttackRate / (target.GetParam(57) / 100.0 + 1.0)));

            // 'tcmd': the target loses MP ([0], plus [1] percent less of its maximum MP).
            if (p.Has(SkillSlot.Tcmd))
            {
                int nMP = 0;
                if (p.Get(SkillSlot.Tcmd, 0) != 0)
                    nMP = p.Get(SkillSlot.Tcmd, 0);
                if (p.Get(SkillSlot.Tcmd, 1) != 0)
                    nMP += (int)(target.MaxMP * (1.0 - p.GetU(SkillSlot.Tcmd, 1) / 100.0));
                if (nMP != 0)
                    target.ConsumeHpMp(0, nMP, 4);
            }

            // The place of the target before the hits (a knocked target moves from it).
            RegionId region = target.Place.Region;
            Vector3 place = target.Place.Position;
            hit.Critical = p.Has(SkillSlot.Ck) ? unchecked((byte)p.GetU(SkillSlot.Ck, 0)) : (byte)0;

            // A shield of the target gets its own target hit result.
            SkillAction? shield = target.SkillBlock.ShieldBuff;
            bool bDone = false;
            SkillTargetHit? shieldHit = null;
            if (shield != null && !skill.PiercesShield)
            {
                shieldHit = result.NewTarget();
                shieldHit.TargetID = entry.GameID;
            }

            for (int nHit = 0; nHit < result.HitCount; ++nHit)
            {
                SkillSingleHit single = new();
                hit.Hits.Add(single);
                SkillSingleHit? shieldSingle = null;
                if (shieldHit != null)
                {
                    shieldSingle = new SkillSingleHit();
                    shieldHit.Hits.Add(shieldSingle);
                }
                if (bDone)
                {
                    single.Kind = 8;
                    if (shieldSingle != null)
                        shieldSingle.Kind = 8;
                    continue;
                }

                // The flags: 1 normal / 2 critical, 4 the caster's body mode 1, 8 the block's flag
                // 0x10, 0x20 a player's roll on its parameter 188 against a non-player.
                single.Flags = bNoAttack || !chr.SkillBlock.Roll(byTargetRate, HitRollFlags(0x43, skill)) ? (byte)1 : (byte)2;
                if (chr.BodyMode == 1)
                    single.Flags |= 4;
                if ((block.Flag & SkillTargetFlags.BodyMode6) != 0)
                    single.Flags |= 8;
                if (target is not PlayerCharacter && chr is PlayerCharacter
                    && chr.SkillBlock.Roll((int)chr.GetParam(188), HitRollFlags(0x4D, skill)))
                    single.Flags |= 0x20;

                SkillData? shieldSkill = null;
                if (shieldSingle != null)
                {
                    shieldSkill = shield!.Data.Skill;
                    if (ShieldTakesHit(shieldHit!, shieldSingle, single, shield, chr, target, data))
                        continue;
                }

                // Blocked: the hit goes on only when the target has 'bldr'.
                if (!bNoAttack && chr.SkillBlock.Roll(hit.BlockRate, HitRollFlags(0x42, skill)))
                {
                    single.Kind = 2;
                    ++hit.Blocked;
                    if (target.SkillBlock.BlockReturnBuff == null)
                        continue;
                    single.PhyDamage = 0;
                    single.MagDamage = 0;
                    single.Damage = 0;
                    single.States = 0;
                    ++hit.HitsLanded;
                    switch (hit.DamageKind)
                    {
                        case 0:
                            CalcSkillDamage(hit, single, chr, target, data, entry, shieldSkill, false);
                            ApplyMonsterClassFactor(single, chr);
                            if (single.Damage == 0)
                                single.Damage = 1;
                            break;
                        case 1:
                            single.Flags = 1;
                            single.Damage = unchecked((uint)formulae.RandomByLevel(chr));
                            if (target.IsMonster && _game.SpecialSpawns.HasRefObj(RefObjIDOf(target)))
                                single.Damage = FixedDamageOf(target);
                            break;
                        case 2:
                            single.Damage = FixedDamageOf(target);
                            break;
                        case 3:
                            single.Damage = unchecked((uint)formulae.CalcValueByType(chr, (ushort)(chr.WeaponTypeID >> 11)));
                            break;
                    }
                    single.States |= ApplyAbnormalStates(hit, target, chr, skill, shieldSkill);
                    ApplyDefenderBuffs(target, chr, skill, hit, single, true);
                    continue;
                }

                // 'ck': the caster's roll kills the target at once.
                ++result.Hit;
                if (!bNoAttack && chr.SkillBlock.Roll(hit.Critical, HitRollFlags(0x48, skill)))
                {
                    single.Kind = 0x86;
                    hit.Dies = true;
                    bDone = true;
                    continue;
                }

                single.PhyDamage = 0;
                single.MagDamage = 0;
                single.Damage = 0;
                single.States = 0;
                single.Kind = 0;
                ++hit.HitsLanded;
                switch (hit.DamageKind)
                {
                    case 0:
                        CalcSkillDamage(hit, single, chr, target, data, entry, shieldSkill, bNoAttack);
                        // A monster target with a fixed damage hit by a COS or a monster.
                        if (target.IsMonster && (chr.IsCos || chr.IsMonster) && _game.SpecialSpawns.HasRefObj(RefObjIDOf(target)))
                            single.Damage = FixedDamageOf(target);
                        ApplyMonsterClassFactor(single, chr);
                        if (single.Damage == 0)
                        {
                            if (!bNoAttack)
                            {
                                single.Damage = 1;
                            }
                            else if (skill.HasStateEffect)
                            {
                                if (hit.Threat == 0 && !p.Has(SkillSlot.Fe) && !p.Has(SkillSlot.Ca) && !p.Has(SkillSlot.Tb))
                                    hit.Threat = 1;
                                single.Flags |= 0x10;
                            }
                        }
                        break;
                    case 1:
                        single.Flags = 1;
                        single.Damage = unchecked((uint)formulae.RandomByLevel(chr));
                        if (target.IsMonster && _game.SpecialSpawns.HasRefObj(RefObjIDOf(target)))
                            single.Damage = FixedDamageOf(target);
                        break;
                    case 2:
                        single.Damage = FixedDamageOf(target);
                        break;
                    case 3:
                        single.Damage = unchecked((uint)formulae.CalcValueByType(chr, (ushort)(chr.WeaponTypeID >> 11)));
                        break;
                    case 4:
                        single.Damage = 1;
                        if (target.IsSiegeObjectOfType(2) || target.IsSiegeStruct)
                            single.Damage = unchecked((uint)formulae.RandomParamRangeA(chr));
                        break;
                }
                single.States |= ApplyAbnormalStates(hit, target, chr, skill, shieldSkill);

                // Without a shield: 'ko' knocks the target down (20 away), 'kb' back ([1] away).
                if (shieldSkill == null)
                {
                    if (p.Has(SkillSlot.Ko) && CanKnockDown(target) && entry.By04 == 0)
                    {
                        byte byRate = formulae.CalcLevelShareRate(target, p.GetU(SkillSlot.Ko, 0), p.GetU(SkillSlot.Ko, 1));
                        if (chr.SkillBlock.Roll(byRate, HitRollFlags(0x44, skill)))
                        {
                            single.Kind = 4;
                            bDone = true;
                            KnockTarget(ref place, ref region, chr, target, 20f);
                            SetKnockPlace(single, place, region);
                            SetTargetMove(hit, place, region, 8);
                            int nRecover = target.Ref is RefObjChar refChar ? refChar.KORecoverTime : 0;
                            uint dwTime = unchecked((uint)nRecover + (uint)skill.Ref.ActionActionDuration);
                            hit.MoveTime = (float)(dwTime / 1000.0 + 0.5);
                            StopActions(target);
                        }
                    }
                    if (p.Has(SkillSlot.Kb) && target.Ref is RefObjChar kbRef && (kbRef.Knockdown & 2) != 0 && single.Kind != 4
                        && entry.By04 == 0 && chr.SkillBlock.Roll(p.Get(SkillSlot.Kb, 0), HitRollFlags(0x45, skill)))
                    {
                        single.Kind = 5;
                        bDone = true;
                        KnockTarget(ref place, ref region, chr, target, p.GetU(SkillSlot.Kb, 1));
                        SetKnockPlace(single, place, region);
                        hit.MoveTime = 2f;
                        SetTargetMove(hit, place, region, 16);
                        StopActions(target);
                    }
                }

                ApplyDefenderBuffs(target, chr, skill, hit, single, false);

                // The threat of a monster: the damage, raised by 'tant' / 'tnt2', 'pwtt' / 'mwtt'
                // and the caster's parameter 187.
                if (target.IsMonster)
                {
                    hit.Threat += single.Damage;
                    uint dwThreat = hit.Threat;
                    int nTant = p.Has(SkillSlot.Tant) ? SkillSlot.Tant : p.Has(SkillSlot.Tnt2) ? SkillSlot.Tnt2 : 0;
                    if (nTant != 0)
                    {
                        uint dwRaised = unchecked((uint)(long)((p.GetU(nTant, 1) / 100.0 + 1.0) * dwThreat));
                        hit.Threat = unchecked(dwRaised + p.GetU(nTant, 0));
                    }
                    if (p.Has(SkillSlot.Pwtt))
                        hit.Threat = unchecked(hit.Threat + (uint)formulae.CalcWeaponPhyValue(chr, p.GetU(SkillSlot.Pwtt, 0)));
                    if (p.Has(SkillSlot.Mwtt))
                        hit.Threat = unchecked(hit.Threat + (uint)formulae.CalcWeaponMagValue(chr, p.GetU(SkillSlot.Mwtt, 0)));
                    hit.Threat = unchecked((uint)(long)((chr.GetParam(187) / 100.0 + 1.0) * hit.Threat));
                }

                hit.Damage = unchecked(hit.Damage + single.Damage);
                if (target.CurHP <= (int)hit.Damage)
                {
                    single.Kind |= 0x80;
                    hit.Dies = true;
                    bDone = true;
                    if (chr.BodyMode != 1 && target.LifeState == 1)
                        hit.KilledLiving = true;
                    data.TargetDied = 1;
                }
            }
        }
    }

    // The place of a knocked target in its hit.
    private static void SetKnockPlace(SkillSingleHit single, Vector3 place, RegionId region)
    {
        single.RegionID = region.Value;
        single.X = (int)place.X;
        single.Y = (int)place.Y;
        single.Z = (int)place.Z;
    }

    /// <summary>
    /// ShieldTakesHit: the shield of the target takes the hit first (its own hit, kind 7): the
    /// damage against the shield's 'pw' (also of the second skill, 'att' [4] percent), what the
    /// shield has left. True when the shield covers both the physical and the magical part ('pw'
    /// [0] bits 4 / 8): the hit itself is then void (kind 8). Else the shield's hit is void.
    /// </summary>
    private bool ShieldTakesHit(SkillTargetHit shieldHit, SkillSingleHit shieldSingle, SkillSingleHit single,
                                SkillAction shield, CharacterObject caster, CharacterObject target, SkillActionData data)
    {
        SkillData skill = data.Skill;
        SkillParams pw = shield.Data.Skill.Params;
        shieldSingle.Flags = single.Flags;
        shieldSingle.Kind = 7;
        if (shield.Data.WallHitsLeft != 0)
        {
            FormulaDefence defence = new(pw.GetU(SkillSlot.Pw, 0), pw.GetU(SkillSlot.Pw, 1), pw.GetU(SkillSlot.Pw, 2));
            Formulae formulae = _game.Formulae;
            byte byLevel = GetSkillMasteryLevel(caster, skill);
            shieldSingle.PhyDamage = unchecked((uint)formulae.CalcPhyDamageToObject(skill, caster, target, shieldSingle.Flags, byLevel, defence));
            int nMag = formulae.CalcMagDamageToObject(skill, caster, target, shieldSingle.Flags, byLevel, defence);
            shieldSingle.MagDamage = unchecked((uint)nMag);
            shieldSingle.Damage = unchecked(shieldSingle.PhyDamage + (uint)nMag);
            SkillData? second = null;
            if (skill.Params.Has(SkillSlot.Att) && skill.Params.Get(SkillSlot.Att, 4) != 0 && data.SecondSkill != null)
            {
                second = data.SecondSkill;
                int nPhy2 = formulae.CalcPhyDamageToObject(second, caster, target, shieldSingle.Flags, byLevel, defence);
                int nMag2 = formulae.CalcMagDamageToObject(second, caster, target, shieldSingle.Flags, byLevel, defence);
                shieldSingle.MagDamage = unchecked(shieldSingle.MagDamage + (uint)nMag2);
                shieldSingle.PhyDamage = unchecked(shieldSingle.PhyDamage + (uint)nPhy2);
                shieldSingle.Damage = unchecked(shieldSingle.Damage + PercentOf((uint)(nMag2 + nPhy2), skill.Params.GetU(SkillSlot.Att, 4)));
            }
            shieldHit.ShieldHit = true;
            shieldHit.Damage = unchecked(shieldHit.Damage + shieldSingle.Damage);
            int nLeft = unchecked((int)(shield.Data.WallHitsLeft - shieldHit.Damage));
            shieldSingle.ShieldLeft = unchecked((ushort)(nLeft < 0 ? 0 : nLeft));
            shieldSingle.Shield1C = unchecked((ushort)pw.GetU(SkillSlot.Pw, 1));
            if (shield.Data.WallHitsLeft <= shieldHit.Damage)
                shieldSingle.Kind |= 0x80;
            bool bPhyCovered = true, bMagCovered = true;
            bool bAtt = skill.Params.Has(SkillSlot.Att);
            uint dwAtt = bAtt ? skill.Params.GetU(SkillSlot.Att, 0) : 0;
            uint dwPw = pw.GetU(SkillSlot.Pw, 0);
            if (bAtt && (dwAtt & 4) != 0 && (dwPw & 4) == 0)
                bPhyCovered = false;
            if ((bAtt && (dwAtt & 8) != 0) || second != null)
            {
                if ((dwPw & 8) == 0)
                    bMagCovered = false;
            }
            if (bPhyCovered && bMagCovered)
            {
                single.Kind = 8;
                return true;
            }
        }
        shieldSingle.Kind = 8;
        return false;
    }

    /// <summary>
    /// CalcSkillDamage: the physical and magical damage of the skill on the target for the damage
    /// kind 0 ('da' on a knocked down target, no physical part for a target entry of by04 1, the
    /// shield's 'pw' bits), the second skill ('att' [4] percent), 'lfst' (the absorb replaces the
    /// sum), 'pdmg' / 'pdm2' (added), 'atca' (raised against the target's abnormal states) and the
    /// target entry's percent.
    /// </summary>
    private void CalcSkillDamage(SkillTargetHit hit, SkillSingleHit single, CharacterObject caster, CharacterObject target,
                                 SkillActionData data, SkillTarget entry, SkillData? shieldSkill, bool bNoAttack)
    {
        SkillData skill = data.Skill;
        SkillParams p = skill.Params;
        Formulae formulae = _game.Formulae;
        if (bNoAttack)
        {
            single.PhyDamage = 0;
            single.MagDamage = 0;
        }
        else
        {
            byte byLevel = GetSkillMasteryLevel(caster, skill);
            single.PhyDamage = unchecked((uint)formulae.CalcPhyDamage(skill, target, single.Flags, caster, byLevel, skill));
            single.MagDamage = unchecked((uint)formulae.CalcMagDamage(skill, target, single.Flags, caster, byLevel, skill));
            if (p.Has(SkillSlot.Da) && target.MotionState == 8)
            {
                single.PhyDamage = PercentOf(p.GetU(SkillSlot.Da, 0), single.PhyDamage);
                single.MagDamage = PercentOf(p.GetU(SkillSlot.Da, 0), single.MagDamage);
            }
        }
        if (entry.By04 == 1)
            single.PhyDamage = 0;
        if (shieldSkill != null)
        {
            uint dwPw = shieldSkill.Params.GetU(SkillSlot.Pw, 0);
            if ((dwPw & 4) != 0)
                single.PhyDamage = 0;
            if ((dwPw & 8) != 0)
                single.MagDamage = 0;
        }
        single.Damage = unchecked(single.PhyDamage + single.MagDamage);

        SkillData? second = data.SecondSkill;
        if (p.Has(SkillSlot.Att) && p.Get(SkillSlot.Att, 4) != 0 && second != null)
        {
            int nPhy2 = 0, nMag2 = 0, nSum2 = 0;
            if (!bNoAttack)
            {
                // The mastery level: at most 90, unless the second skill's is above 90 too.
                byte byLevel = GetSkillMasteryLevel(caster, skill);
                if (byLevel > 90)
                {
                    byLevel = 90;
                    byte byLevel2 = GetSkillMasteryLevel(caster, second);
                    if (byLevel2 > 90)
                        byLevel = byLevel2;
                }
                nPhy2 = formulae.CalcPhyDamage(second, target, single.Flags, caster, byLevel, skill);
                nMag2 = formulae.CalcMagDamage(second, target, single.Flags, caster, byLevel, skill);
                if (p.Has(SkillSlot.Da) && target.MotionState == 8)
                {
                    uint dwDa = p.GetU(SkillSlot.Da, 0);
                    nPhy2 = unchecked((int)PercentOf(dwDa, (uint)nPhy2));
                    nMag2 = unchecked((int)PercentOf(dwDa, (uint)nMag2));
                }
                if (entry.By04 == 1)
                    nPhy2 = 0;
                if (shieldSkill != null)
                {
                    uint dwPw = shieldSkill.Params.GetU(SkillSlot.Pw, 0);
                    if ((dwPw & 4) != 0)
                        nPhy2 = 0;
                    if ((dwPw & 8) != 0)
                        nMag2 = 0;
                }
                nSum2 = nPhy2 + nMag2;
            }
            hit.States |= ApplyAbnormalStates(hit, target, caster, second, shieldSkill);
            single.PhyDamage = unchecked(single.PhyDamage + (uint)nPhy2);
            single.MagDamage = unchecked(single.MagDamage + (uint)nMag2);
            single.Damage = unchecked(single.Damage + PercentOf((uint)nSum2, p.GetU(SkillSlot.Att, 4)));
        }

        // A magical part ends the status 7 (mask bit 0x80).
        if (single.MagDamage != 0 && (target.AbnormalMask & 0x80) != 0)
            target.Abnormal.RemoveStatus(_game, 7);

        if (p.Has(SkillSlot.Lfst))
        {
            single.Damage = unchecked((uint)formulae.CalcAbsorb(skill, target, caster, entry.By05));
            return;
        }
        if (p.Has(SkillSlot.Pdmg))
        {
            uint? dwParamID = p.Has(SkillSlot.GetSAAA) ? p.GetU(SkillSlot.GetSAAA, 0) : null;
            single.Damage = unchecked(single.Damage + (uint)formulae.CalcLevelReducedValue(dwParamID, target, p.Get(SkillSlot.Pdmg, 0), caster));
        }
        else if (p.Has(SkillSlot.Pdm2))
        {
            single.Damage = unchecked(single.Damage + (uint)formulae.GetMaxHPPercent(target, p.GetU(SkillSlot.Pdm2, 0)));
        }
        if (p.Has(SkillSlot.Atca) && (target.AbnormalMask & p.GetU(SkillSlot.Atca, 0)) != 0)
            single.Damage = unchecked((uint)(long)((p.GetU(SkillSlot.Atca, 1) / 100.0 + 1.0) * single.Damage));
        single.Damage = PercentOf(single.Damage, entry.By05);
    }

    /// <summary>ApplyMonsterClassFactor: a monster caster scales the damage by its class (CGObjChar::GetMonsterClassFactor).</summary>
    private static void ApplyMonsterClassFactor(SkillSingleHit single, CharacterObject caster)
    {
        if (caster is MonsterObject mob)
            single.Damage = unchecked((uint)(long)(GetMonsterClassFactor(mob) * (double)single.Damage));
    }

    /// <summary>
    /// CGObjChar::GetMonsterClassFactor (SkillGlobal.cpp): the type (0: 1, 1: 1.3, another logs and
    /// counts 1), clamped to 0.1 .. 10, then by the class (4 .. 6: 1.5 times, 7: 1.8 times, 0 / 1
    /// / 3 / 8 as it is, another 1).
    /// </summary>
    public static float GetMonsterClassFactor(MonsterObject mob)
    {
        float fFactor;
        switch (mob.Type)
        {
            case 0:
                fFactor = 1.0f;
                break;
            case 1:
                fFactor = 1.3f;
                break;
            default:
                Diagnostics.Log(0x2000001, "Unknown Monster Type Detected!!!!!!!!!!");
                fFactor = 1.0f;
                break;
        }
        if (fFactor < (double)0.1f)
            fFactor = 0.1f;
        else if (fFactor >= 10.0f)
            fFactor = 10.0f;
        return mob.Class switch
        {
            0 or 1 or 3 or 8 => fFactor,
            4 or 5 or 6 => (float)(fFactor * 1.5),
            7 => (float)(fFactor * (double)1.8f),
            _ => 1.0f,
        };
    }

    /// <summary>
    /// KnockTarget: the new place of a knocked target, <paramref name="fDistance"/> along the X / Z
    /// direction from the caster to the target, from the place saved before the hits (updated).
    /// </summary>
    private static void KnockTarget(ref Vector3 place, ref RegionId region, CharacterObject caster, CharacterObject target, float fDistance)
    {
        Vector3 dir = RegionId.Offset(caster.Place.Position, caster.Place.Region, target.Place.Position, target.Place.Region);
        dir.Y = 0f;
        float fLength = dir.Length();
        if (fLength > 0f)
            dir /= fLength;
        place.X = dir.X * fDistance + place.X;
        place.Y = place.Y + dir.Y * fDistance;
        place.Z = place.Z + fDistance * dir.Z;
        RegionId.Normalize(ref place, ref region);
    }

    /// <summary>SetTargetMove: the target moves to the place (and updates its cast); its motion becomes <paramref name="byMoveKind"/>.</summary>
    private static void SetTargetMove(SkillTargetHit hit, Vector3 place, RegionId region, byte byMoveKind)
    {
        hit.Position = place;
        hit.Moves = true;
        hit.RegionID = region.Value;
        hit.UpdateCast = true;
        hit.SetsMotion = true;
        hit.MoveKind = byMoveKind;
        hit.NextMotion = 0;
    }

    // ------------------------------------------------------------------------------------------
    // ApplyHitResult

    /// <summary>
    /// sSkillActorData::ApplyHitResult (sub_593800): the result of a hurting skill on every target:
    /// 'dmgt' drains HP / MP to the caster, a shield loses the damage of its hits, else a sitting
    /// target stands up and the target takes the damage (all its HP when it dies; TakeDamage with
    /// the threat); unless the target is under status 24 the hit ends its status 6 (standing up)
    /// and by a 25 % roll its status 14. Every target gets the states of its hits (ApplyStatus). A
    /// knocked target updates its cast, moves to its new place and gets the knock's motion; a
    /// player target has state byte 0x13 cleared.
    /// </summary>
    /// <remarks>
    /// The hits of the caster roll the wear of its equipment first (RollBeserkState 0). Per target
    /// the damage return, the link share and (a player target of a party sharing the experience)
    /// a copy of the party split for each living member are delivered; a player caster's damage
    /// above 1 recovers its 'lkdh' links (RecoverLinks); the target's landed and blocked hits roll
    /// the wear of its equipment (RollBeserkState 1 / 2). The damage event of a monster's AI
    /// (event 2) goes to its tactics, its threat shared first by a player caster's 'lkag' link
    /// (ShareDamageWithLink).
    /// </remarks>
    private void ApplyHitResult(CharacterObject chr, SkillAction action)
    {
        SkillActionData data = action.Data;
        SkillHitResult result = data.HitResult!;
        SkillData skill = data.Skill;
        SkillParams p = skill.Params;
        if (result.Hit != 0)
            RollBeserkState(chr, 0, result.Hit);
        foreach (SkillTargetHit hit in result.Targets)
        {
            if (FindChar(hit.TargetID) is not { } target)
                continue;

            DeliverDamageReturn(hit.DamageReturn);
            hit.DamageReturn = null;
            DeliverDamageReturn(hit.LinkShare);
            hit.LinkShare = null;
            if (hit.PartySplit is { } split && target is PlayerCharacter splitTarget)
            {
                if (splitTarget.Party is { } party && (party.Type & Social.Parties.Party.TypeShareExp) != 0)
                {
                    // Every living member of the split gets its own copy of the block.
                    foreach (uint dwJID in split.JIDs)
                    {
                        if (_game.FindPlayerByJID(dwJID) is { LifeState: 1 } member)
                            member.SkillBlock.DamageReturns.Add(split.Copy());
                    }
                }
                hit.PartySplit = null;
            }

            if (skill.IsHurting)
            {
                if (p.Has(SkillSlot.Dmgt))
                {
                    int nHP = 0, nMP = 0;
                    if (p.Get(SkillSlot.Dmgt, 0) != 0)
                        nHP = DrainShare(p.GetU(SkillSlot.Dmgt, 0), hit.Damage, target.CurHP);
                    if (p.Get(SkillSlot.Dmgt, 1) != 0)
                        nMP = DrainShare(p.GetU(SkillSlot.Dmgt, 1), hit.Damage, target.CurMP);
                    if (nHP != 0 || nMP != 0)
                        chr.Recover(nHP, nMP, 0x40);
                }
                if (hit.ShieldHit)
                {
                    // The hit of the target's shield: its wall loses the damage.
                    if (target.SkillBlock.ShieldBuff is { } shield)
                    {
                        uint dwLeft = shield.Data.WallHitsLeft;
                        shield.Data.WallHitsLeft = dwLeft < hit.Damage ? 0 : dwLeft - hit.Damage;
                    }
                }
                else
                {
                    if ((target.AbnormalMask & 0x40) == 0 && target.MotionState == 4 && target is PlayerCharacter sitting)
                        sitting.ChangeMotion(0);
                    if (chr is PlayerCharacter killer && hit.KilledLiving)
                        GiveKillHwanPoints(killer, target, hit.TargetID);
                    uint dwAmount = hit.Dies ? unchecked((uint)target.CurHP) : hit.Damage;
                    target.TakeDamage(_game, chr, unchecked((int)dwAmount), unchecked((int)hit.Threat), CharacterObject.HitKindSkill);
                    if (chr is PlayerCharacter && dwAmount > 1)
                        RecoverLinks(chr, dwAmount);
                    uint dwMask = target.AbnormalMask;
                    if ((dwMask & 0x1000000) == 0)
                    {
                        if ((dwMask & 0x40) != 0)
                        {
                            target.Abnormal.RemoveStatus(_game, 6);
                            target.SetMotionState(0, 0xFF, 0f);
                        }
                        if ((target.AbnormalMask & 0x4000) != 0 && target.SkillBlock.Roll(25, 0x10000000))
                            target.Abnormal.RemoveStatus(_game, 14);
                    }
                }
            }

            ApplyStatus(hit, target);
            if (hit.HitsLanded != 0)
                RollBeserkState(target, 1, hit.HitsLanded);
            if (hit.Blocked != 0)
                RollBeserkState(target, 2, hit.Blocked);

            if (hit.UpdateCast)
                UpdateCast(target);
            if (hit.Moves)
            {
                Vector3 offset = RegionId.Offset(target.Place.Position, target.Place.Region, hit.Position, new RegionId(hit.RegionID));
                target.MoveBy(offset);
            }
            if (hit.SetsMotion)
                target.SetMotionState(hit.MoveKind, hit.NextMotion, hit.MoveTime);

            if (target.IsMonster)
            {
                // SKILL_DAMAGE_EVENT: the attacker ('dtnt' with a main target: the main target), the
                // damage, the threat less 'dtnt' and the weapon parts of 'pwdt' / 'mwdt'.
                Ai.Tactics.AiDamageEvent ev = new()
                {
                    SourceID = p.Has(SkillSlot.Dtnt) && action.Targets.MainTargetID != 0 ? action.Targets.MainTargetID : chr.GameID,
                    Damage = unchecked((int)hit.Damage),
                    Aggro = unchecked((int)hit.Threat),
                };
                if (chr is PlayerCharacter)
                    ShareDamageWithLink(chr, target, ref ev.Aggro);
                if (p.Has(SkillSlot.Dtnt))
                {
                    ev.Aggro = unchecked(ev.Aggro - p.Get(SkillSlot.Dtnt, 0));
                    ev.AggroPercent = unchecked(ev.AggroPercent - p.Get(SkillSlot.Dtnt, 1));
                }
                if (p.Has(SkillSlot.Pwdt))
                    ev.Aggro = unchecked(ev.Aggro - _game.Formulae.CalcWeaponPhyValue(chr, p.GetU(SkillSlot.Pwdt)));
                if (p.Has(SkillSlot.Mwdt))
                    ev.Aggro = unchecked(ev.Aggro - _game.Formulae.CalcWeaponMagValue(chr, p.GetU(SkillSlot.Mwdt)));
                if (hit.Damage != 0 || ev.Aggro != 0 || ev.AggroPercent != 0)
                    (target as Objects.Npc.NpcObject)?.Tactics?.OnEvent(2, 0, 0, ev);
            }
            else if (target is PlayerCharacter pc)
            {
                pc.ClearStateByte13();
            }
        }
    }

    /// <summary>DrainShare: the 'dmgt' percent of the damage, at most what the target has.</summary>
    private static int DrainShare(uint dwPercent, uint dwDamage, int nAvailable)
    {
        int nShare = (int)(dwPercent / 100.0 * dwDamage);
        return nShare > nAvailable ? nAvailable : nShare;
    }
}
