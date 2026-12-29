using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The parameters and effects of an engaged skill (the three parts at the end of EngageSkill,
/// ZoeZoeRnd.cpp): sSkillActor::ApplyCharParams (sub_594AC0), ApplyEffects (sub_593F50) and
/// AddParamStatus (sub_596960), with the heals (CGCharSkillBlock::ApplyHeal / ApplyActionHeal).
/// </summary>
/// <remarks>
/// The modifiers of an action go to the character's parameter keeper under the action's key
/// (the original passes the action's address); they leave with the action (RemoveFromAllAndNotify).
/// A buff held as target sets the slot of its link kind ('lkdr' / 'lkdh' / 'lkdd' / 'lkag' /
/// 'abnb', the first one) and the stone of 'stns'; a heal by a player tells the AI squad of the
/// healed character (OnHeal).
/// </remarks>
public sealed partial class SkillEngine
{
    // SetValue (sub_4B3510 with the action as the key): the unsigned value as a float.
    private static void SetValue(CharacterObject chr, SkillAction action, ushort wID, ParamCategory kind, uint dwValue) =>
        chr.Params.Set(wID, kind, action.ParamKey, (float)(double)dwValue);

    // SetNegValue: the value negated before the float store.
    private static void SetNegValue(CharacterObject chr, SkillAction action, ushort wID, ParamCategory kind, uint dwValue) =>
        chr.Params.Set(wID, kind, action.ParamKey, (float)-(double)dwValue);

    // SetValueBySixBits ('reat' / 'bgra'): the bits 0x01 .. 0x20 of [0]'s low byte give the
    // parameters wFirstID .. wFirstID + 5 (base) the value [1].
    private static void SetValueBySixBits(CharacterObject chr, SkillAction action, SkillParams p, int nSlot, ushort wFirstID)
    {
        byte byBits = unchecked((byte)p.GetU(nSlot, 0));
        for (int i = 0; i < 6; ++i)
        {
            if ((byBits & (1 << i)) != 0)
                SetValue(chr, action, (ushort)(wFirstID + i), ParamCategory.Base, p.GetU(nSlot, 1));
        }
    }

    // SetValueByKindBits ('dru2' / 'br' / 'dar' / 'odar'): [0] holds 4 or 8 and 1 or 2; 4 & 1, 4 &
    // 2, 8 & 1, 8 & 2 give the parameters wFirstID .. wFirstID + 3 the value [1].
    private static void SetValueByKindBits(CharacterObject chr, SkillAction action, SkillParams p, int nSlot, ushort wFirstID, ParamCategory kind, bool bNegative)
    {
        ReadOnlySpan<uint> masks = [4, 1, 4, 2, 8, 1, 8, 2];
        uint dwFlags = p.GetU(nSlot, 0);
        for (int i = 0; i < 4; ++i)
        {
            if ((dwFlags & masks[2 * i]) == 0 || (dwFlags & masks[2 * i + 1]) == 0)
                continue;
            if (bNegative)
                SetNegValue(chr, action, (ushort)(wFirstID + i), kind, p.GetU(nSlot, 1));
            else
                SetValue(chr, action, (ushort)(wFirstID + i), kind, p.GetU(nSlot, 1));
        }
    }

    // SetReducedRecovery ('pmhp' / 'pmmp' of [3] 2): the parameter loses [1] (base), else [2]
    // (rate). True when the parameter applies (even with both values 0).
    private static bool SetReducedRecovery(CharacterObject chr, SkillAction action, SkillParams p, int nSlot, ushort wID)
    {
        if (!p.Has(nSlot) || p.GetU(nSlot, 3) != 2)
            return false;
        if (p.Get(nSlot, 1) != 0)
            SetNegValue(chr, action, wID, ParamCategory.Base, p.GetU(nSlot, 1));
        else if (p.Get(nSlot, 2) != 0)
            SetNegValue(chr, action, wID, ParamCategory.Rate, p.GetU(nSlot, 2));
        return true;
    }

    // ApplySelfBuffParams (holder 1): the marks and modifiers of a buff on its caster. False when
    // a player's 'reqi' items are not there.
    private bool ApplySelfBuffParams(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillBlock block = chr.SkillBlock;
        SkillParams p = skill.Params;
        if (p.Has(SkillParams.ReqiSlot(0)) && chr is PlayerCharacter && !HasRequiredItems(chr, skill, true, bAvatarByType: true))
            return false;
        if (p.Has(SkillSlot.Skc) && p.Get(SkillSlot.Skc) != 0)
            block.Breakable.Add(action);
        if (p.Has(SkillSlot.Onff))
            chr.Params.Set(26, ParamCategory.Percent, action.ParamKey, 0f);
        if (p.Has(SkillSlot.Rpkt))
            block.Action1F8 = action;
        if (p.Has(SkillSlot.Dgmp))
            block.ManaShieldBuff = action;
        if (p.Has(SkillSlot.Expi))
        {
            SetValue(chr, action, 185, ParamCategory.Base, p.GetU(SkillSlot.Expi, 0));
            SetValue(chr, action, 186, ParamCategory.Base, p.GetU(SkillSlot.Expi, 1));
        }
        if (p.Has(SkillSlot.Expu))
        {
            if (p.Get(SkillSlot.Expu, 0) != 0)
                SetValue(chr, action, 186, ParamCategory.Base, p.GetU(SkillSlot.Expu, 0));
            if (p.Get(SkillSlot.Expu, 1) != 0)
                SetValue(chr, action, 202, ParamCategory.Base, p.GetU(SkillSlot.Expu, 1));
        }
        if (p.Has(SkillSlot.Tant) && KindOf(skill) == 3)
            SetValue(chr, action, 187, ParamCategory.Base, p.GetU(SkillSlot.Tant, 1));
        return true;
    }

    // ApplyTargetBuffParams (holder 2): the links of 'lnks' and the stone of 'stns'.
    private void ApplyTargetBuffParams(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillParams p = skill.Params;
        SkillBlock block = chr.SkillBlock;
        if (p.Has(SkillSlot.Lnks))
        {
            if (p.Has(SkillSlot.Lkdr))
                block.AddLink(action);
            else if (p.Has(SkillSlot.Lkdh))
                block.AddPartyLink(action);
            else if (p.Has(SkillSlot.Lkdd))
                block.PartySplitBuff = action;
            else if (p.Has(SkillSlot.Lkag))
                block.ThreatLink = action;
            else if (p.Has(SkillSlot.Abnb))
                block.AbnormalReturnBuff = action;
        }
        if (p.Has(SkillSlot.Stns))
        {
            // 'stns' [1] percent of the maximum HP, the original's 64-bit truncation.
            action.Data.Stone = new SkillStone
            {
                StartTime = Now,
                Damage = unchecked((uint)(long)(chr.MaxHP * (p.GetU(SkillSlot.Stns, 1) / 100.0))),
            };
            chr.SkillBlock.StoneBuff = action;
        }
    }

    // CalcStatBonus ('stri' / 'inti'): the bonus plus [0], at most [1] percent of the parameter.
    private static float CalcStatBonus(CharacterObject chr, SkillParams p, int nSlot, uint dwBase, ushort wParam)
    {
        float fValue = (float)((double)dwBase + p.GetU(nSlot, 0));
        if (p.Get(nSlot, 1) != 0)
        {
            int nStat = (int)chr.GetParam(wParam);
            float fCap = (float)(p.GetU(nSlot, 1) / 100.0 * nStat);
            if (fCap < fValue)
                fValue = fCap;
        }
        return fValue;
    }

    /// <summary>
    /// sSkillActor::ApplyCharParams (sub_594AC0): the marks and modifiers of the action on the
    /// character. The holder's part (the caster's: a player's missing 'reqi' items switch the
    /// action off and nothing more applies; the target's: the stone), 'stri' / 'inti' (not the
    /// caster of a link), 'spda' (a player's shield), the damage return slot of 'dmgr', 'defp' /
    /// 'defr' / 'ar', the stat modifiers ('cr' .. 'dcmp'), the speeds ('hste' / 'hst2' / 'hst3'),
    /// the hide, the detect slots, 'msid'; the keeper is updated, the speeds and (a change of a
    /// player, unless <paramref name="bNoStatsSend"/>) the stats sent; then 'spi', 'hwit', 'msr'
    /// (the +2F8 action), 'bldr' (the block return buff) and the 'setv' values of the block.
    /// </summary>
    private void ApplyCharParams(CharacterObject chr, SkillAction action, bool bNoStatsSend)
    {
        SkillActionData data = action.Data;
        SkillData skill = data.Skill;
        SkillParams p = skill.Params;
        SkillBlock block = chr.SkillBlock;
        bool bChanged = false;
        if (data.Holder == SkillHolder.Caster)
        {
            if (!ApplySelfBuffParams(chr, action, skill))
            {
                action.Active = 0;
                return;
            }
        }
        else if (data.Holder == SkillHolder.Target)
        {
            ApplyTargetBuffParams(chr, action, skill);
        }

        if (!p.Has(SkillSlot.Lnks) || data.Holder != SkillHolder.Caster)
        {
            if (p.Has(SkillSlot.Stri))
            {
                chr.Params.Set(1, ParamCategory.Base, action.ParamKey, CalcStatBonus(chr, p, SkillSlot.Stri, data.StrBonus, 1));
                bChanged = true;
            }
            if (p.Has(SkillSlot.Inti))
            {
                chr.Params.Set(2, ParamCategory.Base, action.ParamKey, CalcStatBonus(chr, p, SkillSlot.Inti, data.IntBonus, 2));
                bChanged = true;
            }
        }

        // 'spda': the physical defense of the shield lowers 5 by [0] and raises 13 / 14 by [1] percent.
        if (p.Has(SkillSlot.Spda) && chr is PlayerCharacter && chr.GetInventoryItem(7) is InventoryItem shield)
        {
            float fShieldPD = shield.Stats?.PD ?? 0f;
            int nDefense = (int)(p.GetU(SkillSlot.Spda, 0) * (double)fShieldPD / 100.0);
            int nAttack = (int)(p.GetU(SkillSlot.Spda, 1) * (double)fShieldPD / 100.0);
            if (nDefense > 0)
                chr.Params.Set(5, ParamCategory.Base, action.ParamKey, (float)-(double)nDefense);
            if (nAttack > 0)
            {
                float fAttack = nAttack;
                chr.Params.Set(13, ParamCategory.Base, action.ParamKey, fAttack);
                chr.Params.Set(14, ParamCategory.Base, action.ParamKey, fAttack);
            }
            bChanged = true;
        }

        if (p.Has(SkillSlot.Dmgr))
        {
            if (skill.Ref.BasicActivity != 0)
                block.DamageReturnBuff2 = action;
            else
                block.DamageReturnBuff = action;
        }

        // 'defp': 5 / 6 get the bonuses plus [0] / [1], each at most [2] percent of the parameter.
        if (p.Has(SkillSlot.Defp))
        {
            uint dwFirst = unchecked(p.GetU(SkillSlot.Defp, 0) + data.DefBonus1);
            uint dwSecond = unchecked(data.DefBonus2 + p.GetU(SkillSlot.Defp, 1));
            if (p.Get(SkillSlot.Defp, 2) != 0)
            {
                double dRate = p.GetU(SkillSlot.Defp, 2) / 100.0;
                uint dwCapFirst = unchecked((uint)(long)(chr.Params.GetValue(5) * dRate));
                uint dwCapSecond = unchecked((uint)(long)(chr.Params.GetValue(6) * dRate));
                if (dwFirst > dwCapFirst)
                    dwFirst = dwCapFirst;
                if (dwSecond > dwCapSecond)
                    dwSecond = dwCapSecond;
            }
            SetValue(chr, action, 5, ParamCategory.Base, dwFirst);
            SetValue(chr, action, 6, ParamCategory.Base, dwSecond);
            bChanged = true;
        }
        if (p.Has(SkillSlot.Defr))
        {
            SetValue(chr, action, 5, ParamCategory.Rate, p.GetU(SkillSlot.Defr, 0));
            SetValue(chr, action, 6, ParamCategory.Rate, p.GetU(SkillSlot.Defr, 1));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Ar))
        {
            SetValue(chr, action, 7, ParamCategory.Base, p.GetU(SkillSlot.Ar, 0));
            SetValue(chr, action, 8, ParamCategory.Base, p.GetU(SkillSlot.Ar, 1));
            bChanged = true;
        }
        if (ApplyStatParams(chr, action, skill))
            bChanged = true;
        ApplySpeedParams(chr, action, skill);
        if (p.Has(SkillSlot.Hide))
            ApplyHideParams(chr, action, skill);
        if (p.Has(SkillSlot.Dtt))
            block.Action21C = action;
        if (p.Has(SkillSlot.Dttp) && data.Holder == SkillHolder.Target)
            block.Action220 = action;
        if (p.Has(SkillSlot.Msid))
            SetValue(chr, action, 188, ParamCategory.Base, p.GetU(SkillSlot.Msid, 0));

        chr.Params.Update();
        if (p.Has(SkillSlot.Hste) || p.Has(SkillSlot.Hst2) || p.Has(SkillSlot.Hst3))
            chr.UpdateSpeed();
        if (bChanged && chr is PlayerCharacter && !bNoStatsSend)
            chr.SendCharStats();

        if (p.Has(SkillSlot.Spi))
            SetValue(chr, action, 194, ParamCategory.Base, p.GetU(SkillSlot.Spi, 0));
        if (p.Has(SkillSlot.Hwit))
            SetValue(chr, action, 195, ParamCategory.Base, p.GetU(SkillSlot.Hwit, 0));
        if (p.Has(SkillSlot.Msr))
        {
            SetValue(chr, action, 196, ParamCategory.Base, p.GetU(SkillSlot.Msr, 0));
            SetValue(chr, action, 197, ParamCategory.Base, p.GetU(SkillSlot.Msr, 1));
            block.Action2F8 = action;
        }
        if (p.Has(SkillSlot.Bldr))
        {
            SetValue(chr, action, 198, ParamCategory.Base, p.GetU(SkillSlot.Bldr, 0));
            SetValue(chr, action, 199, ParamCategory.Base, p.GetU(SkillSlot.Bldr, 1));
            SetValue(chr, action, 200, ParamCategory.Base, p.GetU(SkillSlot.Bldr, 2));
            block.BlockReturnBuff = action;
        }
        AddSkillParams(chr, skill);
    }

    /// <summary>
    /// CGCharSkillBlock::AddSkillParams (sub_5A02E0): the 'setv' entries of the skill (up to five,
    /// the first missing ends them) become the block's active values by their ID ([0]), the value
    /// [1] being what FindParam's callers read.
    /// </summary>
    public static void AddSkillParams(CharacterObject chr, SkillData skill)
    {
        if (!skill.Params.Has(SkillParams.SetvSlot(0)))
            return;
        for (int i = 0; i < 5; ++i)
        {
            int nSlot = SkillParams.SetvSlot(i);
            if (!skill.Params.Has(nSlot))
                break;
            chr.SetSkillParamValue(skill.Params.GetU(nSlot, 0), skill.Params.GetU(nSlot, 1));
        }
    }

    // ApplyStatParams: the stat modifiers between 'cr' and 'dcmp' (in the order of the binary).
    // True when one of them changes a stat the character sends.
    private bool ApplyStatParams(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillParams p = skill.Params;
        bool bChanged = false;
        if (p.Has(SkillSlot.Cr) && skill.Ref.BasicActivity == 0)
        {
            if (p.Get(SkillSlot.Cr, 0) != 0)
                SetValue(chr, action, 12, ParamCategory.Base, p.GetU(SkillSlot.Cr, 0));
            if (p.Get(SkillSlot.Cr, 1) != 0)
                SetValue(chr, action, 12, ParamCategory.Rate, p.GetU(SkillSlot.Cr, 1));
        }
        if (p.Has(SkillSlot.Hpi))
        {
            SetValue(chr, action, 3, ParamCategory.Rate, p.GetU(SkillSlot.Hpi, 1));
            SetValue(chr, action, 3, ParamCategory.Base, p.GetU(SkillSlot.Hpi, 0));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Mpi))
        {
            SetValue(chr, action, 4, ParamCategory.Rate, p.GetU(SkillSlot.Mpi, 1));
            SetValue(chr, action, 4, ParamCategory.Base, p.GetU(SkillSlot.Mpi, 0));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Reat))
            SetValueBySixBits(chr, action, p, SkillSlot.Reat, 145);
        if (p.Has(SkillSlot.Bgra))
            SetValueBySixBits(chr, action, p, SkillSlot.Bgra, 27);
        if (p.Has(SkillSlot.Real))
            chr.SkillBlock.UpdateStatusResist(p.GetU(SkillSlot.Real, 0), action.Data.ActionID, p.GetU(SkillSlot.Real, 2), p.GetU(SkillSlot.Real, 1), false);
        if (p.Has(SkillSlot.Hr))
        {
            SetValue(chr, action, 11, ParamCategory.Rate, p.GetU(SkillSlot.Hr, 1));
            SetValue(chr, action, 11, ParamCategory.Base, p.GetU(SkillSlot.Hr, 0));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Er))
        {
            SetValue(chr, action, 9, ParamCategory.Base, p.GetU(SkillSlot.Er, 0));
            SetValue(chr, action, 9, ParamCategory.Rate, p.GetU(SkillSlot.Er, 1));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Ru))
            SetValue(chr, action, 33, ParamCategory.Base, p.GetU(SkillSlot.Ru, 0));
        if (p.Has(SkillSlot.Terd))
        {
            SetNegValue(chr, action, 9, ParamCategory.Base, p.GetU(SkillSlot.Terd, 0));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Thrd))
        {
            SetNegValue(chr, action, 11, ParamCategory.Base, p.GetU(SkillSlot.Thrd, 0));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Tpdd))
        {
            SetNegValue(chr, action, 5, ParamCategory.Rate, p.GetU(SkillSlot.Tpdd, 0));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Tpad))
        {
            SetNegValue(chr, action, 13, ParamCategory.Rate, p.GetU(SkillSlot.Tpad, 0));
            SetNegValue(chr, action, 14, ParamCategory.Rate, p.GetU(SkillSlot.Tpad, 0));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Irgc))
        {
            SetValue(chr, action, 25, ParamCategory.Rate, p.GetU(SkillSlot.Irgc, 0));
            SetValue(chr, action, 26, ParamCategory.Rate, p.GetU(SkillSlot.Irgc, 1));
        }
        if (p.Has(SkillSlot.Dru))
        {
            SetValue(chr, action, 128, ParamCategory.Base, p.GetU(SkillSlot.Dru, 0));
            SetValue(chr, action, 129, ParamCategory.Base, p.GetU(SkillSlot.Dru, 0));
            SetValue(chr, action, 130, ParamCategory.Base, p.GetU(SkillSlot.Dru, 1));
            SetValue(chr, action, 131, ParamCategory.Base, p.GetU(SkillSlot.Dru, 1));
        }
        if (p.Has(SkillSlot.Dru2))
            SetValueByKindBits(chr, action, p, SkillSlot.Dru2, 128, ParamCategory.Base, false);
        if (p.Has(SkillSlot.Apau))
        {
            SetValue(chr, action, 13, ParamCategory.Base, p.GetU(SkillSlot.Apau, 0));
            SetValue(chr, action, 14, ParamCategory.Base, p.GetU(SkillSlot.Apau, 0));
            SetValue(chr, action, 15, ParamCategory.Base, p.GetU(SkillSlot.Apau, 1));
            SetValue(chr, action, 16, ParamCategory.Base, p.GetU(SkillSlot.Apau, 1));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Apru))
        {
            SetValue(chr, action, 13, ParamCategory.Rate, p.GetU(SkillSlot.Apru, 0));
            SetValue(chr, action, 14, ParamCategory.Rate, p.GetU(SkillSlot.Apru, 0));
            SetValue(chr, action, 15, ParamCategory.Rate, p.GetU(SkillSlot.Apru, 1));
            SetValue(chr, action, 16, ParamCategory.Rate, p.GetU(SkillSlot.Apru, 1));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Dcri))
            SetValue(chr, action, 57, ParamCategory.Base, p.GetU(SkillSlot.Dcri, 0));
        if (p.Has(SkillSlot.Br))
            SetValueByKindBits(chr, action, p, SkillSlot.Br, 136, ParamCategory.Base, false);
        if (p.Has(SkillSlot.Dar))
            SetValueByKindBits(chr, action, p, SkillSlot.Dar, 132, ParamCategory.Base, false);
        if (p.Has(SkillSlot.Odar))
            SetValueByKindBits(chr, action, p, SkillSlot.Odar, 174, ParamCategory.Multiply, true);
        if (SetReducedRecovery(chr, action, p, SkillSlot.Pmhp, 3))
            bChanged = true;
        if (SetReducedRecovery(chr, action, p, SkillSlot.Pmmp, 4))
            bChanged = true;
        if (p.Has(SkillSlot.Pmdg) && p.GetU(SkillSlot.Pmdg, 3) == 2)
        {
            SetNegValue(chr, action, 178, ParamCategory.Multiply, p.GetU(SkillSlot.Pmdg, 1));
            SetNegValue(chr, action, 179, ParamCategory.Multiply, p.GetU(SkillSlot.Pmdg, 2));
        }
        if (p.Has(SkillSlot.Pmdp) && p.GetU(SkillSlot.Pmdp, 3) == 2)
        {
            SetNegValue(chr, action, 5, ParamCategory.Rate, p.GetU(SkillSlot.Pmdp, 1));
            SetNegValue(chr, action, 6, ParamCategory.Rate, p.GetU(SkillSlot.Pmdp, 2));
            bChanged = true;
        }
        if (p.Has(SkillSlot.Rhru))
        {
            SetValue(chr, action, 170, ParamCategory.Base, p.GetU(SkillSlot.Rhru, 0));
            SetValue(chr, action, 171, ParamCategory.Base, p.GetU(SkillSlot.Rhru, 1));
        }
        if (p.Has(SkillSlot.Gdr))
            SetValue(chr, action, 182, ParamCategory.Base, p.GetU(SkillSlot.Gdr, 0));
        if (p.Has(SkillSlot.Alcu))
            SetValue(chr, action, 172, ParamCategory.Base, p.GetU(SkillSlot.Alcu, 0));
        if (p.Has(SkillSlot.Luck))
            SetValue(chr, action, 173, ParamCategory.Base, p.GetU(SkillSlot.Luck, 0));
        if (p.Has(SkillSlot.Hwir))
            SetValue(chr, action, 184, ParamCategory.Base, p.GetU(SkillSlot.Hwir, 0));
        if (p.Has(SkillSlot.Dcmp))
            SetNegValue(chr, action, 141, ParamCategory.Base, p.GetU(SkillSlot.Dcmp, 0));
        return bChanged;
    }

    // ApplySpeedParams: 'hste' adds [0] to 23 / 24 (multiply) only without a speed buff and takes
    // its place; 'hst2' replaces the speed buff's modifiers and takes the place only when it is
    // free; 'hst3' only adds.
    private static void ApplySpeedParams(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillBlock block = chr.SkillBlock;
        SkillParams p = skill.Params;
        if (p.Has(SkillSlot.Hste))
        {
            if (block.SpeedBuff == null)
            {
                SetValue(chr, action, 23, ParamCategory.Multiply, p.GetU(SkillSlot.Hste, 0));
                SetValue(chr, action, 24, ParamCategory.Multiply, p.GetU(SkillSlot.Hste, 0));
            }
            block.SpeedBuff = action;
        }
        else if (p.Has(SkillSlot.Hst2))
        {
            if (block.SpeedBuff is { } old)
            {
                chr.Params.Remove(23, old.ParamKey);
                chr.Params.Remove(24, old.ParamKey);
            }
            SetValue(chr, action, 23, ParamCategory.Multiply, p.GetU(SkillSlot.Hst2, 0));
            SetValue(chr, action, 24, ParamCategory.Multiply, p.GetU(SkillSlot.Hst2, 0));
            block.SpeedBuff ??= action;
        }
        else if (p.Has(SkillSlot.Hst3))
        {
            SetValue(chr, action, 23, ParamCategory.Multiply, p.GetU(SkillSlot.Hst3, 0));
            SetValue(chr, action, 24, ParamCategory.Multiply, p.GetU(SkillSlot.Hst3, 0));
        }
    }

    // ApplyHideParams: [2] slows the character (23 / 24 less it; 'GET_STSP''s value under the key
    // 6), [0] 1 / 2 is body mode 6 / 7 (the chaser stops); the action is the hide buff.
    private void ApplyHideParams(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillParams p = skill.Params;
        if (p.Get(SkillSlot.Hide, 2) != 0)
        {
            SetNegValue(chr, action, 23, ParamCategory.Multiply, p.GetU(SkillSlot.Hide, 2));
            SetNegValue(chr, action, 24, ParamCategory.Multiply, p.GetU(SkillSlot.Hide, 2));
            if (TryGetvParam(chr, skill, SkillSlot.GetSTSP, out uint dwStsp))
            {
                chr.Params.Set(23, ParamCategory.Multiply, 6, (float)(double)dwStsp);
                chr.Params.Set(24, ParamCategory.Multiply, 6, (float)(double)dwStsp);
            }
            chr.UpdateSpeed();
        }
        uint dwMode = p.GetU(SkillSlot.Hide, 0);
        if (dwMode == 1)
            SetBodyMode(chr, 6);
        else if (dwMode == 2)
            SetBodyMode(chr, 7);
        if (chr is PlayerCharacter)
            chr.EndObserverMenus();
        if (dwMode is 1 or 2 && chr.Navigator.ChaserID != 0 && FindChar(chr.Navigator.ChaserID) is { } chaser)
            StopActions(chaser, 0);
        chr.SkillBlock.HideBuff = action;
    }

    /// <summary>
    /// sSkillActor::ApplyEffects (sub_593F50): 'msch' (1 a reference look, 2 a player's look, 5 / 6
    /// a monster's summoned state) makes the action the transform buff; 'tran'
    /// recovers every living target; a skill of kind 0 with 'heal' heals (no target: the caster
    /// without a required target; 'efr1' kind 6: each target's share; kind 7: every target or the
    /// one with the lowest HP percentage; else every living target unless 'resu'), its buff data
    /// (0xB0BD) going to the caster or the targets; then 'curt' / 'curl' / 'rcur' cure the targets
    /// (or the caster of a self skill).
    /// </summary>
    private void ApplyEffects(CharacterObject chr, SkillAction action)
    {
        SkillData skill = action.Data.Skill;
        SkillParams p = skill.Params;
        SkillTargetBlock targets = action.Targets;

        // 'mcap': a monster target that is not alive drops the item of the reference (its slot 1)
        // at the caster, owned by the caster; the item's data is the monster's reference ID.
        if (p.Has(SkillSlot.Mcap) && _game.Services.RefData.FindRefObj(p.Get(SkillSlot.Mcap, 1)) is { } itemRef)
        {
            foreach (SkillTarget entry in targets.Targets)
            {
                if (FindChar(entry.GameID) is { IsMonster: true } monster && monster.LifeState != 1)
                    chr.ForceDropItem(_game, itemRef.CodeName128, 1, chr.GameID, 0, false, false, (int)(monster.Ref?.ID ?? 0), null);
            }
        }

        if (p.Has(SkillSlot.Msch))
        {
            switch (p.Get(SkillSlot.Msch))
            {
                case 1:
                    // The original casts the character to CGObjPC unchecked.
                    (chr as PlayerCharacter)?.TransformToRef(_game.Services.RefData.FindRefObj(unchecked((int)targets.MschValue)));
                    break;
                case 2:
                    if (FindChar(targets.MschValue) is { IsPlayer: true } look)
                        (chr as PlayerCharacter)?.TransformToObject(look);
                    break;
                case 5:
                case 6:
                    if (chr is Objects.Npc.MonsterObject monster)
                        monster.SetSummoned((byte)p.Get(SkillSlot.Msch));
                    break;
            }
            chr.SkillBlock.TransformBuff = action;
        }

        if (p.Has(SkillSlot.Tran))
        {
            foreach (SkillTarget entry in targets.Targets)
            {
                if (FindChar(entry.GameID) is { LifeState: 1 } target)
                    target.Recover(p.Get(SkillSlot.Tran, 0), p.Get(SkillSlot.Tran, 1), 0x40);
            }
        }

        bool bSendBuff = false;
        if (KindOf(skill) == 0)
        {
            bool bOther = p.Has(SkillSlot.Resu) || p.Has(SkillSlot.Curt) || p.Has(SkillSlot.Cura)
                || p.Has(SkillSlot.Dtnt) || p.Has(SkillSlot.Tant) || p.Has(SkillSlot.Tnt2);
            if (!p.Has(SkillSlot.Heal))
            {
                bSendBuff = bOther;
            }
            else
            {
                // 'heal': HP, HP percent, MP, MP percent; GET_HLRU adds to both percentages.
                uint dwHP = p.GetU(SkillSlot.Heal, 0);
                uint dwHPPercent = p.GetU(SkillSlot.Heal, 1);
                uint dwMP = p.GetU(SkillSlot.Heal, 2);
                uint dwMPPercent = p.GetU(SkillSlot.Heal, 3);
                if (TryGetvParam(chr, skill, SkillSlot.GetHLRU, out uint dwHlru))
                {
                    dwHPPercent = unchecked(dwHPPercent + dwHlru);
                    dwMPPercent = unchecked(dwMPPercent + dwHlru);
                }
                bSendBuff = true;
                bool bEfr1 = p.Has(SkillSlot.Efr1);
                if (targets.Targets.Count == 0)
                {
                    if (skill.Ref.TargetRequired == 0 && chr.LifeState == 1)
                        ApplyActionHeal(chr, dwHPPercent, unchecked((int)dwHP), chr, unchecked((int)dwMP), dwMPPercent, skill);
                }
                else if (bEfr1 && p.Get(SkillSlot.Efr1, 1) == 6)
                {
                    // Each target's share (By05) of the amounts; the percentages stay whole.
                    foreach (SkillTarget entry in targets.Targets)
                    {
                        if (FindChar(entry.GameID) is not { IsChar: true } target)
                            continue;
                        double dShare = entry.By05 / 100.0;
                        int nHP = unchecked((int)(long)(p.GetU(SkillSlot.Heal, 0) * dShare));
                        int nMP = unchecked((int)(long)(p.GetU(SkillSlot.Heal, 2) * dShare));
                        ApplyActionHeal(target, dwHPPercent, nHP, chr, nMP, dwMPPercent, skill);
                    }
                    bSendBuff = false;
                }
                else if (bEfr1 && p.Get(SkillSlot.Efr1, 1) == 7)
                {
                    // 'efr1' [3] 1: only the target with the lowest HP percentage; else every
                    // target. Both use 'heal' without GET_HLRU.
                    float fLowest = 0f;
                    CharacterObject? lowest = null;
                    foreach (SkillTarget entry in targets.Targets)
                    {
                        if (FindChar(entry.GameID) is not { } target)
                            continue;
                        if (p.Get(SkillSlot.Efr1, 3) == 1)
                        {
                            double dCur = target.CurHP;
                            float fPercent = (float)(dCur / target.MaxHP * 100.0);
                            if (fLowest == 0f || fPercent < fLowest)
                            {
                                fLowest = fPercent;
                                lowest = target;
                            }
                        }
                        else
                        {
                            ApplyActionHeal(target, p.GetU(SkillSlot.Heal, 1), unchecked((int)dwHP), chr, unchecked((int)dwMP), p.GetU(SkillSlot.Heal, 3), skill);
                        }
                    }
                    if (lowest != null)
                        ApplyActionHeal(lowest, p.GetU(SkillSlot.Heal, 1), unchecked((int)dwHP), chr, unchecked((int)dwMP), p.GetU(SkillSlot.Heal, 3), skill);
                }
                else if (!p.Has(SkillSlot.Resu))
                {
                    foreach (SkillTarget entry in targets.Targets)
                    {
                        if (FindChar(entry.GameID) is { IsChar: true, LifeState: 1 } target)
                            ApplyActionHeal(target, dwHPPercent, unchecked((int)dwHP), chr, unchecked((int)dwMP), dwMPPercent, skill);
                    }
                }
            }
        }

        // The buff data: to the caster when nothing is targeted ('resu' and 'tant' + 'tnt2'
        // excepted), else to each target that is not alive ('resu') / dead (without 'resu') and
        // is not a player for 'dtnt'.
        if (bSendBuff)
        {
            if (skill.Ref.TargetRequired == 0 && targets.Targets.Count == 0)
            {
                if (!p.Has(SkillSlot.Resu) && (!p.Has(SkillSlot.Tant) || !p.Has(SkillSlot.Tnt2)))
                    SendBuffData(chr, null, skill);
            }
            else
            {
                foreach (SkillTarget entry in targets.Targets)
                {
                    if (FindChar(entry.GameID) is not { } target)
                        continue;
                    if (p.Has(SkillSlot.Dtnt) && target is PlayerCharacter)
                        continue;
                    byte byLife = target.LifeState;
                    if (p.Has(SkillSlot.Resu) ? byLife == 1 : byLife == 2)
                        continue;
                    SendBuffData(target, null, skill);
                }
            }
        }

        if (p.Has(SkillSlot.Resu))
            PostResurrections(chr, skill, targets);

        // 'curt' / 'curl' / 'rcur': the cure of the targets (target flag 1 or a target list), else
        // of the caster of a TargetGroup_Self skill.
        if (p.Has(SkillSlot.Curt) || p.Has(SkillSlot.Curl))
        {
            (uint Mask, ushort Count)? cost = p.Has(SkillSlot.Curt)
                ? (p.GetU(SkillSlot.Curt, 0), unchecked((ushort)p.GetU(SkillSlot.Curt, 1))) : null;
            (uint Mask, int Prob, uint Level)? chance = p.Has(SkillSlot.Curl)
                ? (p.GetU(SkillSlot.Curl, 0), p.Get(SkillSlot.Curl, 1), p.GetU(SkillSlot.Curl, 2)) : null;
            uint? dwMaxCount = p.Has(SkillSlot.Rcur) ? p.GetU(SkillSlot.Rcur, 0) : null;
            if ((targets.Flag & 1) != 0 || targets.Targets.Count != 0)
            {
                foreach (SkillTarget entry in targets.Targets.ToArray())
                    FindChar(entry.GameID)?.Abnormal.CureStatus(_game, null, cost, chance, dwMaxCount);
            }
            else if (skill.Ref.TargetGroupSelf != 0)
            {
                chr.Abnormal.CureStatus(_game, null, cost, chance, dwMaxCount);
            }
        }
    }

    /// <summary>
    /// CGCharSkillBlock::ApplyHeal (sub_5A09F0) on <paramref name="target"/>: 'heal' [0] / [2], or
    /// [1] / [3] percent of the target's maximum HP / MP, raised by its parameters 170 / 171 and
    /// the caster's 'mwhh' / 'mwmh' weapon values; kept by the heal block of a buff, else recovered
    /// at once (0x40).
    /// </summary>
    private void ApplyHeal(CharacterObject target, SkillData skill, CharacterObject caster, SkillHeal? heal)
    {
        SkillParams p = skill.Params;
        int nHP = p.Get(SkillSlot.Heal, 0);
        int nMP = p.Get(SkillSlot.Heal, 2);
        if (p.Get(SkillSlot.Heal, 1) != 0)
            nHP = (int)(target.MaxHP * (p.GetU(SkillSlot.Heal, 1) / 100.0));
        if (p.Get(SkillSlot.Heal, 3) != 0)
        {
            uint dwMP = unchecked(p.GetU(SkillSlot.Heal, 3) * (uint)target.MaxMP);
            nMP = (int)(dwMP / 100.0);
        }
        int nTotalHP = (int)((target.Params.GetValue(170) / 100.0 + 1.0) * nHP);
        int nTotalMP = (int)((target.Params.GetValue(171) / 100.0 + 1.0) * nMP);
        if (p.Has(SkillSlot.Mwhh))
            nTotalHP += _game.Formulae.CalcWeaponMagValue(caster, p.GetU(SkillSlot.Mwhh, 0));
        if (p.Has(SkillSlot.Mwmh))
            nTotalMP += _game.Formulae.CalcWeaponMagValue(caster, p.GetU(SkillSlot.Mwmh, 0));
        if (heal != null)
        {
            heal.HP = nTotalHP;
            heal.MP = nTotalMP;
            return;
        }
        target.Recover(nTotalHP, nTotalMP, 0x40);
        if (caster is PlayerCharacter)
            OnHeal(target, caster, skill, nTotalMP + nTotalHP);
    }

    /// <summary>
    /// CGCharSkillBlock::ApplyActionHeal (sub_5A0850) on <paramref name="target"/>: the amounts
    /// plus their percent ('nmh': the HP percent of the target's maximum HP), raised by its
    /// parameters 170 / 171 and the caster's 'mwhh' / 'mwmh' weapon values; recovered (0x40).
    /// </summary>
    private void ApplyActionHeal(CharacterObject target, uint dwHPPercent, int nHP, CharacterObject caster, int nMP, uint dwMPPercent, SkillData skill)
    {
        SkillParams p = skill.Params;
        int nBaseHP = nHP;
        int nBaseMP = nMP;
        if (dwHPPercent != 0)
        {
            if (p.Has(SkillSlot.Nmh))
                nBaseHP = (int)(target.MaxHP * (dwHPPercent / 100.0));
            else
                nBaseHP = nHP - (int)(unchecked(dwHPPercent * (uint)nHP) / -100.0);
        }
        if (dwMPPercent != 0)
            nBaseMP = nMP - (int)(unchecked(dwMPPercent * (uint)nMP) / -100.0);
        int nTotalHP = (int)((target.Params.GetValue(170) / 100.0 + 1.0) * nBaseHP);
        int nTotalMP = (int)((target.Params.GetValue(171) / 100.0 + 1.0) * nBaseMP);
        if (p.Has(SkillSlot.Mwhh))
            nTotalHP += _game.Formulae.CalcWeaponMagValue(caster, p.GetU(SkillSlot.Mwhh, 0));
        if (p.Has(SkillSlot.Mwmh))
            nTotalMP += _game.Formulae.CalcWeaponMagValue(caster, p.GetU(SkillSlot.Mwmh, 0));
        target.Recover(nTotalHP, nTotalMP, 0x40);
        if (caster is PlayerCharacter)
            OnHeal(target, caster, skill, nTotalHP + nTotalMP);
    }

    /// <summary>
    /// CGCharSkillBlock::OnHeal (sub_5A0650) of the healed <paramref name="owner"/>'s block: for an
    /// 'H' skill and a non-zero amount, every living siege object or monster of the AI squad of
    /// the owner's game ID gets the event 2 {the healer, threat: half the amount (truncated)}; a
    /// player healer's threat is shared first by the owner's 'lkag' link (ShareDamageWithLink).
    /// </summary>
    private void OnHeal(CharacterObject owner, CharacterObject caster, SkillData skill, int nAmount)
    {
        if (skill.Ref.AISkillType != 'H' || nAmount == 0)
            return;
        if (_game.AI.SquadManager.FindSquad(owner.GameID) is not { } squad)
            return;
        // The members are collected first (an event may change the squad), as the original does.
        List<CharacterObject> members = new(squad.Members.Count);
        foreach (Ai.Tactics.AiTactics tactics in squad.Members.Values)
        {
            if (tactics.Owner is { IsAliveSiegeOrMonster: true } member)
                members.Add(member);
        }
        foreach (CharacterObject member in members)
        {
            Ai.Tactics.AiDamageEvent ev = new()
            {
                By14 = 0,
                Dw10 = 0,
                SourceID = caster.GameID,
                Damage = 0,
                Aggro = (int)(nAmount * 0.5),
                AggroPercent = 0,
            };
            if (caster is PlayerCharacter)
                ShareDamageWithLink(owner, member, ref ev.Aggro);
            (member as Objects.Npc.NpcObject)?.Tactics?.OnEvent(2, 0, 0, ev);
        }
    }

    /// <summary>
    /// sSkillActor::AddParamStatus (sub_596960): the parameter status of the skill joins the
    /// block's list (<see cref="SkillParamStatus.Create"/>).
    /// </summary>
    private void AddParamStatus(CharacterObject chr, SkillAction action)
    {
        if (SkillParamStatus.Create(action.Data.Skill, Now) is { } status)
            chr.SkillBlock.ParamStatuses.Add(status);
    }

    // The update of the parameter statuses (the first part of CGCharSkillBlock::Update): an ended
    // status takes its modifiers with it.
    private void UpdateParamStatuses(CharacterObject owner)
    {
        List<SkillParamStatus> statuses = owner.SkillBlock.ParamStatuses;
        for (int i = 0; i < statuses.Count;)
        {
            SkillParamStatus status = statuses[i];
            if (status.Update(_game, owner, Now))
            {
                ++i;
                continue;
            }
            owner.Params.RemoveFromAllAndNotify(status.ParamKey);
            int nAt = statuses.IndexOf(status);
            if (nAt >= 0)
                statuses.RemoveAt(nAt);
            i = nAt >= 0 ? nAt : i;
        }
    }
}
