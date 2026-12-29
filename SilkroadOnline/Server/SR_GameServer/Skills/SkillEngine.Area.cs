using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Geometry;

namespace JmxVsro.GameServer.Skills;

// The targets of a skill area (ZoeZoeRnd.cpp: SKILL_AREA::CollectTargets sub_58CB70, the
// collectors of g_apfnSkillAreaCollect and the common search CollectTargets<TRange>) and the
// relation tests of the skill block (CGCharSkillBlock::IsAttackableTarget sub_5A1AD0,
// IsPartyMember sub_5A1B70).
public sealed partial class SkillEngine
{
    /// <summary>The flags of a skill area ('efr1' value 5, SKILL_AREA +14 dwFlags).</summary>
    private static class AreaFlags
    {
        /// <summary>SKILL_AREA_CASTER: the caster is a target too.</summary>
        public const uint Caster = 0x01;
        /// <summary>SKILL_AREA_PARTY: the party rule of the relation test.</summary>
        public const uint Party = 0x02;
        /// <summary>SKILL_AREA_04: party members are taken.</summary>
        public const uint Members = 0x04;
        /// <summary>SKILL_AREA_08: attackable characters are taken.</summary>
        public const uint Attackable = 0x08;
        /// <summary>SKILL_AREA_OBJECTS: the non-player characters of the cells are searched too.</summary>
        public const uint Objects = 0x10;
        /// <summary>SKILL_AREA_20: the players of the caster's (siege object / structure) owner guild are taken.</summary>
        public const uint OwnGuild = 0x20;
    }

    /// <summary>
    /// SKILL_AREA (GSkillObject.h): the six values of an 'efr1' (or 'efr2' / 'efr3') parameter: +00, the kind (1 around
    /// the caster, 2 around the target, 3 a line, 4 a line to the target, 5 the party, 6 a chain,
    /// 7 a squad), the radius, the largest count (0: any), the share the next target loses (+10)
    /// and the <see cref="AreaFlags"/>.
    /// </summary>
    private readonly record struct SkillArea(uint Kind, uint Radius, uint MaxCount, uint Falloff, uint Flags)
    {
        public static SkillArea Of(SkillData skill, int nSlot = SkillSlot.Efr1)
        {
            SkillParams p = skill.Params;
            return new SkillArea(p.GetU(nSlot, 1), p.GetU(nSlot, 2), p.GetU(nSlot, 3), p.GetU(nSlot, 4), p.GetU(nSlot, 5));
        }
    }

    // The range tests of the common search: the distance of kinds 1 / 2 and the line of 3 / 4.
    private interface IAreaRange
    {
        bool InRange(CharacterObject obj);
    }

    /// <summary>
    /// AreaDistanceRange: within the area radius plus both BC radii of the centre (the caster's
    /// radius is added once; the radius of each candidate on its test).
    /// </summary>
    private readonly struct AreaDistanceRange(CharacterObject caster, SkillArea area, GameObject center) : IAreaRange
    {
        private readonly uint _dwRadius = unchecked(caster.BCRadius + area.Radius);

        public bool InRange(CharacterObject obj) =>
            AreaDistance(obj, center) <= (double)unchecked((uint)(obj.BCRadius + _dwRadius));
    }

    /// <summary>AreaLineRange: sub_58AF60 with the area radius as the width.</summary>
    private readonly struct AreaLineRange(CharacterObject caster, Vector3 dir, SkillArea area) : IAreaRange
    {
        private readonly int _nWidth = unchecked((int)area.Radius);

        public bool InRange(CharacterObject obj) => IsInLine(caster, obj, dir, _nWidth);
    }

    // g_vecSkillChain (0xCE2688): the candidates of kind 6; a taken one becomes null.
    private readonly List<CharacterObject?> _chain = [];

