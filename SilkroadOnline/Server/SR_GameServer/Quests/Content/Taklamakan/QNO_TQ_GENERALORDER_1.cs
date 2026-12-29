using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_GENERALORDER_1 (QNO_TQ_GENERALORDER_4.cpp; object g_QNO_TQ_GENERALORDER_1 0xD4F8E8, dynamic initializer sub_8D1E20, template Q001): level 88 (party level 98) at NPC_CH_GENARAL; one deliver mission at NPC_CH_INDIA (ITEM_QNO_TQ_GENERALORDER_1_01 given). Only its set-up is its own.
/// </summary>
public sealed class QNO_TQ_GENERALORDER_1() : BasicQuest("QNO_TQ_GENERALORDER_1")
{
    /// <summary>vf55 (0x8D1E90; C141). The stores in the binary's order.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL";
        npcList.Npcs[1] = "NPC_CH_INDIA";
        MissionNpcs.Add("NPC_CH_INDIA");
        Npcs2.Add("NPC_CH_GENARAL");
        RewardChoices = 1;
        QuestMission3 pDeliver = new() { Server = game.Quests.Server };
        pDeliver.Deliver2ItemCounts[0] = 1;
        pDeliver.QuestID = ID;
        pDeliver.Index = 0;
        pDeliver.NpcCodeName = "NPC_CH_INDIA";
        pDeliver.Contents = "SN_CON_QNO_TQ_GENERALORDER_1_01";
        pDeliver.DeliverCount = 0;
        pDeliver.DeliverItemCounts[0] = 0;
        pDeliver.DeliverItems[0] = null;
        pDeliver.Deliver2Count = 1;
        pDeliver.Deliver2Items[0] = "ITEM_QNO_TQ_GENERALORDER_1_01";
        pDeliver.Talks[0] = "SN_TALK_QNO_TQ_GENERALORDER_1_05";
        pDeliver.Talks[1] = "SN_TALK_QNO_TQ_GENERALORDER_1_06";
        pDeliver.Talks[2] = "SN_TALK_QNO_TQ_GENERALORDER_1_07";
        Missions.Add(pDeliver);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_INDIA_QS";
        TalkProgress = "SN_TALK_QNO_TQ_GENERALORDER_1_01";
        TalkAccept = "SN_TALK_QNO_TQ_GENERALORDER_1_02";
        TalkNoReward = "SN_TALK_QNO_TQ_GENERALORDER_1_03";
        TalkCannot = "SN_TALK_QNO_TQ_GENERALORDER_1_04";
        TalkReward = "SN_TALK_QNO_TQ_GENERALORDER_1_08";
        ChatDeliver = "SN_TALK_QNO_TQ_GENERALORDER_1_09";
        ChatComplete = "SN_TALK_QNO_TQ_GENERALORDER_1_10";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
