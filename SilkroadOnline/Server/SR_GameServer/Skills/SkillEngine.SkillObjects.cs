using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Skills;

// The behaviour of the skill objects (GSkillObject.cpp: CGSkillObject::Update vf211 0x48CEA0,
// ApplyTo sub_48D690, FireAttack sub_48D9B0 and the buff part of Release vf214 0x48CB90).
public sealed partial class SkillEngine
{
    // The interval of the target search of a skill object (ms).
    private const uint SkillObjectSearchInterval = 300;

    // g_vecSkillCells: the cells of a skill object's search (its own list: an attack's
    // CollectTargets uses the area list while the cells are walked).
    private readonly List<MessageBlock> _objectCells = [];

    /// <summary>
    /// CGSkillObject::Update (vf211, 0x48CEA0). The object dies (life state 3) when its caster is
    /// gone or dead, or its 'dura' passed. Every 300 ms: a buff object first drops the targets
    /// that left its radius (their buff ends, End 1) or lost the buff; then the cells within the
    /// 'efr3' radius are searched. A player is taken by the area flags (the caster with
    /// SKILL_AREA_CASTER; with SKILL_AREA_PARTY the party rule, which once broken stays off for the
    /// search; else SKILL_AREA_08 the attackable ones of a hurting skill, SKILL_AREA_04 the party
    /// members), another character (SKILL_AREA_OBJECTS) when a hurting skill's caster may attack
    /// it, or a monster with 'dtnt'; each within the radius goes to <see cref="ApplySkillObject"/>,
    /// which can stop the search. An attack object then fires (<see cref="FireSkillObject"/>).
    /// </summary>
    /// <remarks>
    /// A siege structure caster of type 2 / 4 in state 1 cannot keep the object up: the buffs of
    /// its targets end and the search is skipped. SKILL_AREA_20 takes the players of the guild that
    /// owns the caster (<see cref="IsOwnGuildSiegeObject"/>; the party rule never sets it, as in the
    /// original).
    /// </remarks>
    public void UpdateSkillObject(SkillObject obj)
    {
        SkillData? skill = obj.Skill;
        CharacterObject? caster = FindChar(obj.CasterID);
        if (skill == null || caster == null
            || (skill.Params.Has(SkillSlot.Dura) && Now - obj.CreateTime > skill.Params.GetU(SkillSlot.Dura))
            || caster.LifeState is 2 or 3)
        {
            obj.SetLifeState(3);
            return;
        }
        if ((caster.IsSiegeStructOfType(2) || caster.IsSiegeStructOfType(4)) && caster is SiegeStructObject { State: 1 })
        {
            _scratchIDs.Clear();
            foreach (uint dwID in obj.Targets)
                _scratchIDs.Add(dwID);
            foreach (uint dwID in _scratchIDs)
                FindChar(dwID)?.SkillBlock.FindBuff(skill.ID, 0)?.End(1);
            obj.Targets.Clear();
            return;
        }
        if (Now - obj.LastUpdate < SkillObjectSearchInterval)
            return;
        obj.LastUpdate = Now;
        uint dwRadius = skill.Params.GetU(SkillSlot.Efr3, 2);
        uint dwFlags = skill.Params.GetU(SkillSlot.Efr3, 5);
        if (obj.Mode == SkillObjectMode.Buff)
            PruneSkillObjectTargets(obj, skill, dwRadius);

        _objectCells.Clear();
        _game.Map.CollectBlocks(obj.WorldID, obj.Place, (float)(double)dwRadius, _objectCells);
        // The party flag is cleared for good by the first player not in the caster's relation the
        // flags ask for (the original keeps it in one local for the whole search).
        bool bParty = (dwFlags & AreaFlags.Party) != 0;
        bool bContinue = true;
        foreach (MessageBlock cell in _objectCells)
        {
            if (!bContinue)
                break;
            if (cell.GetLayer(obj.LayerID) is not { } layer)
                continue;
            foreach (PlayerObject player in layer.Players.Values)
            {
                if (player is not CharacterObject target || target.LifeState == 2)
                    continue;
                bool bApply;
                if (target == caster && (dwFlags & AreaFlags.Caster) != 0)
                    bApply = true;
                else if (bParty)
                    bApply = IsSkillObjectPartyRelation(caster, target, skill, dwFlags, ref bParty);
                else
                    bApply = IsSkillObjectRelation(caster, target, skill, dwFlags);
                if (bApply && RegionId.IsNear(obj.Place.Region, target.Place.Region) && dwRadius > CharDistance(target, obj))
                {
                    bContinue = ApplySkillObject(obj, skill, target);
                    if (!bContinue)
                        break;
                }
            }
            if (!bContinue || (dwFlags & AreaFlags.Objects) == 0)
                continue;
            foreach (GameObject other in layer.Objects.Values)
            {
                if (other is not CharacterObject target || !target.IsChar || target.LifeState == 2)
                    continue;
                bool bApply;
                if (skill.IsHurting && caster.IsEnemy(target, 1))
                    bApply = caster.CheckAttackable(target, 1, out _);
                else if (skill.Params.Has(SkillSlot.Dtnt))
                    bApply = target.IsMonster;
                else
                    continue;
                if (bApply && RegionId.IsNear(obj.Place.Region, target.Place.Region) && dwRadius > CharDistance(target, obj))
                {
                    bContinue = ApplySkillObject(obj, skill, target);
                    if (!bContinue)
                        break;
                }
            }
        }
        if (obj.Mode == SkillObjectMode.Attack)
            FireSkillObject(obj, skill);
    }

