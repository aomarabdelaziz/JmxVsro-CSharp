using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_OLDWOMAN_7 (QNO_RM_OLDWOMAN_7.cpp; object g_QNO_RM_OLDWOMAN_7 0xD38A80, dynamic
/// initializer sub_8A44C0, template Q001): after QNO_RM_OLDWOMAN_6 (level 79, party level 89) at
/// NPC_RM_SLAVE2; one deliver mission (kind 3) of ITEM_QNO_RM_OLDWOMAN_7_01 to NPC_RM_OLDWOMAN.
/// Only SetupConfig is its own.
/// </summary>
public sealed class QNO_RM_OLDWOMAN_7() : BasicQuest("QNO_RM_OLDWOMAN_7")
{
    /// <summary>vf55 (0x8A4530; C141): the stores in the binary's order; 1 when the reward loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_7::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_OLDWOMAN_6");
        cond.Flags |= 1;
        cond.PartyLevel = 89;
        cond.MinLevel = 79;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_RM_SLAVE2";
        npcList.Npcs[1] = "NPC_RM_OLDWOMAN";
        MissionNpcs.Add("NPC_RM_OLDWOMAN");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_RM_OLDWOMAN",
            Contents = "SN_CON_QNO_RM_OLDWOMAN_7",
            PayFlag = 1,
            DeliverCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_RM_OLDWOMAN_7_01";
        deliver.Talks[0] = "SN_TALK_QNO_RM_OLDWOMAN_7_10";
        deliver.Talks[1] = "SN_TALK_QNO_RM_OLDWOMAN_7_06";
        deliver.Talks[2] = "SN_TALK_QNO_RM_OLDWOMAN_7_08";
        deliver.Talks[3] = "SN_TALK_QNO_RM_OLDWOMAN_7_08";
        deliver.TalkCount = 1;
        deliver.DeliverTalks[0] = "SN_TALK_QNO_RM_OLDWOMAN_7_07";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_RM_SLAVE2_QS";
        TalkMenuTitles[1] = "SN_NPC_RM_OLDWOMAN_QS";
        TalkProgress = "SN_TALK_QNO_RM_OLDWOMAN_7_01";
        TalkAccept = "SN_TALK_QNO_RM_OLDWOMAN_7_02";
        TalkNoReward = "SN_TALK_QNO_RM_OLDWOMAN_7_03";
        TalkFail = "SN_TALK_QNO_RM_OLDWOMAN_7_05";
        TalkCannot = "SN_TALK_QNO_RM_OLDWOMAN_7_04";
        ChatDeliver = "SN_TALK_QNO_RM_OLDWOMAN_7_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
