using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

// The checks before a cast (CheckSkillPreEngageCondition_2 and its parts, ZoeZoeRnd.cpp) and the
// buff rules of the skill block (CanApplyBuff, CheckPartyLink).
public sealed partial class SkillEngine
{
    /// <summary>The bits of the checks of <see cref="CheckPreEngage"/>.</summary>
    public static class CheckKind
    {
        /// <summary>1: the cool time (a player).</summary>
        public const byte CoolTime = 0x01;
        /// <summary>2: the buff rules.</summary>
        public const byte Buff = 0x02;
        /// <summary>4: the weapon.</summary>
        public const byte Weapon = 0x04;
        /// <summary>8: the targets.</summary>
        public const byte Targets = 0x08;
        /// <summary>0x10: the HP / MP costs.</summary>
        public const byte Costs = 0x10;
        /// <summary>0x20: the ammunition.</summary>
        public const byte Ammo = 0x20;
        /// <summary>0x40: the sight of the targets.</summary>
        public const byte Sight = 0x40;
        /// <summary>0x80: the chain delay of the cool time.</summary>
        public const byte Chain = 0x80;
        /// <summary>All the checks.</summary>
        public const byte All = 0xFF;
    }

    // The three boss skills that a sleeping caster may still use (s_apszSleepSkill).
    private static readonly string[] s_sleepSkills =
    [
        "MSKILL_SD_HAROERIS_ATTACK04",
        "MSKILL_SD_SETH_ATTACK04",
        "MSKILL_SD_SETH_ATTACK10",
    ];

    // The objects of the cells CheckQuestSkillArea reads (g_vecSkillCells).
    private readonly List<MessageBlock> _cells = [];

