using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_WITCH_1_1 (QNO_EU_WITCH_1_1.cpp; object g_QNO_EU_WITCH_1_1 0xD45FC8, dynamic initializer
/// sub_8C00D0, template Q001): the deliver quest after QNO_EU_WITCH_1 (60 ITEM_QNO_EU_WITCH_1_01
/// from NPC_EU_WITCH to NPC_EU_GENERAL). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_WITCH_1_1() : BasicQuest("QNO_EU_WITCH_1_1")
{
    /// <summary>
    /// vf55 (0x8C0140; C141): the stores in the binary's order (the pre-quest QNO_EU_WITCH_1, party
    /// level 25, minimum level 14, the two NPCs, one deliver mission at NPC_EU_GENERAL), then the
    /// reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_WITCH_1_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_WITCH_1");
        cond.Flags |= 1;
        cond.PartyLevel = 25;
        cond.MinLevel = 14;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        npcList.Npcs[1] = "NPC_EU_GENERAL";
        MissionNpcs.Add("NPC_EU_GENERAL");
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_GENERAL",
            Contents = "SN_CON_QNO_EU_WITCH_1_1",
            DeliverCount = 1,
            PayFlag = 1,
        };
        deliver.DeliverItemCounts[0] = 60;
        deliver.DeliverItems[0] = "ITEM_QNO_EU_WITCH_1_01";
        deliver.Talks[0] = "SN_TALK_QNO_EU_WITCH_1_1_07";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_EU_WITCH_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_WITCH_1_1_01";
        TalkAccept = "SN_TALK_QNO_EU_WITCH_1_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_WITCH_1_1_03";
        TalkCannot = "SN_TALK_QNO_EU_WITCH_1_1_04";
        TalkFail = "SN_TALK_QNO_EU_WITCH_1_1_05";
        TalkReward = "SN_TALK_QNO_EU_WITCH_1_1_07";
        ChatDeliver = "SN_TALK_QNO_EU_WITCH_1_1_08";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