    /// <summary>
    /// SKILL_AREA::CollectTargets (sub_58CB70): the area of the 'efr1' (or of the parameter
    /// <paramref name="nAreaSlot"/>: 'efr2' for a parasite) of <paramref name="area"/> fills the targets of <paramref name="skill"/>. The first target that is a character is the
    /// main target (else none); kinds other than 5 / 6 with the flags 4 or 5 become the party
    /// kind; a player remembers the skill as its last one. A kind outside 1 .. 7 asserts and gives
    /// 0x3006; the collectors' results are not used (0).
    /// </summary>
    /// <param name="byFlag">The by04 of the targets taken (0 for the skill's own area, 1 for the
    /// area of a second skill, 2 for the buffs).</param>
    /// <param name="nAreaSlot">The parameter the area values come from.</param>
    private ushort CollectTargets(CharacterObject chr, SkillTargetBlock targets, SkillData area, SkillData skill, int byFlag,
                                  int nAreaSlot = SkillSlot.Efr1)
    {
        SkillArea values = SkillArea.Of(area, nAreaSlot);
        if (values.Kind > 7)
            Diagnostics.AssertFail("SKILL_AREA::CollectTargets: kind");
        targets.MainTargetID = 0;
        CharacterObject? target = null;
        if (targets.Targets.Count != 0 && FindChar(targets.Targets[0].GameID) is { IsChar: true } first)
        {
            target = first;
            targets.MainTargetID = first.GameID;
        }
        int nKind = unchecked((int)values.Kind);
        if (nKind != 5 && nKind != 6 && values.Flags is 4 or 5)
            nKind = 5;
        if (chr is PlayerCharacter)
            chr.SkillBlock.LastSkillID = skill.ID;
        byte by04 = unchecked((byte)byFlag);
        switch (nKind)
        {
            case 1:
                CollectAroundCaster(chr, target, skill, targets, values, by04);
                return 0;
            case 2:
                CollectAroundTarget(chr, target, skill, targets, values, by04);
                return 0;
            case 3:
                CollectLine(chr, target, skill, targets, values, by04);
                return 0;
            case 4:
                CollectLineToTarget(chr, target, skill, targets, values, by04);
                return 0;
            case 5:
                CollectParty(chr, skill, targets, values, by04);
                return 0;
            case 6:
                CollectChain(chr, target, skill, targets, values, by04);
                return 0;
            case 7:
                CollectSquad(chr, target, targets, values, by04);
                return 0;
        }
        Diagnostics.AssertFail("SKILL_AREA::CollectTargets: kind");
        return 0x3006;
    }

    // ------------------------------------------------------------------------------------------
    // The collectors (g_apfnSkillAreaCollect, 0xC63F60)

    /// <summary>SkillArea_CollectAroundCaster (sub_58A020): a monster drops its targets first; the caster is the centre.</summary>
    private void CollectAroundCaster(CharacterObject chr, CharacterObject? target, SkillData skill,
                                     SkillTargetBlock targets, SkillArea area, byte byFlag)
    {
        if (chr.IsMonster)
            targets.Targets.Clear();
        CollectInCells(chr, target, skill, targets, area, byFlag, chr, new AreaDistanceRange(chr, area, chr));
    }

    /// <summary>
    /// SkillArea_CollectAroundTarget (sub_58A7C0): the target is the centre and not taken itself;
    /// nothing without a target or with more than one; 'dtnt' on a player drops the target.
    /// </summary>
    private void CollectAroundTarget(CharacterObject chr, CharacterObject? target, SkillData skill,
                                     SkillTargetBlock targets, SkillArea area, byte byFlag)
    {
        if (target == null || targets.Targets.Count > 1)
            return;
        if (skill.Params.Has(SkillSlot.Dtnt) && target.IsPlayer)
            targets.Targets.Clear();
        CollectInCells(chr, target, skill, targets, area, byFlag, target, new AreaDistanceRange(chr, area, target));
    }

