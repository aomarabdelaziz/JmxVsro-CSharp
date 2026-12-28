using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Social.Parties;

/// <summary>
/// A quest share of a party (GOBJ_PARTY_SHARE, the values of CParty +0x34 m_mapShare): its kind,
/// the next member in turn, a value and the JIDs of the members that share it.
/// </summary>
public sealed class PartyShare
{
    /// <summary>+00 byKind (the quest's share kind, CGObjPC::vf423).</summary>
    public byte Kind { get; set; }
    /// <summary>+01 byNext: the next member in turn.</summary>
    public byte Next { get; set; }
    /// <summary>+02 dw02.</summary>
    public uint Value { get; set; }
    /// <summary>The JIDs of the members that share it.</summary>
    public List<uint> MemberJIDs { get; } = [];
}

// The shares of a party (Party.cpp 0x5BB970 .. 0x5BDC80): the quest shares, the gold, the kill
// experience and the picked item notice.
public sealed partial class Party
{
    // GOLD_REASON_PARTY_SHARE (Party.cpp).
    private const int GoldReasonPartyShare = 23;
    // The members of a share are within this of its centre.
    private const float ShareRange = 1000.0f;

    private readonly SortedDictionary<uint, PartyShare> _shares = [];

    /// <summary>+34 m_mapShare: the quest shares by quest (event) ID.</summary>
    public IReadOnlyDictionary<uint, PartyShare> Shares => _shares;

    /// <summary>
    /// The distance of the share scans: the square summed as doubles, stored as a float, and its
    /// square root rounded to a float (the x87 code of Party.cpp's PartyShareDistance).
    /// </summary>
    internal static float ShareDistance(Vector3 offset)
    {
        double x = offset.X, y = offset.Y, z = offset.Z;
        float fSquare = (float)(y * y + x * x + z * z);
        return (float)Math.Sqrt(fSquare);
    }

    /// <summary>
    /// CParty::IsInShareRange (sub_5BDB30): the character is within 1000 of the place (an
    /// unordered comparison is out of range); false without a character.
    /// </summary>
    public static bool IsInShareRange(NavPlace place, CharacterObject? chr)
    {
        if (chr == null)
            return false;
        // GetOffset(out, to = the place, from = the character, the character's region, the place's).
        Vector3 offset = RegionId.Offset(chr.Place.Position, chr.Place.Region, place.Position, place.Region);
        return ShareDistance(offset) <= ShareRange;
    }

    /// <summary>
    /// CParty::AddMemberShares (sub_5BBAE0; AddMember, the rejoin): for a party that shares both,
    /// every accepted quest of the player (+0x21F0) gets a share of its kind (slot 423) holding the
    /// player's JID, or the JID joins the quest's share once.
    /// </summary>
    public void AddMemberShares(Game game, PlayerCharacter? pc)
    {
        if (pc == null || !SharesAll)
            return;
        foreach (uint dwQuestID in pc.Quests.AcceptedQuestIDs)
        {
            if (!_shares.TryGetValue(dwQuestID, out PartyShare? share))
            {
                share = new PartyShare { Kind = pc.GetQuestShareKind(game, dwQuestID) };
                share.MemberJIDs.Add(pc.JID);
                _shares.Add(dwQuestID, share);
            }
            else if (!share.MemberJIDs.Contains(pc.JID))
            {
                share.MemberJIDs.Add(pc.JID);
            }
        }
    }

    /// <summary>
    /// CParty::OnMemberQuestAccepted (sub_5BBD80; the quest manager): for a party that shares both,
    /// a new share of the quest (of <paramref name="byKind"/>) holding the player's JID, or the
    /// JID joins the share once. False for no player or another party type.
    /// </summary>
    public bool OnMemberQuestAccepted(PlayerCharacter? pc, uint dwQuestID, byte byKind)
    {
        if (pc == null || !SharesAll)
            return false;
        if (!_shares.TryGetValue(dwQuestID, out PartyShare? share))
        {
            share = new PartyShare { Kind = byKind };
            share.MemberJIDs.Add(pc.JID);
            _shares.Add(dwQuestID, share);
            return true;
        }
        if (!share.MemberJIDs.Contains(pc.JID))
            share.MemberJIDs.Add(pc.JID);
        return true;
    }

