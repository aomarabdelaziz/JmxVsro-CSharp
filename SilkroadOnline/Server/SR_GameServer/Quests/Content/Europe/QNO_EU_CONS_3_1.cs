using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_CONS_3_1 (QNO_EU_CONS_3_1.cpp; object g_QNO_EU_CONS_3_1 0xD3BBB8, dynamic initializer
/// sub_8A8750): the deliver quest after QNO_EU_CONS_3 (ITEM_QNO_EU_CONS_3_01 from NPC_EU_MERCHANT
/// to NPC_EU_SPECIAL). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_CONS_3_1() : BasicQuest("QNO_EU_CONS_3_1")
{
    /// <summary>
    /// vf55 (0x8A87C0; C141): the stores in the binary's order (the pre-quest QNO_EU_CONS_3, party
    /// level 4, minimum level 1, the two NPCs, one deliver mission at NPC_EU_SPECIAL with the talk
    /// count 1, four talks and a deliver talk), then the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_CONS_3_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_CONS_3");
        cond.Flags |= 1;
        cond.PartyLevel = 4;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_MERCHANT";
        npcList.Npcs[1] = "NPC_EU_SPECIAL";
        MissionNpcs.Add("NPC_EU_SPECIAL");
        Npcs2.Add("NPC_EU_MERCHANT");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_SPECIAL",
            Contents = "SN_CON_QNO_EU_CONS_3_1",
            DeliverCount = 1,
            PayFlag = 1,
            TalkCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_EU_CONS_3_01";
        deliver.Talks[0] = "SN_TALK_QNO_EU_CONS_3_1_06";
        deliver.Talks[1] = "SN_TALK_QNO_EU_CONS_3_1_06";
        deliver.Talks[2] = "SN_TALK_QNO_EU_CONS_3_1_06";
        deliver.Talks[3] = "SN_TALK_QNO_EU_CONS_3_1_08";
        deliver.DeliverTalks[0] = "SN_TALK_QNO_EU_CONS_3_1_07";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_EU_MERCHANT_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_SPECIAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_CONS_3_1_01";
        TalkAccept = "SN_TALK_QNO_EU_CONS_3_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_CONS_3_1_03";
        TalkCannot = "SN_TALK_QNO_EU_CONS_3_1_04";
        TalkFail = "SN_TALK_QNO_EU_CONS_3_1_05";
        ChatDeliver = "SN_TALK_QNO_EU_CONS_3_1_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