    // The buff object's targets that left the radius lose the buff (End 1); the ones without the
    // buff (or gone) are dropped.
    private void PruneSkillObjectTargets(SkillObject obj, SkillData skill, uint dwRadius)
    {
        SortedSet<uint> targets = obj.Targets;
        _scratchIDs.Clear();
        foreach (uint dwID in targets)
            _scratchIDs.Add(dwID);
        foreach (uint dwID in _scratchIDs)
        {
            if (FindChar(dwID) is { IsChar: true } target)
            {
                bool bOut = true;
                if (RegionId.IsNear(obj.Place.Region, target.Place.Region))
                    bOut = dwRadius < CharDistance(target, obj);
                SkillAction? buff = target.SkillBlock.FindBuff(skill.ID, 0);
                if (bOut)
                    buff?.End(1);
                else if (buff != null)
                    continue;
            }
            targets.Remove(dwID);
        }
    }

    // The party rule of a skill object's player (the goto of the original): a hurting skill takes
    // an attackable target only with SKILL_AREA_08 (else the party flag goes off); a party member
    // without SKILL_AREA_04 turns the flag off and is not taken; otherwise the flag (or a relation)
    // takes it.
    private static bool IsSkillObjectPartyRelation(CharacterObject caster, CharacterObject target, SkillData skill, uint dwFlags, ref bool bParty)
    {
        bool bRelA = false, bRelB = false;
        // SKILL_AREA_20 (IsOwnGuildSiegeObject) is not tested by the party rule of the original.
        const bool bRelC = false;
        bool bTestParty = false;
        if (skill.IsHurting)
        {
            bRelA = IsAttackableTarget(caster, target);
            if (bRelA)
            {
                if ((dwFlags & AreaFlags.Attackable) != 0)
                {
                    bTestParty = true;
                }
                else
                {
                    bRelA = false;
                    bParty = false;
                }
            }
        }
        if (!bTestParty)
        {
            bRelB = IsPartyMember(caster, target);
            if (bRelB && (dwFlags & AreaFlags.Members) == 0)
            {
                bParty = false;
                return bRelA || bRelC;
            }
        }
        return bParty || bRelB || bRelA || bRelC;
    }

    // The relation of a skill object's player without the party flag: SKILL_AREA_08 the
    // attackable ones of a hurting skill, else SKILL_AREA_04 the party members.
    private static bool IsSkillObjectRelation(CharacterObject caster, CharacterObject target, SkillData skill, uint dwFlags)
    {
        if ((dwFlags & AreaFlags.Attackable) != 0 && skill.IsHurting && IsAttackableTarget(caster, target))
            return true;
        bool bRelB = (dwFlags & AreaFlags.Members) != 0 && IsPartyMember(caster, target);
        bool bRelC = (dwFlags & AreaFlags.OwnGuild) != 0 && IsOwnGuildSiegeObject(caster, target);
        return bRelB || bRelC;
    }

    /// <summary>
    /// CGCharSkillBlock::IsOwnGuildSiegeObject (sub_5A1BB0): a siege object of type 2 or a siege
    /// structure of type 4 whose owner guild (not 0) is the player's guild.
    /// </summary>
    private static bool IsOwnGuildSiegeObject(CharacterObject owner, CharacterObject target)
    {
        uint dwGuildID;
        if (owner.IsSiegeObjectOfType(2) && owner is SiegeObject siegeObject)
            dwGuildID = siegeObject.OwnerGuildID;
        else if (owner.IsSiegeStructOfType(4) && owner is SiegeStructObject siegeStruct)
            dwGuildID = siegeStruct.OwnerGuildID;
        else
            return false;
        return dwGuildID != 0 && target is PlayerCharacter pc && dwGuildID == pc.GuildID;
    }

