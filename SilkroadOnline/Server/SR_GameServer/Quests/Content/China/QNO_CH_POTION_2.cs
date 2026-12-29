using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_POTION_2 (QNO_CH_POTION_2.h/.cpp; the global g_QNO_CH_POTION_2 0xD2FEC8, dynamic
/// initializer sub_891390, template Q001): level 7 (party level 17); NPC_CH_POTION gives it, the
/// deliver mission (kind 3) takes ITEM_QNO_CH_POTION_2_01 to NPC_CH_FERRY2. The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_CH_POTION_2() : BasicQuest("QNO_CH_POTION_2")
{
    /// <summary>vf55 (0x891400; C140 porter): the stores in the binary's order, then the reward (slot 95 with 0): 1 when it loaded.</summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_POTION_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 17;
        cond.MinLevel = 7;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_POTION";
        npcList.Npcs[1] = "NPC_CH_FERRY2";
        MissionNpcs.Add("NPC_CH_FERRY2");
        Npcs2.Add("NPC_CH_POTION");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_FERRY2",
            Contents = "SN_CON_QNO_CH_POTION_2",
            DeliverCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_CH_POTION_2_01";
        deliver.Talks[0] = "SN_TALK_QNO_CH_POTION_2_08";
        deliver.Talks[1] = "SN_TALK_QNO_CH_POTION_2_09";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CH_POTION_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_FERRY2_QS";
        TalkProgress = "SN_TALK_QNO_CH_POTION_2_02";
        TalkAccept = "SN_TALK_QNO_CH_POTION_2_03";
        TalkNoReward = "SN_TALK_QNO_CH_POTION_2_04";
        TalkFail = "SN_TALK_QNO_CH_POTION_2_05";
        TalkCannot = "SN_TALK_QNO_CH_POTION_2_06";
        TalkReward = "SN_TALK_QNO_CH_POTION_2_10";
        ChatComplete = "SN_TALK_QNO_CH_POTION_2_11";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
