using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_ORNAMENT_2 (QNO_TQ_GENERALORDER_4.cpp; object g_QNO_TQ_ORNAMENT_2 0xD503D8, dynamic initializer sub_8D5E70, template Q001): after QNO_TQ_ORNAMENT_1 (level 84, party level 94) at NPC_CH_ACCESSORY; one deliver mission at NPC_CH_POTION (ITEM_QNO_TQ_ORNAMENT_2_01 delivered, _02 given). Only its set-up is its own.
/// </summary>
public sealed class QNO_TQ_ORNAMENT_2() : BasicQuest("QNO_TQ_ORNAMENT_2")
{
    /// <summary>vf55 (0x8D5EE0; C141). The stores in the binary's order.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_ORNAMENT_1");
        cond.Flags |= 1;
        cond.PartyLevel = 94;
        cond.MinLevel = 84;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_ACCESSORY";
        npcList.Npcs[1] = "NPC_CH_POTION";
        MissionNpcs.Add("NPC_CH_POTION");
        Npcs2.Add("NPC_CH_ACCESSORY");
        RewardChoices = 1;
        QuestMission3 pDeliver = new() { Server = game.Quests.Server };
        pDeliver.DeliverItemCounts[0] = 1;
        pDeliver.Deliver2ItemCounts[0] = 1;
        pDeliver.QuestID = ID;
        pDeliver.Index = 0;
        pDeliver.NpcCodeName = "NPC_CH_POTION";
        pDeliver.Contents = "SN_CON_QNO_TQ_ORNAMENT_2_01";
        pDeliver.DeliverCount = 1;
        pDeliver.DeliverItems[0] = "ITEM_QNO_TQ_ORNAMENT_2_01";
        pDeliver.Deliver2Count = 1;
        pDeliver.Deliver2Items[0] = "ITEM_QNO_TQ_ORNAMENT_2_02";
        pDeliver.Talks[0] = "SN_TALK_QNO_TQ_ORNAMENT_2_06";
        pDeliver.Talks[1] = "SN_TALK_QNO_TQ_ORNAMENT_2_07";
        pDeliver.Talks[2] = "SN_TALK_QNO_TQ_ORNAMENT_2_08";
        Missions.Add(pDeliver);
        TalkMenuTitles[0] = "SN_NPC_CH_ACCESSORY_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_POTION_QS";
        TalkProgress = "SN_TALK_QNO_TQ_ORNAMENT_2_01";
        TalkAccept = "SN_TALK_QNO_TQ_ORNAMENT_2_02";
        TalkNoReward = "SN_TALK_QNO_TQ_ORNAMENT_2_03";
        TalkCannot = "SN_TALK_QNO_TQ_ORNAMENT_2_04";
        TalkFail = "SN_TALK_QNO_TQ_ORNAMENT_2_05";
        TalkReward = "SN_TALK_QNO_TQ_ORNAMENT_2_09";
        ChatComplete = "SN_TALK_QNO_TQ_ORNAMENT_2_11";
        ChatDeliver = "SN_TALK_QNO_TQ_ORNAMENT_2_10";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
