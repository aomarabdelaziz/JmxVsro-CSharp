using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_SOLDIER_EA2_3 (QNO_WC_SOLDIER_EA2_3.h/.cpp; the global g_QNO_WC_SOLDIER_EA2_3 0xD32AC8,
/// dynamic initializer sub_894C40, chunk 60): after QNO_WC_SOLDIER_EA2_2 (level 13, party level 24)
/// at NPC_WC_SOLDIER_EA2: 2 x ITEM_QNO_WC_SOLDIER_EA2_3_01 delivered to NPC_CH_GENARAL (kind 3).
/// The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_WC_SOLDIER_EA2_3() : BasicQuest("QNO_WC_SOLDIER_EA2_3")
{
    /// <summary>
    /// vf55 (0x894CB0; C141): the quest lists flag, the achievement limit 1, the pre-quest
    /// QNO_WC_SOLDIER_EA2_2, level 13 (party level 24), the NPCs NPC_WC_SOLDIER_EA2 / NPC_CH_GENARAL
    /// (the mission NPC NPC_CH_GENARAL, m_vecNPC2 NPC_WC_SOLDIER_EA2), one reward choice, the
    /// deliver mission (2 x _01 to NPC_CH_GENARAL; the talks _06 / _10), the talk menu titles and
    /// texts, then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_SOLDIER_EA2_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_WC_SOLDIER_EA2_2");
        cond.Flags |= 1;
        cond.PartyLevel = 24;
        cond.MinLevel = 13;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_WC_SOLDIER_EA2";
        npcList.Npcs[1] = "NPC_CH_GENARAL";
        MissionNpcs.Add("NPC_CH_GENARAL");
        Npcs2.Add("NPC_WC_SOLDIER_EA2");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_GENARAL",
            Contents = "SN_CON_QNO_WC_SOLDIER_EA2_3",
            DeliverCount = 1,
        };
        deliver.DeliverItemCounts[0] = 2;
        deliver.DeliverItems[0] = "ITEM_QNO_WC_SOLDIER_EA2_3_01";
        deliver.Talks[0] = "SN_TALK_QNO_WC_SOLDIER_EA2_3_06";
        deliver.Talks[1] = "SN_TALK_QNO_WC_SOLDIER_EA2_3_10";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_WC_SOLDIER_EA2_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_GENARAL_QS";
        TalkProgress = "SN_TALK_QNO_WC_SOLDIER_EA2_3_01";
        TalkAccept = "SN_TALK_QNO_WC_SOLDIER_EA2_3_02";
        TalkNoReward = "SN_TALK_QNO_WC_SOLDIER_EA2_3_03";
        TalkCannot = "SN_TALK_QNO_WC_SOLDIER_EA2_3_04";
        TalkFail = "SN_TALK_QNO_WC_SOLDIER_EA2_3_05";
        TalkReward = "SN_TALK_QNO_WC_SOLDIER_EA2_3_07";
        ChatDeliver = "SN_TALK_QNO_WC_SOLDIER_EA2_3_08";
        ChatComplete = "SN_TALK_QNO_WC_SOLDIER_EA2_3_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