    /// <summary>
    /// CGSkillObject::ApplyTo (sub_48D690). A trap catches a monster of its 'qest' reference IDs
    /// (up to three) whose AI has no target or the caster as its target: the caster raises event
    /// 0x1D (the object's game ID, the monster) and the object dies (the search stops). An attack
    /// collects its 'efr1' area (with a caster) and adds the target while below the 'efr3' largest
    /// count. A buff gives a target without the buff and its overlaps a new buff of stage 1 held
    /// as target (with the heal block of 'heal'), while below the largest count. False for a
    /// 'trap' skill (the search stops), else true.
    /// </summary>
    private bool ApplySkillObject(SkillObject obj, SkillData skill, CharacterObject target)
    {
        SkillParams p = skill.Params;
        uint dwMax = p.GetU(SkillSlot.Efr3, 3);
        switch (obj.Mode)
        {
            case SkillObjectMode.Trap:
                if (!target.IsMonster)
                    break;
                for (int i = 1; i <= 3; ++i)
                {
                    uint dwRefObjID = p.GetU(SkillSlot.Qest, i);
                    if (dwRefObjID == 0)
                        break;
                    if (RefObjIDOf(target) != dwRefObjID)
                        continue;
                    // The trap monster's AI (its command source): the game ID of its target.
                    if ((target as NpcObject)?.Tactics is not { } tactics)
                        continue;
                    uint dwOwner = tactics.Targets[0].ID;
                    if (dwOwner != 0 && dwOwner != obj.CasterID)
                        continue;
                    if (FindChar(obj.CasterID) is not { } caster)
                        continue;
                    caster.RaiseEvent2(0x1D, obj.GameID, target);
                    obj.SetLifeState(3);
                    return false;
                }
                break;

            case SkillObjectMode.Attack:
            {
                if (obj.Attack is not { } attack)
                    break;
                if (p.Has(SkillSlot.Efr1) && FindChar(obj.CasterID) is { } caster)
                    CollectTargets(caster, attack.Targets, skill, skill, 0);
                List<SkillTarget> vec = attack.Targets.Targets;
                if (dwMax == 0 || (uint)vec.Count < dwMax)
                    vec.Add(new SkillTarget { GameID = target.GameID, By04 = 0, By05 = 100 });
                break;
            }

            case SkillObjectMode.Buff:
            {
                if (dwMax != 0 && (uint)obj.Targets.Count >= dwMax)
                    break;
                SkillBlock block = target.SkillBlock;
                if (block.FindBuff(obj.SkillID, 0) != null || block.HasOverlap(unchecked((uint)skill.Ref.ActionOverlap)))
                    break;
                SkillAction buff = NewBuffAction(skill, 1);
                buff.Data.Holder = SkillHolder.Target;
                if (p.Has(SkillSlot.Heal))
                {
                    buff.Data.Heal = new SkillHeal();
                    // The original passes the target as the healer too.
                    ApplyHeal(target, skill, target, buff.Data.Heal);
                }
                block.AddAction(buff);
                if (!obj.Targets.Add(target.GameID))
                    Util.Diagnostics.AssertFail("CGSkillObject::ApplyTo: target twice");
                break;
            }
        }
        return !p.Has(SkillSlot.Trap);
    }

    /// <summary>
    /// CGSkillObject::FireAttack (sub_48D9B0): with targets and the caster, once per 'puls' the
    /// attack's hits are made and applied; a 'trap' skill sends 0xB0BC kind 3 (the object's
    /// result, SendObjectResult) and the object dies, another kind 2 (SendSkillResult). The
    /// targets are cleared either way.
    /// </summary>
    private void FireSkillObject(SkillObject obj, SkillData skill)
    {
        if (obj.Attack is not { } attack)
            return;
        List<SkillTarget> vec = attack.Targets.Targets;
        if (vec.Count == 0)
            return;
        if (FindChar(obj.CasterID) is { } caster)
        {
            SkillParams p = skill.Params;
            bool bFire = true;
            if (p.Has(SkillSlot.Puls))
            {
                if (Now - obj.LastFire < p.GetU(SkillSlot.Puls, 0))
                    bFire = false;
                else
                    obj.LastFire = Now;
            }
            if (bFire)
            {
                SkillTargetBlock targets = attack.Targets;
                targets.Flag = 0;
                targets.TargetID = 0;
                targets.MainTargetID = 0;
                targets.SkillID = skill.ID;
                attack.Data.HPCost = 0;
                attack.Data.MPCost = 0;
                attack.Data.HwanCost = 0;
                HitTargets(caster, attack);
                // A skill that does not hit leaves no hit result (the original would read it through null).
                if (attack.Data.HitResult is { } result)
                {
                    ApplyHitResult(caster, attack);
                    if (p.Has(SkillSlot.Trap))
                    {
                        SendObjectResult(caster, obj.GameID, result);
                        obj.SetLifeState(3);
                    }
                    else
                    {
                        SendSkillResult(caster, result, skill);
                    }
                }
            }
        }
        vec.Clear();
    }

    /// <summary>
    /// The game part of CGSkillObject::Release (vf214, 0x48CB90): the attack's action IDs go back
    /// and every target's buff of the skill ends (End 1). The object's own part follows
    /// (<see cref="SkillObject.Release"/>).
    /// </summary>
    public void ReleaseSkillObject(SkillObject obj)
    {
        obj.Attack?.Release(ActionIds);
        if (obj.Skill is { } skill)
        {
            foreach (uint dwID in obj.Targets)
                FindChar(dwID)?.SkillBlock.FindBuff(skill.ID, 0)?.End(1);
        }
    }
}
