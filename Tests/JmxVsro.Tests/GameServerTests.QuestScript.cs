using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Content;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// Phase 8 wave 1, area qscript: CNormalEvent and CSummonScrollEvent bodies, CGetHaveQuestID,
// QEVENT_GUIDE and the player quest slots added for them.
internal static partial class GameServerTests
{
    public static void QuestScriptEvents()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter player, _, List<OverlapJobLocal> jobs, _) = QuestPlayer();

        // CNormalEvent: the cumulative ratios, the reward choice of event 60, the selection reset.
        PlainEvent evt = new(10050);
        evt.RatioCount = 3;
        evt.Ratios[0] = 10f;
        evt.Ratios[1] = 20f;
        evt.Ratios[2] = 70f;
        evt.BuildCumulativeRatios();
        Check(evt.CumulativeRatios[0] == 10f && evt.CumulativeRatios[1] == 30f && evt.CumulativeRatios[2] == 100f, "the event's cumulative ratios");
        evt.Reward.Type = 1;
        evt.Reward.Items.Add(PotionRefID, new EventRewardItem { RefItemID = PotionRefID, Count = 1, Ratio = 100f });
        Check(evt.RaiseEvent(game, null, 60, 4242, player) == 0, "event 60 of an item the reward does not have: 0");
        Check(evt.RaiseEvent(game, null, 60, PotionRefID, player) == 1 && evt.Reward.Items[PotionRefID].Selected == 1, "event 60 selects the reward item of type 1");
        Check(evt.ClearRewardSelection(game) == 1 && evt.Reward.Items[PotionRefID].Selected == 0, "the selection is cleared");
        evt.Reward.Type = 2;
        Check(evt.PickRandomReward(game) == 1 && evt.Reward.Items[PotionRefID].Selected == 1, "a random reward of ratio 100 is always picked");
        evt.Reward.Type = 3;
        Check(evt.HasRewardSlots(game, player) == 0, "reward type 3 never has room");
        Check(evt.TakeItems(game, player, "ITEM_ETC_HP_POTION_01", 0) == 1, "taking no items succeeds");

        // The pay item check.
        evt.PayItemCount = 1;
        evt.PayItems[0] = "ITEM_NOWHERE";
        Check(evt.CheckPayItems(game) == 0 && diag.Logs.Any(l => l.Contains("false codename[ ITEM] in Quest : QEV_PROBE[10050] -> ITEM_NOWHERE")),
              "an unknown pay item is logged");
        evt.PayItems[0] = "ITEM_ETC_HP_POTION_01";
        Check(evt.CheckPayItems(game) == 1, "a known pay item passes");

        // CSummonScrollEvent: the monster registration, events 4 / 6 by the ID.
        ProbeSummonEvent summon = new();
        Check(summon.RegisterAtMob(game, "CHAR_CH_MAN_ADVENTURER") == 1 && game.Quests.Lookups.RefObjEventIDs[1907].SequenceEqual([0u]),
              "the summon event registered at the monster's reference object");
        Check(summon.RegisterAtMob(game, "MOB_NOWHERE") == 0 && diag.Asserts.Any(a => a.Contains("MOB_NOWHERE")), "an unknown monster is asserted");
        summon.PayItemCount = 2;
        summon.Ratios[0] = 40f;
        summon.Ratios[1] = 60f;
        summon.BuildCumulativeRatios();
        Check(summon.CumulativeRatios[1] == 100f, "the summon event's cumulative ratios");
        Check(summon.OnEvent04(game, null, 4, 0, player) == 0, "event 4 of another ID answers the ID");

        // CGetHaveQuestID over the lookups.
        GetHaveQuestID handler = new(game.Quests);
        new ProbeBasicQuest("QNO_PROBE", 1001).Init().RegisterAtItem(game, "ITEM_ETC_HP_POTION_01");
        Check(handler.CheckEvent3(1001, 21, "ITEM_ETC_HP_POTION_01") == 1 && handler.CheckEvent3(1002, 21, "ITEM_ETC_HP_POTION_01") == 0
              && handler.CheckEvent3(1001, 21, "ITEM_NOWHERE") == 0, "the item quest IDs of event 21 (a code name)");
        game.Quests.Lookups.ReputationQuests.Add(1001);
        game.Quests.Lookups.KillPlayerQuests.Add(1002);
        List<uint> ids = [];
        Check(handler.CheckQuest5(1001) == 1 && handler.CheckQuest5(1002) == 0 && handler.GetKind53EventIDs(ids) && ids.SequenceEqual([1002u]),
              "the reputation and kill-player sets");

        // QEVENT_GUIDE looks its ID up.
        QuestEventGuide guide = new();
        Check(guide.Initialize(game) == 1 && guide.ID == EventGuideQuestID && guide.RaiseEvent(game, null, 1, 0, null) == 0, "QEVENT_GUIDE's ID");

        // The Hwan level of a reward: the record.
        int nJobs = jobs.Count;
        byte byLevel = (byte)(player.Record.HwanLevel + 1);
        Check(player.UpdateHwanLevel(game, byLevel), "UpdateHwanLevel answers TRUE");
        Check(player.Record.HwanLevel == byLevel, "the Hwan level is stored");
        // The test record has no table (BuildUpdate gives no statement): nothing is posted.
        Check(jobs.Count == nJobs, "no statement without the record's table");
    }

    // An event with the base slots of CNormalEvent.
    private sealed class PlainEvent : NormalEvent
    {
        public PlainEvent(uint dwID) : base("QEV_PROBE")
        {
            ID = dwID;
        }

        public override int SetupConfig(Game game) => 1;
    }
}
