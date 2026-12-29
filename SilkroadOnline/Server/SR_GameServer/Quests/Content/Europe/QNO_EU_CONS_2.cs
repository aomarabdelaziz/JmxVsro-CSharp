using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_CONS_2 (QNO_EU_CONS_2.cpp; object g_QNO_EU_CONS_2 0xD3B640, dynamic initializer
/// sub_8A8420): a deliver quest (ITEM_QNO_EU_CONS_2_01 from NPC_EU_POTION to NPC_EU_MERCHANT).
/// Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_CONS_2() : BasicQuest("QNO_EU_CONS_2")
{
    /// <summary>
    /// vf55 (0x8A8490; C141): the stores in the binary's order (party level 4, minimum level 1, the
    /// two NPCs, one deliver mission at NPC_EU_MERCHANT), then the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_CONS_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 4;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_POTION";
        npcList.Npcs[1] = "NPC_EU_MERCHANT";
        MissionNpcs.Add("NPC_EU_MERCHANT");
        Npcs2.Add("NPC_EU_POTION");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_MERCHANT",
            Contents = "SN_CON_QNO_EU_CONS_2",
            DeliverCount = 1,
            PayFlag = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_EU_CONS_2_01";
        deliver.Talks[0] = "SN_TALK_QNO_EU_CONS_2_05";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_EU_POTION_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_MERCHANT_QS";
        TalkProgress = "SN_TALK_QNO_EU_CONS_2_01";
        TalkAccept = "SN_TALK_QNO_EU_CONS_2_02";
        TalkNoReward = "SN_TALK_QNO_EU_CONS_2_03";
        TalkCannot = "SN_TALK_QNO_EU_CONS_2_04";
        TalkFail = "SN_TALK_QNO_EU_CONS_2_07";
        ChatDeliver = "SN_TALK_QNO_EU_CONS_2_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
