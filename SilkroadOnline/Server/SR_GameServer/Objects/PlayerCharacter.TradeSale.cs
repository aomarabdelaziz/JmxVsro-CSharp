using JmxVsro.GameServer.TradeJobs;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects;

// The trade parts of a sale to a town NPC (GPackageItem.cpp: the specialty branch of CGShop::SellItem
// sub_6194E0, Shop_IsCartTooFar, Shop_HasSpecialTradeQuest).
public sealed partial class PlayerCharacter
{
    /// <summary>The gold reason of a specialty sold without a party (CGShop::SellItem: 0x14).</summary>
    public const int GoldReasonSpecialtySale = 0x14;
    /// <summary>The char log of the weekly trijob reward of a trader's sale (0x61).</summary>
    public const byte LogOpTrijobReward = 0x61;

    /// <summary>
    /// The specialty branch of CGShop::SellItem (GPackageItem.cpp:1325, a specialty with a profit):
    /// in a party the party shares the profit and the trade experience
    /// (<see cref="Social.Parties.Party.ShareTradeProfit"/> with the price, then
    /// <see cref="Social.Parties.Party.ShareTradeExp"/> of the grown profit); otherwise the price is
    /// gold (reason 0x14) and the trade experience is CalcValueByKind of the profit. Then the weekly
    /// reward, a tenth of the price (0xFFFFFFFF asserts): a trader's contribution grows by it (the
    /// trijob part saved, 0x400, the char log 0x61 {reward, 0}), and an AQ_Trijob TRIJOB_ADD_REWARD
    /// of it goes to the second overlap task ("Failed To Update Weekly Trijob Reward!!" when it
    /// cannot be made, "Failed To Post AsycQuery for Update Weekly Trijob Reward!!" when it is not
    /// posted).
    /// </summary>
    public void OnSpecialtySold(Game game, long nPrice, long nProfit)
    {
        if (Party is { } party)
        {
            party.ShareTradeProfit(ref nProfit, this, nPrice);
            party.ShareTradeExp(this, nProfit);
        }
        else
        {
            OffsetGold(game.Services.Log, nPrice, GoldReasonSpecialtySale, 1, 0);
            OffsetTrijobExp(game, game.Formulae.CalcValueByKind(this, nProfit));
        }
        long nReward = (long)(nPrice * 0.1);
        if (unchecked((uint)nReward) == 0xFFFFFFFF)
            Diagnostics.AssertFail("CGShop::SellItem: the weekly reward");
        uint dwReward = unchecked((uint)nReward);
        if (TrijobJobType == 1)
        {
            AddTrijobContribution(unchecked((int)dwReward));
            game.BackupPlayer(this, 0x400);
            game.Services.Log.LogChar(null, this, LogOpTrijobReward, dwReward, 0);
        }
        TrijobJob job = new(game);
        if (!job.Init(this, TrijobJobKind.AddReward, new TrijobJobData(dwReward, string.Empty)))
        {
            job.ReturnToPool();
            Diagnostics.Log(LogFlags.Warning, "Failed To Update Weekly Trijob Reward!!");
        }
        else if (!game.PostTrijobJob(job, 1))
        {
            Diagnostics.Log(LogFlags.Warning, "Failed To Post AsycQuery for Update Weekly Trijob Reward!!");
        }
    }

    /// <summary>
    /// Shop_IsCartTooFar (GPackageItem.cpp:489): the player's cart is more than 1000 away.
    /// </summary>
    /// <remarks>The original reads the cart without a test; without one the port asserts and answers true (too far).</remarks>
    public bool IsCartTooFar()
    {
        if (CosMgr.Cart is not { } cart)
        {
            Diagnostics.AssertFail("Shop_IsCartTooFar: no cart");
            return true;
        }
        System.Numerics.Vector3 offset = RegionId.Offset(Place.Position, Place.Region, cart.Place.Position, cart.Place.Region);
        return offset.Length() > 1000.0;
    }

    /// <summary>
    /// Shop_HasSpecialTradeQuest (GPackageItem.cpp:499): false when the NPC has a special trade quest
    /// (<see cref="Npc.NpcNpcObject.GetSpecialTradeQuestName"/>) the player has not achieved
    /// (GetAchievementCountByName 0).
    /// </summary>
    public bool HasSpecialTradeQuest(Game game, Npc.NpcNpcObject npc)
    {
        string quest = npc.GetSpecialTradeQuestName();
        if (quest.Length == 0)
            return true;
        return GetAchievementCountByName(game, quest) != 0;
    }
}
