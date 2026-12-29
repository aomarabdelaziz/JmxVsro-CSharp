using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_17 (QNO_EU_EASTEU_17.cpp; object g_QNO_EU_EASTEU_17 0xD418B0, dynamic initializer sub_8B0BA0, template
/// Q001): a deliver quest (ITEM_QNO_EU_EASTEU_16_01 from NPC_EU_GENERAL to NPC_EU_WITCH). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_EASTEU_17() : BasicQuest("QNO_EU_EASTEU_17")
{
    /// <summary>
    /// vf55 (0x8B0C10; C141): the stores in the binary's order, then the reward (slot 95 with 0): 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_17::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_EASTEU_16");
        cond.Flags |= 1;
        cond.PartyLevel = 17;
        cond.MinLevel = 7;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_GENERAL";
        npcList.Npcs[1] = "NPC_EU_WITCH";
        MissionNpcs.Add("NPC_EU_WITCH");
        Npcs2.Add("NPC_EU_GENERAL");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_EASTEU_17",
            DeliverCount = 1,
            PayFlag = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_EU_EASTEU_16_01";
        deliver.Talks[0] = "SN_TALK_QNO_EU_EASTEU_17_06";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_EU_GENERAL_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_17_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_17_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_17_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_17_04";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_17_05";
        ChatDeliver = "SN_TALK_QNO_EU_EASTEU_17_07";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
