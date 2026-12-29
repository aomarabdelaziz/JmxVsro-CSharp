using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_8 (QNO_EU_EASTEU_8.cpp; object g_QNO_EU_EASTEU_8 0xD3ECF0, dynamic initializer sub_8ACF40, template
/// Q001): a deliver quest (ITEM_QNO_EU_EASTEU_7_01 to NPC_EU_SMITH, who gives ITEM_QNO_EU_EASTEU_8_01). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_EASTEU_8() : BasicQuest("QNO_EU_EASTEU_8")
{
    /// <summary>
    /// vf55 (0x8ACFB0; C141): the stores in the binary's order, then the reward (slot 95 with 0): 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_8::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_EASTEU_7");
        cond.Flags |= 1;
        cond.PartyLevel = 14;
        cond.MinLevel = 4;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        npcList.Npcs[1] = "NPC_EU_SMITH";
        MissionNpcs.Add("NPC_EU_SMITH");
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_SMITH",
            Contents = "SN_CON_QNO_EU_EASTEU_8",
            DeliverCount = 1,
            Deliver2Count = 1,
            TalkCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.Deliver2ItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_EU_EASTEU_7_01";
        deliver.Deliver2Items[0] = "ITEM_QNO_EU_EASTEU_8_01";
        deliver.DeliverTalks[0] = "SN_TALK_COMMON_NEXT";
        deliver.Talks[0] = "SN_TALK_QNO_EU_EASTEU_8_06";
        deliver.Talks[1] = "SN_TALK_QNO_EU_EASTEU_8_08";
        deliver.Talks[2] = "SN_TALK_QNO_EU_EASTEU_8_09";
        deliver.Talks[3] = "SN_TALK_QNO_EU_EASTEU_8_07";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_EU_WITCH_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_SMITH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_8_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_8_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_8_03";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_8_05";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_8_04";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_8_10";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_8_12";
        ChatDeliver = "SN_TALK_QNO_EU_EASTEU_8_11";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