    /// <summary>
    /// CheckSkillPreEngageCondition_2 (0x58D8F0): 0 when the skill may be cast, else the error. The
    /// checks run in the original's order; <paramref name="nKind"/> chooses the optional ones
    /// (<see cref="CheckKind"/>). A null <paramref name="skill"/> is the target block's skill.
    /// </summary>
    public ushort CheckPreEngage(CharacterObject chr, SkillTargetBlock targets, byte nKind, SkillData? skill)
    {
        SkillBlock block = chr.SkillBlock;
        skill ??= Table.Find(targets.SkillID);
        if (skill == null)
            return 0x3003;
        SkillParams p = skill.Params;
        string code = skill.Ref.BasicCode ?? string.Empty;
        bool bSleepSkill = false;
        foreach (string sleep in s_sleepSkills)
        {
            // CompareStringA(NORM_IGNORECASE | SORT_STRINGSORT).
            if (string.Equals(code, sleep, StringComparison.OrdinalIgnoreCase))
            {
                bSleepSkill = true;
                break;
            }
        }
        if (targets.Flag != SkillTargetFlags.NoStateCheck && IsCastStoppedByState(chr, skill, bSleepSkill))
            return 0x3009;
        if (p.Has(SkillSlot.Rpkt) && block.Action1F8 != null)
            return 0x3009;
        if (p.Has(SkillSlot.Qest))
        {
            ushort wError = CheckQuestSkillArea(chr, skill);
            if (wError != 0)
                return wError;
        }

        // 'msch': the transformation (1: into the reference object of the target block, 2: the
        // job suit test).
        if (p.Has(SkillSlot.Msch))
        {
            if (chr.BodyMode == 1)
                return 0x3031;
            int nMsch = p.Get(SkillSlot.Msch);
            if (nMsch == 1)
            {
                if (_game.Services.RefData.FindRefObj(unchecked((int)targets.MschValue)) is not RefObjChar refChar)
                    return 0x3006;
                if (chr.Level < refChar.Lvl)
                    return 0x3008;
                if (chr.IsRiding || chr.HasMotionStateChange || chr.MotionState == 4)
                    return 0x3009;
            }
            else if (nMsch == 2 && IsJobSuitOrFreeBattle(chr))
            {
                return 0x3039;
            }
        }

        // 'hide': not in body mode 1 (unless 'trap'); a player with state 0x0D not for hide 1 / 2.
        if (p.Has(SkillSlot.Hide))
        {
            if (!p.Has(SkillSlot.Trap) && chr.BodyMode == 1)
                return 0x3031;
            if (chr is PlayerCharacter pc && p.Get(SkillSlot.Hide) is 1 or 2 && pc.State0D != 0)
                return 0x3028;
        }

        // 'reqc': bit 4 HP at most 30 % ((double)0.3f), bit 0x10 the target flag 0x10, bit 0x20
        // the flag 0 of the skill block.
        if (p.Has(SkillSlot.Reqc))
        {
            uint dwReqc = p.GetU(SkillSlot.Reqc);
            if ((dwReqc & 4) != 0 && chr.MaxHP * 0.30000001192092896 < chr.CurHP)
                return 0x3036;
            if ((dwReqc & 0x10) != 0 && (targets.Flag & SkillTargetFlags.BodyMode6) == 0)
                return 0x3034;
            if ((dwReqc & 0x20) != 0 && !block.IsFlag0Set)
                return 0x3032;
        }

        // The teleports: not in state 0x80 ('tele' / 'tel3') or with a shield.
        if ((chr.AbnormalMask & 0x80) != 0 && (p.Has(SkillSlot.Tele) || p.Has(SkillSlot.Tel3)))
            return 0x3009;
        if (block.ShieldBuff != null && HasTeleport(skill))
            return 0x3009;

        if (chr is PlayerCharacter player)
        {
            if ((nKind & CheckKind.CoolTime) != 0
                && !player.CoolTimes.IsSkillReady(skill, (nKind & CheckKind.Chain) != 0, false,
                                                  player.FindUsableSkill(skill.ID) != null, Now, _game))
            {
                return 0x3005;
            }
            if (p.Has(SkillSlot.Ao) || p.Has(SkillSlot.Pw))
            {
                if (player.MotionState is 4 or 18 or 8 or 15 or 17)
                    return 0x3009;
                if (player.RideState == 1)
                    return 0x3009;
            }
        }

        if ((nKind & CheckKind.Weapon) != 0)
        {
            ushort wError = CheckWeapon(chr, skill);
            if (wError != 0)
                return wError;
        }
        if ((nKind & CheckKind.Targets) != 0)
        {
            if (skill.Ref.TargetRequired == 1)
            {
                ushort wError = CheckTargets(chr, targets, skill);
                if (wError != 0)
                    return wError;
            }
            else
            {
                // A hurting skill without a target: only on a battle field, else 0x3009 ('qest') or 0x3018.
                if (skill.IsHurting && (p.Has(SkillSlot.Qest) || skill.Ref.BasicActivity != 1)
                    && (chr.Region?.Ref?.IsBattleField ?? 0) == 0)
                {
                    return p.Has(SkillSlot.Qest) ? (ushort)0x3009 : (ushort)0x3018;
                }
                if (chr is PlayerCharacter && (targets.Flag & SkillTargetFlags.Target) != 0)
                    return 0x3006;
            }
        }

        // The costs: HP / MP plus their percentages of the maximum; a player's MP by parameter 0x8D.
        if ((nKind & CheckKind.Costs) != 0)
        {
            var row = skill.Ref;
            int nHP = (ushort)row.ConsumeHP;
            int nMP = (ushort)row.ConsumeMP;
            if (row.ConsumeHPRatio != 0)
                nHP += (int)(chr.MaxHP * ((ushort)row.ConsumeHPRatio / 100.0));
            if (row.ConsumeMPRatio != 0)
                nMP += (int)(chr.MaxMP * ((ushort)row.ConsumeMPRatio / 100.0));
            if (chr is PlayerCharacter)
                nMP = (int)(chr.GetParam(Objects.Params.ParamID.SkillMPCostRate) / 100.0 * nMP);
            if (nHP > 0 && chr.CurHP < nHP)
                return 0x3013;
            if (nMP > 0 && chr.CurMP < nMP)
                return 0x3004;
        }

        // The buff rules: a hidden caster in body mode 4, the links ('lnks' with 'efr3'), the
        // overlaps of a buff without a target.
        if ((nKind & CheckKind.Buff) != 0)
        {
            if (chr.BodyMode == 4 && p.Has(SkillSlot.Hide))
                return 0x300C;
            if (p.Has(SkillSlot.Lnks))
            {
                if (p.Has(SkillSlot.Efr3))
                {
                    ushort wError = CheckPartyLink(chr, skill, null);
                    if (wError != 0)
                        return wError;
                }
            }
            else if (skill.Ref.TargetRequired == 0 && !CanApplyBuff(chr, skill, chr))
            {
                return 0x300C;
            }
        }

        // 'cnsm': the ammunition of a player (the TypeID 3 / 4 and the count).
        if ((nKind & CheckKind.Ammo) != 0 && chr is PlayerCharacter && p.Has(SkillSlot.Cnsm))
        {
            if (chr.GetInventoryItem(ShieldSlot) is not { IsBullet: true } ammo)
                return 0x300E;
            if (((ammo.TypeID >> 7) & 0x0F) != p.GetU(SkillSlot.Cnsm))
                return 0x300E;
            if (p.Get(SkillSlot.Cnsm, 1) != 0 && (uint)(ammo.TypeID >> 11) != p.GetU(SkillSlot.Cnsm, 1))
                return 0x300E;
            if (ammo.StockCount <= 0)
                return 0x300E;
        }

        // Every target must exist and be in sight of the caster.
        if ((nKind & CheckKind.Sight) != 0 && chr is PlayerCharacter && targets.Targets.Count != 0)
        {
            NavPlace own = chr.Place;
            foreach (SkillTarget target in targets.Targets)
            {
                if (FindChar(target.GameID) is not { } obj)
                    return 0x3006;
                if (!_game.Map.Navigation.CanSee(ref own, in obj.Place))
                    return 0x3010;
            }
        }
        return 0;
    }

