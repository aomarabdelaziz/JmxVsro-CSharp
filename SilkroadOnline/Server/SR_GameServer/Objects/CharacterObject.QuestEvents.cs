using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects;

// The quest events of a kill or a pick up (GObjChar.cpp:1686 .. 1870: CGObjChar::RaisePartyEvent,
// SharePartyEvent (slot 325), DistributePartyEvent (slot 326), IsInShareRange, NextShareIndex).
public abstract partial class CharacterObject
{
    // The event IDs above this are not shared (SharePartyEvent).
    private const uint MaxSharedEventID = 10000;
    // CGObjChar::IsInShareRange: the members of a share are within this of the target.
    private const double EventShareRange = 1000.0;

    /// <summary>
    /// CGObjChar::RaisePartyEvent (GObjChar.cpp:1686): the quest event of a kill (4 / 53) or a pick
    /// up (6). A target in a party that shares the experience and the items shares the event
    /// (<see cref="SharePartyEvent"/>); else kind 4 / 53 goes to the target (RaiseEvent2 with this
    /// character), kind 6 to this character (with the target).
    /// </summary>
    public void RaisePartyEvent(Game game, CharacterObject target, byte byKind)
    {
        if (target is PlayerCharacter { Party: { } party } pcTarget
            && (party.Type & Party.TypeShareExp) != 0 && (party.Type & Party.TypeShareItems) != 0)
        {
            SharePartyEvent(game, pcTarget, byKind);
        }
        else if (byKind == 4 || byKind == 53)
        {
            target.RaiseEvent2(byKind, 0, this);
        }
        else if (byKind == 6)
        {
            RaiseEvent2(6, 0, target);
        }
    }

    /// <summary>
    /// CGObjChar::SharePartyEvent (slot 325, GObjChar.cpp:1708): the share of an event between the
    /// members of the target's shared party. Kind 53: each kind-53 event ID up to 10000 with a
    /// party share (the target's slot 425) is handed out. Otherwise the global event IDs (above
    /// 10000 to every member in range, else by the party share) and then this object's event IDs
    /// (above 10000 to the target alone: kind 4 with this object, kind 6 with the target; else by
    /// the party share).
    /// </summary>
    private void SharePartyEvent(Game game, PlayerCharacter target, byte byKind)
    {
        Quests.Engine.QuestManager quests = game.Quests;
        if (byKind == 53)
        {
            List<uint> kind53 = [];
            if (quests.GetKind53EventIDs(kind53))
            {
                foreach (uint dwID in kind53)
                {
                    if (dwID <= MaxSharedEventID && target.FillQuestShare(dwID) is { } share53)
                        DistributePartyEvent(game, share53, target, 53, dwID);
                }
            }
            return;
        }

        IReadOnlyList<uint> globalIDs = quests.GlobalEventIDs;
        for (int i = 0; i < globalIDs.Count; ++i)
        {
            uint dwID = globalIDs[i];
            if (dwID > MaxSharedEventID)
                DistributePartyEvent(game, null, target, byKind, dwID);
            else if (target.FillQuestShare(dwID) is { } share)
                DistributePartyEvent(game, share, target, byKind, dwID);
        }

        List<uint> objIDs = [];
        if (!quests.GetObjEventIDs(this, objIDs))
            return;
        foreach (uint dwID in objIDs)
        {
            if (dwID > MaxSharedEventID)
            {
                // Not shared: the target alone (another kind than 4 / 6 is dropped).
                if (byKind == 4)
                    target.RaiseEvent2(4, dwID, this);
                else if (byKind == 6)
                    RaiseEvent2(6, dwID, target);
            }
            else if (target.FillQuestShare(dwID) is { } share)
            {
                DistributePartyEvent(game, share, target, byKind, dwID);
            }
        }
    }

