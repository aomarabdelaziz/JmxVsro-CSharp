using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_PRIEST1_1 (QNO_WC_PRIEST1_1.h/.cpp; the global g_QNO_WC_PRIEST1_1 0xD35688, dynamic
/// initializer sub_898050, template Q001): level 11 (party level 21) at NPC_WC_PRIEST1: kill 30
/// MOB_WC_HYUNGNO / _CLON (kind 2). The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_WC_PRIEST1_1() : BasicQuest("QNO_WC_PRIEST1_1")
{
    /// <summary>
    /// vf55 (0x8980C0; C141): the quest lists flag, the achievement limit 1, level 11 (party level
    /// 21), the NPC NPC_WC_PRIEST1 (list, m_vecNPC2), one reward choice, the kill mission (m_dw149
    /// 30), the talk menu title and texts (SN_TALK_QNO_WC_PRIEST1_2 .. 7), then the reward (slot 95
    /// with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_PRIEST1_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 21;
        cond.MinLevel = 11;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_WC_PRIEST1";
        Npcs2.Add("NPC_WC_PRIEST1");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_WC_PRIEST1_1",
            MonsterCount = 2,
            Dw149 = 30,
        };
        kill.Monsters[0] = "MOB_WC_HYUNGNO";
        kill.Monsters[1] = "MOB_WC_HYUNGNO_CLON";
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_WC_PRIEST1_QS";
        TalkProgress = "SN_TALK_QNO_WC_PRIEST1_2";
        TalkAccept = "SN_TALK_QNO_WC_PRIEST1_3";
        TalkNoReward = "SN_TALK_QNO_WC_PRIEST1_4";
        TalkCannot = "SN_TALK_QNO_WC_PRIEST1_5";
        TalkReward = "SN_TALK_QNO_WC_PRIEST1_6";
        ChatComplete = "SN_TALK_QNO_WC_PRIEST1_7";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