    private const int ShieldSlot = CharacterObject.ShieldSlot;

    // GetInventoryItem(8) a job suit, or a player in a free battle team.
    private static bool IsJobSuitOrFreeBattle(CharacterObject chr) =>
        chr.GetInventoryItem(8) is { IsJobSuit: true } || (chr is PlayerCharacter pc && pc.IsInFreeBattleTeam);

    /// <summary>
    /// IsCastStoppedByState (part of sub_58D8F0): sleep (0x40) stops a cast that is not a sleep
    /// skill and has no 'nmf'; a stone buff always; then the states 0x4041 (0x4001 for a sleep
    /// skill: the GS-4130 fix of the C++) without 'nmf'. A sealing stone ("MOB_RM_SEALSTONE" in the
    /// code name) ignores the sleep and state tests.
    /// </summary>
    private bool IsCastStoppedByState(CharacterObject chr, SkillData skill, bool bSleepSkill)
    {
        uint dwMask = chr.AbnormalMask;
        bool bNmf = skill.Params.Has(SkillSlot.Nmf);
        string codeName = chr.Ref?.CodeName128 ?? string.Empty;
        bool bSealStone = codeName.Contains("MOB_RM_SEALSTONE", StringComparison.Ordinal);
        if ((dwMask & 0x40) != 0 && !bSleepSkill && !bNmf)
        {
            if (LogDeadSkill)
                Diagnostics.Log(0x3000000, $"CheckSkillPreEngageCondition() -- Skill Cancel (Sleep)  [target:{codeName}]");
            if (!bSealStone)
                return true;
        }
        if (chr.SkillBlock.StoneBuff != null)
        {
            if (LogDeadSkill)
                Diagnostics.Log(0x3000000, $"CheckSkillPreEngageCondition() -- Skill Cancel (StoneSkill)  [target:{codeName}]");
            return true;
        }
        uint dwStopMask = bSleepSkill ? 0x4001u : 0x4041u;
        return (dwMask & dwStopMask) != 0 && !bNmf && !bSealStone;
    }

    /// <summary>
    /// CheckQuestSkillArea (the 'qest' test of sub_58D8F0): no skill object nearer than efr3[2] and
    /// no monster nearer than five times that (the cells within 5 * efr3[2]). 0, 0x3037 or 0x3038.
    /// </summary>
    private ushort CheckQuestSkillArea(CharacterObject chr, SkillData skill)
    {
        uint dwRange = skill.Params.GetU(SkillSlot.Efr3, 2);
        float fRange = (float)(dwRange * 5.0);
        _cells.Clear();
        _game.Map.CollectBlocks(chr.WorldID, chr.Place, fRange, _cells);
        foreach (MessageBlock cell in _cells)
        {
            if (cell.GetLayer(chr.LayerID) is not { } layer)
                continue;
            foreach (GameObject obj in layer.Objects.Values)
            {
                if (obj is SkillObject)
                {
                    if (dwRange > DistanceBetween(obj, chr))
                        return 0x3037;
                }
                else if (obj.IsMonster && unchecked(dwRange * 5u) > DistanceBetween(obj, chr))
                {
                    return 0x3038;
                }
            }
        }
        return 0;
    }

