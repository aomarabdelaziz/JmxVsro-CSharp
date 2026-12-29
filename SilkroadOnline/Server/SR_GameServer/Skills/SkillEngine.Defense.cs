using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

// The answer of a defender's buffs to a hit and the damage it returns (ZoeZoeRnd.cpp:
// CGCharSkillBlock::ApplyDefenderBuffs sub_5A0B80, ReturnDamage, DeliverDamageReturn,
// CGCharSkillBlock::ApplyDamageReturn sub_59B070 and the damage returns of the block's Update).
public sealed partial class SkillEngine
{
    // The roll kinds of CGCharSkillBlock::Roll (the kind in the top byte).
    private const uint RollDamageReturn = 70u << 24;
    private const uint RollBuffBreak = 75u << 24;
    // SKILL_DAMAGE_TO_MP_RATE: the MP a point of damage costs a 'dgmp' buff.
    private const double DamageToMPRate = 1.5;
    // The most damage one return applies.
    private const uint DamageReturnMax = 0xFFFFFF;
    /// <summary>0xB0BC: the damage a character takes from a return {1, skill, flags, ID, count, 3-byte amounts}.</summary>
    public const ushort MsgDamageReturn = 0xB0BC;

    /// <summary>
    /// CGCharSkillBlock::ApplyDefenderBuffs (sub_5A0B80): the buffs of the target that answer a hit
    /// with damage. 'dmgr' (the active passive, else the activity buff; not against a siege
    /// structure): within its range [3] and by a roll (kind 70) on [0] it returns [1] / [2]
    /// percent of the physical / magical damage. 'bldr' (a blocked hit only): within range [0],
    /// without a roll. Every active 'lkdr' link passes a share to the link's caster (the whole
    /// damage at [1] 100, else [1] percent of the physical / magical parts by the bits of [0]; the
    /// link ends after [2] shares). 'lkdd' (a party sharing the experience) splits what the
    /// character does not keep ([0] percent) over the living members within
    /// <see cref="PartySplitRange"/>. 'dgmp' takes [0] percent of the damage from the MP (1.5 MP a
    /// point); what the MP cannot pay stays damage. 'abnb' gives an attacker within range [0] the
    /// abnormal states of the buff (a returned hit of the attacker's block). Then, for any hit,
    /// every breakable buff whose 'skc' [0] matches the hitting skill's 'att' ends by a roll (kind
    /// 75) on 100 less 'skc' [2] and the GET_MUCR / GET_DSER values.
    /// </summary>
    /// <remarks>
    /// The original reads the party of 'lkdd' at +0x1CB8 without a player check: only a player
    /// has one here.
    /// </remarks>
    private void ApplyDefenderBuffs(CharacterObject target, CharacterObject attacker, SkillData skill, SkillTargetHit hit, SkillSingleHit single, bool bBlocked)
    {
        SkillBlock block = target.SkillBlock;
        if (single.Damage != 0 && (single.PhyDamage != 0 || single.MagDamage != 0))
        {
            // 'dmgr': the active buff +0x204, else +0x208; a roll (kind 70) on [0], range [3].
            SkillAction? returnBuff = block.DamageReturnBuff;
            if (returnBuff == null || returnBuff.Active != 1)
                returnBuff = block.DamageReturnBuff2;
            if (returnBuff != null && !RefTypeID.Is(attacker.TypeID, 1, 1, 2, 5)
                && RegionId.IsNear(attacker.Place.Region, target.Place.Region))
            {
                SkillParams buff = returnBuff.Data.Skill.Params;
                double fDistance = CharDistance(target, attacker);
                if (buff.GetU(SkillSlot.Dmgr, 3) > fDistance && block.Roll(buff.Get(SkillSlot.Dmgr, 0), RollDamageReturn))
                    ReturnDamage(hit, single, buff.GetU(SkillSlot.Dmgr, 1), buff.GetU(SkillSlot.Dmgr, 2), attacker, skill, target);
            }

            // 'bldr' (a blocked hit only; such a hit goes on only with this buff): no roll, range [0].
            if (block.BlockReturnBuff is { } bladeBuff && bBlocked
                && RegionId.IsNear(attacker.Place.Region, target.Place.Region))
            {
                SkillParams buff = bladeBuff.Data.Skill.Params;
                double fDistance = CharDistance(target, attacker);
                if (buff.GetU(SkillSlot.Bldr, 0) > fDistance)
                    ReturnDamage(hit, single, buff.GetU(SkillSlot.Bldr, 1), buff.GetU(SkillSlot.Bldr, 2), attacker, skill, target);
            }

            ApplyLinkShares(block, attacker, skill, hit, single);
            ApplyPartySplit(target, attacker, skill, hit, single);

            // 'dgmp': [0] percent of the damage is taken from the MP; what the MP cannot pay stays damage.
            if (block.ManaShieldBuff is { } manaBuff)
            {
                uint dwPercent = manaBuff.Data.Skill.Params.GetU(SkillSlot.Dgmp, 0);
                uint dwDamage = single.Damage;
                int nAbsorbed = (int)(dwPercent / 100.0 * dwDamage);
                single.Damage = unchecked(dwDamage - (uint)nAbsorbed);
                int nMP = (int)(nAbsorbed * DamageToMPRate);
                if (target.CurMP < nMP)
                {
                    int nOver = nMP - target.CurMP;
                    single.Damage = unchecked(single.Damage + (uint)(int)(long)(nOver / DamageToMPRate));
                    nMP = target.CurMP;
                }
                target.ConsumeHpMp(0, nMP, 4);
            }

            // 'abnb': the attacker within range [0] gets the abnormal states of the buff (a new
            // target hit result in the attacker's block).
            if (block.AbnormalReturnBuff is { } abnormalBuff && RegionId.IsNear(attacker.Place.Region, target.Place.Region))
            {
                SkillData buffSkill = abnormalBuff.Data.Skill;
                Vector3 offset = RegionId.Offset(attacker.Place.Position, attacker.Place.Region, target.Place.Position, target.Place.Region);
                float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
                if ((double)buffSkill.Params.GetU(SkillSlot.Abnb) > MathF.Sqrt(fSquare))
                {
                    SkillTargetHit newHit = new();
                    // The shield of the attacker: its skill gives the 'pw' of the states.
                    SkillData? shieldSkill = attacker.SkillBlock.ShieldBuff?.Data.Skill;
                    ApplyAbnormalStates(newHit, attacker, target, buffSkill, shieldSkill);
                    attacker.SkillBlock.AddReturnedHit(newHit);
                }
            }
        }

        // The buffs +0x2D4 break on a hit of a skill whose 'att' matches their 'skc' [0].
        if (block.Breakable.Count != 0)
        {
            foreach (SkillAction buff in block.Breakable.ToArray())
            {
                SkillParams bp = buff.Data.Skill.Params;
                int nResist = bp.Get(SkillSlot.Skc, 2);
                if (bp.Has(SkillSlot.GetMUCR) && target.TryGetSkillParamValue(bp.GetU(SkillSlot.GetMUCR), out uint dwMucr))
                    nResist = unchecked(nResist + (int)dwMucr);
                if (bp.Has(SkillSlot.GetDSER) && target.TryGetSkillParamValue(bp.GetU(SkillSlot.GetDSER), out uint dwDser))
                    nResist = unchecked(nResist + (int)dwDser);
                if (skill.Params.Has(SkillSlot.Att) && (bp.GetU(SkillSlot.Skc) & skill.Params.GetU(SkillSlot.Att)) != 0
                    && block.Roll(100 - nResist, RollBuffBreak))
                {
                    buff.End(0);   // only clears the buff's active flag
                }
            }
        }
    }

