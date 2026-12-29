using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_SLAVE1_3 (QNO_RM_SLAVE1_3.cpp; object g_QNO_RM_SLAVE1_3 0xD38FF8, dynamic initializer
/// sub_8A4830, template Q001): after QNO_RM_SLAVE1_2 (level 75, party level 85) at NPC_RM_SLAVE1;
/// two deliver missions (kind 3) at NPC_RM_SLAVE2 and NPC_RM_SLAVE3. Only SetupConfig is its own.
/// </summary>
public sealed class QNO_RM_SLAVE1_3() : BasicQuest("QNO_RM_SLAVE1_3")
{
    /// <summary>
    /// vf55 (0x8A48A0; C141): the stores in the binary's order; the two deliver missions are built
    /// in a loop over m_dw484 (2; a third index would assert and push a mission with the head
    /// only). 1 when the reward loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_SLAVE1_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_SLAVE1_2");
        cond.Flags |= 1;
        cond.PartyLevel = 85;
        cond.MinLevel = 75;
        npcList.Flags |= 1;
        npcList.Count = 3;
        npcList.Npcs[0] = "NPC_RM_SLAVE1";
        npcList.Npcs[1] = "NPC_RM_SLAVE2";
        npcList.Npcs[2] = "NPC_RM_SLAVE3";
        MissionNpcs.Add("NPC_RM_SLAVE2");
        MissionNpcs.Add("NPC_RM_SLAVE3");
        Npcs2.Add("NPC_RM_SLAVE1");
        RewardChoices = 2;
        int i = 0;
        do
        {
            QuestMission3 deliver = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = unchecked((byte)i),
            };
            if (i == 0 || i == 1)
            {
                if (i == 1)
                {
                    deliver.NpcCodeName = "NPC_RM_SLAVE3";
                    deliver.Contents = "SN_CON_QNO_RM_SLAVE1_3_03";
                    deliver.DeliverItems[0] = "ITEM_QNO_RM_SLAVE1_3_04";
                    deliver.Deliver2Items[0] = "ITEM_QNO_RM_SLAVE1_3_03";
                    deliver.Talks[0] = "SN_TALK_QNO_RM_SLAVE1_3_10";
                    deliver.Talks[1] = "SN_TALK_QNO_RM_SLAVE1_3_18";
                    deliver.Talks[2] = "SN_TALK_QNO_RM_SLAVE1_3_12";
                    deliver.Talks[3] = "SN_TALK_QNO_RM_SLAVE1_3_11";
                    deliver.Text108 = "SN_TALK_QNO_RM_SLAVE1_3_15";
                }
                else
                {
                    deliver.NpcCodeName = "NPC_RM_SLAVE2";
                    deliver.Contents = "SN_CON_QNO_RM_SLAVE1_3_02";
                    deliver.DeliverItems[0] = "ITEM_QNO_RM_SLAVE1_3_01";
                    deliver.Deliver2Items[0] = "ITEM_QNO_RM_SLAVE1_3_02";
                    deliver.Talks[0] = "SN_TALK_QNO_RM_SLAVE1_3_06";
                    deliver.Talks[1] = "SN_TALK_QNO_RM_SLAVE1_3_17";
                    deliver.Talks[2] = "SN_TALK_QNO_RM_SLAVE1_3_09";
                    deliver.Talks[3] = "SN_TALK_QNO_RM_SLAVE1_3_08";
                    deliver.Text108 = "SN_TALK_QNO_RM_SLAVE1_3_14";
                }
                deliver.DeliverTalks[0] = "SN_TALK_COMMON_NEXT";
                deliver.TalkCount = 1;
                deliver.Deliver2ItemCounts[0] = 1;
                deliver.Deliver2Count = 1;
                deliver.DeliverItemCounts[0] = 1;
                deliver.DeliverCount = 1;
            }
            else
            {
                Diagnostics.AssertFail("CQNO_RM_SLAVE1_3::SetupConfig: mission index");
            }
            Missions.Add(deliver);
            ++i;
        }
        while (i < (int)RewardChoices);
        TalkMenuTitles[0] = "SN_NPC_RM_SLAVE1_QS";
        TalkMenuTitles[1] = "SN_NPC_RM_SLAVE2_QS";
        TalkMenuTitles[2] = "SN_NPC_RM_SLAVE3_QS";
        TalkProgress = "SN_TALK_QNO_RM_SLAVE1_3_01";
        TalkAccept = "SN_TALK_QNO_RM_SLAVE1_3_02";
        TalkNoReward = "SN_TALK_QNO_RM_SLAVE1_3_03";
        TalkFail = "SN_TALK_QNO_RM_SLAVE1_3_09";
        TalkCannot = "SN_TALK_QNO_RM_SLAVE1_3_04";
        TalkReward = "SN_TALK_QNO_RM_SLAVE1_3_13";
        ChatComplete = "SN_TALK_QNO_RM_SLAVE1_3_16";
        ChatDeliver = "SN_TALK_QNO_RM_SLAVE1_3_14";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
