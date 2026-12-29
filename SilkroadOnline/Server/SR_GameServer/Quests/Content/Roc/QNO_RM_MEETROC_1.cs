using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_MEETROC_1 (QNO_RM_MEETROC_1.cpp; object g_QNO_RM_MEETROC_1 0xD604E0, dynamic initializer
/// sub_90B920, template Q001; C141; vftable 0xB3CF64, only SetupConfig is its own): level 80,
/// party level 100, at NPC_RM_VILLAGECHIEF; two gather missions (kind 1: ITEM_QNO_RM_MEETROC_1_01
/// from MOB_QT_RM_FEATHERMASK_01 at 50 %, _02 from MOB_QT_RM_ROCKY_CLON_01 at 100 %) and
/// ITEM_QNO_RM_MEETROC_1_03 delivered to NPC_RM_SLAVE1 (kind 3).
/// </summary>
public sealed class QNO_RM_MEETROC_1() : BasicQuest("QNO_RM_MEETROC_1")
{
    /// <summary>vf55 (0x90B990; C141): the stores in the binary's order; 1 when the reward loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_MEETROC_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        cond.Flags |= 1;
        AchievementLimit = 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 80;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_RM_VILLAGECHIEF";
        npcList.Npcs[1] = "NPC_RM_SLAVE1";
        MissionNpcs.Add("NPC_RM_SLAVE1");
        Npcs2.Add("NPC_RM_VILLAGECHIEF");
        RewardChoices = 3;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_RM_VILLAGECHIEF",
            Contents = "SN_CON_QNO_RM_MEETROC_1_01",
            MonsterCount = 1,
            ItemNeed = 1,
            PayKind = 0,
            ItemCodeName = "ITEM_QNO_RM_MEETROC_1_01",
        };
        gather.DropRatios[0] = 50.0f;
        gather.Monsters[0] = "MOB_QT_RM_FEATHERMASK_01";
        Missions.Add(gather);
        gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_RM_VILLAGECHIEF",
            Contents = "SN_CON_QNO_RM_MEETROC_1_02",
            MonsterCount = 1,
            ItemNeed = 1,
            PayKind = 0,
            ItemCodeName = "ITEM_QNO_RM_MEETROC_1_02",
        };
        gather.DropRatios[0] = 100.0f;
        gather.Monsters[0] = "MOB_QT_RM_ROCKY_CLON_01";
        Missions.Add(gather);
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 2,
            NpcCodeName = "NPC_RM_SLAVE1",
            Contents = "SN_CON_QNO_RM_MEETROC_1_03",
            Deliver2Count = 1,
        };
        deliver.Deliver2ItemCounts[0] = 1;
        deliver.Deliver2Items[0] = "ITEM_QNO_RM_MEETROC_1_03";
        deliver.Talks[0] = "SN_TALK_QNO_RM_MEETROC_1_05";
        deliver.Talks[1] = "SN_TALK_QNO_RM_MEETROC_1_06";
        deliver.Talks[2] = "SN_TALK_QNO_RM_MEETROC_1_07";
        Missions.Add(deliver);
        RewardIndexCount = 0;
        TalkMenuTitles[0] = "SN_NPC_RM_VILLAGECHIEF_QS";
        TalkMenuTitles[1] = "SN_NPC_RM_SLAVE1_QS";
        TalkProgress = "SN_TALK_QNO_RM_MEETROC_1_01";
        TalkAccept = "SN_TALK_QNO_RM_MEETROC_1_02";
        TalkNoReward = "SN_TALK_QNO_RM_MEETROC_1_03";
        TalkCannot = "SN_TALK_QNO_RM_MEETROC_1_04";
        TalkReward = "SN_TALK_QNO_RM_MEETROC_1_08";
        ChatComplete = "SN_TALK_QNO_RM_MEETROC_1_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
