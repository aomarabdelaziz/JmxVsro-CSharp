using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_2_2 (QNO_EU_HWAN_2_2.cpp; object g_QNO_EU_HWAN_2_2 0xD5E988, dynamic initializer sub_908600, template Q001): after QNO_EU_HWAN_2_1 (level and
/// party level 100) NPC_EU_GENERAL gives the quest; one dialog mission (kind 6) at NPC_EU_WITCH; the other slots are
/// CBasicQuest's.
/// </summary>
public sealed class QNO_EU_HWAN_2_2() : BasicQuest("QNO_EU_HWAN_2_2")
{
    /// <summary>
    /// vf55 (0x908670; C141): the stores in the binary's order (two NPCs, the mission NPC NPC_EU_WITCH, one
    /// dialog mission paid at once), then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_HWAN_2_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_HWAN_2_1");
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 100;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_GENERAL";
        npcList.Npcs[1] = "NPC_EU_WITCH";
        MissionNpcs.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_HWAN_2_2",
            PayFlag = 1,
        };
        dialog.Talks[0] = "SN_TALK_QNO_EU_HWAN_2_2_05";
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_EU_GENERAL_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_HWAN_2_2_01";
        TalkAccept = "SN_TALK_QNO_EU_HWAN_2_2_02";
        TalkNoReward = "SN_TALK_QNO_EU_HWAN_2_2_03";
        TalkCannot = "SN_TALK_QNO_EU_HWAN_2_2_04";
        ChatDeliver = "SN_TALK_QNO_EU_HWAN_2_2_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
