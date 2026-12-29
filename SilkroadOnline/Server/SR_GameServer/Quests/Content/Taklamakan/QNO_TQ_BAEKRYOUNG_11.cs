using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_11 (QNO_TQ_BAEKRYOUNG_10.cpp; object g_QNO_TQ_BAEKRYOUNG_11 0xD54578, dynamic initializer sub_8E46A0, template Q001): after QNO_TQ_BAEKRYOUNG_10 (level 88, party level 98) at NPC_CH_GENARAL_SP; one deliver mission at NPC_KT_ACCESSORY. Only its set-up is its own.
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_11() : BasicQuest("QNO_TQ_BAEKRYOUNG_11")
{
    /// <summary>vf55 (0x8E4710; C141). The stores in the binary's order.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_10");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SP";
        npcList.Npcs[1] = "NPC_KT_ACCESSORY";
        MissionNpcs.Add("NPC_KT_ACCESSORY");
        Npcs2.Add("NPC_CH_GENARAL_SP");
        RewardChoices = 1;
        QuestMission3 pDeliver = new() { Server = game.Quests.Server };
        pDeliver.DeliverItemCounts[0] = 1;
        pDeliver.Deliver2ItemCounts[0] = 1;
        pDeliver.QuestID = ID;
        pDeliver.Index = 0;
        pDeliver.NpcCodeName = "NPC_KT_ACCESSORY";
        pDeliver.Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_11_01";
        pDeliver.DeliverCount = 1;
        pDeliver.DeliverItems[0] = "ITEM_QNO_TQ_BAEKRYEONG_11_01";
        pDeliver.Deliver2Count = 2;
        pDeliver.Deliver2Items[0] = "ITEM_QNO_TQ_BAEKRYEONG_11_02";
        pDeliver.Deliver2ItemCounts[1] = 100;
        pDeliver.Deliver2Items[1] = "ITEM_QNO_TQ_BAEKRYEONG_11_03";
        pDeliver.Talks[0] = "SN_TALK_QNO_TQ_BAEKRYEONG_11_06";
        pDeliver.Talks[1] = "SN_TALK_QNO_TQ_BAEKRYEONG_11_07";
        pDeliver.Talks[2] = "SN_TALK_QNO_TQ_BAEKRYEONG_11_08";
        Missions.Add(pDeliver);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_SP_QS";
        TalkMenuTitles[1] = "SN_NPC_KT_ACCESSORY_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_11_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_11_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_11_03";
        TalkCannot = "SN_TALK_QNO_TQ_BAEKRYEONG_11_04";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_11_05";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_11_09";
        ChatDeliver = "SN_TALK_QNO_TQ_BAEKRYEONG_11_10";
        ChatComplete = "SN_TALK_QNO_TQ_BAEKRYEONG_11_11";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
