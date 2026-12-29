using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_HORSE_3 (QNO_EU_EASTEU_21.cpp, C141; object g_QNO_CA_HORSE_3 0xD42E90, dynamic
/// initializer sub_8B6130, template Q001): after QNO_CA_HORSE_2 (level 19, party level 29) at
/// NPC_CA_HORSE: one deliver mission (kind 3) of 30 ITEM_QNO_CA_HORSE_2_01 to NPC_CA_WAREHOUSE.
/// Only the configuration is its own.
/// </summary>
public sealed class QNO_CA_HORSE_3() : BasicQuest("QNO_CA_HORSE_3")
{
    /// <summary>vf55 (0x8B61A0): the stores in the binary's order; the reward (slot 95 with 0): 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_HORSE_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_HORSE_2");
        cond.Flags |= 1;
        cond.PartyLevel = 29;
        cond.MinLevel = 19;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CA_HORSE";
        npcList.Npcs[1] = "NPC_CA_WAREHOUSE";
        Answers[5] = "SN_TALK_COMMON_OK";
        MissionNpcs.Add("NPC_CA_WAREHOUSE");
        Npcs2.Add("NPC_CA_HORSE");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CA_WAREHOUSE",
            Contents = "SN_CON_QNO_CA_HORSE_3",
            DeliverCount = 1,
            PayFlag = 1,
        };
        deliver.DeliverItemCounts[0] = 30;
        deliver.DeliverItems[0] = "ITEM_QNO_CA_HORSE_2_01";
        deliver.Talks[0] = "SN_TALK_QNO_CA_HORSE_3_06";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CA_HORSE_QS";
        TalkMenuTitles[1] = "SN_NPC_CA_WAREHOUSE_QS";
        TalkProgress = "SN_TALK_QNO_CA_HORSE_3_01";
        TalkAccept = "SN_TALK_QNO_CA_HORSE_3_02";
        TalkNoReward = "SN_TALK_QNO_CA_HORSE_3_03";
        TalkCannot = "SN_TALK_QNO_CA_HORSE_3_04";
        TalkFail = "SN_TALK_QNO_CA_HORSE_3_05";
        ChatDeliver = "SN_TALK_QNO_CA_HORSE_3_07";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
