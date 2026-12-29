using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_FLYSHIP1_2 (QNO_RM_FLYSHIP1_2.cpp; object g_QNO_RM_FLYSHIP1_2 0xD35EC0, dynamic
/// initializer sub_89C100, template Q001): after QNO_RM_FLYSHIP1_1 (level 72, party level 82) at
/// NPC_RM_FLYSHIP1; one deliver mission (kind 3) of ITEM_QNO_RM_FLYSHIP1_2_01 to NPC_RM_YOUNGWOMAN1.
/// Only SetupConfig is its own.
/// </summary>
public sealed class QNO_RM_FLYSHIP1_2() : BasicQuest("QNO_RM_FLYSHIP1_2")
{
    /// <summary>vf55 (0x89C170; C141): the stores in the binary's order; 1 when the reward loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_FLYSHIP1_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_FLYSHIP1_1");
        cond.Flags |= 1;
        cond.PartyLevel = 82;
        cond.MinLevel = 72;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_RM_FLYSHIP1";
        npcList.Npcs[1] = "NPC_RM_YOUNGWOMAN1";
        MissionNpcs.Add("NPC_RM_YOUNGWOMAN1");
        Npcs2.Add("NPC_RM_FLYSHIP1");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_RM_YOUNGWOMAN1",
            Contents = "SN_CON_QNO_RM_FLYSHIP1_2",
            DeliverCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_RM_FLYSHIP1_2_01";
        deliver.Talks[0] = "SN_TALK_QNO_RM_FLYSHIP1_2_07";
        deliver.Talks[1] = "SN_TALK_QNO_RM_FLYSHIP1_2_08";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_RM_FLYSHIP1_QS";
        TalkMenuTitles[1] = "SN_NPC_RM_YOUNGWOMAN1_QS";
        TalkProgress = "SN_TALK_QNO_RM_FLYSHIP1_2_01";
        TalkAccept = "SN_TALK_QNO_RM_FLYSHIP1_2_02";
        TalkNoReward = "SN_TALK_QNO_RM_FLYSHIP1_2_03";
        TalkFail = "SN_TALK_QNO_RM_FLYSHIP1_2_05";
        TalkCannot = "SN_TALK_QNO_RM_FLYSHIP1_2_04";
        TalkReward = "SN_TALK_QNO_RM_FLYSHIP1_2_09";
        ChatComplete = "SN_TALK_QNO_RM_FLYSHIP1_2_10";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