    // DistanceBetween: the distance of the places across their regions (the sum of the squares
    // as a float, then sqrtf).
    private static double DistanceBetween(GameObject obj, GameObject from)
    {
        System.Numerics.Vector3 offset = RegionId.Offset(from.Place.Position, from.Place.Region, obj.Place.Position, obj.Place.Region);
        float fSquare = offset.X * offset.X + offset.Y * offset.Y + offset.Z * offset.Z;
        return MathF.Sqrt(fSquare);
    }

    // ------------------------------------------------------------------------------------------
    // The targets

    /// <summary>
    /// Skill_CheckTargets (part of sub_58D8F0): every target of a target block (flag 1) must be a
    /// near character that is not a silk pet, alive (unless the skill selects dead bodies or has
    /// 'resu'), attackable for a hurting skill, valid for the skill's target groups, the 'hitm'
    /// caster if one holds the owner, PK-allowed between players, within 'resu' / 'reqa' / 'reqc' /
    /// 'msch' / 'lnks', able to take the buff, and within the monster classes of 'ca' / 'mcap'. A
    /// place block (flag 2) needs a place.
    /// </summary>
    /// <remarks>
    /// The caster of the owner's abnormal status 9 (sleep) may not be targeted. A COS target needs an
    /// owner (else the assert); its PK relation is tested against the owner (CheckPKRelation, which
    /// takes the owner) and its 'resu' level is its own. A siege structure
    /// must have state 0, a player's skill on it must be the basic attack or a building skill
    /// (TargetType_Building; it becomes LastSkillID), and a structure other than types 5 / 6 must
    /// have HP; a player's skill on a siege object of type 2 must be the basic attack.
    /// </remarks>
    public ushort CheckTargets(CharacterObject chr, SkillTargetBlock targets, SkillData skill)
    {
        var row = skill.Ref;
        SkillParams p = skill.Params;
        if ((targets.Flag & SkillTargetFlags.Target) != 0)
        {
            if (targets.Targets.Count == 0)
                return 0x3006;
            // The caster of an active status 9 (sleep) of the owner.
            uint dwSleepSource = (chr.AbnormalMask & 0x200) != 0 && chr.Abnormal[9].Active ? chr.Abnormal[9].CasterID : 0;
            foreach (SkillTarget entry in targets.Targets)
            {
                uint dwTargetID = entry.GameID;
                GameObject? obj = _game.FindObject(dwTargetID);
                if (obj == null || CosSummonerItem.IsSilkPet(obj.TypeID))
                    return 0x3006;
                if (!RegionId.IsNear(chr.Place.Region, obj.Place.Region))
                    return 0x3006;
                if (obj is not CharacterObject target)
                {
                    if (row.TargetRequired != 0 && row.TargetTypeAnimal != 0)
                        return 0x3006;
                    continue;
                }
                if (dwSleepSource == dwTargetID)
                    return 0x3006;
                if (row.TargetEtcSelectDeadBody == 0)
                {
                    if (!p.Has(SkillSlot.Resu) && target.LifeState is 2 or 3)
                        return 0x3006;
                    if (target.IsSiegeStruct)
                    {
                        if (target is Objects.Siege.SiegeStructObject siegeStruct && siegeStruct.State != 0)
                            return 0x3006;
                        if (chr is PlayerCharacter)
                        {
                            uint dwSkillID = skill.ID;
                            if (GetBasicAttackSkillID(chr) != dwSkillID && row.TargetTypeBuilding == 0)
                                return 0x3006;
                            chr.SkillBlock.LastSkillID = dwSkillID;
                        }
                        if (!target.IsSiegeStructOfType(6) && !target.IsSiegeStructOfType(5) && target.CurHP == 0)
                            return 0x3006;
                    }
                    else if (target.IsSiegeObjectOfType(2) && chr is PlayerCharacter)
                    {
                        uint dwSkillID = skill.ID;
                        if (GetBasicAttackSkillID(chr) != dwSkillID)
                            return 0x3006;
                        chr.SkillBlock.LastSkillID = dwSkillID;
                    }
                }
                if (skill.IsHurting && !chr.CheckAttackable(target, 0, out ushort wAttackError))
                    return wAttackError;
                if (!IsValidTarget(chr, target, skill))
                    return 0x3006;
                // The original copies status 9 when its mask bit is set and compares the object of
                // its caster ID with the target.
                if ((chr.AbnormalMask & 0x200) != 0 && chr.Abnormal[9].CasterID == target.GameID)
                    return 0x3006;
                if (chr.SkillBlock.HitmBuff is { } hitm && hitm.Data.CasterID != dwTargetID)
                    return 0x3006;
                // A COS target without an owner asserts; a COS with an owner stands for its owner.
                PlayerCharacter? cosOwner = target.IsCos ? (target as CosObject)?.Owner : null;
                if (target.IsCos && cosOwner == null)
                    Diagnostics.AssertFail("Skill_CheckTargets: COS target without owner");
                PlayerCharacter? relationTarget = target as PlayerCharacter ?? cosOwner;
                if (relationTarget != null)
                {
                    if (chr is PlayerCharacter casterPC && chr != target && !casterPC.IsGM)
                    {
                        ushort wError = CheckPKRelation(casterPC, relationTarget, skill);
                        if (wError != 0)
                            return wError;
                    }
                    // 'resu': the target's level must not exceed its first value.
                    if (p.Has(SkillSlot.Resu) && chr is PlayerCharacter && p.GetU(SkillSlot.Resu) != 0
                        && (uint)target.Level > p.GetU(SkillSlot.Resu))
                    {
                        return 0x3012;
                    }
                }
                if (p.Has(SkillSlot.Reqa) && target.MotionState != 8 && (target.AbnormalMask & p.GetU(SkillSlot.Reqa)) == 0)
                    return 0x3006;
                if (p.Has(SkillSlot.Reqc))
                {
                    int nReqc = p.Get(SkillSlot.Reqc) & 0xFF;
                    if ((nReqc & 1) != 0 && target.MotionState != 8)
                        return 0x3006;
                    if ((nReqc & 8) != 0 && PartyIDOf(chr) != PartyIDOf(target))
                        return 0x3006;
                }
                if (p.Has(SkillSlot.Msch) && p.Get(SkillSlot.Msch) == 2)
                {
                    if (target is PlayerCharacter && IsJobSuitOrFreeBattle(target))
                        return 0x3039;
                    if (p.GetU(SkillSlot.Msch, 1) < (uint)target.Level)
                        return 0x3035;
                    if (target is PlayerCharacter suited && (suited.IsGM || suited.PKState == 2))
                        return 0x3039;
                }
                if (p.Has(SkillSlot.Lnks))
                {
                    ushort wError = CheckPartyLink(chr, skill, target);
                    if (wError != 0)
                        return wError;
                }
                bool bSameCast = false;
                if (chr == target && chr.SkillBlock.Casting is { } casting)
                    bSameCast = casting.Data.Skill == skill;
                if (!bSameCast && !CanApplyBuff(target, skill, chr))
                    return 0x300C;
                if (target is MonsterObject monster)
                {
                    if (p.Has(SkillSlot.Ca) && monster.Class != 0)
                        return 0x3033;
                    if (p.Has(SkillSlot.Mcap))
                    {
                        if (monster.Class != 0)
                            return 0x3033;
                        if (monster.Ref is not RefObjChar mobRef)
                            return 0x3006;
                        ushort wTypeID = monster.TypeID;
                        if (RefTypeID.Is(wTypeID, 1, 1, 2, 1, 4) || RefTypeID.Is(wTypeID, 1, 1, 2, 1, 2)
                            || RefTypeID.Is(wTypeID, 1, 1, 2, 1, 3))
                        {
                            return 0x3006;
                        }
                        if (p.GetU(SkillSlot.Mcap) < mobRef.Lvl)
                            return 0x3035;
                    }
                }
            }
        }
        if ((targets.Flag & SkillTargetFlags.Position) != 0 && targets.Positions.Count == 0)
            return 0x3006;
        return 0;
    }