    // SKILL_PARTY_SPLIT_RANGE: the X / Z range of the party members an 'lkdd' buff splits the damage over.
    private const double PartySplitRange = 1000.0;

    /// <summary>
    /// The 'lkdr' part of ApplyDefenderBuffs: every active link buff of the block passes a share of
    /// the hit to the caster of its link (the hit's link share, made for the first share). A buff
    /// without its link is switched off and logged; a gone caster passes nothing.
    /// </summary>
    private void ApplyLinkShares(SkillBlock block, CharacterObject attacker, SkillData skill, SkillTargetHit hit, SkillSingleHit single)
    {
        List<SkillAction> links = block.Links;
        for (int i = 0; i < links.Count; ++i)
        {
            SkillAction link = links[i];
            if (link.Active == 0)
                continue;
            SkillActionData actor = link.Data;
            if (actor.Link is not { } partnerLink)
            {
                link.Active = 0;
                Diagnostics.Log(0x2000001, $"Empty LinkSkillactor [{actor.Skill.ID}]");
                continue;
            }
            SkillParams lp = actor.Skill.Params;
            if (FindChar(partnerLink.CasterID) is not { } partner)
                continue;
            int nPhy = 0, nMag = 0, nShare;
            uint dwRate = lp.GetU(SkillSlot.Lkdr, 1);
            if (dwRate == 100)
            {
                nShare = unchecked((int)single.Damage);
            }
            else
            {
                // [0]: 4 physical / 8 magical, each with bit 1 or 2.
                uint dwFlags = lp.GetU(SkillSlot.Lkdr, 0);
                if ((dwFlags & 4) != 0 && (dwFlags & 1) != 0)
                    nPhy = (int)(dwRate / 100.0 * single.PhyDamage);
                if ((dwFlags & 4) != 0 && (dwFlags & 2) != 0)
                    nPhy = (int)(dwRate / 100.0 * single.PhyDamage);
                if ((dwFlags & 8) != 0 && (dwFlags & 1) != 0)
                    nMag = (int)(dwRate / 100.0 * single.MagDamage);
                if ((dwFlags & 8) != 0 && (dwFlags & 2) != 0)
                    nMag = (int)(dwRate / 100.0 * single.MagDamage);
                nShare = unchecked(nMag + nPhy);
            }
            if (nShare == 0)
                continue;
            hit.LinkShare ??= SkillDamageReturn.Create(skill, partner.GameID, attacker.GameID);
            single.PhyDamage = unchecked(single.PhyDamage - (uint)nPhy);
            single.MagDamage = unchecked(single.MagDamage - (uint)nMag);
            int nDamage = unchecked((int)single.Damage);
            if (nShare > nDamage)
                nShare = nDamage;
            single.Damage = unchecked((uint)(nDamage - nShare));
            hit.LinkShare.Add(unchecked((uint)nShare));
            // [2]: the link ends after that many shares (the counter of the link).
            uint dwLimit = lp.GetU(SkillSlot.Lkdr, 2);
            if (dwLimit != 0)
            {
                ++partnerLink.ShareCount;
                if (partnerLink.ShareCount >= dwLimit)
                    link.Active = 0;
            }
        }
    }