    /// <summary>
    /// SkillArea_CollectLine (sub_58B160): the line from the caster to the target, or with flag
    /// 0x40 to the first position (the target is then dropped and may be taken), flat and as long
    /// as the skill's range (the default range without one).
    /// </summary>
    private void CollectLine(CharacterObject chr, CharacterObject? target, SkillData skill,
                             SkillTargetBlock targets, SkillArea area, byte byFlag)
    {
        if (target == null || targets.Targets.Count > 1)
            return;
        Vector3 dir;
        if ((targets.Flag & SkillTargetFlags.Placed) == 0)
        {
            dir = RegionId.Offset(chr.Place.Position, chr.Place.Region, target.Place.Position, target.Place.Region);
        }
        else
        {
            target = null;
            targets.Targets.Clear();
            dir = RegionId.Offset(chr.Place.Position, chr.Place.Region, targets.Place.Position, targets.Place.Region);
        }
        dir.Y = 0f;
        dir = NavMath.NormalizeOrZero(dir);
        ushort wRange = unchecked((ushort)skill.Ref.ActionRange);
        if (wRange == 0)
            wRange = chr.DefaultRange;
        float fRange = wRange;
        dir *= fRange;
        CollectInCells(chr, target, skill, targets, area, byFlag, chr, new AreaLineRange(chr, dir, area));
    }

    /// <summary>SkillArea_CollectLineToTarget (sub_58B870): the line from the caster to the target, the target the centre.</summary>
    private void CollectLineToTarget(CharacterObject chr, CharacterObject? target, SkillData skill,
                                     SkillTargetBlock targets, SkillArea area, byte byFlag)
    {
        if (target == null || targets.Targets.Count > 1)
            return;
        Vector3 dir = RegionId.Offset(chr.Place.Position, chr.Place.Region, target.Place.Position, target.Place.Region);
        CollectInCells(chr, target, skill, targets, area, byFlag, target, new AreaLineRange(chr, dir, area));
    }

    /// <summary>
    /// SkillArea_CollectParty (sub_58BEF0): a player only; with the caster flag the caster (share
    /// 100), then the near party members of the world within the radius (alive unless 'resu').
    /// </summary>
    private void CollectParty(CharacterObject chr, SkillData skill, SkillTargetBlock targets, SkillArea area, byte byFlag)
    {
        if (chr is not PlayerCharacter player)
            return;
        if ((area.Flags & AreaFlags.Caster) != 0)
            targets.Targets.Add(new SkillTarget { GameID = chr.GameID, By04 = byFlag, By05 = 100 });
        if (player.Party is not { } party)
            return;
        foreach (Social.Parties.PartyMember member in party.Members)
        {
            if (_game.FindPlayerByJID(member.JID) is not { } pc || pc == player)
                continue;
            if (!skill.Params.Has(SkillSlot.Resu) && pc.LifeState != 1)
                continue;
            if (!RegionId.IsNear(player.Place.Region, pc.Place.Region))
                continue;
            if (Social.Parties.PlayerParty.WorldKey(player) != Social.Parties.PlayerParty.WorldKey(pc))
                continue;
            Vector3 offset = RegionId.Offset(player.Place.Position, player.Place.Region, pc.Place.Position, pc.Place.Region);
            if ((double)area.Radius >= offset.Length())
                targets.Targets.Add(new SkillTarget { GameID = pc.GameID, By04 = byFlag, By05 = 100 });
        }
    }

