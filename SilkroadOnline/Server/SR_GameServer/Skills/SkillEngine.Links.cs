using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Skills;

// The link skills and the parasites (ZoeZoeRnd.cpp: CGCharSkillBlock::SendLinkData sub_59AFF0,
// SendSkillResult sub_59B220, SendObjectResult sub_59B2A0, ShareDamageWithLink sub_5A03A0,
// RecoverLinks sub_5A04A0, the returned hits of the block's Update; skill\SkillGlobal.cpp:
// Kind3_SpreadParasite, Kind3_SecondAttack and the link / parasite part of Kind3_Update).
public sealed partial class SkillEngine
{
    /// <summary>The link of a skill to the caster's client: skill ID, link action ID, partner game ID, name.</summary>
    public const ushort MsgLinkData = 0xB0BE;

    /// <summary>
    /// CGCharSkillBlock::SendLinkData (sub_59AFF0): 0xB0BE to the owner's client {skill ID, the
    /// link's action ID, its partner, its name}. Only a player has a client here (the original
    /// allocates the message for the owner's peer).
    /// </summary>
    public static void SendLinkData(CharacterObject owner, SkillData skill, SkillLink link)
    {
        if (owner is not PlayerCharacter player || player.AllocClientMsg(MsgLinkData) is not { } msg)
            return;
        WriteLinkData(msg, skill, link);
        player.SendClientMsg(msg);
    }

    /// <summary>The body of 0xB0BE (SendLinkData).</summary>
    public static void WriteLinkData(Msg msg, SkillData skill, SkillLink link) =>
        msg.WriteUInt32(skill.ID).WriteUInt32(link.LinkActionID).WriteUInt32(link.PartnerID).WriteString(link.Name);

    /// <summary>
    /// CGCharSkillBlock::SendSkillResult (sub_59B220): 0xB0BC {2, the owner's game ID, the skill ID,
    /// the hit result} to the region.
    /// </summary>
    public static void SendSkillResult(CharacterObject owner, SkillHitResult result, SkillData skill)
    {
        Msg msg = new(MsgDamageReturn);
        msg.WriteByte(2).WriteUInt32(owner.GameID).WriteUInt32(skill.ID);
        result.Write(msg);
        owner.SendToBlock(msg);
    }

    /// <summary>
    /// CGCharSkillBlock::SendObjectResult (sub_59B2A0): 0xB0BC {3, the object's game ID, the hit
    /// result} to the region of the block's owner.
    /// </summary>
    public static void SendObjectResult(CharacterObject owner, uint dwObjectID, SkillHitResult result)
    {
        Msg msg = new(MsgDamageReturn);
        msg.WriteByte(3).WriteUInt32(dwObjectID);
        result.Write(msg);
        owner.SendToBlock(msg);
    }

    /// <summary>
    /// CGCharSkillBlock::ShareDamageWithLink (sub_5A03A0): the owner's active 'lkag' link buff
    /// takes [0] percent of <paramref name="nDamage"/> (the threat a monster gets) to the link's
    /// caster: <paramref name="monster"/>'s AI gets the event 2 of the share from it. A buff
    /// without its link, or a skill without 'lkag', is switched off and logged.
    /// </summary>
    private void ShareDamageWithLink(CharacterObject owner, CharacterObject monster, ref int nDamage)
    {
        SkillAction? link = owner.SkillBlock.ThreatLink;
        if (link == null || link.Active == 0)
            return;
        if (link.Data.Link is not { } partner)
        {
            link.Active = 0;
            Diagnostics.Log(0x2000001, $"Empty LinkSkillactor [{link.Data.Skill.ID}]");
            return;
        }
        if (FindChar(partner.CasterID) is not { } target)
            return;
        SkillParams p = link.Data.Skill.Params;
        // The 'lkag' value is checked as RecoverLinks does (the original reads it without a check).
        if (!p.Has(SkillSlot.Lkag))
        {
            link.Active = 0;
            Diagnostics.Log(0x2000001, $"Empty LinkRefSkill [{link.Targets.SkillID}]");
            return;
        }
        int nShare = (int)(p.GetU(SkillSlot.Lkag) / 100.0 * nDamage);
        nDamage = unchecked(nDamage - nShare);
        (monster as Objects.Npc.NpcObject)?.Tactics?.OnEvent(2, 0, 0, new Ai.Tactics.AiDamageEvent
        {
            SourceID = target.GameID,
            Aggro = nShare,
            AggroPercent = 0,
            Dw10 = 0,
            Damage = 0,
            By14 = 0,
        });
    }

