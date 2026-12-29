using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_OLDWOMAN_3 (QNO_RM_OLDWOMAN_3.cpp; object g_QNO_RM_OLDWOMAN_3 0xD374A0, dynamic
/// initializer sub_89ECA0, template Q001): after QNO_RM_OLDWOMAN_2 (level 79, party level 89, job
/// 2) at NPC_RM_VILLAGECHIEF; one dialog mission (kind 6) at NPC_KT_MINISTER. Only SetupConfig is
/// its own.
/// </summary>
public sealed class QNO_RM_OLDWOMAN_3() : BasicQuest("QNO_RM_OLDWOMAN_3")
{
    /// <summary>vf55 (0x89ED10; C141): the stores in the binary's order; 1 when the reward loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_OLDWOMAN_2");
        cond.Flags |= 1;
        cond.PartyLevel = 89;
        cond.MinLevel = 79;
        cond.Flags |= 0x1000;
        cond.Job = 2;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_RM_VILLAGECHIEF";
        npcList.Npcs[1] = "NPC_KT_MINISTER";
        MissionNpcs.Add("NPC_KT_MINISTER");
        Npcs2.Add("NPC_RM_VILLAGECHIEF");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_KT_MINISTER",
            Contents = "SN_CON_QNO_RM_OLDWOMAN_3_01",
            TalkCount = 2,
        };
        dialog.Talks[0] = "SN_TALK_QNO_RM_OLDWOMAN_3_05";
        dialog.Talks[1] = "SN_TALK_QNO_RM_OLDWOMAN_3_10";
        dialog.Talks[2] = "SN_TALK_QNO_RM_OLDWOMAN_3_07";
        dialog.Talks[3] = "SN_TALK_QNO_RM_OLDWOMAN_3_09";
        dialog.Talks[10] = "SN_TALK_QNO_RM_OLDWOMAN_3_06";
        dialog.Talks[11] = "SN_TALK_QNO_RM_OLDWOMAN_3_08";
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_RM_VILLAGECHIEF_QS";
        TalkMenuTitles[1] = "SN_NPC_KT_MINISTER_QS";
        TalkProgress = "SN_TALK_QNO_RM_OLDWOMAN_3_01";
        TalkAccept = "SN_TALK_QNO_RM_OLDWOMAN_3_02";
        TalkNoReward = "SN_TALK_QNO_RM_OLDWOMAN_3_03";
        ChatDeliver = "SN_TALK_QNO_RM_OLDWOMAN_3_12";
        TalkCannot = "SN_TALK_QNO_RM_OLDWOMAN_3_04";
        TalkReward = "SN_TALK_QNO_RM_OLDWOMAN_3_11";
        ChatComplete = "SN_TALK_QNO_RM_OLDWOMAN_3_13";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