    /// <summary>
    /// SkillArea_CollectChain (sub_58C170): the candidates are the party members (flags 4 / 5) or
    /// the characters within reach of the target ((count + 1) * radius, at most 450); 'eshp'
    /// without a target takes the lowest HP rate within the radius of the caster first; every
    /// further target is the nearest candidate within the radius of the first one.
    /// </summary>
    private void CollectChain(CharacterObject chr, CharacterObject? target, SkillData skill,
                              SkillTargetBlock targets, SkillArea area, byte byFlag)
    {
        List<SkillTarget> vec = targets.Targets;
        int nCount = unchecked((int)area.MaxCount);
        _chain.Clear();
        byte byShare = unchecked((byte)(100 - (byte)area.Falloff));
        float fReach = (float)((nCount + 1) * (double)area.Radius);
        if (fReach > 450.0)
            fReach = 450f;
        bool bParty = false;
        uint dwFlags = area.Flags;
        if (dwFlags is 4 or 5)
        {
            if ((dwFlags & AreaFlags.Caster) != 0)
                _chain.Add(chr);
            if (chr is PlayerCharacter { Party: { } party })
            {
                foreach (Social.Parties.PartyMember member in party.Members)
                {
                    if (_game.FindPlayerByJID(member.JID) is { LifeState: 1 } pc && pc != chr && pc != target)
                        _chain.Add(pc);
                }
            }
        }
        else
        {
            if (target == null || vec.Count > 1)
                return;
            _cells.Clear();
            _game.Map.CollectBlocks(chr.WorldID, target.Place, fReach, _cells);
            foreach (MessageBlock cell in _cells)
            {
                if (cell.GetLayer(chr.LayerID) is not { } layer)
                    continue;
                foreach (PlayerObject obj in layer.Players.Values)
                {
                    if (obj == target || obj is not CharacterObject candidate || candidate.LifeState != 1)
                        continue;
                    if (candidate == chr && target != chr)
                    {
                        if ((dwFlags & AreaFlags.Caster) != 0)
                            _chain.Add(candidate);
                        continue;
                    }
                    if (IsChainCandidate(chr, candidate, skill, dwFlags, ref bParty))
                        _chain.Add(candidate);
                }
                if ((dwFlags & AreaFlags.Objects) == 0)
                    continue;
                foreach (GameObject obj in layer.Objects.Values)
                {
                    if (!IsAreaObject(chr, target, obj, out CharacterObject? candidate))
                        continue;
                    if (IsObjectRelation(chr, candidate, skill) == true)
                        _chain.Add(candidate);
                }
            }
        }

        if (skill.Params.Has(SkillSlot.Eshp) && target == null)
        {
            if (_chain.Count == 0)
                return;
            // std::sort with SkillArea_HasLowerHPRate (a before b when b's rate is higher): the
            // lowest HP rate first.
            _chain.Sort((a, b) => HPRate(a!).CompareTo(HPRate(b!)));
            int nAt = -1;
            for (int i = 0; i < _chain.Count; ++i)
            {
                float fDistance = MathF.Sqrt(OffsetSquare(_chain[i]!, chr));
                if (area.Radius >= (double)fDistance)
                {
                    nAt = i;
                    break;
                }
            }
            if (nAt < 0)
                return;
            target = _chain[nAt];
            _chain.RemoveAt(nAt);
            vec.Add(new SkillTarget { GameID = target!.GameID, By04 = byFlag, By05 = 100 });
        }
        if (target == null)
            return;

        for (int n = 0; n < nCount - 1; ++n)
        {
            float fBest = 10000f;
            int nBest = -1;
            for (int i = 0; i < _chain.Count; ++i)
            {
                if (_chain[i] is not { } candidate)
                    continue;
                float fDistance = MathF.Sqrt(OffsetSquare(candidate, target));
                if (fReach >= (double)fDistance)
                {
                    if (area.Radius >= (double)fDistance && fBest > fDistance)
                    {
                        fBest = fDistance;
                        nBest = i;
                    }
                }
                else
                {
                    _chain[i] = null;
                }
            }
            if (nBest < 0)
                return;
            AddTarget(vec, _chain[nBest]!, byFlag, ref byShare, area);
            _chain[nBest] = null;
        }
    }

    /// <summary>
    /// SkillArea_CollectSquad (sub_58CA60): a monster drops its targets, takes itself with the
    /// caster flag, then the other monsters of the target's AI squad.
    /// </summary>
    private void CollectSquad(CharacterObject chr, CharacterObject? target, SkillTargetBlock targets, SkillArea area, byte byFlag)
    {
        if (!chr.IsMonster || target == null)
            return;
        targets.Targets.Clear();
        if ((area.Flags & AreaFlags.Caster) != 0)
            targets.Targets.Add(new SkillTarget { GameID = chr.GameID, By04 = byFlag, By05 = 100 });
        if (_game.AI.SquadManager.FindSquad(target.GameID) is not { } squad)
            return;
        foreach (Ai.Tactics.AiTactics member in squad.Members.Values)
        {
            if (member.Owner is { } owner && owner != chr && owner.IsMonster)
                targets.Targets.Add(new SkillTarget { GameID = owner.GameID, By04 = byFlag, By05 = 100 });
        }
    }

