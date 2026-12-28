using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Social.Parties;

// The trade profit and the trade experience of a sale of specialty goods by a party member
// (Party.cpp CollectJobMembersInRange 0x5BCFF0, ShareTradeProfit 0x5BD180, ShareTradeExp 0x5BD510).
public sealed partial class Party
{
    /// <summary>GOLD_REASON_TRADE_PROFIT (Party.cpp): the gold of a trade profit.</summary>
    public const int GoldReasonTradeProfit = 20;
    /// <summary>GOLD_REASON_HUNTER_PROFIT (Party.cpp): the hunters' part of a trade profit.</summary>
    public const int GoldReasonHunterProfit = 21;

    /// <summary>
    /// CParty::CollectJobMembersInRange (sub_5BCFF0): the living members in the world of
    /// <paramref name="pc"/> within 1000 of it (X / Z) whose job state is <paramref name="byJob"/>,
    /// in the order of the member list.
    /// </summary>
    private void CollectJobMembersInRange(byte byJob, PlayerCharacter pc, List<PlayerCharacter> members)
    {
        uint dwWorld = PlayerParty.WorldKey(pc);
        foreach (PartyMember member in _members)
        {
            if (game.FindPlayerByJID(member.JID) is not { LifeState: 1 } other)
                continue;
            if (PlayerParty.WorldKey(other) != dwWorld)
                continue;
            Vector3 offset = RegionId.OffsetXZ(pc.Place.Position, pc.Place.Region, other.Place.Position, other.Place.Region);
            if (!(ShareDistance(offset) > ShareRange) && other.GetJobState() == byJob)
                members.Add(other);
        }
    }

    /// <summary>
    /// CParty::ShareTradeProfit (sub_5BD180): a trader's sale: the profit grows by 0.05 per further
    /// trader in range; the seller gets 4 / (hunters + 4) of it, less the old profit, plus the
    /// price (reason 20), and <paramref name="nProfit"/> becomes the grown profit; each hunter in
    /// range gets the hunters' part (hunters / (hunters + 4)) times 1.05 shared (reason 21). A
    /// thief's sale: each thief in range gets the price times its rate, shared (reason 20). False
    /// for another job.
    /// </summary>
    public bool ShareTradeProfit(ref long nProfit, PlayerCharacter pc, long nAmount)
    {
        byte byJob = pc.GetJobState();
        if (byJob == JobTrader)
        {
            List<PlayerCharacter> traders = [];
            CollectJobMembersInRange(JobTrader, pc, traders);
            float fTraderRate = (float)((uint)(traders.Count - 1) * (double)0.05f + 1.0);
            long nGrown = (long)(nProfit * (double)fTraderRate);

            List<PlayerCharacter> hunters = [];
            CollectJobMembersInRange(JobHunter, pc, hunters);
            float fProfit = nGrown;
            long nTrader = (long)(4.0 / (uint)(hunters.Count + 4) * fProfit);
            pc.OffsetGold(game.Services.Log, nTrader - nProfit + nAmount, GoldReasonTradeProfit, 1, 0);
            nProfit = nGrown;

            uint dwHunters = (uint)hunters.Count;
            if (dwHunters != 0)
            {
                float fPart = (float)((double)dwHunters / (dwHunters + 4));
                long nHunter = (long)((double)fProfit * fPart * (double)1.05f / dwHunters);
                foreach (PlayerCharacter hunter in hunters)
                    hunter.OffsetGold(game.Services.Log, nHunter, GoldReasonHunterProfit, 1, 0);
            }
            return true;
        }
        if (byJob == JobThief)
        {
            List<PlayerCharacter> thieves = [];
            CollectJobMembersInRange(JobThief, pc, thieves);
            float fRate = (float)((uint)(thieves.Count - 1) * (double)0.05f + 1.0);
            long nShare = (long)((double)nAmount * fRate / (uint)thieves.Count);
            foreach (PlayerCharacter thief in thieves)
                thief.OffsetGold(game.Services.Log, nShare, GoldReasonTradeProfit, 1, 0);
            return true;
        }
        return false;
    }

    /// <summary>
    /// CParty::ShareTradeExp (sub_5BD510): a trader's sale gives the seller its CalcValueByKind of
    /// the profit and each hunter in range its own times (1 + 0.05 per further hunter) / (hunters
    /// + 4); a thief's sale gives each thief in range the seller's value times its rate, shared.
    /// False for another job.
    /// </summary>
    public bool ShareTradeExp(PlayerCharacter pc, long nValue)
    {
        byte byJob = pc.GetJobState();
        if (byJob == JobTrader)
        {
            List<PlayerCharacter> members = [];
            CollectJobMembersInRange(JobTrader, pc, members);
            pc.OffsetTrijobExp(game, game.Formulae.CalcValueByKind(pc, nValue));

            // The same list, emptied, collects the hunters.
            members.Clear();
            CollectJobMembersInRange(JobHunter, pc, members);
            uint dwCount = (uint)members.Count;
            float fRate = (float)((unchecked(dwCount - 1) * (double)0.05f + 1.0) / unchecked(dwCount + 4));
            foreach (PlayerCharacter hunter in members)
            {
                int nExp = game.Formulae.CalcValueByKind(hunter, nValue);
                hunter.OffsetTrijobExp(game, (int)(nExp * (double)fRate));
            }
            return true;
        }
        if (byJob == JobThief)
        {
            List<PlayerCharacter> thieves = [];
            CollectJobMembersInRange(JobThief, pc, thieves);
            float fRate = (float)((uint)(thieves.Count - 1) * (double)0.05f + 1.0);
            int nExp = game.Formulae.CalcValueByKind(pc, nValue);
            int nShare = (int)(nExp * (double)fRate / (uint)thieves.Count);
            foreach (PlayerCharacter thief in thieves)
                thief.OffsetTrijobExp(game, nShare);
            return true;
        }
        return false;
    }
}