    /// <summary>
    /// CParty::OnMemberQuestRemoved (sub_5BC090): the player's JID leaves the share of the quest;
    /// an emptied share leaves the map. True when the JID was in it.
    /// </summary>
    public bool OnMemberQuestRemoved(PlayerCharacter? pc, uint dwQuestID)
    {
        if (pc == null || !SharesAll || !_shares.TryGetValue(dwQuestID, out PartyShare? share))
            return false;
        if (!share.MemberJIDs.Remove(pc.JID))
            return false;
        if (share.MemberJIDs.Count == 0)
            _shares.Remove(dwQuestID);
        return true;
    }

    /// <summary>
    /// CParty::RemoveMemberFromShares (sub_5BBF60; CPartyManager::RemoveMember): the JID leaves
    /// every share; the shares it empties leave the map. False for JID 0 or another party type.
    /// </summary>
    public bool RemoveMemberFromShares(uint dwJID)
    {
        if (dwJID == 0 || !SharesAll)
            return false;
        List<uint>? emptied = null;
        foreach ((uint dwQuestID, PartyShare share) in _shares)
        {
            if (share.MemberJIDs.Remove(dwJID) && share.MemberJIDs.Count == 0)
                (emptied ??= []).Add(dwQuestID);
        }
        if (emptied != null)
        {
            foreach (uint dwQuestID in emptied)
                _shares.Remove(dwQuestID);
        }
        return true;
    }

    /// <summary>CParty::SetShareNext (sub_5BB970; CGObjPC::vf424): the share of the quest gets the next member and the value; false without it.</summary>
    public bool SetShareNext(uint dwQuestID, byte byNext, uint dwValue)
    {
        if (!_shares.TryGetValue(dwQuestID, out PartyShare? share))
            return false;
        share.Next = byNext;
        share.Value = dwValue;
        return true;
    }

    /// <summary>CParty::FillShare (sub_5BB9E0; CGObjPC::vf425): a copy of the share of the quest; null without it (a share without JIDs asserts).</summary>
    public PartyShare? FillShare(uint dwQuestID)
    {
        if (!_shares.TryGetValue(dwQuestID, out PartyShare? share))
            return null;
        if (share.MemberJIDs.Count == 0)
        {
            Diagnostics.AssertFail("CParty::FillShare: no members");
            return null;
        }
        PartyShare copy = new() { Kind = share.Kind, Next = share.Next, Value = share.Value };
        copy.MemberJIDs.AddRange(share.MemberJIDs);
        return copy;
    }

    /// <summary>The shares are cleared (CPartyManager::DismissParty).</summary>
    internal void ClearShares() => _shares.Clear();

    /// <summary>
    /// CParty::ShareGold (sub_5BC7F0; CGObjPC::AddGold): a party that shares the items (else an
    /// assert and false) splits a positive amount over the player and every member in the
    /// player's world within 1000 of <paramref name="place"/> (reason 23); the player also gets
    /// the rest. False when no member takes part.
    /// </summary>
    public bool ShareGold(PlayerCharacter pc, uint dwAmount, NavPlace place)
    {
        if ((Type & TypeShareItems) == 0)
        {
            Diagnostics.AssertFail("CParty::ShareGold: the party does not share the items");
            return false;
        }
        if ((int)dwAmount <= 0 || _members.Count == 0)
            return true;
        List<PlayerCharacter> takers = [];
        foreach (PartyMember member in _members)
        {
            if (game.FindPlayerByJID(member.JID) is not { } other)
                continue;
            bool bTake = pc.JID == member.JID
                || (PlayerParty.WorldKey(pc) == PlayerParty.WorldKey(other) && IsInShareRange(place, other));
            if (bTake)
                takers.Add(other);
        }
        int nCount = takers.Count;
        if (nCount == 0)
            return false;
        long nShare = dwAmount / (uint)nCount;
        long nRest = dwAmount % (uint)nCount;
        if (nShare > 0)
        {
            foreach (PlayerCharacter taker in takers)
                taker.OffsetGold(game.Services.Log, taker == pc ? nShare + nRest : nShare, GoldReasonPartyShare, 1, 1);
        }
        else
        {
            if (dwAmount >= nCount)
                Diagnostics.AssertFail("CParty::ShareGold: no share of an amount above the count");
            pc.OffsetGold(game.Services.Log, nRest, GoldReasonPartyShare, 1, 1);
        }
        return true;
    }

