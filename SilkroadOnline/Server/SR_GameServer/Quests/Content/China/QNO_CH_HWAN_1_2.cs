using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Taklamakan;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_2 (QNO_TQ_BAEKRYOUNG_16.cpp, C141; object g_QNO_CH_HWAN_1_2, dynamic initializer
/// sub_8F2E10, template Q001): after QNO_CH_HWAN_1_1 (level 95, party level 95) at NPC_CH_GENARAL: a
/// dialog mission (kind 6) at NPC_CH_SHAMAN. Only the set-up is its own.
/// </summary>
public sealed class QNO_CH_HWAN_1_2() : BasicQuest("QNO_CH_HWAN_1_2")
{
    /// <summary>vf55 (0x8F2E80; C141). The stores in the binary's order; 1 when the reward loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CH_HWAN_1_1");
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL";
        npcList.Npcs[1] = "NPC_CH_SHAMAN";
        MissionNpcs.Add("NPC_CH_SHAMAN");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_SHAMAN",
            Contents = "SN_CON_QNO_CH_HWAN_1_2",
            PayFlag = 1,
        };
        dialog.Talks[0] = "SN_TALK_QNO_CH_HWAN_1_2_05";
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_SHAMAN_QS";
        TalkProgress = "SN_TALK_QNO_CH_HWAN_1_2_01";
        TalkAccept = "SN_TALK_QNO_CH_HWAN_1_2_02";
        TalkNoReward = "SN_TALK_QNO_CH_HWAN_1_2_03";
        TalkCannot = "SN_TALK_QNO_CH_HWAN_1_2_04";
        ChatDeliver = "SN_TALK_QNO_CH_HWAN_1_2_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