    /// <summary>
    /// CGCharSkillBlock::RecoverLinks (sub_5A04A0): the owner's damage <paramref name="dwAmount"/>
    /// is shared over its 'lkdh' links; the caster of each active one recovers [0] / [1] percent of
    /// the share as HP / MP (each at most [2]). A buff without its link, or a skill without
    /// 'lkdh', is switched off and logged.
    /// </summary>
    private void RecoverLinks(CharacterObject owner, uint dwAmount)
    {
        List<SkillAction> links = owner.SkillBlock.PartyLinks;
        uint dwCount = (uint)links.Count;
        if (dwCount == 0)
            return;
        uint dwPer = dwAmount / dwCount;
        if (dwPer == 0)
            return;
        for (int i = 0; i < links.Count; ++i)
        {
            SkillAction link = links[i];
            if (link.Active == 0)
                continue;
            if (link.Data.Link is not { } partner)
            {
                link.Active = 0;
                Diagnostics.Log(0x2000001, $"Empty LinkSkillactor [{link.Data.Skill.ID}]");
                continue;
            }
            if (FindChar(partner.CasterID) is not { } target)
                continue;
            SkillParams p = link.Data.Skill.Params;
            if (!p.Has(SkillSlot.Lkdh))
            {
                link.Active = 0;
                Diagnostics.Log(0x2000001, $"Empty LinkRefSkill [{link.Targets.SkillID}]");
                continue;
            }
            CalcLinkRecovery(p.GetU(SkillSlot.Lkdh, 0), p.GetU(SkillSlot.Lkdh, 1), p.GetU(SkillSlot.Lkdh, 2), dwPer,
                             out uint dwHP, out uint dwMP);
            target.Recover(unchecked((int)dwHP), unchecked((int)dwMP), 0x40);
        }
    }

    /// <summary>
    /// The amounts of RecoverLinks: the share as a float, the HP / MP percentages of it truncated
    /// (fistp), each capped by <paramref name="dwCap"/>.
    /// </summary>
    public static void CalcLinkRecovery(uint dwHPPercent, uint dwMPPercent, uint dwCap, uint dwPer, out uint dwHP, out uint dwMP)
    {
        float fPer = dwPer;
        dwHP = unchecked((uint)(int)(dwHPPercent / 100.0 * fPer));
        dwMP = unchecked((uint)(int)(fPer * (dwMPPercent / 100.0)));
        if (dwHP >= dwCap)
            dwHP = dwCap;
        if (dwMP >= dwCap)
            dwMP = dwCap;
    }

    /// <summary>
    /// The returned hits of CGCharSkillBlock::Update: each hit an 'abnb' buff returned to the owner
    /// gives its states (ApplyStatus), then the list is empty.
    /// </summary>
    private void UpdateReturnedHits(CharacterObject owner)
    {
        List<SkillTargetHit> hits = owner.SkillBlock.ReturnedHits;
        if (hits.Count == 0)
            return;
        SkillTargetHit[] pending = [.. hits];
        hits.Clear();
        foreach (SkillTargetHit hit in pending)
            ApplyStatus(hit, owner);
    }

    // ------------------------------------------------------------------------------------------
    // Kind 3: the links and the parasites

    // The second pair of an action (pTargetBlock2 / pData2, sSkillPreEngageData::New and
    // sSkillActorData::New): an empty target block and a parameter block of the skill.
    private SkillAction NewSecondPair(SkillData skill) =>
        new(new SkillTargetBlock(), new SkillActionData(skill, ActionIds));

    /// <summary>
    /// The link of 'lnks' (sLinkSkillData::New and its fields in Kind3_Engage / UseSkill): the caster
    /// keeps a new action of the stage (Kind3_NewAction, the extra duration of the cast) that holds
    /// the link to the partner.
    /// </summary>
    private SkillAction NewLinkAction(CharacterObject caster, SkillData skill, uint dwStage, uint dwPartnerID, uint dwBuffActionID,
                                      string name, uint dwExtraDuration)
    {
        SkillAction linkAction = NewBuffAction(skill, dwStage);
        SkillActionData linkData = linkAction.Data;
        linkData.Link = new SkillLink
        {
            CasterID = caster.GameID,
            PartnerID = dwPartnerID,
            LinkActionID = linkData.ActionID,
            BuffActionID = dwBuffActionID,
            Name = name,
        };
        linkData.ExtraDuration = dwExtraDuration;
        return linkAction;
    }

