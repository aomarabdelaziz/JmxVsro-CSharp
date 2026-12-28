using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Abnormal;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The abnormal states the hits give (sTargetHitResult::ApplyAbnormalStates and its tables,
/// ZoeZoeRnd.cpp), their application to the target (ApplyStatus) and the end of status 24
/// (CGCharSkillBlock::OnStatus24End).
/// </summary>
public sealed partial class SkillEngine
{
    /// <summary>The 'tb' state ended (to the region): kind 4, the flag (0x80 the owner died), the game ID, the damage.</summary>
    public const ushort MsgStateDamage = 0xB0BC;

    // g_adwBurnValueByLevel: the 'bu' damage per tick by the skill value [2].
    private static readonly uint[] s_adwBurnValueByLevel =
    [
           0,    8,    9,   11,   12,   14,   15,   17,   19,   20,
          22,   24,   26,   29,   31,   33,   36,   39,   41,   44,
          47,   50,   54,   57,   61,   64,   68,   72,   76,   81,
          85,   90,   95,  100,  106,  111,  117,  123,  129,  136,
         142,  149,  157,  164,  172,  180,  189,  197,  206,  216,
         226,  236,  246,  257,  268,  280,  292,  305,  318,  331,
         345,  359,  374,  389,  405,  422,  439,  457,  475,  494,
         513,  533,  554,  576,  598,  621,  645,  670,  695,  721,
         749,  777,  806,  835,  866,  898,  931,  965, 1000, 1036,
        1074, 1112, 1152, 1193, 1236, 1280, 1325, 1371, 1419, 1469,
        1520, 1573, 1627, 1683, 1741, 1800, 1862, 1925, 1991, 2058,
        2127, 2199, 2272, 2348, 2427, 2507, 2590, 2676, 2764, 2855,
        2949, 3045, 3145, 3247, 3352, 3461, 3573, 3688, 3806, 3928,
        4054, 4183, 4316, 4454, 4595, 4740, 4890, 5044, 5202, 5365,
        5533,
    ];

    // SKILL_STATE_MIN_CHANCE_RATE: (double)0.1f.
    private const double StateMinChanceRate = 0.10000000149011612;
    // SKILL_STATE_DEFAULT_INTERVAL: the tick of a state without 'puls'.
    private const uint StateDefaultInterval = 2000;

    private enum ResistState { Fz, Fb, Es, Bu, Ps, Zb }

    // RESIST_STATE_INFO: the parameter, the target's resistance and reduction, the roll kind, the
    // status index, the bit of the result.
    private readonly record struct ResistStateInfo(int Slot, ushort ResistParam, ushort ReduceParam, uint RollKind, byte Index, uint Bit);

    private static readonly ResistStateInfo[] s_aResistState =
    [
        new(SkillSlot.Fz, 27, 145, 1, 0, 0x01),
        new(SkillSlot.Fb, 28, 146, 2, 1, 0x02),
        new(SkillSlot.Es, 29, 147, 3, 3, 0x04),
        new(SkillSlot.Bu, 30, 148, 4, 2, 0x08),
        new(SkillSlot.Ps, 31, 149, 5, 4, 0x10),
        new(SkillSlot.Zb, 32, 150, 6, 5, 0x20),
    ];

    // STATE_VALUE: the status field and the skill value it takes.
    private readonly record struct StateValue(Action<AbnormalStatus, uint> Set, int Value);

    // LEVEL_STATE_INFO: the parameter, the resistance, the roll kind, the status index, the bit,
    // a ticking state, level 0 takes the attacker's, the values the status keeps.
    private readonly record struct LevelStateInfo(int Slot, int Resist, uint RollKind, byte Index, uint Bit, bool Interval, bool OwnLevel, StateValue[] Values);

    private static readonly Action<AbnormalStatus, uint> s_setDw2C = (s, v) => s.Dw2C = v;
    private static readonly Action<AbnormalStatus, uint> s_setDw34 = (s, v) => s.Dw34 = v;
    private static readonly Action<AbnormalStatus, uint> s_setDw38 = (s, v) => s.Dw38 = v;
    private static readonly Action<AbnormalStatus, uint> s_setDw3C = (s, v) => s.Dw3C = v;
    private static readonly Action<AbnormalStatus, uint> s_setDw40 = (s, v) => s.Dw40 = v;
    private static readonly Action<AbnormalStatus, uint> s_setDw44 = (s, v) => s.Dw44 = v;
    private static readonly Action<AbnormalStatus, uint> s_setDw48 = (s, v) => s.Dw48 = v;

    // LEVEL_STATE_ST: the stun, blocked by a shield of 'pw' bit 4 against an 'att' bit 4 skill.
    private const int LevelStateSt = 7;

    private static readonly LevelStateInfo[] s_aLevelState =
    [
        new(SkillSlot.Se,    0,  7,  6, 0x00000040, false, false, []),
        new(SkillSlot.Rt,    1,  8,  7, 0x00000080, false, false, []),
        new(SkillSlot.Sl,    2,  9,  8, 0x00000100, false, true,  []),
        new(SkillSlot.Fe,    3, 10,  9, 0x00000200, false, false, []),
        new(SkillSlot.My,    4, 11, 10, 0x00000400, true,  false, [new(s_setDw3C, 3)]),
        new(SkillSlot.Bl,    5, 12, 11, 0x00000800, true,  false, [new(s_setDw38, 3), new(s_setDw40, 4)]),
        new(SkillSlot.Dn,    6, 14, 13, 0x00002000, false, false, [new(s_setDw48, 3)]),
        new(SkillSlot.St,    7, 15, 14, 0x00004000, false, true,  []),
        new(SkillSlot.Ds,    8, 17, 15, 0x00008000, true,  false, [new(s_setDw44, 3)]),
        new(SkillSlot.Ca,    9, 18, 16, 0x00010000, true,  false, []),
        new(SkillSlot.Cssr, 12, 19, 19, 0x00080000, false, false, [new(s_setDw38, 3)]),
        new(SkillSlot.Csit, 13, 20, 20, 0x00100000, false, false, [new(s_setDw38, 3)]),
        new(SkillSlot.Cspd, 10, 21, 17, 0x00020000, false, false, [new(s_setDw34, 3)]),
        new(SkillSlot.Csmd, 11, 22, 18, 0x00040000, false, false, [new(s_setDw34, 3)]),
        new(SkillSlot.Cshp, 14, 23, 21, 0x00200000, false, false, [new(s_setDw2C, 3), new(s_setDw34, 4), new(s_setDw38, 5)]),
        new(SkillSlot.Csmp, 15, 24, 22, 0x00400000, false, false, [new(s_setDw2C, 3), new(s_setDw34, 4), new(s_setDw38, 5)]),
    ];

    // StateRollFlags: the kind in the top byte (CGCharSkillBlock::Roll).
    private static uint StateRollFlags(uint dwKind) => dwKind << 24;

    // StateInterval: 'puls' [0], else 2000 ms.
    private static uint StateInterval(SkillData skill) =>
        skill.Params.Has(SkillSlot.Puls) ? skill.Params.GetU(SkillSlot.Puls, 0) : StateDefaultInterval;

    // FindParam(id)[1] of a skill parameter value ('getv'), if the character has it.
    private static bool TryGetvParam(CharacterObject chr, SkillData skill, int nSlot, out uint dwValue)
    {
        dwValue = 0;
        return skill.Params.Has(nSlot) && chr.TryGetSkillParamValue(skill.Params.GetU(nSlot, 0), out dwValue);
    }

    // SetStateSource: who caused the state and on whom.
    private static void SetStateSource(AbnormalStatus status, CharacterObject attacker, CharacterObject target)
    {
        status.CasterID = attacker.GameID;
        status.W54 = attacker.TypeID;
        status.Dw50 = target.GameID;
        status.Dw58 = 0;
        status.PvPValue = 0;
        if (attacker is PlayerCharacter pc)
            status.Dw58 = pc.JID;
    }

    // NewState: a new state of the index at the end of the hit's states (NewStatus, sub_597950).
    private static AbnormalStatus NewState(SkillTargetHit hit, byte byIndex)
    {
        AbnormalStatus status = new();
        status.SetIndex(byIndex);
        hit.Statuses.Add(status);
        return status;
    }

    /// <summary>
    /// sTargetHitResult::ApplyAbnormalStates (sub_590680): the abnormal states the skill gives the
    /// target (none for a vehicle, a hit of damage kind 2 or a siege structure). The target's parameter 169 is the bonus of every
    /// chance (and one more level for the level states). A shield of 'pw' bit 8 blocks the states
    /// of a skill without 'st'; a skill with 'st' and 'att' bit 4 against a shield of 'pw' bit 4
    /// loses its stun. Then the resist states (fz, fb, es, bu, ps, zb), the level states and 'tb'
    /// (0x1000000 in the result).
    /// </summary>
    private uint ApplyAbnormalStates(SkillTargetHit hit, CharacterObject target, CharacterObject attacker, SkillData skill, SkillData? shieldSkill)
    {
        if (target.IsVehicle || hit.DamageKind == 2 || target.IsSiegeStruct)
            return 0;

        SkillParams p = skill.Params;
        uint dwResult = 0;
        int nBonus = (int)target.GetParam(169);
        int nHas169 = nBonus != 0 ? 1 : 0;
        bool bBlocked = false, bStunBlocked = false;
        if (shieldSkill != null)
        {
            uint dwShield = shieldSkill.Params.GetU(SkillSlot.Pw, 0);
            if ((dwShield & 8) != 0 && !p.Has(SkillSlot.St))
                bBlocked = true;
            if (p.Has(SkillSlot.St) && p.Has(SkillSlot.Att) && (p.GetU(SkillSlot.Att, 0) & 4) != 0 && (dwShield & 4) != 0)
                bStunBlocked = true;
        }

        for (int i = 0; i < s_aResistState.Length; ++i)
        {
            if (p.Has(s_aResistState[i].Slot) && !bBlocked && ApplyResistState((ResistState)i, hit, target, attacker, skill, nBonus))
                dwResult |= s_aResistState[i].Bit;
        }
        for (int i = 0; i < s_aLevelState.Length; ++i)
        {
            if (!p.Has(s_aLevelState[i].Slot))
                continue;
            if (i == LevelStateSt ? bStunBlocked : bBlocked)
                continue;
            if (ApplyLevelState(i, hit, target, attacker, skill, nBonus, nHas169))
                dwResult |= s_aLevelState[i].Bit;
        }
        if (p.Has(SkillSlot.Tb) && !bBlocked && ApplyStateTB(hit, target, attacker, skill, nBonus, nHas169))
            return dwResult | 0x1000000;
        return dwResult;
    }

    // ApplyResistState: the attacker's roll on the chance [1] (+ the bonus), the target's
    // resistance, the amount [0] less the target's reduction.
    private static bool ApplyResistState(ResistState nState, SkillTargetHit hit, CharacterObject target, CharacterObject attacker, SkillData skill, int nBonus)
    {
        ResistStateInfo info = s_aResistState[(int)nState];
        SkillParams p = skill.Params;
        if (!attacker.SkillBlock.Roll(unchecked(nBonus + p.Get(info.Slot, 1)), StateRollFlags(info.RollKind)))
            return false;
        int nResist = (int)target.GetParam(info.ResistParam);
        if (nResist >= 100)
            return false;
        int nAmount = (int)((100 - nResist) / 100.0 * p.GetU(info.Slot, 0));
        if (nState == ResistState.Ps && TryGetvParam(attacker, skill, SkillSlot.GetRPTU, out uint dwRptu))
            nAmount = unchecked(nAmount + (int)dwRptu);
        nAmount -= (int)target.GetParam(info.ReduceParam);
        if (nAmount <= 0)
            return false;

        AbnormalStatus status = NewState(hit, info.Index);
        if (nState is ResistState.Bu or ResistState.Ps)
            status.Interval = StateInterval(skill);
        status.Level = 0;
        status.Level2 = unchecked((ushort)nAmount);
        switch (nState)
        {
            case ResistState.Fz:
            case ResistState.Fb:
            case ResistState.Es:
                status.Dw14 = p.GetU(info.Slot, 1);
                break;
            case ResistState.Bu:
                status.F20 = 1.0f;
                status.Dw14 = p.GetU(info.Slot, 1);
                status.W24 = unchecked((ushort)s_adwBurnValueByLevel[p.GetU(info.Slot, 2)]);
                break;
        }
        status.Duration = unchecked((uint)Formulae.GetCountCost(info.Index, status.Level2));
        if (nState == ResistState.Es)
        {
            status.Dw28 = p.GetU(info.Slot, 2);
        }
        else if (nState == ResistState.Ps)
        {
            status.Dw38 = p.GetU(info.Slot, 2);
            if (TryGetvParam(attacker, skill, SkillSlot.GetRPDU, out uint dwRpdu))
                status.Dw38 = unchecked(status.Dw38 + dwRpdu);
        }
        SetStateSource(status, attacker, target);
        return true;
    }

    // AttackerStateLevel: a siege object attacker's owner level (slot 405), else a tenth of the
    // attacker's level.
    private static int AttackerStateLevel(CharacterObject attacker) =>
        attacker.IsSiegeObjectOfType(2) && attacker is Objects.Siege.SiegeObject siegeObject ? siegeObject.OwnerLevel : attacker.Level / 10;

    // ResistedChance: the target's resistance lowers the chance; its value is halved once per level
    // the skill is above the resistance's level; the items' sum is a percent of what is left.
    private static int ResistedChance(CharacterObject target, int nResist, uint dwSkillLevel, int nChance, int nBonus)
    {
        target.SkillBlock.GetStatusResist(nResist, out int nResistLevel, out int nResistValue, out int nItemResist);
        if (nResistLevel != 0)
        {
            int nDiff = unchecked((int)dwSkillLevel) - nResistLevel;
            while (nDiff > 0)
            {
                nResistValue /= 2;
                --nDiff;
            }
        }
        int nTotal = nBonus + nChance - nResistValue;
        if (nItemResist != 0 && nTotal > 0)
            nTotal = (int)((1.0 - nItemResist / 100.0) * nTotal);
        return nTotal;
    }

    // ApplyLevelState: duration [0] and chance [1] fall with the level of the target above 10 *
    // level (2.5 % / 5 % per level, at least half / a tenth of the base).
    private static bool ApplyLevelState(int nState, SkillTargetHit hit, CharacterObject target, CharacterObject attacker, SkillData skill, int nBonus, int nHas169)
    {
        LevelStateInfo info = s_aLevelState[nState];
        SkillParams p = skill.Params;
        int nLevel = p.Get(info.Slot, 2);
        if (info.OwnLevel && nLevel == 0)
            nLevel = AttackerStateLevel(attacker);
        int nLevelDiff = target.Level - 10 * (nLevel + nHas169);
        if (nLevelDiff < 0)
            nLevelDiff = 0;
        uint dwBase = p.GetU(info.Slot, 0);
        int nDuration = (int)((1.0 - nLevelDiff * 2.5 / 100.0) * dwBase);
        float fChance = p.GetU(info.Slot, 1);
        int nChance = (int)((1.0 - 5 * nLevelDiff / 100.0) * fChance);
        int nMinDuration = (int)(dwBase * 0.5);
        int nMinChance = (int)(fChance * StateMinChanceRate);
        if (nDuration < nMinDuration)
            nDuration = nMinDuration;
        if (nChance < nMinChance)
            nChance = nMinChance;
        int nTotal = ResistedChance(target, info.Resist, p.GetU(info.Slot, 2), nChance, nBonus);
        if (!attacker.SkillBlock.Roll(nTotal, StateRollFlags(info.RollKind)))
            return false;

        AbnormalStatus status = NewState(hit, info.Index);
        if (info.Interval)
            status.Interval = StateInterval(skill);
        status.Level2 = 0;
        status.Level = unchecked((byte)nLevel);
        status.Duration = unchecked((uint)nDuration);
        foreach (StateValue value in info.Values)
            value.Set(status, p.GetU(info.Slot, value.Value));
        SetStateSource(status, attacker, target);
        return true;
    }

    // ApplyStateTB: 'tb' (status 24): the duration is one of the non-zero bytes of [0] (in seconds)
    // at random, the chance as for the level states without the duration; [3] (+ the attacker's
    // GET_TRAA parameter) is the damage at the end.
    private static bool ApplyStateTB(SkillTargetHit hit, CharacterObject target, CharacterObject attacker, SkillData skill, int nBonus, int nHas169)
    {
        SkillParams p = skill.Params;
        int nLevelDiff = target.Level - 10 * (nHas169 + p.Get(SkillSlot.Tb, 2));
        if (nLevelDiff < 0)
            nLevelDiff = 0;
        float fChance = p.GetU(SkillSlot.Tb, 1);
        int nMinChance = (int)(fChance * StateMinChanceRate);
        int nChance = (int)((1.0 - 5 * nLevelDiff / 100.0) * fChance);
        if (nChance < nMinChance)
            nChance = nMinChance;
        int nTotal = ResistedChance(target, 16, p.GetU(SkillSlot.Tb, 2), nChance, nBonus);

        uint dwBytes = p.GetU(SkillSlot.Tb, 0);
        Span<byte> abPicked = stackalloc byte[4];
        int nCount = 0;
        for (int i = 0; i < 4; ++i)
        {
            byte by = unchecked((byte)(dwBytes >> (8 * i)));
            if (by != 0)
                abPicked[nCount++] = by;
        }
        // A 'tb' whose [0] is 0 gives no state (the original divides by a count of 0).
        if (nCount == 0)
            return false;
        int nPick = Random.Shared.Next(0x8000) % nCount;
        if (!attacker.SkillBlock.Roll(nTotal, StateRollFlags(25)))
            return false;

        AbnormalStatus status = NewState(hit, 0x18);
        status.Level2 = 0;
        status.Duration = 1000u * abPicked[nPick];
        status.Level = unchecked((byte)p.GetU(SkillSlot.Tb, 2));
        status.Dw1C = p.GetU(SkillSlot.Tb, 3);
        if (TryGetvParam(attacker, skill, SkillSlot.GetTRAA, out uint dwTraa))
            status.Dw1C = unchecked(status.Dw1C + dwTraa);
        SetStateSource(status, attacker, target);
        return true;
    }

    /// <summary>
    /// sTargetHitResult::ApplyStatus (sub_593ED0): every state of the hit is added to the target;
    /// with one added the target's states go to its client (0x30D2).
    /// </summary>
    private void ApplyStatus(SkillTargetHit hit, CharacterObject target)
    {
        bool bAdded = false;
        foreach (AbnormalStatus status in hit.Statuses)
        {
            if (target.Abnormal.AddStatus(_game, status))
                bAdded = true;
        }
        if (bAdded)
            target.Abnormal.SendUpdate(Now);
    }

    /// <summary>
    /// CGCharSkillBlock::OnStatus24End (sub_59B300): the status' value (Dw1C) is the damage of the
    /// caster; an owner with no more HP than that takes all of it and the flag 0x80 goes out with
    /// 0xB0BC (to the region). A mercenary, siege object or monster that keeps HP gets the AI's
    /// damage event 2 {caster, damage, threat: the damage for a living siege object or monster}.
    /// </summary>
    /// <remarks>
    /// With a player attacker the threat is first shared by the owner's own 'lkag' link
    /// (ShareDamageWithLink on the owner's block, as the original).
    /// </remarks>
    public void OnStatus24End(CharacterObject owner, AbnormalStatus status)
    {
        byte byFlag = 0;
        if (owner.CurHP > unchecked((int)status.Dw1C))
        {
            CharacterObject? attacker = FindChar(status.CasterID);
            owner.TakeDamage(_game, attacker, unchecked((int)status.Dw1C), unchecked((int)status.Dw1C), CharacterObject.HitKindSkill, status);
            if (owner.IsMercenarySiegeOrMonster)
            {
                Ai.Tactics.AiDamageEvent ev = new()
                {
                    SourceID = status.CasterID,
                    Damage = unchecked((int)status.Dw1C),
                };
                if (owner.IsAliveSiegeOrMonster)
                {
                    ev.Aggro = unchecked((int)status.Dw1C);
                    if (attacker is PlayerCharacter)
                        ShareDamageWithLink(owner, owner, ref ev.Aggro);
                }
                (owner as Objects.Npc.NpcObject)?.Tactics?.OnEvent(2, 0, 0, ev);
            }
        }
        else
        {
            int nHP2 = owner.CurHP;
            int nHP = owner.CurHP;
            CharacterObject? attacker = FindChar(status.CasterID);
            owner.TakeDamage(_game, attacker, nHP, nHP2, CharacterObject.HitKindSkill, status);
            byFlag = 0x80;
        }

        Msg msg = new(MsgStateDamage);
        msg.WriteByte(4).WriteByte(byFlag).WriteUInt32(owner.GameID).WriteUInt16(unchecked((ushort)status.Dw1C));
        owner.SendToBlock(msg);
    }
}
