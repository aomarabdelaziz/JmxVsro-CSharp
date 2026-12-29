using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_STONEBOARD_1 (QNO_TQ_STONEBOARD_1.cpp; object g_QNO_TQ_STONEBOARD_1 0xD51440, dynamic initializer sub_8DB1C0, template Q001): level 80 (party level 90) at NPC_CH_GENARAL_SW; one deliver mission at NPC_WC_GENARAL_SW (ITEM_QNO_TQ_STONEBOARD_1_01 delivered, _03 / _02 given). Only its set-up is its own.
/// </summary>
public sealed class QNO_TQ_STONEBOARD_1() : BasicQuest("QNO_TQ_STONEBOARD_1")
{
    /// <summary>vf55 (0x8DB230; C141). The stores in the binary's order.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 90;
        cond.MinLevel = 80;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SW";
        npcList.Npcs[1] = "NPC_WC_GENARAL_SW";
        MissionNpcs.Add("NPC_WC_GENARAL_SW");
        Npcs2.Add("NPC_CH_GENARAL_SW");
        RewardChoices = 1;
        QuestMission3 pDeliver = new() { Server = game.Quests.Server };
        pDeliver.DeliverItemCounts[0] = 1;
        pDeliver.Deliver2ItemCounts[0] = 1;
        pDeliver.Deliver2ItemCounts[1] = 1;
        pDeliver.QuestID = ID;
        pDeliver.Index = 0;
        pDeliver.NpcCodeName = "NPC_WC_GENARAL_SW";
        pDeliver.Contents = "SN_CON_QNO_TQ_STONEBOARD_1_01";
        pDeliver.DeliverCount = 1;
        pDeliver.DeliverItems[0] = "ITEM_QNO_TQ_STONEBOARD_1_01";
        pDeliver.Deliver2Count = 2;
        pDeliver.Deliver2Items[0] = "ITEM_QNO_TQ_STONEBOARD_1_03";
        pDeliver.Deliver2Items[1] = "ITEM_QNO_TQ_STONEBOARD_1_02";
        pDeliver.Talks[0] = "SN_TALK_QNO_TQ_STONEBOARD_1_06";
        pDeliver.Talks[1] = "SN_TALK_QNO_TQ_STONEBOARD_1_07";
        pDeliver.Talks[2] = "SN_TALK_QNO_TQ_STONEBOARD_1_05";
        Missions.Add(pDeliver);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_SW_QS";
        TalkMenuTitles[1] = "SN_NPC_WC_GENARAL_SW_QS";
        TalkProgress = "SN_TALK_QNO_TQ_STONEBOARD_1_01";
        ChatDeliver = "SN_TALK_QNO_TQ_STONEBOARD_1_09";
        TalkAccept = "SN_TALK_QNO_TQ_STONEBOARD_1_02";
        TalkNoReward = "SN_TALK_QNO_TQ_STONEBOARD_1_03";
        TalkCannot = "SN_TALK_QNO_TQ_STONEBOARD_1_04";
        TalkFail = "SN_TALK_QNO_TQ_STONEBOARD_1_05";
        TalkReward = "SN_TALK_QNO_TQ_STONEBOARD_1_08";
        ChatComplete = "SN_TALK_QNO_TQ_STONEBOARD_1_10";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
