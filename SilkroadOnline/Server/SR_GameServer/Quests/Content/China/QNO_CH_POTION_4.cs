using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_POTION_4 (QNO_CH_POTION_4.h/.cpp; the global g_QNO_CH_POTION_4, dynamic initializer
/// sub_890430, template Q001): after QNO_CH_POTION_2, level 7 (party level 17); NPC_CH_POTION gives
/// it, two deliver missions (kind 3): ITEM_QNO_CH_POTION_4_01 to NPC_CH_FERRY2 and _02 to
/// NPC_CH_FERRY. The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_CH_POTION_4() : BasicQuest("QNO_CH_POTION_4")
{
    /// <summary>
    /// vf55 (0x8904A0; C140 porter): the stores in the binary's order; the deliver missions in the loop
    /// over m_dw484 (another index asserts and adds the record unset), m_adwC0[18] (Text108) the
    /// texts _13 / _12. Then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_POTION_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CH_POTION_2");
        cond.Flags |= 1;
        cond.PartyLevel = 17;
        cond.MinLevel = 7;
        npcList.Flags |= 1;
        npcList.Count = 3;
        npcList.Npcs[0] = "NPC_CH_POTION";
        npcList.Npcs[1] = "NPC_CH_FERRY2";
        npcList.Npcs[2] = "NPC_CH_FERRY";
        MissionNpcs.Add("NPC_CH_FERRY2");
        MissionNpcs.Add("NPC_CH_FERRY");
        Npcs2.Add("NPC_CH_POTION");
        RewardChoices = 2;
        int i = 0;
        do
        {
            QuestMission3 deliver = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = (byte)i,
            };
            if (i == 0)
            {
                deliver.NpcCodeName = "NPC_CH_FERRY2";
                deliver.Contents = "SN_CON_QNO_CH_POTION_4_01";
                deliver.DeliverItems[0] = "ITEM_QNO_CH_POTION_4_01";
                deliver.Talks[0] = "SN_TALK_QNO_CH_POTION_4_06";
                deliver.Talks[1] = "SN_TALK_QNO_CH_POTION_4_07";
                deliver.Text108 = "SN_TALK_QNO_CH_POTION_4_13";
            }
            else if (i == 1)
            {
                deliver.NpcCodeName = "NPC_CH_FERRY";
                deliver.Contents = "SN_CON_QNO_CH_POTION_4_02";
                deliver.DeliverItems[0] = "ITEM_QNO_CH_POTION_4_02";
                deliver.Talks[0] = "SN_TALK_QNO_CH_POTION_4_08";
                deliver.Talks[1] = "SN_TALK_QNO_CH_POTION_4_09";
                deliver.Text108 = "SN_TALK_QNO_CH_POTION_4_12";
            }
            else
            {
                Diagnostics.AssertFail("CQNO_CH_POTION_4::SetupConfig: mission index");
                Missions.Add(deliver);
                ++i;
                continue;
            }
            deliver.DeliverItemCounts[0] = 1;
            deliver.DeliverCount = 1;
            Missions.Add(deliver);
            ++i;
        }
        while (i < (int)RewardChoices);
        TalkMenuTitles[0] = "SN_NPC_CH_POTION_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_FERRY2_QS";
        TalkMenuTitles[2] = "SN_NPC_CH_FERRY_QS";
        TalkProgress = "SN_TALK_QNO_CH_POTION_4_01";
        TalkAccept = "SN_TALK_QNO_CH_POTION_4_02";
        TalkNoReward = "SN_TALK_QNO_CH_POTION_4_03";
        TalkFail = "SN_TALK_QNO_CH_POTION_4_05";
        TalkCannot = "SN_TALK_QNO_CH_POTION_4_04";
        TalkReward = "SN_TALK_QNO_CH_POTION_4_10";
        ChatComplete = "SN_TALK_QNO_CH_POTION_4_11";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