    /// <summary>
    /// The 'lkdd' part of ApplyDefenderBuffs: with a party sharing the experience, the living
    /// members within <see cref="PartySplitRange"/> (X / Z) other than the character are listed in
    /// the hit's split once (its target ID holds their count); each takes an equal share of what
    /// the character does not keep ([0] percent), which keeps the rest.
    /// </summary>
    private void ApplyPartySplit(CharacterObject target, CharacterObject attacker, SkillData skill, SkillTargetHit hit, SkillSingleHit single)
    {
        if (target.SkillBlock.PartySplitBuff is not { } splitBuff)
            return;
        if (target is not PlayerCharacter owner || owner.Party is not { } party || (party.Type & Party.TypeShareExp) == 0)
            return;
        uint dwKeep = splitBuff.Data.Skill.Params.GetU(SkillSlot.Lkdd, 0);
        int nKept = (int)(unchecked(100u - dwKeep) / 100.0 * single.Damage);
        if (hit.PartySplit == null)
        {
            uint dwCount = 0;
            foreach (PartyMember entry in party.Members)
            {
                if (_game.FindPlayerByJID(entry.JID) is not { } member)
                    continue;
                if (member.LifeState != 1 || member == owner)
                    continue;
                Vector3 offset = RegionId.OffsetXZ(owner.Place.Position, owner.Place.Region, member.Place.Position, member.Place.Region);
                if (offset.Length() > PartySplitRange)
                    continue;
                if (++dwCount == 1)
                    hit.PartySplit = new SkillDamageReturn { SkillID = skill.ID, SourceID = attacker.GameID };
                hit.PartySplit!.JIDs.Add(member.JID);
            }
            // The target ID holds the count here.
            if (dwCount != 0)
                hit.PartySplit!.TargetID = dwCount;
        }
        if (hit.PartySplit is { TargetID: not 0 } split)
        {
            int nEach = unchecked((int)(unchecked(single.Damage - (uint)nKept) / split.TargetID));
            if (nEach > 0)
            {
                single.Damage = unchecked((uint)nKept);
                split.Add(unchecked((uint)nEach));
            }
        }
    }

