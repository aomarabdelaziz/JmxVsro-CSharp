using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_9 (QNO_TQ_BAEKRYOUNG_10.cpp; object g_QNO_TQ_BAEKRYOUNG_9 0xD53A88, dynamic initializer sub_8E2C80, template Q001): after QNO_TQ_BAEKRYOUNG_8 (level 88, party level 98) at NPC_CH_GENARAL_SP; one deliver mission at NPC_CH_MOONSHADOW (the texts are SN_TALK_QNO_TQ_BAEKRYEONG_9_* (sic)). Only its set-up is its own.
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_9() : BasicQuest("QNO_TQ_BAEKRYOUNG_9")
{
    /// <summary>vf55 (0x8E2CF0; C141). The stores in the binary's order.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_8");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SP";
        npcList.Npcs[1] = "NPC_CH_MOONSHADOW";
        MissionNpcs.Add("NPC_CH_MOONSHADOW");
        Npcs2.Add("NPC_CH_GENARAL_SP");
        RewardChoices = 1;
        QuestMission3 pDeliver = new() { Server = game.Quests.Server };
        pDeliver.DeliverItemCounts[0] = 1;
        pDeliver.DeliverItemCounts[1] = 1;
        pDeliver.Deliver2ItemCounts[0] = 1;
        pDeliver.QuestID = ID;
        pDeliver.Index = 0;
        pDeliver.NpcCodeName = "NPC_CH_MOONSHADOW";
        pDeliver.Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_9_01";
        pDeliver.DeliverCount = 2;
        pDeliver.DeliverItems[0] = "ITEM_QNO_TQ_BAEKRYEONG_9_03";
        pDeliver.DeliverItems[1] = "ITEM_QNO_TQ_BAEKRYEONG_9_01";
        pDeliver.Deliver2Count = 1;
        pDeliver.Deliver2Items[0] = "ITEM_QNO_TQ_BAEKRYEONG_9_02";
        pDeliver.Talks[0] = "SN_TALK_QNO_TQ_BAEKRYEONG_9_06";
        pDeliver.Talks[1] = "SN_TALK_QNO_TQ_BAEKRYEONG_9_09";
        pDeliver.Talks[2] = "SN_TALK_QNO_TQ_BAEKRYEONG_9_10";
        pDeliver.Talks[3] = "SN_TALK_QNO_TQ_BAEKRYEONG_9_08";
        pDeliver.TalkCount = 1;
        pDeliver.DeliverTalks[0] = "SN_TALK_QNO_TQ_BAEKRYEONG_9_07";
        Missions.Add(pDeliver);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_SP_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_MOONSHADOW_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_9_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_9_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_9_03";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_9_05";
        TalkCannot = "SN_TALK_QNO_TQ_BAEKRYEONG_9_04";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_9_11";
        ChatDeliver = "SN_TALK_QNO_TQ_BAEKRYEONG_9_12";
        ChatComplete = "SN_TALK_QNO_TQ_BAEKRYEONG_9_13";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