    // CGObjPC::GetPartyID of the caster and the target as the original reads them (a character that
    // is not a player has none here).
    private static uint PartyIDOf(CharacterObject chr) => chr is PlayerCharacter pc ? pc.PartyID : 0;

    /// <summary>
    /// Skill_IsValidTarget (sub_58D7A0): the target groups of the skill for a player caster (a
    /// skill with TargetGroup_DontCare, or a caster that is not a player, takes any target).
    /// </summary>
    public static bool IsValidTarget(CharacterObject chr, CharacterObject target, SkillData skill)
    {
        var row = skill.Ref;
        if (row.TargetGroupDontCare != 0 || chr is not PlayerCharacter)
            return true;
        if (target.IsNpcNpc
            || ((row.TargetGroupAlly != 0 || row.TargetGroupParty != 0) && target is not PlayerCharacter)
            || (row.TargetGroupSelf == 0 && chr == target)
            || (row.TargetEtcSelectDeadBody != 0 && target.LifeState == 1))
        {
            return false;
        }
        if (row.TargetGroupEnemyM != 0)
        {
            if (row.TargetGroupEnemyP == 0 && target is PlayerCharacter)
                return false;
        }
        else if (target.IsMonster)
        {
            return false;
        }
        if (row.TargetGroupEnemyP != 0 && row.TargetGroupEnemyM == 0 && target is not PlayerCharacter)
            return false;
        if (row.TargetGroupAlly == 0 && row.TargetGroupSelf == 0 && row.TargetGroupParty != 0)
        {
            uint dwParty = PartyIDOf(chr);
            if (dwParty == 0 || PartyIDOf(target) == 0 || dwParty != PartyIDOf(target))
                return false;
        }
        return target.MotionState != 8 || skill.Params.Has(SkillSlot.Da);
    }

