using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_LOTTERY_2 (QNO_CH_LOTTERY_2.h/.cpp, C137; the global g_QNO_CH_LOTTERY_2, dynamic initializer
/// sub_8929B0, template Q001): the lottery quest of NPC_CH_LOTTERY after QNO_CH_POTION_5 or
/// QNO_CH_EUROPE_3 (level 25, party level 35, holding one of their daily items): QNO_CH_BIGMAN_1
/// cleared (kind 9); the pay takes every ticket ITEM_QNO_CH_BIGMAN_1_01.
/// </summary>
public sealed class QNO_CH_LOTTERY_2() : BasicQuest("QNO_CH_LOTTERY_2")
{
    private const string Ticket = "ITEM_QNO_CH_BIGMAN_1_01";

    /// <summary>vf55 (0x892A20): the stores in the binary's order; the reward (slot 95 with 0): 1 when it loaded.</summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_LOTTERY_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        AnyPreQuests.Add("QNO_CH_POTION_5");
        AnyPreQuests.Add("QNO_CH_EUROPE_3");
        cond.Flags |= 1;
        cond.PartyLevel = 35;
        cond.MinLevel = 25;
        cond.Flags |= 4;
        cond.AnyItems.Add("ITEM_QNO_CH_POTION_5_04");
        cond.AnyItems.Add("ITEM_QNO_CH_POTION_5_05");
        cond.AnyItems.Add("ITEM_QNO_CH_POTION_5_06");
        cond.AnyItems.Add("ITEM_QNO_CH_EUROPE_3_04");
        cond.AnyItems.Add("ITEM_QNO_CH_EUROPE_3_05");
        cond.AnyItems.Add("ITEM_QNO_CH_EUROPE_3_06");
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_LOTTERY";
        Npcs2.Add("NPC_CH_LOTTERY");
        RewardChoices = 1;
        QuestMission9 mission = new()
        {
            Server = game.Quests.Server,
            Count = 1,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_CH_LOTTERY_2",
            QuestCodeName = "QNO_CH_BIGMAN_1",
        };
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_CH_LOTTERY_QS";
        TalkAccept = "SN_TALK_QNO_CH_LOTTERY_2_02";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x892EB0; the NPC, the event, the kind, the player). One NPC (handler 0). Kind 0: status 4
    /// page 1 "_01" (accept / deny); running (1 / 7 / 8): the first talk only marks the data started,
    /// closes the menu and updates the spots; later, holding a ticket: pay step 1, saved, then the
    /// reward window "_06" (page 3), or page 0 "_05" when slot 66 fails and the fail text is set;
    /// without a ticket page 0 "_04"; status 2: the reward window "_06" (page 3). Kind 1: the spots
    /// (the menu stays). Kind 2, status 4: page 1 (page 2 first): the accept starts the quest when
    /// PrepareQuestData gives 1 (slot 61, "_02"; another result returns), the deny shows "_03"; page 2
    /// closes the menu and updates the spots. Kind 2, another status: page 0 closes the menu and
    /// updates the spots; page 3 pays (pay step 1, saved, slot 65 with 1; logged on failures) and
    /// deletes every ticket stack (a failed deletion asserts: 0); then the menu closed, COMMON_END
    /// after a pay (m_dw48C) and the spots. The last call's result (the binary returns void).
    /// </summary>
    /// <remarks>
    /// Without a player 0; a running quest without quest data (the original writes through NULL)
    /// returns 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_2_01", Answers, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (pc.GetQuestData(ID) is not { } entry)
                    return 0;
                BasicQuestData data = new(entry.Data);
                if (data.Started != 1)
                {
                    data.Started = 1;
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                if (QuestScriptUtil.InquireItem(game, pc, Ticket, 2, 0) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_2_04", Answers, 0, 1, handler);
                }
                data.PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0 && TalkFail != null)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_2_05", Answers, 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_CH_LOTTERY_2_06", handler);
                menu.Page = 3;
                return nResult;
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_CH_LOTTERY_2_06", handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_2_03", Answers, 0, 1, handler);
                int nPrepared = pc.PrepareQuestData(game, ID);
                if (nPrepared != 1)
                    return nPrepared;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_LOTTERY_2_02", Answers, 0, 1, handler);
            }
            if (menu.Page != 2)
                return 0;
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        bool bPaid = false;
        uint dwPage = menu.Page;
        if (dwPage == 0)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (dwPage == 3)
        {
            if (pc.GetQuestData(ID) is not { } pay)
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
            }
            else
            {
                new BasicQuestData(pay.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) == 0)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                }
                else
                {
                    bPaid = true;
                    for (int nTotal = QuestScriptUtil.InquireItem(game, pc, Ticket, 2, -1); nTotal > 0;)
                    {
                        int nCount = QuestScriptUtil.InquireItem(game, pc, Ticket, 1, -1);
                        if (nCount == 0)
                            break;
                        int nSlot = QuestScriptUtil.InquireItem(game, pc, Ticket, 0, -1);
                        if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nCount, 0) != 1)
                        {
                            Diagnostics.AssertFail("CQNO_CH_LOTTERY_2::OnEvent01: ticket");
                            return 0;
                        }
                        nTotal -= nCount;
                    }
                }
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }
}
