using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Social.Parties;

// The trijob experience of a party (Party.cpp:1314).
public sealed partial class Party
{
    /// <summary>JOB_HUNTER: the job state of a hunter.</summary>
    private const byte JobHunter = 2;

    /// <summary>
    /// CParty::ShareTrijobExp (Party.cpp:1314): the trijob experience of a kill by
    /// <paramref name="pc"/> (a job state of 4 asserts: false). The living members in the world of
    /// <paramref name="target"/> within 1000 of it take part (a hunter's kill only the hunters); each
    /// gets its CalcLevelValueRate against the target times its part of the level sum and the party
    /// rate (1 + 0.05 per further member).
    /// </summary>
    public bool ShareTrijobExp(PlayerCharacter pc, CharacterObject target)
    {
        byte byJob = pc.GetJobState();
        if (byJob == 4)
        {
            Diagnostics.AssertFail("CParty::ShareTrijobExp: no job state");
            return false;
        }

        List<PlayerCharacter> members = [];
        int nLevelSum = 0;
        uint dwTargetWorld = PlayerParty.WorldKey(target);
        foreach (PartyMember member in _members)
        {
            if (game.FindPlayerByJID(member.JID) is not { LifeState: 1 } other)
                continue;
            if (PlayerParty.WorldKey(other) != dwTargetWorld)
                continue;
            Vector3 offset = RegionId.OffsetXZ(target.Place.Position, target.Place.Region, other.Place.Position, other.Place.Region);
            if (ShareDistance(offset) > ShareRange)
                continue;
            if (byJob != JobHunter || other.GetJobState() == JobHunter)
            {
                nLevelSum += other.Level;
                members.Add(other);
            }
        }

        float fRate = (float)((uint)(members.Count - 1) * (double)0.05f + 1.0);
        foreach (PlayerCharacter member in members)
        {
            float fShare = (float)(member.Level / (double)nLevelSum);
            int nExp = game.Formulae.CalcLevelValueRate(member, target);
            member.OffsetTrijobExp(game, (int)(nExp * (fShare * (double)fRate)));
        }
        return true;
    }
}