    /// <summary>
    /// CheckPKRelation (the relation test of sub_58CC70): 0 to go on, else 0x3006. Players of one
    /// party always may; an attack relation needs a hurting skill, another relation a helping one;
    /// relation 16 between two of the last kind 8 follows the skill; different last kinds need a
    /// hurting skill.
    /// </summary>
    public static ushort CheckPKRelation(PlayerCharacter chr, PlayerCharacter other, SkillData skill)
    {
        byte byMaskSelf = chr.GetRelationMask(out uint dwLastSelf);
        byte byMaskOther = other.GetRelationMask(out uint dwLastOther);
        int nRelation = chr.GetCommonRelation(byMaskSelf, byMaskOther, other);
        if (other.PartyID == chr.PartyID && other.PartyID != 0)
            return 0;
        if (chr.CanAttackInRelation(nRelation, other, 1))
        {
            if (!skill.IsHurting)
                return 0x3006;
        }
        else if (nRelation == 16)
        {
            if (dwLastOther == 8)
                return skill.IsHurting ? (ushort)0 : (ushort)0x3006;
        }
        else if (skill.IsHurting)
        {
            return 0x3006;
        }
        if (dwLastOther == dwLastSelf)
            return 0;
        return skill.IsHurting ? (ushort)0 : (ushort)0x3006;
    }

    // ------------------------------------------------------------------------------------------
    // The weapon

