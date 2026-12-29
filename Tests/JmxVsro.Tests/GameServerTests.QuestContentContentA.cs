using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Events;
using JmxVsro.GameServer.Quests.Content.Khotan;
using JmxVsro.GameServer.Quests.Content.Special;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Content.Trade;
using JmxVsro.GameServer.Quests.Content.Tutorial;
using JmxVsro.GameServer.Quests.Content.Westchina;

namespace JmxVsro.Tests;

// Phase 8 wave 2, area ContentA: representative quest content classes per shape (QEV_*, QSP_*,
// QTUTORIAL2_*, QNO_CH_*, QNO_WC_*, QNO_KT_*, QNO_TRADE_*).
internal static partial class GameServerTests
{
    // The set-up blocks slot 17 makes.
    private static T ContentABlocks<T>(T quest) where T : BasicQuest
    {
        quest.Condition = new QuestCondition();
        quest.NpcList = new QuestNpcList();
        return quest;
    }

    public static void QuestContentContentA()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter pc, _, _, _) = QuestPlayer();

        // QEV_ALL_BASIC_n (template Q015) and the Chins boxes (QEVChinsBox)
        QEV_ALL_BASIC_1 basic1 = new();
        Check(basic1.Level == 5 && basic1.EventText == "SN_TALK_QEV_ALL_BASIC_1_03" && new QEV_ALL_BASIC_10().Level == 42,
              "all basic events: the level and the text");
        QEV_CHINS_COURAGE_BOX courage = new();
        Check(courage.SetupConfig(game) == 1 && courage.ID == 10141 && courage.GlobalEvent == 1 && courage.PayItemCount == 9
              && courage.PayItems[0] == "ITEM_ETC_HP_SPOTION_01" && courage.DropItems[0] == "ITEM_ETC_TREASUREBOX_KEY_COURAGE"
              && courage.NpcCodeNames[0] == "NPC_TQ_TREASUREBOX1" && courage.FirstNpcMenus[2] == "SN_TALK_QET_TQ_TREASUREBOX_05",
              "Chins box: the set-up");

        // a set-up without the blocks of slot 17 asserts and fails
        int nAsserts = diag.Asserts.Count;
        Check(new QNO_CH_LOTTERY_2().SetupConfig(game) == 0 && diag.Asserts.Count == nAsserts + 1, "no set-up blocks: asserted, 0");

        // QNO_CH_LOTTERY_2: the stores (no reward data: LoadReward fails, 0)
        QNO_CH_LOTTERY_2 lottery2 = ContentABlocks(new QNO_CH_LOTTERY_2());
        Check(lottery2.SetupConfig(game) == 0 && lottery2.AnyPreQuests.SequenceEqual(["QNO_CH_POTION_5", "QNO_CH_EUROPE_3"])
              && lottery2.Condition!.AnyItems.Count == 6 && lottery2.Condition.PartyLevel == 35 && lottery2.Condition.MinLevel == 25
              && lottery2.Missions.Count == 1 && lottery2.Missions[0] is QuestMission9 { Count: 1, QuestCodeName: "QNO_CH_BIGMAN_1", Contents: "SN_CON_QNO_CH_LOTTERY_2" }
              && lottery2.TalkAccept == "SN_TALK_QNO_CH_LOTTERY_2_02" && lottery2.NpcList!.Npcs[0] == "NPC_CH_LOTTERY",
              "QNO_CH_LOTTERY_2: the set-up");
        QNO_CH_POTION_2 potion2 = ContentABlocks(new QNO_CH_POTION_2());
        potion2.SetupConfig(game);
        Check(potion2.TalkReward == "SN_TALK_QNO_CH_POTION_2_10" && potion2.Missions[0] is QuestMission3 { NpcCodeName: "NPC_CH_FERRY2" },
              "QNO_CH_POTION_2: the set-up");

        // QNO_CH_BIGMAN_1: the bet answers
        QNO_CH_BIGMAN_1 bigman = new();
        int nResult = bigman.BuildBetAnswers(game, pc, 0);
        Check(nResult == 0 && bigman.BetAnswerCount == 0 && bigman.BetSum == 0 && bigman.BetTarget >= 150 && bigman.BetTarget <= 200
              && bigman.BetTarget % 10 == 0, "BIGMAN: a new round without lottery items");
        Check(bigman.BuildBetAnswers(game, pc, 1) == 0 && bigman.BetAnswerCount == 1 && bigman.BetAnswers[0] == "SN_TALK_QNO_CH_BIGMAN_1_15",
              "BIGMAN: a continued round appends the stop answer");
        nAsserts = diag.Asserts.Count;
        Check(QNO_CH_BIGMAN_1.TakeBetItem(game, pc, 15) && diag.Asserts.Count == nAsserts + 1, "BIGMAN: an unknown bet value asserts, TRUE");

        // QPotion5 (QNO_CH_POTION_5 / QNO_CH_EUROPE_3)
        QNO_CH_EUROPE_3 europe3 = ContentABlocks(new QNO_CH_EUROPE_3());
        europe3.SetupConfig(game);
        Check(europe3.Repeatable == 1 && europe3.PreQuests.SequenceEqual(["QNO_CH_LOTTERY_1"]) && europe3.NoAchievementQuests.SequenceEqual(["QNO_CH_LOTTERY_2"])
              && europe3.Missions.Count == 3 && europe3.Missions[2] is QuestMission1 { ItemNeed: 100, ItemCodeName: "ITEM_QNO_CH_EUROPE_3_03" } m2
              && m2.DropRatios[0] == 100.0f && ((QuestMission1)europe3.Missions[0]).DropRatios[0] == 50.0f
              && europe3.ChatComplete == "SN_TALK_QNO_CH_EUROPE_3_09", "QPotion5: the set-up");
        europe3.Ready = 1;
        europe3.OnEvent01(game, null, 1, 0, pc);
        Check(pc.Menu.Page == 1, "QPotion5 (EUROPE_3): the first offer is page 1");
        QNO_CH_POTION_5 potion5 = ContentABlocks(new QNO_CH_POTION_5());
        potion5.Ready = 1;
        potion5.OnEvent01(game, null, 1, 0, pc);
        Check(pc.Menu.Page == 10, "QPotion5 (POTION_5): the first offer is page 10");

        // QTradeSpecial
        Check(QNO_TRADE_AM_SPECIAL_1.s_Text is { FirstTitle: "SN_NPC_AM_SPECIAL_QS", SecondTitle: "SN_NPC_EU_UNION2_QS", MinLevel: 20, AM: true }
              && QNO_TRADE_AM_SPECIAL_1.s_Text.Talks[0] == null && QNO_TRADE_AM_SPECIAL_1.s_Text.Talks[13] == "SN_TALK_QNO_TRADE_AM_SPECIAL_1_13"
              && QNO_TRADE_AM_SPECIAL_1.s_Text.Items[1] == "ITEM_QNO_TRADE_AM_SPECIAL_1_02", "trade special: the texts of the macro");
        QNO_TRADE_AM_SPECIAL_1 am = ContentABlocks(new QNO_TRADE_AM_SPECIAL_1());
        QNO_TRADE_CH_SPECIAL2_1 ch = ContentABlocks(new QNO_TRADE_CH_SPECIAL2_1());
        am.SetupConfig(game);
        ch.SetupConfig(game);
        Check(am.TalkMenuTitle == "SN_NPC_AM_SPECIAL_QS" && ch.TalkMenuTitle == null && ch.TalkMenuTitles[1] == "SN_NPC_CH_KISAENG3_QS"
              && ch.Condition is { Job: 1, JobEqual: 1, MinLevel: 20 } && ch.MissionNpcs.SequenceEqual(["NPC_CH_KISAENG3"])
              && ch.Missions[0] is QuestMission3 { DeliverCount: 1, Deliver2Count: 1 } deliver && deliver.Talks[2] == "SN_TALK_QNO_TRADE_CH_SPECIAL2_1_11"
              && deliver.Deliver2Items[0] == "ITEM_QNO_TRADE_CH_SPECIAL2_1_02"
              && ch.Missions[1] is QuestMission2 { Index: 1, Dw149: 20 } kill && kill.Monsters[0] == "MOB_CH_WHITETIGER"
              && ch.TalkFail == "SN_TALK_QNO_TRADE_CH_SPECIAL2_1_07", "trade special: the set-up");
        Check(ch.OnEvent01(game, null, 1, 0, pc) == 0, "trade special: slot 22 without an NPC: 0");

        // Khotan
        QNO_KT_SMITH_2 smith2 = ContentABlocks(new QNO_KT_SMITH_2());
        smith2.SetupConfig(game);
        Check(smith2.Answers[3] == "SN_TALK_QNO_KT_SMITH_2_02" && smith2.Answers[4] == "SN_TALK_QNO_KT_SMITH_2_04"
              && new QNO_KT_SMITH_3().Answers[3] == "SN_TALK_COMMON_PREVIOUS" && smith2.PreQuestCounts[0] == 3, "QNO_KT_SMITH_2: the answers 3 / 4");
        QNO_KT_HORSE_1 horse = ContentABlocks(new QNO_KT_HORSE_1());
        horse.SetupConfig(game);
        Check(horse.AchievementLimit == 3 && horse.OneKillPerEvent == 2 && horse.Missions.Count == 3
              && horse.Missions[0] is QuestMission1 { TakeAll: 1, GoldPerItem: 0, ItemNeed: 250 }
              && horse.Missions[2] is QuestMission1 { TakeAll: 0, GoldPerItem: 400, NpcCodeName: "NPC_CH_HORSE" } && horse.TalkMenuTitles[2] == "SN_NPC_CH_HORSE_QS",
              "QNO_KT_HORSE_1: the set-up");
        QNO_KT_ACCESSORY_2 accessory2 = ContentABlocks(new QNO_KT_ACCESSORY_2());
        accessory2.SetupConfig(game);
        Check(accessory2.FinishedQuests.SequenceEqual(["QNO_KT_SMITH_2", "QNO_KT_SMITH_3"]) && accessory2.PreQuestCounts[0] == 3
              && accessory2.TalkMenuTitle == "SN_NPC_KT_ACCESSORY_QS", "QNO_KT_ACCESSORY_2: the set-up");
        Check(accessory2.OnEvent01(game, null, 1, 0, pc) == 0, "PlainTalk: a quest that is not ready: 0");
        accessory2.Ready = 1;
        pc.Menu.Page = 0;
        accessory2.OnEvent01(game, null, 1, 0, pc);
        Check(pc.Menu.Page == 1, "PlainTalk: status 4 shows the progress page 1");

        // the helpers' shapes: QSP ex-inventory, a tutorial step, a Westchina gather quest
        QSP_CH_EXINVENTORY_1 exInventory = ContentABlocks(new QSP_CH_EXINVENTORY_1());
        exInventory.SetupConfig(game);
        Check(exInventory.Missions[0] is QuestMission1 { ItemCodeName: "ITEM_QSP_CH_EXINVENTORY_1_01", Contents: "SN_CON_QSP_CH_EXINVENTORY_1" }
              && exInventory.NpcList!.Npcs[0] == "NPC_CH_ACCESSORY", "QSP ex-inventory: the set-up");
        QTUTORIAL2_CH_3 tutorial = ContentABlocks(new QTUTORIAL2_CH_3());
        tutorial.SetupConfig(game);
        Check(tutorial.RetryAfterDrop == 1 && tutorial.PreQuests.SequenceEqual(["QTUTORIAL2_CH_2"]) && tutorial.NpcList!.Npcs[1] == "NPC_CH_SOLDIER_SO1",
              "tutorial step 3: the set-up");
        QNO_WC_ARMOR_1 armor = ContentABlocks(new QNO_WC_ARMOR_1());
        armor.SetupConfig(game);
        Check(armor.Condition is { PartyLevel: 38, MinLevel: 28 } && armor.Missions[0] is QuestMission1 { ItemNeed: 20 }, "QNO_WC_ARMOR_1: the set-up");
    }
}