    /// <summary>
    /// Kind3_SecondAttack: the attack of a link or a parasite on a tick, with the second pair of
    /// the action: the hits (HitTargets), 0xB0BC kind 2 (SendSkillResult), the result applied.
    /// </summary>
    /// <remarks>A skill that does not hit leaves no hit result: then nothing is sent (the original would read it through null).</remarks>
    private void SecondAttack(CharacterObject chr, SkillAction second, SkillData skill)
    {
        HitTargets(chr, second);
        if (second.Data.HitResult is not { } result)
            return;
        SendSkillResult(chr, result, skill);
        ApplyHitResult(chr, second);
    }

    // The second pair made ready for a tick: no targets, flag 0, the skill ID, no costs.
    private static void ResetSecondPair(SkillAction second, SkillData skill)
    {
        SkillTargetBlock targets = second.Targets;
        targets.Targets.Clear();
        targets.Flag = 0;
        targets.MainTargetID = 0;
        targets.SkillID = skill.ID;
        targets.TargetID = 0;
        SkillActionData data = second.Data;
        data.HPCost = 0;
        data.MPCost = 0;
        data.HwanCost = 0;
    }

    /// <summary>
    /// The link / parasite part of Kind3_Update (inside its do / while). A link held by the
    /// partner ends once its caster is gone (its caster ID 0). The caster's side ends once the
    /// partner is gone (its partner ID 0); an attack link on a character (a hurting skill without
    /// 'hntp') hits the partner every 'puls' (not with 'hitm'); a plain link with a range
    /// ('lnks' [1]) ends when the partner is in another world or farther. A parasite held by
    /// another ends once its owner is gone; the owner's tick ('puls') spreads a helping parasite
    /// (<see cref="SpreadParasite"/>) or, for a hurting one, attacks the 'efr2' area.
    /// </summary>
    /// <returns>True when the buff ends.</returns>
    private bool UpdateLinkOrParasite(CharacterObject chr, SkillAction action, SkillData skill)
    {
        SkillActionData data = action.Data;
        SkillParams p = skill.Params;
        if (data.Link is { } link)
        {
            if (data.Holder != SkillHolder.Caster)
            {
                // The holder's side: the caster must still be there.
                if (_game.FindObject(link.CasterID) == null)
                {
                    link.CasterID = 0;
                    return true;
                }
                return false;
            }
            if (_game.FindObject(link.PartnerID) is not { } partner)
            {
                link.PartnerID = 0;
                return true;
            }
            if (partner.IsChar && skill.IsHurting && !p.Has(SkillSlot.Hntp))
            {
                // The caster's side of an attack link: the partner is hit every 'puls'.
                bool bTick = true;
                if (p.Has(SkillSlot.Puls))
                {
                    if (Now - link.LastPulse >= p.GetU(SkillSlot.Puls, 0))
                        link.LastPulse = Now;
                    else
                        bTick = false;
                }
                if (p.Has(SkillSlot.Hitm) || !bTick)
                    return false;
                if (action.Second is not { } second)
                {
                    // Kind3_Start makes the pair for every hurting skill without 'dtt'.
                    Diagnostics.AssertFail("Kind3_Update: no link attack data");
                    return false;
                }
                ResetSecondPair(second, skill);
                second.Targets.Targets.Add(new SkillTarget { GameID = partner.GameID, By04 = 0, By05 = 0x64 });
                SecondAttack(chr, second, skill);
                return false;
            }
            // A plain link: it breaks when the partner leaves the world or the 'lnks' range.
            uint dwRange = p.GetU(SkillSlot.Lnks, 1);
            if (dwRange == 0)
                return false;
            if (chr.WorldID != partner.WorldID)
                return true;
            // fcompp: broken when the range is below the length (NaN keeps it).
            return dwRange < CharDistance(partner, chr);
        }

        if (data.Parasite is not { } parasite)
            return false;
        if (data.Holder != SkillHolder.Caster)
        {
            // A holder: the owner must still be there.
            return _game.FindObject(parasite.OwnerID) == null;
        }
        bool bParasiteTick = true;
        if (p.Has(SkillSlot.Puls))
        {
            if (Now - parasite.LastPulse >= p.GetU(SkillSlot.Puls, 0))
                parasite.LastPulse = Now;
            else
                bParasiteTick = false;
        }
        if (!skill.IsHurting)
        {
            SpreadParasite(chr, skill, parasite, bParasiteTick);
            return false;
        }
        if (!bParasiteTick)
            return false;
        // The owner's attack on the 'efr2' area.
        if (action.Second is not { } attack)
        {
            Diagnostics.Log(0x2000001, $"parasite attack data empty[skillid:{skill.ID}]");
            return false;
        }
        ResetSecondPair(attack, skill);
        if (CollectTargets(chr, attack.Targets, skill, skill, 0, SkillSlot.Efr2) != 0)
            return false;
        if (attack.Targets.Targets.Count == 0)
            return false;
        SecondAttack(chr, attack, skill);
        return false;
    }

