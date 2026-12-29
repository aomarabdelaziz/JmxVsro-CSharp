using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_CH_7 (QTUTORIAL2_CH_7.h / .cpp; the object 0xD2BA10, dynamic initializer sub_882380,
/// template Q001; C134): the Chinese tutorial end (<see cref="QTutorial2Step7"/>): NPC_CH_GENARAL
/// only shows the progress page; the dialog mission at NPC_CH_SOLDIER_SO1 (the CH_1 texts)
/// completes it, reward 0 exp. Overrides 22 and 70 (the shape) and 55.
/// </summary>
public sealed class QTUTORIAL2_CH_7() : QTutorial2Step7("QTUTORIAL2_CH_7")
{
    /// <summary>
    /// Slot 55 (0x8823F0): the previous step QTUTORIAL2_CH_6, country 0, level 1 (no party level),
    /// the general, the dialog mission at NPC_CH_SOLDIER_SO1 with the CH_1 texts (no m_dw11 store),
    /// the progress text and a reward without exp. 1; 0 (asserted) without the set-up blocks.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTUTORIAL2_CH_7::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= QuestCondition.FlagQuestLists;
        AchievementLimit = 1;
        PreQuests.Add("QTUTORIAL2_CH_6");
        cond.Flags |= QuestCondition.FlagCountry;
        cond.Country = 0;
        cond.Flags |= QuestCondition.FlagMinLevel;
        cond.MinLevel = 1;
        RetryAfterDrop = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_GENARAL";
        Npcs2.Add("NPC_CH_GENARAL");
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QTUTORIAL2_CH_1",
            NpcCodeName = "NPC_CH_SOLDIER_SO1",
            PayFlag = 1,
        };
        mission.Talks[0] = "SN_TALK_QTUTORIAL2_CH_1_05";
        mission.Talks[1] = "SN_TALK_QTUTORIAL2_CH_1_06";
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_CH_GENARAL_QS";
        TalkProgress = "SN_TALK_QTUTORIAL2_CH_7_01";
        RewardIndexCount = 0;
        AddReward(new QuestReward { Exp = 0 });
        return 1;
    }
}