    /// <summary>
    /// CParty::ShareKillExp (sub_5BCA60; CGObjNPC::DistributeExp): the experience of the kill for
    /// the living members in the world of the centre (the killer, the NPC without one) within 1000
    /// of it. The country bonus: with members of another country than 0, 1 + 0.2 a further one of
    /// them + 0.1 a member of country 0; with only country 0, 1 + 0.1 a further member. A party
    /// support monster scales by the reached rate of its level and the average level. A member
    /// with more than 70 % of the level sum in a share of 3 or more with a top level of 21 or more
    /// gets half the bonus. Each member's rate is its part of the level sum. Returns the members
    /// that took part (<paramref name="wCount"/>); false (asserted) for a party that does not
    /// share the experience.
    /// </summary>
    public bool ShareKillExp(CharacterObject? killer, NpcObject npc, uint dwDamage, out ushort wCount)
    {
        wCount = 0;
        if ((Type & TypeShareExp) == 0)
        {
            Diagnostics.AssertFail("CParty::ShareKillExp: the party does not share the experience");
            return false;
        }
        CharacterObject center = killer ?? npc;
        uint dwCenterWorld = PlayerParty.WorldKey(center);
        List<PlayerCharacter> takers = [];
        int nLevelSum = 0, nCountry0 = 0, nOtherCountry = 0, nMaxLevel = 0;
        foreach (PartyMember member in _members)
        {
            if (game.FindPlayerByJID(member.JID) is not { LifeState: 1 } other)
                continue;
            if (dwCenterWorld != PlayerParty.WorldKey(other))
                continue;
            Vector3 offset = RegionId.OffsetXZ(center.Place.Position, center.Place.Region, other.Place.Position, other.Place.Region);
            if (ShareDistance(offset) > ShareRange)
                continue;
            if (other.Level > nMaxLevel)
                nMaxLevel = other.Level;
            if (other.Ref?.Country is not null and not 0)
                ++nOtherCountry;
            else
                ++nCountry0;
            nLevelSum += other.Level;
            takers.Add(other);
        }
        wCount = (ushort)takers.Count;

        float fBonus = 1.0f;
        if (nOtherCountry > 0)
        {
            float fCountry0 = (float)(nCountry0 * (double)0.1f);
            fBonus = (float)(1.0 + (nOtherCountry - 1) * (double)0.2f + fCountry0);
        }
        else if (nCountry0 > 0 && nCountry0 == takers.Count)
        {
            fBonus = (float)(1.0 + (nCountry0 - 1) * (double)0.1f);
        }

        float fRate = 1.0f;
        if (npc is MonsterObject { IsPartyMonster: true } && takers.Count > 0)
            fRate = Formulae.GetReachedRate(npc.Level, nLevelSum / takers.Count);

        foreach (PlayerCharacter taker in takers)
        {
            float fShareBonus = fBonus;
            float fLevelRate = (float)(taker.Level / (double)nLevelSum);
            if (fLevelRate > 0.7 && takers.Count >= 3 && nMaxLevel >= 21)
                fShareBonus = (float)((fBonus - 1.0) * 0.5 + 1.0);
            float fExp = (float)(fLevelRate * (double)fShareBonus * fRate);
            taker.GainKillExp(game, npc, dwDamage, fExp, 3);
        }
        return true;
    }

    /// <summary>
    /// CParty::NotifyPickedItem (sub_5BDC80; the pick up): for a party that shares the items and an
    /// update with both players, the RefObjID, the TypeID and the value: 0x3068 {picker JID,
    /// RefObjID, the value} to the other members online here. The value goes as a DWORD (3-3-5
    /// except TypeID4 1), a WORD (other 3-3 items) or the BYTE 1.
    /// </summary>
    public void NotifyPickedItem(StorageUpdate update)
    {
        if ((Type & TypeShareItems) == 0 || update.PC is not { } picker || update.PC2 == null
            || update.Params[1] == 0 || update.Params[2] == 0 || update.Params[3] == 0)
            return;
        ushort wTypeID = unchecked((ushort)update.Params[2]);
        Msg msg = new(PartyOpcodes.PickedItem);
        msg.WriteUInt32(picker.JID).WriteUInt32(update.Params[1]);
        if (RefTypeID.Is(wTypeID, 0, 3, 3, 5) && wTypeID >> 11 != 1)
            msg.WriteUInt32(update.Params[3]);
        else if (RefTypeID.Is(wTypeID, 0, 3, 3))
            msg.WriteUInt16(unchecked((ushort)update.Params[3]));
        else
            msg.WriteByte(1);
        BroadcastToLocalMembers(msg, picker.JID);
    }
}