    /// <summary>
    /// Skill_CheckWeapon (sub_58D480), a player only: the 'reqi' items (armour kinds, the shield,
    /// the weapon, the avatar; with 'reqn' each must match) or the cast weapons of the row
    /// (ReqCast_Weapon1 / 2, 0xFF none), and a usable weapon (0x300F). 0x300D for a wrong item.
    /// </summary>
    /// <remarks>
    /// 'reqi' 14 (sub_58D480) needs a valid avatar item in avatar slot 4 when its value is 1. A
    /// cast weapon of kind 16 needs the player's siege authority (<see cref="CheckSiegeWeaponAuthority"/>).
    /// </remarks>
    public ushort CheckWeapon(CharacterObject chr, SkillData skill)
    {
        if (chr is not PlayerCharacter)
            return 0;
        SkillParams p = skill.Params;
        ushort wErrorA = 0;
        ushort wErrorB = 0;
        if (p.Has(SkillParams.ReqiSlot(0)))
        {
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
                            {
                                wErrorA = 0;
                                bMatched = true;
                            }
                        }
                        else
                        {
                            for (int n = 1; ;)
                            {
                                ushort wArmor = chr.GetArmorTypeID(n);
                                if (dwKind != (uint)((wArmor >> 7) & 0x0F))
                                {
                                    wErrorA = 0;
                                    break;
                                }
                                if (!chr.IsArmorUsable(n))
                                {
                                    bMatched = false;
                                    wErrorA = 0x300F;
                                    break;
                                }
                                bMatched = true;
                                if (++n > 6)
                                    break;
                            }
                        }
                        break;
                    case 4:
                        if ((uint)(wShield >> 11) == dwValue)
                        {
                            bMatched = chr.IsShieldUsable;
                            wErrorA = bMatched ? (ushort)0 : (ushort)0x300F;
                        }
                        break;
                    case 6:
                        if ((uint)(wWeapon >> 11) == dwValue)
                        {
                            bMatched = chr.IsWeaponUsable;
                            wErrorA = bMatched ? (ushort)0 : (ushort)0x300F;
                        }
                        break;
                    case 14:
                        if (dwValue == 1 && HasValidAvatarSlot4(chr))
                            bMatched = true;
                        break;
                }
                if (p.Has(SkillSlot.Reqn))
                {
                    if (!bMatched)
                        return wErrorA != 0 ? wErrorA : (ushort)0x300D;
                    bMatched = false;
                    ++nMatchCount;
                }
            }
            if (!((nMatchCount != 0 && nMatchCount == i) || bMatched))
                return wErrorA != 0 ? wErrorA : (ushort)0x300D;
        }
        else
        {
            byte byWeapon1 = skill.Ref.ReqCastWeapon1;
            byte byWeapon2 = skill.Ref.ReqCastWeapon2;
            if (byWeapon1 == 0xFF && byWeapon2 == 0xFF)
                return 0;
            byte byKind = (byte)((chr.WeaponTypeID >> 11) & 0x1F);
            if (byKind == 0)
                byKind = 1;
            if ((byWeapon1 == 0xFF || byWeapon1 != byKind) && (byWeapon2 == 0xFF || byWeapon2 != byKind))
                wErrorB = 0x300D;
            else if (byKind == 16 && chr is PlayerCharacter player)
                CheckSiegeWeaponAuthority(player, ref wErrorB);
            if (!chr.IsWeaponUsable)
                return 0x300F;
        }
        if (wErrorB == wErrorA)
            return wErrorB;
        return wErrorB == 0 ? wErrorA : wErrorB;
    }

    /// <summary>
    /// CGObjPC::CheckSiegeWeaponAuthority (sub_4F1130): 0x3047 unless the weapon (inventory slot 6)
    /// has a reference and the player's guild member a siege authority sharing a bit with the low
    /// byte of its Params[4] (+0x320).
    /// </summary>
    public static void CheckSiegeWeaponAuthority(PlayerCharacter player, ref ushort wResult)
    {
        if (player.Inventory[CharacterObject.WeaponSlot] is { } weapon
            && weapon.RefItem is { } refItem
            && player.Guild is { } guild
            && guild.FindMember(player.CharID) is { } member
            && (member.GetSiegeAuthority() & unchecked((byte)refItem.Params[4].Param)) != 0)
        {
            return;
        }
        wResult = 0x3047;
    }

    // ------------------------------------------------------------------------------------------
    // The buff rules

    /// <summary>
    /// CGCharSkillBlock::CanApplyBuff (sub_59D870): whether the buff of <paramref name="caster"/>
    /// may go on <paramref name="owner"/>. A buff (kind 3, not 'msch' 1) against each buff of the
    /// block (kind 3 without 'cbuf'): the same 'dttp' group (the caster's own: yes; a stronger one
    /// held as target: no; else the old one ends), a parasite of the same group and a lower level
    /// (both end), the same skill group (a lower level: no; else the old one ends). Then neither the
    /// 'ovl2' nor the Action_Overlap bits may be taken.
    /// </summary>
    public bool CanApplyBuff(CharacterObject owner, SkillData skill, CharacterObject caster)
    {
        SkillBlock block = owner.SkillBlock;
        SkillParams p = skill.Params;
        if (!(p.Has(SkillSlot.Msch) && p.Get(SkillSlot.Msch) == 1) && KindOf(skill) == 3)
        {
            foreach (SkillAction buff in block.Actions)
            {
                SkillActionData data = buff.Data;
                SkillData other = data.Skill;
                if (KindOf(other) != 3 || other.Params.Has(SkillSlot.Cbuf))
                    continue;
                if (p.Has(SkillSlot.Dttp) && other.Params.Has(SkillSlot.Dttp)
                    && p.Get(SkillSlot.Dttp) == other.Params.Get(SkillSlot.Dttp))
                {
                    if (owner == caster)
                        return true;
                    if (data.Holder == SkillHolder.Caster)
                        continue;
                    if (p.GetU(SkillSlot.Dttp, 1) < other.Params.GetU(SkillSlot.Dttp, 1))
                        return false;
                    buff.Active = 0;
                    return true;
                }
                if (p.Has(SkillSlot.Efr2) && !skill.IsHurting)
                {
                    if (string.Equals(other.Ref.BasicGroup, skill.Ref.BasicGroup, StringComparison.Ordinal)
                        && skill.Ref.BasicLevel >= other.Ref.BasicLevel
                        && other.Params.Has(SkillSlot.Efr2) && !other.IsHurting
                        && data.Parasite is { } parasite
                        && FindChar(parasite.OwnerID)?.SkillBlock.FindBuff(other.ID, 0) is { } found)
                    {
                        buff.Active = 0;
                        found.Active = 0;
                        return true;
                    }
                    continue;
                }
                if (p.Has(SkillSlot.Lks2))
                    continue;
                if (other.Params.Has(SkillSlot.Lnks) && data.Holder == SkillHolder.Caster)
                    continue;
                if (skill.Ref.GroupID != 0 && skill.Ref.GroupID == other.Ref.GroupID)
                {
                    if (skill.Ref.BasicLevel < other.Ref.BasicLevel)
                        return false;
                    buff.Active = 0;
                    return true;
                }
            }
        }
        if (p.Has(SkillSlot.Ovl2) && block.HasOverlap(p.GetU(SkillSlot.Ovl2)))
            return false;
        return !block.HasOverlap(unchecked((uint)skill.Ref.ActionOverlap));
    }

    /// <summary>
    /// CGCharSkillBlock::CheckPartyLink (sub_59DC80): the active link buffs of the caster of the same
    /// 'lnks' kind: the same skill on the same partner (0x300C), another non-'lks2' link of the kind
    /// (0x300C), or as many links as 'lnks'[2] (0x3029; 0x3037 for a 'qest' trap). 0 when allowed.
    /// </summary>
    public static ushort CheckPartyLink(CharacterObject owner, SkillData skill, CharacterObject? target)
    {
        SkillParams p = skill.Params;
        uint dwLnks = p.GetU(SkillSlot.Lnks);
        uint dwLimit = p.GetU(SkillSlot.Lnks, 2);
        uint dwCount = 0;
        foreach (SkillAction action in owner.SkillBlock.Actions)
        {
            SkillActionData data = action.Data;
            SkillData other = data.Skill;
            if (other.Ref.BasicActivity == 0 || data.Holder != SkillHolder.Caster)
                continue;
            if (data.Link is not { } link)
                continue;
            uint dwPartner = link.PartnerID;
            uint dwKind = other.Params.GetU(SkillSlot.Lnks);
            if (dwKind != dwLnks)
                continue;
            bool bSameTarget = target != null && target.GameID == dwPartner;
            bool bOtherLks2 = other.Params.Has(SkillSlot.Lks2);
            if (other.ID == skill.ID)
            {
                if (p.Has(SkillSlot.Lks2))
                {
                    if (bOtherLks2 && bSameTarget)
                        return 0x300C;
                }
                else if (!bOtherLks2)
                {
                    if (bSameTarget)
                        return 0x300C;
                    ++dwCount;
                }
            }
            else if (p.Has(SkillSlot.Lks2))
            {
                if (!bOtherLks2)
                    continue;
                if (bSameTarget)
                    ++dwCount;
            }
            else
            {
                if (!bOtherLks2 && dwKind != 0)
                    return 0x300C;
                continue;
            }
            if (dwLimit == 0 || dwCount != dwLimit)
                continue;
            return p.Has(SkillSlot.Qest) && p.Has(SkillSlot.Trap) ? (ushort)0x3037 : (ushort)0x3029;
        }
        return 0;
    }
}
