using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The buffs: the action handler of kind 3 (SkillActionHandler_Kind3 and its stages, the end of an
/// action sSkillActor::Finish, skill\SkillGlobal.cpp), the passive end (FinishKind4), the buff
/// message (CGCharSkillBlock::SendBuffData) and the passive engage (EngagePassiveSkills).
/// </summary>
/// <remarks>
/// The link skills ('lnks') and the parasites ('efr2') are SkillEngine.Links.cs, the skill
/// objects of 'efr3' SkillEngine.SkillObjects.cs. Not ported yet: the taunt of 'hitm' on a player
/// (FindTarget and the relation), the 'pola' modifier, the migration of the buffs (events 4 / 5).
/// </remarks>
public sealed partial class SkillEngine
{
    /// <summary>The buff of a character (to the region): game ID, skill ID, action ID, [holder], [extra duration], [caster].</summary>
    public const ushort MsgBuffData = 0xB0BD;
    /// <summary>The hit of a summoned hawk (to the region): action ID, target, damage (0x8000: the target died).</summary>
    public const ushort MsgSummonHit = 0x30D1;

    // ------------------------------------------------------------------------------------------
    // Kind 3

    /// <summary>
    /// SkillActionHandler_Kind3 (sub_5830B0), the buffs. Event 0 checks the request (0x5F for a
    /// hurting skill, else 0x1F) and takes the costs (the ratios, a player's parameter 0x8D, the
    /// 'GET_WIMD' / 'GET_BDMD' / 'GET_HLMD' reductions), the extra duration ('GET_RPBU' /
    /// 'GET_STDU' add, else 'GET_DTDR' a share of 'dura'), the MP roll of the block's +2F8 action;
    /// the cast starts (0x3000, the cool time of a player, 0xB070) and with a casting time or
    /// 'onff' the action is the cast (0); without, it goes on as event 2. Event 2 runs the stage
    /// (0 the end of the casting, 1 the start of a buff, 2 its tick). Event 6 ends it (Finish).
    /// Events 4 / 5 (the migration data) give 1.
    /// </summary>
    private int HandleKind3(int nEvent, CharacterObject chr, SkillAction action)
    {
        SkillBlock block = chr.SkillBlock;
        SkillActionData data = action.Data;
        SkillData skill = data.Skill;
        switch (nEvent)
        {
            case 0:
            {
                ushort wError = CheckPreEngage(chr, action.Targets, skill.IsHurting ? (byte)0x5F : (byte)0x1F, skill);
                if (wError != 0)
                {
                    SendError(chr, wError);
                    return 2;
                }
                SetCosts(chr, data, true);
                ReadOnlySpan<int> mpReduce = [SkillSlot.GetWIMD, SkillSlot.GetBDMD, SkillSlot.GetHLMD];
                foreach (int nSlot in mpReduce)
                {
                    if (TryGetvParam(chr, skill, nSlot, out uint dwValue))
                        data.MPCost = ReduceCost(dwValue, data.MPCost);
                }
                int nDurBonus = skill.Params.Has(SkillSlot.GetRPBU) ? SkillSlot.GetRPBU
                    : skill.Params.Has(SkillSlot.GetSTDU) ? SkillSlot.GetSTDU : 0;
                if (nDurBonus != 0)
                {
                    if (TryGetvParam(chr, skill, nDurBonus, out uint dwBonus))
                        data.ExtraDuration = unchecked(data.ExtraDuration + dwBonus);
                }
                else if (TryGetvParam(chr, skill, SkillSlot.GetDTDR, out uint dwDtdr))
                {
                    data.ExtraDuration = unchecked((uint)(long)(dwDtdr / 100.0 * skill.Params.GetU(SkillSlot.Dura, 0)));
                }
                RollMPReduce(chr, data);
                action.CastState = SkillCastState.Starting;
                action.StartTick = Now;
                action.Stage = 0;
                block.AddAction(action);
                if (chr is PlayerCharacter player)
                    player.CoolTimes.StartSkillCoolTime(skill, player.Param140, Now, _game, player);
                SendCastStart(chr, data, action.CastState, action.Targets);
                if (unchecked((uint)skill.Ref.ActionCastingTime) > 0 || skill.Params.Has(SkillSlot.Onff))
                {
                    block.Casting = action;
                    return 0;
                }
                // An event 0 without casting time goes on as event 2.
                goto case 2;
            }
            case 2:
                return action.Stage switch
                {
                    0 => Kind3Engage(chr, action, skill),
                    1 => Kind3Start(chr, action, skill),
                    2 => Kind3Update(chr, action, skill),
                    _ => 0,
                };
            case 4:
            case 5:
                // Events 4 / 5 push and pop the buff of a migrated character (the skill ID and the
                // elapsed time in a message; SAS_PopMigrationData). No caller of SkillActionHandler
                // sends them (only 0 / 2 / 3 / 6, ZoeZoeRnd.cpp), so they are unreachable in the
                // original too: the answer 1 is kept and nothing else is ported.
                return 1;
            case 6:
                return Finish(chr, action);
            default:
                Diagnostics.AssertFail("SkillActionHandler_Kind3: event " + nEvent);
                return 1;
        }
    }

    // Kind3_ReduceCost: (1 - value / 100) * cost, truncated.
    private static uint ReduceCost(uint dwValue, uint dwCost) => unchecked((uint)(long)((1.0 - dwValue / 100.0) * dwCost));

    // Kind3_NewAction: a new action of the skill at the stage with a fresh target block (the skill
    // ID, flag 0) and parameter block (no costs).
    private SkillAction NewBuffAction(SkillData skill, uint dwStage)
    {
        SkillTargetBlock targets = new() { SkillID = skill.ID, Flag = 0, MainTargetID = 0, TargetID = 0 };
        return new SkillAction(targets, new SkillActionData(skill, ActionIds)) { Stage = dwStage };
    }

    // The costs of the cast are taken (ConsumeHpMp flags 4) and cleared.
    private static void ConsumeCosts(CharacterObject chr, SkillActionData data)
    {
        chr.ConsumeHpMp(unchecked((int)data.HPCost), unchecked((int)data.MPCost), 4);
        data.HPCost = 0;
        data.MPCost = 0;
        data.HwanCost = 0;
    }

    // The failure of a stage 0: 0xB071 kind 2, no cast.
    private static int FailEngage(CharacterObject chr, SkillAction action)
    {
        SendResult(chr, 2, 0, action.Data.ActionID, false);
        chr.SkillBlock.Casting = null;
        return 2;
    }

    /// <summary>
    /// Kind3_Engage (event 2, stage 0: the end of the casting). A cast with casting time is checked
    /// again (0x1C, an ended action fails); 0 while the casting lasts. A buff with a required
    /// target goes to every target of the list ('efr1' kind 2 collects them; 0xB071 kind 1, forced
    /// with a preparing time): each character that takes the buff (CanApplyBuff, no special spawn)
    /// gets a new buff of stage 1 held as target, with the caster's extra duration and bonuses, the
    /// stop of 'stns', the heal block, the notice of 'terd' / 'thrd'; an 'msch' 2 buff stays with
    /// the caster; with 'lnks' the caster keeps a link action of stage 1 to the buff (the partner's
    /// name, 'GET_HLAT' / 'GET_HLFS' as the buff's bonuses). An 'efr3' skill leaves a skill object
    /// at the caster (0xB071 kind 2 when it cannot); with 'lnks' the caster keeps a link action of
    /// stage 2 to it (0xB0BE). An area buff ('efr1', an activity other than 1) goes to every target
    /// of the area ('dttp' only on the hidden of its body mode; held as target unless on the caster
    /// or a hide). Else a buff of the caster: refused when its overlaps are taken; it becomes the
    /// cast; an 'efr2' buff without 'dtt' starts as a parasite around the caster ('efr2' [2] plus
    /// 'GET_MUER' / 'GET_DSER' as the range; the caster a holder with 'efr2' [5] bit 1). 2.
    /// </summary>
    private int Kind3Engage(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillBlock block = chr.SkillBlock;
        SkillActionData data = action.Data;
        SkillParams p = skill.Params;
        var row = skill.Ref;
        uint dwCastingTime = unchecked((uint)row.ActionCastingTime);

        if (dwCastingTime > 0 && (CheckPreEngage(chr, action.Targets, 0x1C, skill) != 0 || action.Active == 0))
            return FailEngage(chr, action);
        if (Now - action.StartTick <= dwCastingTime)
            return 0;
        block.Casting = null;

        if (row.TargetRequired != 0 && action.Targets.Targets.Count > 0)
        {
            if (p.Has(SkillSlot.Efr1) && CollectTargets(chr, action.Targets, skill, skill, 2) != 0)
                return FailEngage(chr, action);
            ConsumeCosts(chr, data);
            SendResult(chr, 1, 0, data.ActionID, unchecked((uint)row.ActionPreparingTime) > 0);
            foreach (SkillTarget entry in action.Targets.Targets.ToArray())
            {
                if (FindChar(entry.GameID) is not { } target)
                    continue;
                if (!target.IsChar || !CanApplyBuff(target, skill, chr))
                    continue;
                if (_game.SpecialSpawns.HasRefObj(RefObjIDOf(target)))
                    continue;

                SkillAction buff = NewBuffAction(skill, 1);
                SkillActionData buffData = buff.Data;
                buffData.Holder = SkillHolder.Target;
                buffData.ExtraDuration = data.ExtraDuration;
                if (p.Has(SkillSlot.Stns))
                {
                    StopActions(target, 0);
                    if (target is PlayerCharacter stoned)
                        stoned.StoneSourceID = chr.GameID;
                }
                if (TryGetvParam(chr, skill, SkillSlot.GetHLBP, out uint dwHlbp))
                    buffData.DefBonus1 = dwHlbp;
                else if (!p.Has(SkillSlot.GetHLBP) && TryGetvParam(chr, skill, SkillSlot.GetHLSM, out uint dwHlsm))
                    buffData.DefBonus2 = dwHlsm;
                if (p.Has(SkillSlot.Heal) && !p.Has(SkillSlot.Eshp))
                {
                    buffData.Heal = new SkillHeal();
                    ApplyHeal(target, skill, chr, buffData.Heal);
                }
                if (p.Has(SkillSlot.Hitm) && target is PlayerCharacter && target.LifeState == 1)
                    ApplyTaunt(chr, target, buffData);
                if (p.Has(SkillSlot.Lnks))
                {
                    // The caster keeps a link action to the buff.
                    string name = target is PlayerCharacter linked
                        ? (linked.JobState == 4 ? linked.Name : linked.NickName)
                        : string.Empty;
                    SkillAction linkAction = NewLinkAction(chr, skill, 1, target.GameID, buffData.ActionID, name, data.ExtraDuration);
                    if (TryGetvParam(chr, skill, SkillSlot.GetHLAT, out uint dwHlat))
                        buffData.StrBonus = dwHlat;
                    if (TryGetvParam(chr, skill, SkillSlot.GetHLFS, out uint dwHlfs))
                        buffData.IntBonus = dwHlfs;
                    block.AddAction(linkAction);
                    buffData.Link = linkAction.Data.Link;
                }
                if (p.Has(SkillSlot.Terd) || p.Has(SkillSlot.Thrd))
                {
                    // The target takes notice of the caster (a hit of 0).
                    if (target is PlayerCharacter)
                        target.TakeDamage(_game, chr, 0, 0, CharacterObject.HitKindSkill);
                    else if (target.IsCos)
                        (target as Objects.Cos.CosObject)?.Owner?.TakeDamage(_game, chr, 0, 0, CharacterObject.HitKindSkill);
                    else
                        (target as NpcObject)?.Tactics?.OnEvent(2, 0, 0, new Ai.Tactics.AiDamageEvent { SourceID = chr.GameID, Damage = 0, Aggro = 1 });
                }
                // 'msch' 2: the caster keeps the buff, the target's ID in the target block.
                CharacterObject holder = target;
                if (p.Has(SkillSlot.Msch) && p.Get(SkillSlot.Msch) == 2)
                {
                    buff.Targets.MschValue = target.GameID;
                    holder = chr;
                }
                holder.SkillBlock.AddAction(buff);
                if (holder == chr)
                    buffData.Holder = SkillHolder.Caster;
            }
            return 2;
        }

        // 'efr3': a skill object of the caster's world (CGObjFactory::CreateNPC of a _DUMMY record).
        if (p.Has(SkillSlot.Efr3))
        {
            ConsumeCosts(chr, data);
            if (_game.CreateSkillObject(chr, skill) is not { } skillObject)
                return FailEngage(chr, action);
            SendResult(chr, 1, 0, data.ActionID, false);
            if (!p.Has(SkillSlot.Lnks))
            {
                block.Casting = null;
                return 2;
            }
            SkillAction linkAction = NewLinkAction(chr, skill, 2, skillObject.GameID, 0, string.Empty, data.ExtraDuration);
            SendLinkData(chr, skill, linkAction.Data.Link!);
            block.AddAction(linkAction);
            return 2;
        }

        if (p.Has(SkillSlot.Efr1) && row.BasicActivity != 1)
        {
            if (CollectTargets(chr, action.Targets, skill, skill, 2) != 0)
                return FailEngage(chr, action);
            ConsumeCosts(chr, data);
            SendResult(chr, 1, 0, data.ActionID, false);
            foreach (SkillTarget entry in action.Targets.Targets.ToArray())
            {
                if (FindChar(entry.GameID) is not { } target)
                    continue;
                if (!CanApplyBuff(target, skill, chr))
                    continue;
                // 'dttp' 1 / 2: only a target in body mode 6 / 7.
                if (p.Has(SkillSlot.Dttp))
                {
                    if (p.Get(SkillSlot.Dttp) == 1 && target.BodyMode != 6)
                        continue;
                    if (p.Get(SkillSlot.Dttp) == 2 && target.BodyMode != 7)
                        continue;
                }
                SkillAction buff = NewBuffAction(skill, 1);
                if (p.Has(SkillSlot.Heal) && !p.Has(SkillSlot.Eshp))
                {
                    buff.Data.Heal = new SkillHeal();
                    ApplyHeal(target, skill, chr, buff.Data.Heal);
                }
                if (target != chr && !p.Has(SkillSlot.Hide))
                    buff.Data.Holder = SkillHolder.Target;
                buff.Data.ExtraDuration = data.ExtraDuration;
                target.SkillBlock.AddAction(buff);
            }
            return 2;
        }

        // A buff of the caster: the overlaps must be free.
        if ((p.Has(SkillSlot.Ovl2) && block.HasOverlap(p.GetU(SkillSlot.Ovl2))) || block.HasOverlap(unchecked((uint)row.ActionOverlap)))
            return FailEngage(chr, action);
        ConsumeCosts(chr, data);
        action.Stage = 1;
        SendResult(chr, 1, 0, data.ActionID, false);
        SkillAction self = NewBuffAction(skill, 1);
        self.Data.ExtraDuration = data.ExtraDuration;
        if (p.Has(SkillSlot.Efr2) && !p.Has(SkillSlot.Dtt))
        {
            // 'efr2': a parasite around the caster (its range raised by 'MUER' / 'DSER').
            self.CastState = SkillCastState.Starting;
            SkillParasite parasite = new() { OwnerID = chr.GameID, Range = p.GetU(SkillSlot.Efr2, 2) };
            self.Data.Parasite = parasite;
            if ((p.GetU(SkillSlot.Efr2, 5) & 1) != 0)
                parasite.Holders.Add(chr.GameID);
            if (TryGetvParam(chr, skill, SkillSlot.GetMUER, out uint dwMuer))
                parasite.Range = unchecked(parasite.Range + dwMuer);
            if (TryGetvParam(chr, skill, SkillSlot.GetDSER, out uint dwDser))
                parasite.Range = unchecked(parasite.Range + dwDser);
        }
        block.AddAction(self);
        block.Casting = self;
        return 2;
    }

    /// <summary>
    /// Kind3_Start (event 2, stage 1: the buff starts). Not while an 'ao' buff holds motion 15 (2).
    /// The overlaps must be free (2); the buff goes to the region (0xB0BD); a buff held as target
    /// takes 'ovl2' as its overlap (none for 'dttp'); a link action of the caster has no overlap
    /// and sends its link (0xB0BE) instead. 'scls' sets the block flags, the overlap bits are set,
    /// a hurting skill without 'dtt' gets its second pair (the attack of a link or a parasite),
    /// 'mom' starts, the skill engages (EngageSkill) and the stage is 2; 'ao' holds motion 15;
    /// SKILL_BATTLE_ARENA_FLAG_GET_01 is the block's +218 action. 0.
    /// </summary>
    /// <remarks>
    /// The original makes a new second pair over one a parasite holder's buff already has (the old
    /// one leaks); here the old one gives its action IDs back first.
    /// </remarks>
    private int Kind3Start(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillBlock block = chr.SkillBlock;
        SkillParams p = skill.Params;
        var row = skill.Ref;
        block.Casting = null;
        if (p.Has(SkillSlot.Ao) && chr.MotionState == 0x0F)
            return 2;
        action.StartTick = Now;
        uint dwOverlap = unchecked((uint)row.ActionOverlap);
        if (p.Has(SkillSlot.Lnks) && action.Data.Holder == SkillHolder.Caster)
        {
            dwOverlap = 0;
            if (action.Data.Link is { } link)
                SendLinkData(chr, skill, link);
        }
        else
        {
            if (block.HasOverlap(dwOverlap))
                return 2;
            if (action.Data.Holder == SkillHolder.Target)
            {
                if (p.Has(SkillSlot.Ovl2))
                    dwOverlap = p.GetU(SkillSlot.Ovl2);
                else if (p.Has(SkillSlot.Dttp))
                    dwOverlap = 0;
            }
            SendBuffData(chr, action.Data, skill);
        }
        if (p.Has(SkillSlot.Scls) && p.Get(SkillSlot.Scls) != 0)
            block.UpdateFlags(p.GetU(SkillSlot.Scls), action.Data);
        if (dwOverlap != 0)
            block.SetOverlapBits(dwOverlap, false);
        if (p.Has(SkillSlot.Ovl2) && p.Get(SkillSlot.Ovl2) != 0)
            block.SetOverlapBits(p.GetU(SkillSlot.Ovl2), false);
        if (!p.Has(SkillSlot.Dtt) && skill.IsHurting)
        {
            action.Second?.Release(ActionIds);
            action.Second = NewSecondPair(skill);
        }
        if (p.Has(SkillSlot.Mom))
        {
            action.Data.MomTick = Now;
            action.Data.MomCount = 0;
        }
        EngageSkill(chr, action);
        action.Stage = 2;
        // The listener of the target block: 0, the action starts (the skill keeper's).
        action.Targets.Trigger?.Invoke(0, action);
        if (p.Has(SkillSlot.Ao))
            chr.SetMotionState(0x0F, 0xFF, 0f);
        if (p.Has(SkillSlot.Pola))
            chr.SetModifier(true, skill);
        if (string.Equals(row.BasicCode, "SKILL_BATTLE_ARENA_FLAG_GET_01", StringComparison.OrdinalIgnoreCase))
            block.Action218 = action;
        return 0;
    }

    /// <summary>
    /// Kind3_Update (event 2, stage 2: the tick of a running buff). It ends (Finish, 3) when it was
    /// stopped, a 'reqc' bit 0x20 buff of the caster lost the block flag, a 'reqi' buff of the
    /// caster lost its items (not SKILL_CH_FIRE_SHIELD_), the time of a timed target block or of
    /// 'dura' plus the extra duration passed, an 'onff' buff of the caster cannot pay its MP (else
    /// it pays every interval, less 'GET_BDMD') or the 'summ' time passed. Meanwhile 'mom' grows
    /// its parameters every interval, a 'hitm' buff of a player ends without its caster, the heal
    /// block heals every 'puls', and a link or a parasite ticks (<see cref="UpdateLinkOrParasite"/>:
    /// it can end the buff). A shield wall without hits ends the shield (3); a hawk hits (SummonTick).
    /// </summary>
    private int Kind3Update(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillBlock block = chr.SkillBlock;
        SkillActionData data = action.Data;
        SkillParams p = skill.Params;
        var row = skill.Ref;
        bool bEnd = action.Active == 0;
        if (p.Has(SkillSlot.Reqc) && data.Holder == SkillHolder.Caster && (p.Get(SkillSlot.Reqc) & 0x20) != 0 && !block.IsFlag0Set)
            bEnd = true;

        do
        {
            if (p.Has(SkillParams.ReqiSlot(0)) && data.Holder == SkillHolder.Caster
                && !HasRequiredItems(chr, skill, false)
                && !row.BasicCode.Contains("SKILL_CH_FIRE_SHIELD_", StringComparison.Ordinal))
            {
                bEnd = true;
                break;
            }
            if (bEnd)
                break;

            // 'stns': the stone passes its damage on (a damage return of the holder, no source).
            if (data.Stone is { } stone)
            {
                bool bHit = false;
                if (stone.StartTime != 0)
                {
                    if (Now - stone.StartTime >= p.GetU(SkillSlot.Stns, 0))
                    {
                        stone.StartTime = 0;
                        bHit = true;
                    }
                }
                else if (Now - stone.LastTick >= p.GetU(SkillSlot.Stns, 2))
                {
                    bHit = true;
                }
                if (bHit)
                {
                    stone.LastTick = Now;
                    SkillDamageReturn stoneHit = new() { TargetID = chr.GameID, SkillID = unchecked((uint)skill.Ref.ID), SourceID = 0 };
                    stoneHit.Add(stone.Damage);
                    chr.SkillBlock.DamageReturns.Add(stoneHit);
                }
            }

            // 'mom': the parameters grow with every interval.
            if (p.Has(SkillSlot.Mom))
            {
                if (Now - data.MomTick >= p.GetU(SkillSlot.Mom, 0) || data.MomCount == 0)
                {
                    data.MomTick = Now;
                    ++data.MomCount;
                    uint dwValue = unchecked(data.MomCount * p.GetU(SkillSlot.Mom, 3) * p.GetU(SkillSlot.Mom, 1));
                    float fValue = dwValue;
                    uint dwKey = action.ParamKey;
                    ParamKeeper param = chr.Params;
                    param.Set(0x80, ParamCategory.Base, dwKey, fValue);
                    param.Set(0x81, ParamCategory.Base, dwKey, fValue);
                    param.Set(0x82, ParamCategory.Base, dwKey, fValue);
                    param.Set(0x83, ParamCategory.Base, dwKey, fValue);
                    param.Set(5, ParamCategory.Rate, dwKey, fValue);
                    param.Set(6, ParamCategory.Rate, dwKey, fValue);
                    param.Set(9, ParamCategory.Base, dwKey, fValue);
                    param.Set(9, ParamCategory.Rate, dwKey, fValue);
                    param.Set(0x0B, ParamCategory.Rate, dwKey, fValue);
                    param.Set(0x0B, ParamCategory.Base, dwKey, fValue);
                }
            }

            // 'hitm' on a player: the buff ends once its caster is gone.
            if (chr is PlayerCharacter && p.Has(SkillSlot.Hitm) && data.Holder == SkillHolder.Target
                && _game.FindObject(data.CasterID) == null)
            {
                action.End(0);
            }

            // The heal block: HP / MP every 'puls' interval.
            if (data.Heal is { } heal)
            {
                bool bHeal = true;
                if (p.Has(SkillSlot.Puls))
                {
                    if (Now - heal.LastTick < p.GetU(SkillSlot.Puls, 0))
                        bHeal = false;
                    else
                        heal.LastTick = Now;
                }
                if (bHeal && (heal.HP != 0 || heal.MP != 0))
                    chr.Recover(heal.HP, heal.MP, 0x40);
            }

            if (UpdateLinkOrParasite(chr, action, skill))
                bEnd = true;
        }
        while (false);

        if (!p.Has(SkillSlot.Efr3))
        {
            SkillTargetBlock targets = action.Targets;
            if ((targets.Flag & 4) != 0 && (targets.Flag & 8) != 0)
            {
                if (Now - action.StartTick > targets.Duration)
                    return Finish(chr, action);
                if (bEnd)
                    return Finish(chr, action);
            }
            else
            {
                if (bEnd)
                    return Finish(chr, action);
                bool bOnff = p.Has(SkillSlot.Onff), bDura = p.Has(SkillSlot.Dura);
                if (!bOnff && bDura)
                {
                    if (Now - action.StartTick > unchecked(data.ExtraDuration + p.GetU(SkillSlot.Dura, 0)))
                        return Finish(chr, action);
                }
                else if (bOnff && !bDura && data.Holder == SkillHolder.Caster)
                {
                    if (data.OnOffLastTick is not { } dwLastTick)
                    {
                        Diagnostics.AssertFail("SkillActionHandler_Kind3: no on / off block");
                        dwLastTick = 0;
                    }
                    if (Now - dwLastTick > p.GetU(SkillSlot.Onff, 0))
                    {
                        int nCost = p.Get(SkillSlot.Onff, 1);
                        if (chr.CurMP < nCost)
                            return Finish(chr, action);
                        if (TryGetvParam(chr, skill, SkillSlot.GetBDMD, out uint dwBdmd))
                            nCost = (int)((1.0 - dwBdmd / 100.0) * nCost);
                        chr.ConsumeHpMp(0, nCost, 4);
                        data.OnOffLastTick = Now;
                    }
                }
                else if (p.Has(SkillSlot.Summ) && Now - action.StartTick > p.GetU(SkillSlot.Summ, 0))
                {
                    return Finish(chr, action);
                }
            }
        }
        else if (bEnd)
        {
            return Finish(chr, action);
        }

        // A shield wall without hits left ends the shield (3).
        if (p.Has(SkillSlot.Pw) && block.ShieldBuff == action && data.WallHitsLeft == 0)
        {
            uint dwOverlap = unchecked((uint)row.ActionOverlap);
            if (data.Holder == SkillHolder.Target)
            {
                if (p.Has(SkillSlot.Ovl2))
                    dwOverlap = p.GetU(SkillSlot.Ovl2);
                if (dwOverlap != 0)
                    block.SetOverlapBits(dwOverlap, true);
            }
            else if (!p.Has(SkillSlot.Lnks) && dwOverlap != 0)
            {
                block.SetOverlapBits(dwOverlap, true);
            }
            block.ShieldBuff = null;
            chr.SetMotionState(0, 0xFF, 0f);
            return 3;
        }
        if (data.HawkAttack != null)
            SummonTick(chr, action);
        return 0;
    }

    /// <summary>
    /// sSkillActor::SummonTick (sub_582750): the hawk hits its living target with the fixed damage
    /// of 'summ' (the character's weapon skill's mastery level; a special spawn's fixed damage; at
    /// least 1) once per interval ([2]) of its aim; 0x30D1 to the region (0x8000: the target died).
    /// A target that is gone is dropped.
    /// </summary>
    private void SummonTick(CharacterObject chr, SkillAction action)
    {
        SkillActionData data = action.Data;
        if (data.HawkAttack is not { } hawk)
        {
            Diagnostics.AssertFail("sSkillActor::SummonTick: no hawk");
            return;
        }
        if (hawk.TargetID == 0)
            return;
        if (FindChar(hawk.TargetID) is not { IsChar: true, LifeState: 1 } target)
        {
            hawk.TargetID = 0;
            return;
        }
        SkillParams p = data.Skill.Params;
        uint dwInterval = p.GetU(SkillSlot.Summ, 2);
        if (Now - hawk.LastTick < dwInterval)
            return;
        if (Now - hawk.StartTick > dwInterval)
            return;
        hawk.LastTick = Now;

        uint dwWeaponSkill = chr is PlayerCharacter pc ? pc.GetWeaponSkillID(pc.WeaponTypeID) : 0;
        SkillData? weaponSkill = FindUsableSkill(chr, dwWeaponSkill);
        if (weaponSkill == null)
        {
            Diagnostics.AssertFail("sSkillActor::SummonTick: no weapon skill");
            return;
        }
        // FORMULA_FIXED_DAMAGE: the physical and magical values at +0C / +10 of 'summ'.
        FormulaFixedDamage fixedDamage = new(p.GetU(SkillSlot.Summ, 3), p.GetU(SkillSlot.Summ, 4));
        byte byLevel = GetSkillMasteryLevel(chr, weaponSkill);
        Formulae formulae = _game.Formulae;
        uint dwPhy = unchecked((ushort)formulae.CalcPhyFixedDamage(target, chr, fixedDamage, byLevel));
        uint dwDamage = unchecked((ushort)(formulae.CalcMagFixedDamage(target, chr, fixedDamage, byLevel) + dwPhy));
        if ((ushort)dwDamage == 0)
            dwDamage = 1;
        if (target.IsMonster && _game.SpecialSpawns.HasRefObj(RefObjIDOf(target)))
            dwDamage = FixedDamageOf(target);
        target.TakeDamage(_game, chr, unchecked((ushort)dwDamage), unchecked((ushort)dwDamage), CharacterObject.HitKindSkill);
        if (target.LifeState is 2 or 3)
            dwDamage |= 0x8000;
        Msg msg = new(MsgSummonHit);
        msg.WriteUInt32(data.ActionID).WriteUInt32(hawk.TargetID).WriteUInt16(unchecked((ushort)dwDamage));
        chr.SendToBlock(msg);
    }

    /// <summary>
    /// sSkillActor::Finish (sub_5829D0): the end of a buff (held by the caster or by a target).
    /// First the link or the parasite: a partner's buff forgets the link; the caster's link action
    /// clears no overlap, releases the relation of 'hntp' and ends its partner (a skill object
    /// dies, a character's buff of the link ends with End 1); a holder leaves the parasite's set;
    /// the owner's parasite ends the buffs of the other holders (End 0). The caster's side drops
    /// the breakable buff, the +1F8 action and the mana shield; the target's side takes 'ovl2' as
    /// the overlap to clear, leaves the slot of its link kind ('lkdr' / 'lkdh' lists, 'lkdd',
    /// 'lkag', 'abnb') and drops the stone. Then the damage return slot,
    /// the block flags of the buff, the overlap bits, the status resistance of 'real', the hide
    /// (body mode 0, the 'GET_STSP' speeds), the detect slots, the transformation, the motion of an
    /// 'ao' / 'pw' buff, the cast, the shield, the 'hitm' and summon slots, the linked action, the
    /// speed buff ('hst2' gives the other speed buff its speed back), the arena action; 'chcr' /
    /// 'cmcr' cut HP / MP above their share of the maximum (with the vital change); the speeds;
    /// the 'ovl2' bits. Always 3.
    /// </summary>
    private int Finish(CharacterObject chr, SkillAction action)
    {
        SkillActionData data = action.Data;
        SkillData skill = data.Skill;
        SkillParams p = skill.Params;
        SkillBlock block = chr.SkillBlock;
        uint dwReset = unchecked((uint)skill.Ref.ActionOverlap);

        if (data.Link is { } link)
        {
            if (data.Holder == SkillHolder.Target)
            {
                link.PartnerID = 0;
                data.Link = null;
            }
            else
            {
                dwReset = 0;
                if (p.Has(SkillSlot.Hntp))
                    chr.Relations.ReleaseRelation(link.Relation);
                if (link.PartnerID != 0 && _game.FindObject(link.PartnerID) is { } partner)
                {
                    if (partner is SkillObject skillObject)
                    {
                        skillObject.SetLifeState(3);
                    }
                    else if ((partner as CharacterObject)?.SkillBlock.FindBuff(skill.ID, link.BuffActionID) is { } partnerBuff)
                    {
                        partnerBuff.End(1);
                        partnerBuff.Data.Link = null;
                    }
                }
            }
        }
        else if (data.Parasite is { } parasite)
        {
            if (data.Holder == SkillHolder.Target)
            {
                parasite.Holders.Remove(chr.GameID);
                data.Parasite = null;
            }
            else
            {
                foreach (uint dwHolderID in parasite.Holders)
                {
                    if (FindChar(dwHolderID) is { } holder && holder != chr
                        && holder.SkillBlock.FindBuff(skill.ID, 0) is { } holderBuff)
                    {
                        holderBuff.End(0);
                        holderBuff.Data.Parasite = null;
                    }
                }
            }
        }

        if (data.Holder == SkillHolder.Caster)
        {
            if (p.Has(SkillSlot.Skc) && p.Get(SkillSlot.Skc) != 0)
                block.Breakable.Remove(action);
            if (p.Has(SkillSlot.Rpkt))
                block.Action1F8 = null;
            if (p.Has(SkillSlot.Dgmp))
                block.ManaShieldBuff = null;
        }
        else if (data.Holder == SkillHolder.Target)
        {
            if (p.Has(SkillSlot.Ovl2))
                dwReset = p.GetU(SkillSlot.Ovl2);
            if (p.Has(SkillSlot.Lnks))
            {
                if (p.Has(SkillSlot.Lkdr))
                    block.RemoveLink(action);
                else if (p.Has(SkillSlot.Lkdh))
                    block.RemovePartyLink(action);
                else if (p.Has(SkillSlot.Lkdd))
                    block.PartySplitBuff = null;
                else if (p.Has(SkillSlot.Lkag))
                    block.ThreatLink = null;
                else if (p.Has(SkillSlot.Abnb))
                    block.AbnormalReturnBuff = null;
            }
            if (p.Has(SkillSlot.Stns))
            {
                block.StoneBuff = null;
                if (chr is PlayerCharacter stoned)
                    stoned.StoneSourceID = 0;
            }
        }
        if (p.Has(SkillSlot.Dmgr))
            block.DamageReturnBuff2 = null;
        if (data.BlockFlags != 0)
            block.UpdateFlags(data.BlockFlags, null);
        if (dwReset != 0)
            block.SetOverlapBits(dwReset, true);
        if (p.Has(SkillSlot.Real))
            block.UpdateStatusResist(p.GetU(SkillSlot.Real, 0), data.ActionID, p.GetU(SkillSlot.Real, 2), p.GetU(SkillSlot.Real, 1), true);
        if (p.Has(SkillSlot.Hide) && !p.Has(SkillSlot.Trap))
        {
            SetBodyMode(chr, 0);
            if (p.Has(SkillSlot.GetSTSP))
            {
                chr.Params.Remove(0x17, 6);
                chr.Params.Remove(0x18, 6);
            }
            block.HideBuff = null;
        }
        if (p.Has(SkillSlot.Dtt))
            block.Action21C = null;
        if (p.Has(SkillSlot.Dttp) && data.Holder == SkillHolder.Target)
            block.Action220 = null;
        if (p.Has(SkillSlot.Msch))
        {
            if (p.Get(SkillSlot.Msch) is 1 or 2)
                (chr as PlayerCharacter)?.EndTransform();
            block.TransformBuff = null;
        }
        if ((p.Has(SkillSlot.Ao) || p.Has(SkillSlot.Pw)) && chr.MotionState == 0x0F)
        {
            chr.SetMotionState(0, 0xFF, 0f);
            block.Casting = null;
        }
        if (block.Casting == action)
            block.Casting = null;
        if (p.Has(SkillSlot.Pw))
        {
            block.ShieldBuff = null;
            chr.SetMotionState(0, 0xFF, 0f);
        }
        if (p.Has(SkillSlot.Hitm) && data.Holder == SkillHolder.Target)
            block.HitmBuff = null;
        if (data.HawkAttack != null)
            block.SummonAction = null;
        if (skill.Ref.BasicActivity == 1 && KindOf(skill) == 3 && p.Has(SkillSlot.Att))
            block.LinkedAction = null;
        if (p.Has(SkillSlot.Hste))
        {
            block.SpeedBuff = null;
        }
        else if (p.Has(SkillSlot.Hst2))
        {
            // The other speed buff gets its speed back (parameters 0x17 / 0x18).
            if (block.SpeedBuff is { } other)
            {
                if (other == action)
                {
                    block.SpeedBuff = null;
                }
                else
                {
                    SkillData otherSkill = other.Data.Skill;
                    if (otherSkill.Params.Has(SkillSlot.Hste))
                    {
                        chr.Params.Set(0x17, ParamCategory.Multiply, other.ParamKey, otherSkill.Params.GetU(SkillSlot.Hste));
                        chr.Params.Set(0x18, ParamCategory.Multiply, other.ParamKey, otherSkill.Params.GetU(SkillSlot.Hste));
                    }
                    else
                    {
                        Diagnostics.Log(0x2000001, $"HST2 Changed param skill error [{otherSkill.Ref.ID}]");
                    }
                }
            }
        }
        if (p.Has(SkillSlot.Pola))
            chr.SetModifier(false, skill);
        if (block.Action218 is { } arena && arena.Data.Skill.Ref.ID == skill.Ref.ID)
            block.Action218 = null;
        // The listener of the target block: 1, the action ends (the skill keeper's).
        action.Targets.Trigger?.Invoke(1, action);

        bool bVital = false;
        if (p.Has(SkillSlot.Chcr))
        {
            int nLimit = (int)(p.GetU(SkillSlot.Chcr) / 100.0 * chr.MaxHP);
            if (chr.CurHP > nLimit)
                chr.SetCurHP(nLimit);
            bVital = true;
        }
        if (p.Has(SkillSlot.Cmcr))
        {
            int nLimit = (int)(p.GetU(SkillSlot.Cmcr) / 100.0 * chr.MaxMP);
            if (chr.CurMP > nLimit)
                chr.SetCurMP(nLimit);
            chr.SendVitalChange();
        }
        else if (bVital)
        {
            chr.SendVitalChange();
        }
        if (p.Has(SkillSlot.Hste) || p.Has(SkillSlot.Hst2))
            chr.UpdateSpeed();
        if (p.Has(SkillSlot.Ovl2) && p.Get(SkillSlot.Ovl2) != 0)
            block.SetOverlapBits(p.GetU(SkillSlot.Ovl2), true);
        return 3;
    }

    // The taunt of a 'hitm' buff on a living player (SkillGlobal.cpp:1017): when the caster is
    // found (filter 0) the player takes notice of it (a hit of 0) and the buff keeps the caster;
    // a character or structure found ends the player's first relation, and a character other
    // than the player and not a pet is observed again (mask 2, range 0x140).
    private void ApplyTaunt(CharacterObject caster, CharacterObject target, SkillActionData buffData)
    {
        if (target.FindTarget(_game, caster.GameID, 0, out CharacterObject? found) != FindTargetResult.Ok || found == null)
            return;
        target.TakeDamage(_game, caster, 0, 0, CharacterObject.HitKindSkill);
        buffData.CasterID = caster.GameID;
        if (found.IsChar || found.IsStruct)
        {
            Objects.Relations.RelationManager relations = target.Relations;
            relations.DetachFirst(0);
            if (found != target && found.IsChar && !found.IsPet)
                relations.GetRelation(0)?.Observe(found, 2, 0x140);
        }
    }

    // CGObjChar::SetBodyMode (slot 198) with 0xFF, 0, 0: a player's, or an NPC's.
    private static void SetBodyMode(CharacterObject chr, byte byMode)
    {
        if (chr is PlayerCharacter pc)
            pc.SetBodyMode(byMode, 0xFF, 0f, 0);
        else if (chr is NpcObject npc)
            npc.SetBodyMode(byMode);
    }

    /// <summary>
    /// sSkillActor::FinishKind4 (sub_587210), the end of a passive: 'dmgr' clears the damage return
    /// buff, 'real' removes the status resistance.
    /// </summary>
    private static void FinishKind4(CharacterObject chr, SkillAction action)
    {
        SkillParams p = action.Data.Skill.Params;
        if (p.Has(SkillSlot.Dmgr))
            chr.SkillBlock.DamageReturnBuff = null;
        if (p.Has(SkillSlot.Real))
            chr.SkillBlock.UpdateStatusResist(p.GetU(SkillSlot.Real, 0), action.Data.ActionID, p.GetU(SkillSlot.Real, 2), p.GetU(SkillSlot.Real, 1), true);
    }

    // ------------------------------------------------------------------------------------------
    // The required items

    /// <summary>
    /// HasEquippedRequiredItems (sub at ZoeZoeRnd.cpp, <paramref name="bReqn"/>) and the walk of
    /// Kind3_HasRequiredItems (the tick, without the 'reqn' count): the 'reqi' slots (up to five,
    /// the first missing ends them): the armour kinds 1 .. 3 / 9 .. 11 (one slot by its value, or
    /// with value 0 every slot 1 .. 6 of the kind), 4 the shield, 6 the weapon, 14 the avatar.
    /// With 'reqn' every slot must match.
    /// </summary>
    /// <remarks>
    /// 'reqi' 14 has two forms: <paramref name="bAvatarByType"/> (HasRequiredItems, ZoeZoeRnd.cpp)
    /// matches the class (TypeID &gt;&gt; 11) of the item in avatar slot 4 (GetAvatarSlot4TypeID,
    /// sub_4EAE20) against the value; otherwise (Kind3_HasRequiredItems, HasEquippedRequiredItems)
    /// a value of 1 needs an item in avatar slot 4 whose period is valid. Only a player has an
    /// avatar inventory: any other character never matches kind 14.
    /// </remarks>
    private bool HasRequiredItems(CharacterObject chr, SkillData skill, bool bReqn, bool bAvatarByType = false)
    {
        SkillParams p = skill.Params;
        ushort wShield = chr.ShieldTypeID;
        ushort wWeapon = chr.WeaponTypeID;
        bool bMatched = false;
        int nMatchCount = 0;
        int i = 0;
        for (; i < 5; ++i)
        {
            int nSlot = SkillParams.ReqiSlot(i);
            if (!p.Has(nSlot) || bMatched)
                break;
            uint dwKind = p.GetU(nSlot);
            uint dwValue = p.GetU(nSlot, 1);
            switch (dwKind)
            {
                case 1:
                case 2:
                case 3:
                case 9:
                case 10:
                case 11:
                    if (dwValue != 0)
                    {
                        ushort wArmor = chr.GetArmorTypeID((int)dwValue);
                        if ((uint)(wArmor >> 11) == dwValue && chr.IsArmorUsable((int)dwValue))
                            bMatched = true;
                    }
                    else
                    {
                        for (int n = 1; n <= 6; ++n)
                        {
                            ushort wArmor = chr.GetArmorTypeID(n);
                            if (dwKind != (uint)((wArmor >> 7) & 0x0F))
                            {
                                bMatched = false;
                                break;
                            }
                            if (chr.IsArmorUsable(n))
                                bMatched = true;
                        }
                    }
                    break;
                case 4:
                    if ((uint)(wShield >> 11) == dwValue && chr.IsShieldUsable)
                        bMatched = true;
                    break;
                case 6:
                    if ((uint)(wWeapon >> 11) == dwValue && chr.IsWeaponUsable)
                        bMatched = true;
                    break;
                case 14:
                    if (bAvatarByType)
                    {
                        ushort wAvatar = GetAvatarSlot4(chr)?.TypeID ?? 0;
                        if ((uint)(wAvatar >> 11) == dwValue)
                            bMatched = true;
                    }
                    else if (dwValue == 1 && HasValidAvatarSlot4(chr))
                        bMatched = true;
                    break;
            }
            if (bReqn && p.Has(SkillSlot.Reqn))
            {
                if (!bMatched)
                    return false;
                bMatched = false;
                ++nMatchCount;
            }
        }
        if (nMatchCount != 0 && nMatchCount == i)
            return true;
        return bMatched;
    }

    /// <summary>CGObjChar::GetAvatarInventoryItem(4): the item of avatar slot 4; null for a non-player.</summary>
    private static InventoryItem? GetAvatarSlot4(CharacterObject chr) => (chr as PlayerCharacter)?.AvatarInventory[4];

    /// <summary>The 'reqi' 14 test of the tick and of HasEquippedRequiredItems: avatar slot 4 holds an item whose period is valid (CGItem::IsAvatarPeriodValid).</summary>
    private bool HasValidAvatarSlot4(CharacterObject chr) =>
        GetAvatarSlot4(chr) is { } item && item.IsAvatarPeriodValid(_game.UnixNow());

    /// <summary>
    /// CGCharSkillBlock::ReapplyItemBuffs (sub_59F0E0, after an equipment change): every 'reqi' buff
    /// of the caster: one with an activity whose items are gone ends (not SKILL_CH_FIRE_SHIELD_);
    /// a passive whose items are there gets its parameters back (ApplyCharParams without the
    /// stats) and is on; a passive whose items are gone loses its status resistance (with the
    /// level and value read swapped, as the original), its parameter values and modifiers and is off.
    /// </summary>
    public void ReapplyItemBuffs(CharacterObject chr)
    {
        SkillBlock block = chr.SkillBlock;
        foreach (SkillAction buff in block.Actions.ToArray())
        {
            SkillActionData data = buff.Data;
            SkillData skill = data.Skill;
            if (!skill.Params.Has(SkillParams.ReqiSlot(0)) || data.Holder != SkillHolder.Caster)
                continue;
            bool bMatched = HasRequiredItems(chr, skill, true);
            if (skill.Ref.BasicActivity != 0)
            {
                if (!bMatched && !skill.Ref.BasicCode.Contains("SKILL_CH_FIRE_SHIELD_", StringComparison.Ordinal))
                    buff.End(0);
            }
            else if (bMatched)
            {
                if (buff.Active == 0)
                {
                    ApplyCharParams(chr, buff, true);
                    buff.Active = 1;
                }
            }
            else if (buff.Active == 1)
            {
                SkillParams p = skill.Params;
                if (p.Has(SkillSlot.Real))
                    block.UpdateStatusResist(p.GetU(SkillSlot.Real, 0), data.ActionID, p.GetU(SkillSlot.Real, 1), p.GetU(SkillSlot.Real, 2), true);
                RemoveSkillParams(chr, skill);
                chr.Params.RemoveFromAllAndNotify(buff.ParamKey);
                buff.Active = 0;
            }
        }
    }

    // ------------------------------------------------------------------------------------------
    // The messages and the passives

    /// <summary>
    /// CGCharSkillBlock::SendBuffData (sub_59AF00): 0xB0BD to the region {game ID, skill ID,
    /// action ID (0 without the parameter block), ['efta': the holder], ['GET_RPBU' / 'GET_STDU' /
    /// 'GET_DTDR': the extra duration], ['hitm': the caster]}.
    /// </summary>
    /// <remarks>
    /// The original reads the holder, extra duration and caster through the parameter block even
    /// when ApplyEffects passes none (a NULL read); the port writes 0 for them.
    /// </remarks>
    public static void SendBuffData(CharacterObject owner, SkillActionData? data, SkillData skill)
    {
        SkillParams p = skill.Params;
        Msg msg = new(MsgBuffData);
        msg.WriteUInt32(owner.GameID).WriteUInt32(skill.ID).WriteUInt32(data?.ActionID ?? 0);
        if (p.Has(SkillSlot.Efta))
            msg.WriteByte(data?.Holder ?? 0);
        if (p.Has(SkillSlot.GetRPBU) || p.Has(SkillSlot.GetSTDU) || p.Has(SkillSlot.GetDTDR))
            msg.WriteUInt32(data?.ExtraDuration ?? 0);
        if (p.Has(SkillSlot.Hitm))
            msg.WriteUInt32(data?.CasterID ?? 0);
        owner.SendToBlock(msg);
    }

    /// <summary>
    /// CGCharSkillBlock::EngagePassiveSkills (sub at ZoeZoeRnd.cpp): every learned skill of a player
    /// without activity (the passives, in the order of the skill IDs) gets a new action (the skill,
    /// target flag 0) that its handler engages (event 3). Other characters have learned none.
    /// </summary>
    public void EngagePassiveSkills(CharacterObject chr)
    {
        if (chr is not PlayerCharacter player)
            return;
        foreach (uint dwSkillID in player.Skills.Skills.Keys.Order().ToArray())
        {
            if (Table.Find(dwSkillID) is not { } skill || skill.Ref.BasicActivity != 0)
                continue;
            SkillTargetBlock targets = new() { SkillID = skill.ID, Flag = 0 };
            SkillAction action = new(targets, new SkillActionData(skill, ActionIds));
            HandleAction(3, chr, action);
        }
    }

    /// <summary>
    /// CGObjChar::UpdateStates (the 0.3 s schedule): the skill block (<see cref="Update"/>), then
    /// the abnormal states (CGCharAbnormalStatusMgr::Update).
    /// </summary>
    public void UpdateStates(CharacterObject chr)
    {
        Update(chr);
        chr.Abnormal.Update(_game);
    }
}
