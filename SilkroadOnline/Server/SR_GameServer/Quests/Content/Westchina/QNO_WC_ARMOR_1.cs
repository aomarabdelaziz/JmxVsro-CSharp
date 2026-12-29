using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_ARMOR_1 (QNO_WC_ARMOR_1.h/.cpp; the global g_QNO_WC_ARMOR_1 0xD35110, dynamic initializer
/// sub_897D40, template Q001): level 28 (party level 38) at NPC_WC_ARMOR: 20 ITEM_QNO_WC_ARMOR_1
/// from MOB_OA_REDSCORPION / _CLON (drop ratios 40 / 20; kind 1). The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_WC_ARMOR_1() : BasicQuest("QNO_WC_ARMOR_1")
{
    /// <summary>
    /// vf55 (0x897DB0; C141): the quest lists flag, the achievement limit 1, level 28 (party level
    /// 38), the NPC NPC_WC_ARMOR (list, m_vecNPC2), one reward choice, the gather mission, the talk
    /// menu title and texts, then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_ARMOR_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 38;
        cond.MinLevel = 28;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_WC_ARMOR";
        Npcs2.Add("NPC_WC_ARMOR");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_WC_ARMOR",
            Contents = "SN_CON_QNO_WC_ARMOR_1",
            MonsterCount = 2,
            ItemNeed = 20,
            ItemCodeName = "ITEM_QNO_WC_ARMOR_1",
        };
        gather.DropRatios[0] = 40.0f;
        gather.DropRatios[1] = 20.0f;
        gather.Monsters[0] = "MOB_OA_REDSCORPION";
        gather.Monsters[1] = "MOB_OA_REDSCORPION_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_WC_ARMOR_QS";
        TalkProgress = "SN_TALK_QNO_WC_ARMOR_1_01";
        TalkAccept = "SN_TALK_QNO_WC_ARMOR_1_02";
        TalkNoReward = "SN_TALK_QNO_WC_ARMOR_1_03";
        TalkCannot = "SN_TALK_QNO_WC_ARMOR_1_04";
        TalkReward = "SN_TALK_QNO_WC_ARMOR_1_05";
        ChatComplete = "SN_TALK_QNO_WC_ARMOR_1_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
