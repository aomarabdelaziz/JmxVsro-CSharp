using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_GORIA_3 (QNO_CA_GORIA_3.cpp; object g_QNO_CA_GORIA_3, dynamic initializer sub_8C0B00,
/// template Q001): after QNO_CA_GORIA_2 at NPC_CA_HUNTER, one dialog mission at
/// NPC_CA_SOLDIER_EA1. Only SetupConfig is its own.
/// </summary>
public sealed class QNO_CA_GORIA_3() : BasicQuest("QNO_CA_GORIA_3")
{
    /// <summary>
    /// vf55 (0x8C0B70; C141): the stores in the binary's order (party level 40, minimum level 29,
    /// the two NPCs, one dialog mission at NPC_CA_SOLDIER_EA1), then the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_GORIA_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_GORIA_2");
        cond.Flags |= 1;
        cond.PartyLevel = 40;
        cond.MinLevel = 29;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CA_HUNTER";
        npcList.Npcs[1] = "NPC_CA_SOLDIER_EA1";
        MissionNpcs.Add("NPC_CA_SOLDIER_EA1");
        Npcs2.Add("NPC_CA_HUNTER");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CA_SOLDIER_EA1",
            Contents = "SN_CON_QNO_CA_GORIA_3",
        };
        dialog.Talks[0] = "SN_TALK_QNO_CA_GORIA_3_05";
        dialog.Talks[1] = "SN_TALK_QNO_CA_GORIA_3_06";
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_CA_HUNTER_QS";
        TalkMenuTitles[1] = "SN_NPC_CA_SOLDIER_EA1_QS";
        TalkProgress = "SN_TALK_QNO_CA_GORIA_3_01";
        TalkAccept = "SN_TALK_QNO_CA_GORIA_3_02";
        TalkNoReward = "SN_TALK_QNO_CA_GORIA_3_03";
        TalkCannot = "SN_TALK_QNO_CA_GORIA_3_04";
        TalkReward = "SN_TALK_QNO_CA_GORIA_3_07";
        ChatDeliver = "SN_TALK_QNO_CA_GORIA_3_08";
        ChatComplete = "SN_TALK_QNO_CA_GORIA_3_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