    // ------------------------------------------------------------------------------------------
    // The common search (CollectTargets<TRange>)

    /// <summary>
    /// CollectTargets&lt;TRange&gt; (kinds 1 .. 4): the players, then (with the objects flag) the
    /// other characters of the cells within 300 of the centre, alive and not the excluded one,
    /// by the relation rule of the flags and within range; the search ends at the largest count.
    /// </summary>
    private void CollectInCells<TRange>(CharacterObject chr, CharacterObject? excluded, SkillData skill,
                                        SkillTargetBlock targets, SkillArea area, byte byFlag,
                                        GameObject center, TRange range) where TRange : IAreaRange
    {
        List<SkillTarget> vec = targets.Targets;
        byte byShare = unchecked((byte)(100 - (byte)area.Falloff));
        bool bParty = false;
        _cells.Clear();
        _game.Map.CollectBlocks(chr.WorldID, center.Place, 300f, _cells);
        foreach (MessageBlock cell in _cells)
        {
            if (cell.GetLayer(chr.LayerID) is not { } layer)
                continue;
            foreach (PlayerObject obj in layer.Players.Values)
            {
                if (obj == excluded || obj is not CharacterObject candidate || candidate.LifeState != 1)
                    continue;
                if (candidate == chr)
                {
                    if ((area.Flags & AreaFlags.Caster) == 0)
                        continue;
                    AddTarget(vec, candidate, byFlag, ref byShare, area);
                }
                else
                {
                    if (!IsAreaRelation(chr, candidate, skill, area.Flags, ref bParty))
                        continue;
                    if (!range.InRange(candidate))
                        continue;
                    AddTarget(vec, candidate, byFlag, ref byShare, area);
                }
                if (area.MaxCount != 0 && vec.Count >= area.MaxCount)
                    return;
            }

            if ((area.Flags & AreaFlags.Objects) == 0)
                continue;
            foreach (GameObject obj in layer.Objects.Values)
            {
                if (!IsAreaObject(chr, excluded, obj, out CharacterObject? candidate))
                    continue;
                if (IsObjectRelation(chr, candidate, skill) != true)
                    continue;
                if (!range.InRange(candidate))
                    continue;
                AddTarget(vec, candidate, byFlag, ref byShare, area);
                if (area.MaxCount != 0 && vec.Count >= area.MaxCount)
                    return;
            }
        }
    }

    /// <summary>
    /// The relation rule of a player candidate of kinds 1 .. 4 (the goto chain of the original):
    /// with the party flag (once seen, it stays for the search) a hurting skill takes an
    /// attackable candidate only with flag 8, a helping one skips a hostile player; party members
    /// are taken; otherwise flag 8 takes an attackable candidate of a hurting skill (two players
    /// only when hostile) and flag 4 the party members.
    /// </summary>
    private static bool IsAreaRelation(CharacterObject chr, CharacterObject candidate, SkillData skill, uint dwFlags, ref bool bParty)
    {
        if ((dwFlags & AreaFlags.Party) != 0)
            bParty = true;
        bool bRelA = false;
        bool bRelB;
        if (bParty)
        {
            if (skill.IsHurting)
            {
                bRelA = IsAttackableTarget(chr, candidate);
                if (bRelA)
                {
                    if ((dwFlags & AreaFlags.Attackable) != 0)
                        return true; // check_party with bParty set: add
                    bRelA = false;
                    bParty = false;
                }
            }
            else if (chr is PlayerCharacter casterPC && candidate is PlayerCharacter targetPC && targetPC.IsHostileTo(casterPC))
            {
                return false;
            }
            bRelB = IsPartyMember(chr, candidate);
            if (bRelB && (dwFlags & AreaFlags.Members) == 0)
            {
                bParty = false;
                return bRelA; // check_relation
            }
            if (bParty)
                return true;
        }
        else
        {
            if ((dwFlags & AreaFlags.Attackable) != 0 && skill.IsHurting)
            {
                bRelA = IsAttackableTarget(chr, candidate);
                if (chr is PlayerCharacter casterPC && candidate is PlayerCharacter targetPC && !targetPC.IsHostileTo(casterPC))
                    return false;
                if (bRelA)
                    return true;
            }
            if ((dwFlags & AreaFlags.Members) == 0)
                return false;
            bRelB = IsPartyMember(chr, candidate);
        }
        return bRelB || bRelA;
    }