    /// <summary>
    /// ReturnDamage ('dmgr' / 'bldr'): <paramref name="dwPhyPercent"/> / <paramref name="dwMagPercent"/>
    /// percent of the physical / magical damage go back to the attacker; the damage of the hit
    /// stays as it is. The conversions are the original's 64-bit truncations.
    /// </summary>
    private static void ReturnDamage(SkillTargetHit hit, SkillSingleHit single, uint dwPhyPercent, uint dwMagPercent,
                                     CharacterObject attacker, SkillData skill, CharacterObject owner)
    {
        int nMag = (int)(long)(dwMagPercent / 100.0 * single.MagDamage);
        int nPhy = (int)(long)(dwPhyPercent / 100.0 * single.PhyDamage);
        uint dwReturn = unchecked((uint)(nPhy + nMag));
        if (dwReturn == 0)
            return;
        hit.DamageReturn ??= SkillDamageReturn.Create(skill, attacker.GameID, owner.GameID);
        hit.DamageReturn.Add(dwReturn);
    }

    /// <summary>DeliverDamageReturn: the block goes to its receiver's queue; without the receiver it is dropped.</summary>
    private void DeliverDamageReturn(SkillDamageReturn? data)
    {
        if (data != null && FindChar(data.TargetID) is { } receiver)
            receiver.SkillBlock.DamageReturns.Add(data);
    }

    /// <summary>
    /// The damage returns of CGCharSkillBlock::Update: each queued block is applied
    /// (<see cref="ApplyDamageReturn"/>). A riding player's cart, vehicle or pet takes it instead.
    /// </summary>
    private void UpdateDamageReturns(CharacterObject owner)
    {
        List<SkillDamageReturn> returns = owner.SkillBlock.DamageReturns;
        if (returns.Count == 0)
            return;
        SkillDamageReturn[] pending = [.. returns];
        returns.Clear();
        foreach (SkillDamageReturn data in pending)
        {
            CharacterObject receiver = owner;
            if (owner is PlayerCharacter pc && pc.IsRiding)
            {
                if (pc.CosMgr.Ride is not { } ride)
                    Diagnostics.AssertFail("CGCharSkillBlock::Update: no ride");
                else if (ride.IsCart || ride.IsVehicle || ride.IsPet)
                    receiver = ride;
            }
            ApplyDamageReturn(receiver, data);
        }
    }

    /// <summary>
    /// CGCharSkillBlock::ApplyDamageReturn (sub_59B070): the damage (at most 0xFFFFFF) with as much
    /// threat and no attacker, hit kind 1. A lethal return takes the current HP from the source
    /// (none for a COS, or a player the source may not hurt by an abnormal state) with flag 0x80.
    /// Then 0xB0BC goes to the region.
    /// </summary>
    private void ApplyDamageReturn(CharacterObject owner, SkillDamageReturn data)
    {
        byte byFlags = 0;
        uint dwDamage = data.Damage;
        if (dwDamage >= DamageReturnMax)
            dwDamage = DamageReturnMax;
        data.Damage = dwDamage;
        if (owner.CurHP > (int)dwDamage)
        {
            owner.TakeDamage(_game, null, (int)dwDamage, (int)dwDamage, CharacterObject.HitKindSkill);
        }
        else
        {
            CharacterObject? source = FindChar(data.SourceID);
            if (source != null)
            {
                if (owner is PlayerCharacter ownerPC && source is PlayerCharacter sourcePC)
                {
                    if (!ownerPC.CanDamageByAbnormal(sourcePC, true))
                        source = null;
                }
                else if (owner.IsCos)
                {
                    source = null;
                }
            }
            int nHP = owner.CurHP;
            owner.TakeDamage(_game, source, nHP, nHP, CharacterObject.HitKindSkill);
            byFlags = 0x80;
        }

        Msg msg = new(MsgDamageReturn);
        msg.WriteByte(1).WriteUInt32(data.SkillID).WriteByte(byFlags).WriteUInt32(owner.GameID)
           .WriteByte((byte)data.Damages.Count);
        Span<byte> amount = stackalloc byte[4];
        foreach (uint dwAmount in data.Damages)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(amount, dwAmount);
            msg.WriteBytes(amount[..3]);
        }
        owner.SendToBlock(msg);
    }

    // Char_Distance: the length of the offset across the regions.
    private static double CharDistance(GameObject to, GameObject from) =>
        RegionId.Offset(from.Place.Position, from.Place.Region, to.Place.Position, to.Place.Region).Length();
}