    // The game IDs of a set being visited while it changes (the parasite holders, the targets of a skill object).
    private readonly List<uint> _scratchIDs = [];

    /// <summary>
    /// Kind3_SpreadParasite: the parasite tick of a helping skill on its owner. A holder that is
    /// gone leaves the set. A holder in the owner's party keeps the buff while it is not near the
    /// owner's region or, in the owner's world, within the range (out of range it gets its 'ovl2'
    /// bits cleared); any other holder but the owner ends its buff (End 0). With 'eshp' the holder
    /// of the lowest HP share is healed on a tick. Then each living party member of a player owner
    /// near its region, in its world and within the range that is not in the set and can take the
    /// buff gets it (held as target, the shared parasite; a hurting skill casts it with its second
    /// pair) and its 'ovl2' bits.
    /// </summary>
    private void SpreadParasite(CharacterObject chr, SkillData skill, SkillParasite parasite, bool bTick)
    {
        SkillParams p = skill.Params;
        SortedSet<uint> holders = parasite.Holders;
        float fMinRatio = 0.0f;
        CharacterObject? minChar = null;
        _scratchIDs.Clear();
        foreach (uint dwID in holders)
            _scratchIDs.Add(dwID);
        foreach (uint dwID in _scratchIDs)
        {
            if (FindChar(dwID) is not { } holder)
            {
                holders.Remove(dwID);
                continue;
            }
            bool bKeep = false;
            if (chr is PlayerCharacter owner && holder is PlayerCharacter holderPC && owner.PartyID != 0
                && holderPC.PartyID == owner.PartyID)
            {
                if (!RegionId.IsNear(chr.Place.Region, holder.Place.Region))
                {
                    bKeep = true;
                }
                else if (chr.WorldID == holder.WorldID)
                {
                    // fcompp: out of range when the range is below the distance (NaN: in range).
                    if (!(parasite.Range < CharDistance(holder, chr)))
                        bKeep = true;
                    else if (p.Has(SkillSlot.Ovl2))
                        holder.SkillBlock.SetOverlapBits(p.GetU(SkillSlot.Ovl2), true);
                }
            }
            if (!bKeep && holder != chr)
            {
                holder.SkillBlock.FindBuff(skill.ID, 0)?.End(0);
                continue;
            }
            if (p.Has(SkillSlot.Eshp))
            {
                double dHP = holder.CurHP;
                float fRatio = (float)(dHP / holder.MaxHP * 100.0);
                // fucom / fcom: a NaN share is never taken after the first.
                if (fMinRatio == 0.0f || fRatio < fMinRatio)
                {
                    fMinRatio = fRatio;
                    minChar = holder;
                }
            }
        }
        if (bTick && minChar != null)
            ApplyHeal(minChar, skill, chr, null);

        if (chr is not PlayerCharacter pc || pc.Party is not { } party)
            return;
        foreach (Social.Parties.PartyMember entry in party.Members)
        {
            if (_game.FindPlayerByJID(entry.JID) is not { } member || member == chr)
                continue;
            if (member.LifeState == 2)
                continue;
            if (!p.Has(SkillSlot.Efr2))
            {
                Diagnostics.Log(0x2000001, $"RefSkill parasite param empty[name:{pc.Name}-skillid:{skill.ID}]");
                continue;
            }
            if (holders.Contains(member.GameID))
                continue;
            if (!RegionId.IsNear(chr.Place.Region, member.Place.Region))
                continue;
            if (chr.WorldID != member.WorldID)
                continue;
            // fcompp, C0: too far when the range is below the distance (NaN too).
            if (!(parasite.Range >= CharDistance(member, chr)))
                continue;
            if (!CanApplyBuff(member, skill, chr))
                continue;
            SkillAction buff = NewBuffAction(skill, 1);
            buff.Data.Holder = SkillHolder.Target;
            buff.Data.Parasite = parasite;
            if (skill.IsHurting)
            {
                buff.CastState = SkillCastState.Starting;
                buff.Second = NewSecondPair(skill);
            }
            member.SkillBlock.AddAction(buff);
            holders.Add(member.GameID);
            if (p.Has(SkillSlot.Ovl2))
                member.SkillBlock.SetOverlapBits(p.GetU(SkillSlot.Ovl2), false);
        }
    }
}