    /// <summary>
    /// IsChainCandidate (part of sub_58C170): the party rule of kinds 1 .. 4; without the party
    /// flag an attackable candidate of a hurting skill with flag 8 (two players only when
    /// hostile), else the party members with flag 4.
    /// </summary>
    private static bool IsChainCandidate(CharacterObject chr, CharacterObject candidate, SkillData skill, uint dwFlags, ref bool bParty)
    {
        if ((dwFlags & AreaFlags.Party) != 0)
            bParty = true;
        bool bRelA = false;
        bool bRelB = false;
        if (bParty)
        {
            if (skill.IsHurting)
            {
                bRelA = IsAttackableTarget(chr, candidate);
                if (bRelA)
                {
                    if ((dwFlags & AreaFlags.Attackable) != 0)
                        return true; // check_party with bParty set
                    bRelA = false;
                    bParty = false;
                }
            }
            else if (chr is PlayerCharacter casterPC && candidate is PlayerCharacter targetPC && targetPC.IsHostileTo(casterPC))
            {
                return false;
            }
            bRelB = IsPartyMember(chr, candidate);
            if (bRelB && (dwFlags & AreaFlags.Members) == 0)
            {
                bParty = false;
                return bRelA;
            }
            return bParty || bRelB || bRelA;
        }
        if ((dwFlags & AreaFlags.Attackable) != 0 && skill.IsHurting && IsAttackableTarget(chr, candidate))
        {
            if (chr is not PlayerCharacter casterPC2 || candidate is not PlayerCharacter targetPC2)
                return true;
            return targetPC2.IsHostileTo(casterPC2);
        }
        if ((dwFlags & AreaFlags.Members) == 0)
            return false;
        return IsPartyMember(chr, candidate);
    }