    /// <summary>
    /// CGObjChar::DistributePartyEvent (slot 326, GObjChar.cpp:1763): hands the event out. Without
    /// a share every member of the target's party in range gets it. A share of kind 0 goes in turn
    /// from its next member: a kill (4 / 53) to the first member in range whose result (slot 129)
    /// is 1, the turn passing on over the others (out of range, missing or result 2); a pick up (6)
    /// to the member in turn, the turn passing on with a result of 1 or 2; the member saves the
    /// turn (slot 424). Kinds 1 / 4 / 5: every member of the share in range. Kinds 2 / 3: the
    /// target alone. Another kind asserts.
    /// </summary>
    private void DistributePartyEvent(Game game, PartyShare? share, PlayerCharacter target, byte byKind, uint dwEventID)
    {
        if (share == null)
        {
            if (target.Party is not { } party)
            {
                Diagnostics.AssertFail("CGObjChar::DistributePartyEvent: no party");
                return;
            }
            foreach (PartyMember entry in party.Members)
            {
                if (game.FindPlayerByJID(entry.JID) is not { } member || !IsInShareRange(target, member))
                    continue;
                RaiseShareEvent(member, byKind, dwEventID);
            }
            return;
        }

        switch (share.Kind)
        {
            case 0:
            {
                byte byCount = unchecked((byte)share.MemberJIDs.Count);
                if (byCount <= share.Next)
                    share.Next = 0;
                if (byKind == 4 || byKind == 53)
                {
                    for (int i = 0; i < byCount; ++i)
                    {
                        if (game.FindPlayerByJID(share.MemberJIDs[share.Next]) is not { } member)
                        {
                            share.Next = NextShareIndex(share.Next, byCount);
                            continue;
                        }
                        if (IsInShareRange(target, member))
                        {
                            member.RaiseEvent2(byKind, dwEventID, this);
                            byte byResult = member.GetEventResultInfo(dwEventID, byKind);
                            if (byResult == 1)
                            {
                                // Taken: the next member gets the next turn.
                                share.Next = NextShareIndex(share.Next, byCount);
                                member.SetQuestShareNext(dwEventID, share.Next, share.Value);
                                return;
                            }
                            if (byResult != 2)
                                continue;
                        }
                        // Out of range (or result 2): the turn passes on.
                        share.Next = NextShareIndex(share.Next, byCount);
                        member.SetQuestShareNext(dwEventID, share.Next, share.Value);
                    }
                }
                else if (byKind == 6)
                {
                    if (game.FindPlayerByJID(share.MemberJIDs[share.Next]) is { } member)
                    {
                        RaiseEvent2(6, dwEventID, member);
                        byte byResult = member.GetEventResultInfo(dwEventID, 6);
                        if (byResult == 1 || byResult == 2)
                            share.Next = NextShareIndex(share.Next, unchecked((byte)share.MemberJIDs.Count));
                        member.SetQuestShareNext(dwEventID, share.Next, share.Value);
                    }
                }
                break;
            }
            case 1:
            case 4:
            case 5:
                foreach (uint dwJID in share.MemberJIDs)
                {
                    if (game.FindPlayerByJID(dwJID) is not { } member || !IsInShareRange(target, member))
                        continue;
                    RaiseShareEvent(member, byKind, dwEventID);
                }
                break;
            case 2:
            case 3:
                RaiseShareEvent(target, byKind, dwEventID);
                break;
            default:
                Diagnostics.AssertFail("CGObjChar::DistributePartyEvent: share kind " + share.Kind);
                break;
        }
    }

    // The event of one receiver: a kill (4 / 53) goes to it with this object, a pick up (6) to this
    // object with it.
    private void RaiseShareEvent(CharacterObject receiver, byte byKind, uint dwEventID)
    {
        if (byKind == 4 || byKind == 53)
            receiver.RaiseEvent2(byKind, dwEventID, this);
        else if (byKind == 6)
            RaiseEvent2(6, dwEventID, receiver);
    }

    /// <summary>
    /// CGObjChar::IsInShareRange (GObjChar.cpp:741): both in the same world and layer, and the XZ
    /// offset (the y kept, from the first object's region) within 1000.
    /// </summary>
    internal static bool IsInShareRange(GameObject first, GameObject second)
    {
        if (PlayerParty.WorldKey(first) != PlayerParty.WorldKey(second))
            return false;
        System.Numerics.Vector3 offset = RegionId.OffsetXZ(first.Place.Position, first.Place.Region,
                                                           second.Place.Position, second.Place.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        return Math.Sqrt(fSquare) <= EventShareRange;
    }

    /// <summary>CGObjChar::NextShareIndex (slot 328, GObjChar.cpp:764): the next index, 0 after the last.</summary>
    internal static byte NextShareIndex(byte byIndex, byte byCount)
    {
        byte byNext = unchecked((byte)(byIndex + 1));
        return byNext == byCount ? (byte)0 : byNext;
    }
}

public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC::vf424 (0x4ED120, GObjPC.cpp:10161): the party share of the event gets the next member
    /// and the value (CParty::SetShareNext); without a party "SetAddCountByPublicQuest (%d, %d, %d)"
    /// is logged.
    /// </summary>
    public void SetQuestShareNext(uint dwEventID, byte byNext, uint dwValue)
    {
        if (Party is { } party)
        {
            party.SetShareNext(dwEventID, byNext, dwValue);
            return;
        }
        Diagnostics.Log(0x2000001, $"SetAddCountByPublicQuest ({unchecked((int)dwEventID)}, {byNext}, {unchecked((int)dwValue)})");
    }

    /// <summary>
    /// CGObjPC::vf425 (0x4ED160, GObjPC.cpp:10172): a copy of the party share of the event
    /// (CParty::FillShare); null without one. Without a party it asserts.
    /// </summary>
    public PartyShare? FillQuestShare(uint dwEventID)
    {
        if (Party is not { } party)
        {
            Diagnostics.AssertFail("CGObjPC::vf425: no party");
            return null;
        }
        return party.FillShare(dwEventID);
    }
}
