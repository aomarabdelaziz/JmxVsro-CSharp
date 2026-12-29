using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_ACCESSORY_3 (QNO_WC_ACCESSORY_3.h/.cpp; the global g_QNO_WC_ACCESSORY_3 0xD33040, dynamic
/// initializer sub_894FF0, chunk 60): after QNO_WC_ACCESSORY_2 (level 16, party level 26) at
/// NPC_WC_ACCESSORY: ITEM_QNO_WC_ACCESSORY_3_01 delivered to NPC_CH_ACCESSORY for
/// ITEM_QNO_WC_ACCESSORY_3_02 (kind 3). The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_WC_ACCESSORY_3() : BasicQuest("QNO_WC_ACCESSORY_3")
{
    /// <summary>
    /// vf55 (0x895060; C141): the quest lists flag, the achievement limit 1, the pre-quest
    /// QNO_WC_ACCESSORY_2, level 16 (party level 26), the NPCs NPC_WC_ACCESSORY / NPC_CH_ACCESSORY
    /// (the mission NPC NPC_CH_ACCESSORY, m_vecNPC2 NPC_WC_ACCESSORY), one reward choice, the
    /// deliver mission (1 x _01 to NPC_CH_ACCESSORY, 1 x _02 back; the talks _06 / _10), the talk
    /// menu titles and texts, then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_ACCESSORY_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_WC_ACCESSORY_2");
        cond.Flags |= 1;
        cond.PartyLevel = 26;
        cond.MinLevel = 16;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_WC_ACCESSORY";
        npcList.Npcs[1] = "NPC_CH_ACCESSORY";
        MissionNpcs.Add("NPC_CH_ACCESSORY");
        Npcs2.Add("NPC_WC_ACCESSORY");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_ACCESSORY",
            Contents = "SN_CON_QNO_WC_ACCESSORY_3",
            DeliverCount = 1,
            Deliver2Count = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.Deliver2ItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_WC_ACCESSORY_3_01";
        deliver.Deliver2Items[0] = "ITEM_QNO_WC_ACCESSORY_3_02";
        deliver.Talks[0] = "SN_TALK_QNO_WC_ACCESSORY_3_06";
        deliver.Talks[1] = "SN_TALK_QNO_WC_ACCESSORY_3_10";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_WC_ACCESSORY_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_ACCESSORY_QS";
        TalkProgress = "SN_TALK_QNO_WC_ACCESSORY_3_01";
        TalkAccept = "SN_TALK_QNO_WC_ACCESSORY_3_02";
        TalkNoReward = "SN_TALK_QNO_WC_ACCESSORY_3_03";
        TalkCannot = "SN_TALK_QNO_WC_ACCESSORY_3_04";
        TalkFail = "SN_TALK_QNO_WC_ACCESSORY_3_05";
        TalkReward = "SN_TALK_QNO_WC_ACCESSORY_3_07";
        ChatDeliver = "SN_TALK_QNO_WC_ACCESSORY_3_08";
        ChatComplete = "SN_TALK_QNO_WC_ACCESSORY_3_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
