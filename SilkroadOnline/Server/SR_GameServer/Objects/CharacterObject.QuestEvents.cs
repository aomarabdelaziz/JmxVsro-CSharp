using JmxVsro.GameServer.Social.Parties;

namespace JmxVsro.GameServer.Objects;

// The quest events of a kill (GObjChar.cpp: CGObjChar::RaisePartyEvent).
public abstract partial class CharacterObject
{
    private static int s_nSharePartyEventNoted;

    /// <summary>
    /// CGObjChar::RaisePartyEvent (GObjChar.cpp): the quest event of a kill. A target in a party
    /// that shares the experience and the items shares the event (SharePartyEvent); else kind 4 / 53
    /// goes to the target (RaiseEvent2 with this character), kind 6 to this character (with the
    /// target).
    /// </summary>
    /// <remarks>
    /// Not ported yet: SharePartyEvent / DistributePartyEvent (the party share of the quest events,
    /// CGObjPC slots 424 / 425 and GetEventResultInfo have no C# equivalent yet); a shared party's
    /// kill raises nothing here (noted once).
    /// </remarks>
    public void RaisePartyEvent(Game game, CharacterObject target, byte byKind)
    {
        if (target is PlayerCharacter { Party: { } party }
            && (party.Type & Party.TypeShareExp) != 0 && (party.Type & Party.TypeShareItems) != 0)
        {
            NoteOnce(ref s_nSharePartyEventNoted, "the party share of the quest events (CGObjChar::SharePartyEvent)");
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
}