    /// <summary>
    /// The object filter of the area searches: a character, not the caster or the excluded one,
    /// alive, not MOB_AUTOMOB and not a silk pet.
    /// </summary>
    private bool IsAreaObject(CharacterObject chr, CharacterObject? excluded, GameObject obj,
                              [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CharacterObject? candidate)
    {
        candidate = null;
        if (!obj.IsChar || obj is not CharacterObject character || character == chr || character == excluded
            || character.LifeState != 1 || unchecked((uint)(character.Ref?.ID ?? 0)) == Table.AutoMobRefObjID
            || CosSummonerItem.IsSilkPet(character.TypeID))
        {
            return false;
        }
        candidate = character;
        return true;
    }

    // The relation of an object candidate: a hurting skill an attackable one, a helping skill with
    // 'dtnt' a monster; null (skipped) for a helping skill without 'dtnt'.
    private static bool? IsObjectRelation(CharacterObject chr, CharacterObject candidate, SkillData skill)
    {
        if (skill.IsHurting)
            return IsAttackableTarget(chr, candidate);
        if (!skill.Params.Has(SkillSlot.Dtnt))
            return null;
        return candidate.IsMonster;
    }

    /// <summary>
    /// AddTarget: the entry with the current share (by05); the next share loses the area's +10
    /// percent (truncated).
    /// </summary>
    private static void AddTarget(List<SkillTarget> vec, GameObject obj, byte byFlag, ref byte byShare, SkillArea area)
    {
        vec.Add(new SkillTarget { GameID = obj.GameID, By04 = byFlag, By05 = byShare });
        uint dwShare = unchecked((100 - area.Falloff) * byShare);
        byShare = unchecked((byte)(int)(dwShare / 100.0));
    }

    // ------------------------------------------------------------------------------------------
    // The geometry

    /// <summary>AreaDistance: the distance of the object to the centre across their regions (float).</summary>
    private static float AreaDistance(GameObject obj, GameObject center) => MathF.Sqrt(OffsetSquare(obj, center));

    /// <summary>OffsetSquare: the squared length of the offset from <paramref name="from"/> to <paramref name="to"/> (y * y + x * x + z * z, float).</summary>
    private static float OffsetSquare(GameObject to, GameObject from)
    {
        Vector3 offset = RegionId.Offset(from.Place.Position, from.Place.Region, to.Place.Position, to.Place.Region);
        return offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
    }

    /// <summary>
    /// SkillArea_IsInLine (sub_58AF60): the flat distance of the target is within the line's length
    /// plus both BC radii, and its distance from the line is below its BC radius plus the width.
    /// </summary>
    private static bool IsInLine(CharacterObject caster, CharacterObject target, Vector3 dir, int nWidth)
    {
        Vector3 offset = RegionId.Offset(caster.Place.Position, caster.Place.Region, target.Place.Position, target.Place.Region);
        offset.Y = 0f;
        float fDistance = MathF.Sqrt(offset.X * offset.X + 0f * 0f + offset.Z * offset.Z);
        float fDirLength = MathF.Sqrt(dir.Y * dir.Y + dir.X * dir.X + dir.Z * dir.Z);
        double dReach = (int)caster.BCRadius + (double)fDirLength;
        if ((int)target.BCRadius + dReach < fDistance)
            return false;
        Vector3 unitDir = NavMath.NormalizeOrZero(dir);
        Vector3 unitOffset = NavMath.NormalizeOrZero(offset);
        float fDot = unitDir.X * unitOffset.X + unitDir.Y * unitOffset.Y + unitDir.Z * unitOffset.Z;
        if (fDot < -1f)
            fDot = -1f;
        else if (!(fDot < 1f))
            fDot = 1f;
        float fAngle = (float)Math.Acos(fDot);
        float fSide = (float)Math.Sin(fAngle) * fDistance;
        uint dwWidth = unchecked((uint)(target.BCRadius + nWidth));
        return fSide < (double)dwWidth;
    }

    // The HP rate of SkillArea_HasLowerHPRate (sub_58C0E0): HP / max HP * 100.
    private static double HPRate(CharacterObject chr) => chr.CurHP / (double)chr.MaxHP * 100.0;

    // ------------------------------------------------------------------------------------------
    // The relations of the skill block

    /// <summary>
    /// CGCharSkillBlock::IsAttackableTarget (sub_5A1AD0): an enemy of the owner (with the filter
    /// off) that the owner may attack (a player with flags 3, another with 1); a riding player is not.
    /// </summary>
    public static bool IsAttackableTarget(CharacterObject owner, CharacterObject target)
    {
        if (!owner.IsEnemy(target, 0))
            return false;
        bool bResult = owner.CheckAttackable(target, owner is PlayerCharacter ? 3 : 1, out _);
        if (bResult && target is PlayerCharacter && target.IsRiding)
            return false;
        return bResult;
    }

    /// <summary>
    /// CGCharSkillBlock::IsPartyMember (sub_5A1B70): two players in one party.
    /// </summary>
    /// <remarks>Parties come with Phase 5: a player has none, so this is false.</remarks>
    public static bool IsPartyMember(CharacterObject owner, CharacterObject? target)
    {
        if (owner is not PlayerCharacter ownerPC || target is not PlayerCharacter targetPC)
            return false;
        if (ownerPC.PartyID == 0 || targetPC.PartyID == 0)
            return false;
        return ownerPC.PartyID == targetPC.PartyID;
    }
}
