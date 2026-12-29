using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_EU_7 (QTUTORIAL2_EU_7_2.h / .cpp; the object 0xD2DAE0, dynamic initializer
/// sub_888320, template Q001; C137): the European tutorial end (<see cref="QTutorial2Step7"/>):
/// three NPCs (NPC_EU_ADVICE / 2 / 3), the dialog mission at NPC_EU_ADVICE3 with the EU_1 texts,
/// reward 0 exp; the start test of CQTUTORIAL2_EU_1 with the third NPC as quest giver. Overrides
/// 22 and 70 (the shape), 55 and 71.
/// </summary>
public sealed class QTUTORIAL2_EU_7() : QTutorial2Step7("QTUTORIAL2_EU_7")
{
    /// <summary>
    /// Slot 55 (vf55 0x888390; diffed with CQTUTORIAL2_CH_7's 0x8823F0): the previous step
    /// QTUTORIAL2_EU_6, country 1, level 1, the three NPCs (only the first in the second NPC list),
    /// the dialog mission at NPC_EU_ADVICE3 with the EU_1 texts, the menu titles per NPC, the
    /// progress text and a reward without exp, in the binary's order. 1; 0 (asserted) without the
    /// set-up blocks.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTUTORIAL2_EU_7::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= QuestCondition.FlagQuestLists;
        AchievementLimit = 1;
        PreQuests.Add("QTUTORIAL2_EU_6");
        cond.Flags |= QuestCondition.FlagCountry;
        cond.Country = 1;
        cond.Flags |= QuestCondition.FlagMinLevel;
        cond.MinLevel = 1;
        RetryAfterDrop = 1;
        npcList.Flags |= 1;
        npcList.Count = 3;
        npcList.Npcs[0] = "NPC_EU_ADVICE";
        npcList.Npcs[1] = "NPC_EU_ADVICE2";
        npcList.Npcs[2] = "NPC_EU_ADVICE3";
        Npcs2.Add("NPC_EU_ADVICE");
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QTUTORIAL2_EU_1",
            NpcCodeName = "NPC_EU_ADVICE3",
            PayFlag = 1,
        };
        mission.Talks[0] = "SN_TALK_QTUTORIAL2_EU_1_05";
        mission.Talks[1] = "SN_TALK_QTUTORIAL2_EU_1_06";
        Missions.Add(mission);
        TalkMenuTitles[0] = "SN_NPC_EU_ADVICE_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_ADVICE2_QS";
        TalkMenuTitles[2] = "SN_NPC_EU_ADVICE3_QS";
        TalkProgress = "SN_TALK_QTUTORIAL2_EU_7_01";
        RewardIndexCount = 0;
        AddReward(new QuestReward { Exp = 0 });
        return 1;
    }

    /// <summary>
    /// Slot 71 (vf71 0x888640; diffed with CQTUTORIAL2_EU_1's 0x882C10: one more NPC test):
    /// CBasicQuest::CanStartTutorial2 with the three NPCs.
    /// </summary>
    public override int CanStart(Game game, PlayerCharacter pc, GameObject? npc, int bTimerFree) =>
        CanStartTutorial2(game, pc, npc, bTimerFree, 3);
}
