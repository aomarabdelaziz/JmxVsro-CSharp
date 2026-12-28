using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Parties;

// The Hwan points of a party kill (Party.cpp: CParty::GiveHwanPoints sub_5BCF30).
public sealed partial class Party
{
    /// <summary>
    /// CParty::GiveHwanPoints (sub_5BCF30): a party that shares the experience (eight members;
    /// asserted otherwise) gives the points to every living member in the target's world.
    /// </summary>
    public void GiveHwanPoints(CharacterObject target, uint dwCount)
    {
        if ((Type & TypeShareExp) == 0)
        {
            Diagnostics.AssertFail("CParty::GiveHwanPoints: not eight members");
            return;
        }
        uint dwTargetWorld = PlayerParty.WorldKey(target);
        foreach (PartyMember member in _members.ToArray())
        {
            if (game.FindPlayerByJID(member.JID) is not { } pc || pc.LifeState != 1)
                continue;
            if (PlayerParty.WorldKey(pc) == dwTargetWorld)
                pc.AddHwanCount(unchecked((int)dwCount), unchecked((int)target.GameID));
        }
    }
}
