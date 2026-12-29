using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_LOTTERY_1 (QNO_CH_LOTTERY_1.h/.cpp, C137; the global g_QNO_CH_LOTTERY_1 0xD30F30, dynamic
/// initializer sub_892500, template Q001): the lottery talk at NPC_CH_LOTTERY after QNO_WC_FERRY4_1
/// (level 25, party level 35, holding ITEM_QNO_WC_FERRY4_1_01). No missions and no reward: the talk
/// itself closes the quest (achievement, saved, slot 62).
/// </summary>
public sealed class QNO_CH_LOTTERY_1() : BasicQuest("QNO_CH_LOTTERY_1")
{
    private static readonly string[] s_answer02 = ["SN_TALK_QNO_CH_LOTTERY_1_02"];
    private static readonly string[] s_answer04 = ["SN_TALK_QNO_CH_LOTTERY_1_04"];

    /// <summary>vf55 (0x892570): the stores in the binary's order; no NPC in m_vecNPC2, no mission, no reward. 1.</summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_LOTTERY_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_WC_FERRY4_1");
        cond.Flags |= 1;
        cond.PartyLevel = 35;
        cond.MinLevel = 25;
        cond.Flags |= 4;
        cond.AllItems.Add("ITEM_QNO_WC_FERRY4_1_01");
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_LOTTERY";
        TalkMenuTitle = "SN_NPC_CH_LOTTERY_QS";
        return 1;
    }

    /// <summary>
    /// vf22 (0x8926E0; the NPC, the event, the kind, the player). One NPC (handler 0). Kind 0: status 4
    /// page 10 "_01" (the answer "_02"); status 2 page 3 "_06" (the answer Answers[5]). Kind 1: the menu
    /// closed and the spots. Kind 2, status 4: page 10 -> 20 "_03" (the answer "_04"); 20 -> 1 "_05"
    /// (accept / deny); page 1 (page 2 first): a deny gives page 11 "_07"; the accept closes the quest
    /// (SaveClearQuestNow, then the achievement, saved and slot 62) and shows "_06"; page 2 "_08" as an
    /// event message, then closed and the spots; page 11 closed and the spots. The last call's result
    /// (the binary returns void), 0 otherwise.
    /// </summary>
    /// <remarks>The original asks for the quest data and does not read it (left out). Without a player 0.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        GameServer.Events.QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_1_01", s_answer02, 1, handler);
            }
            byte byStatus0 = pc.GetQuestStatus(ID);
            if (byStatus0 != 2)
                return byStatus0;
            menu.Page = 3;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_1_06", Answers, 5, 1, handler);
        }
        if (nKind == 1)
        {
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        if (nKind != 2)
            return 0;
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 4)
            return byStatus;
        switch (menu.Page)
        {
            case 1:
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                {
                    menu.Page = 11;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_1_07", Answers, 0, 1, handler);
                }
                if (pc.SaveClearQuestNow(game, ID) != 0)
                {
                    pc.AddQuestAchievementCount(game, ID);
                    pc.SaveQuestNow(game, ID);
                    CloseQuest(game, pc);
                }
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_1_06", Answers, 0, 1, handler);
            }
            case 2:
                pc.SendQuestEventMessage("SN_TALK_QNO_CH_LOTTERY_1_08");
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 10:
                menu.Page = 20;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_1_03", s_answer04, 1, handler);
            case 11:
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 20:
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_1_05", Answers, 1, 2, handler);
            default:
                return 0;
        }
    }
}
