using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_SHAMAN_2 (QNO_CH_SHAMAN_2.h/.cpp; the global g_QNO_CH_SHAMAN_2, dynamic initializer
/// sub_892150, template Q001): after QNO_CH_SHAMAN_1, level 1 (party level 10); NPC_CH_SHAMAN gives
/// it, the deliver mission (kind 3) takes ITEM_QNO_CH_SHAMAN_1 to NPC_CH_INDIA and gives
/// ITEM_QNO_CH_SHAMAN_2_01 back. The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_CH_SHAMAN_2() : BasicQuest("QNO_CH_SHAMAN_2")
{
    /// <summary>vf55 (0x8921C0; C141): the stores in the binary's order, then the reward (slot 95 with 0): 1 when it loaded.</summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_SHAMAN_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CH_SHAMAN_1");
        cond.Flags |= 1;
        cond.PartyLevel = 10;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_SHAMAN";
        npcList.Npcs[1] = "NPC_CH_INDIA";
        MissionNpcs.Add("NPC_CH_INDIA");
        Npcs2.Add("NPC_CH_SHAMAN");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_INDIA",
            Contents = "SN_CON_QNO_CH_SHAMAN_2",
            DeliverCount = 1,
            Deliver2Count = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_CH_SHAMAN_1";
        deliver.Deliver2ItemCounts[0] = 1;
        deliver.Deliver2Items[0] = "ITEM_QNO_CH_SHAMAN_2_01";
        deliver.Talks[0] = "SN_TALK_QNO_CH_SHAMAN_2_07";
        deliver.Talks[1] = "SN_TALK_QNO_CH_SHAMAN_2_08";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CH_SHAMAN_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_INDIA_QS";
        TalkProgress = "SN_TALK_QNO_CH_SHAMAN_2_01";
        TalkAccept = "SN_TALK_QNO_CH_SHAMAN_2_02";
        TalkNoReward = "SN_TALK_QNO_CH_SHAMAN_2_03";
        TalkFail = "SN_TALK_QNO_CH_SHAMAN_2_05";
        TalkCannot = "SN_TALK_QNO_CH_SHAMAN_2_04";
        TalkReward = "SN_TALK_QNO_CH_SHAMAN_2_09";
        ChatComplete = "SN_TALK_QNO_CH_SHAMAN_2_11";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
