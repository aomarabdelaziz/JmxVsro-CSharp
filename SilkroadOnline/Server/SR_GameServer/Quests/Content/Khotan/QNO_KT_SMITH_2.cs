using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Khotan;

/// <summary>
/// CQNO_KT_SMITH_2 (QNO_KT_SMITH_3.h/.cpp, C134; the global g_QNO_KT_SMITH_2 0xD3AB50, dynamic
/// initializer sub_8A7490, template Q001): after QNO_KT_ACCESSORY_1 (achievement count 3), level 55
/// (party level 68) at NPC_KT_SMITH: one gather mission (kind 1) of 100 ITEM_QNO_KT_SMITH_2_01 from
/// MOB_TK_DEVILEYE / _CLON (20 %). The offer has two choices (the answers 3 / 4 are the quest's _02 /
/// _04): accepting also reopens QNO_KT_ACCESSORY_2 / _3, the other choice reopens this quest and
/// QNO_KT_SMITH_3. The drop reopens QNO_KT_ACCESSORY_2 / _3 (status 4).
/// </summary>
public sealed class QNO_KT_SMITH_2() : BasicQuest("QNO_KT_SMITH_2")
{
    /// <summary>
    /// vf55 (0x8A7500): the stores in the binary's order (no country flag; the answers 3 / 4 of the
    /// offer replaced by the quest's _02 / _04); the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_KT_SMITH_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_KT_ACCESSORY_1");
        PreQuestCounts[0] = 3;
        cond.Flags |= 1;
        cond.PartyLevel = 68;
        cond.MinLevel = 55;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_KT_SMITH";
        Npcs2.Add("NPC_KT_SMITH");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_KT_SMITH",
            Contents = "SN_CON_QNO_KT_SMITH_2",
            MonsterCount = 2,
            ItemNeed = 100,
            ItemCodeName = "ITEM_QNO_KT_SMITH_2_01",
        };
        gather.DropRatios[0] = 20.0f;
        gather.DropRatios[1] = 20.0f;
        gather.Monsters[0] = "MOB_TK_DEVILEYE";
        gather.Monsters[1] = "MOB_TK_DEVILEYE_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_KT_SMITH_QS";
        TalkProgress = "SN_TALK_QNO_KT_SMITH_2_03";
        TalkAccept = "SN_TALK_QNO_KT_SMITH_2_06";
        TalkNoReward = "SN_TALK_QNO_KT_SMITH_2_07";
        TalkCannot = "SN_TALK_QNO_KT_SMITH_2_08";
        TalkReward = "SN_TALK_QNO_KT_SMITH_2_09";
        ChatComplete = "SN_TALK_QNO_KT_SMITH_2_10";
        Answers[3] = "SN_TALK_QNO_KT_SMITH_2_02";
        Answers[4] = "SN_TALK_QNO_KT_SMITH_2_04";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8A77A0; the NPC, the event, the kind, the player). Kind 0: status 4 the offer "_01" with
    /// the two choices (page 1); running: the first talk only marks Started (not saved) and closes the
    /// menu, later ones the reward window (page 4, the pay step 1 saved) or the cannot / fail text
    /// (page 0); status 2 the reward window. Kind 1: the spots. Kind 2, status 4: page 1 choice 5 the
    /// progress page with accept / deny (page 2), the other choice "_05" (page 3) and this quest and
    /// QNO_KT_SMITH_3 reopened; page 2 accept (choice 5) prepares and starts the quest with the accept
    /// text and reopens QNO_KT_ACCESSORY_2 / _3 (deny: the no-reward text); page 3 closes. Kind 2
    /// otherwise: page 4 pays (slot 65 with 1; logged on failures), every page closes the menu (the end
    /// chat after a pay) and refreshes the spots.
    /// </summary>
    /// <remarks>Without a player 0; a running quest without quest data (the original writes through NULL) returns 0.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        int nResult = 0;
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_KT_SMITH_2_01", Answers, 3, 2, handler);
            }
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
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
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, TalkCannot, Answers, 0, 1, handler);
                }
                data.PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, TalkFail, Answers, 0, 1, handler);
                }
                nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                menu.Page = 4;
                return nResult;
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 4;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            switch (menu.Page)
            {
                case 1:
                {
                    uint dwResponse = menu.Response;
                    menu.Page = 2;
                    if (dwResponse == 5)
                        return QuestScriptUtil.ShowMenu(pc, ID, TalkProgress, Answers, 1, 2, handler);
                    QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_KT_SMITH_2_05", Answers, 0, 1, handler);
                    menu.Page = 3;
                    if (!Smith2Reopen(game, pc, ID, ID, ref nResult))
                        return nResult;
                    uint dwSmith3 = game.Quests.Server.GetQuestIDByCodeName("QNO_KT_SMITH_3");
                    Smith2Reopen(game, pc, dwSmith3, dwSmith3, ref nResult);
                    return nResult;
                }
                case 2:
                {
                    uint dwResponse = menu.Response;
                    menu.Page = 3;
                    if (dwResponse != 5)
                        return QuestScriptUtil.ShowMenu(pc, ID, TalkNoReward, Answers, 0, 1, handler);
                    if (pc.PrepareQuestData(game, ID) == 1)
                    {
                        StartQuest(game, pc);
                        QuestScriptUtil.ShowMenu(pc, ID, TalkAccept, Answers, 0, 1, handler);
                    }
                    uint dwAccessory2 = game.Quests.Server.GetQuestIDByCodeName("QNO_KT_ACCESSORY_2");
                    if (!Smith2Reopen(game, pc, dwAccessory2, dwAccessory2, ref nResult))
                        return nResult;
                    uint dwAccessory3 = game.Quests.Server.GetQuestIDByCodeName("QNO_KT_ACCESSORY_3");
                    Smith2Reopen(game, pc, dwAccessory3, dwAccessory3, ref nResult);
                    return nResult;
                }
                case 3:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                default:
                    return unchecked((int)(menu.Page - 3));
            }
        }
        bool bPaid = false;
        if (menu.Page == 4)
        {
            if (pc.GetQuestData(ID) is { } pay)
            {
                new BasicQuestData(pay.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
            }
            else
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf63 (0x8A7D60; nArg is not read): CBasicQuest::DropQuest without the script, the timers and the
    /// block reset: a ready quest unregisters the handlers of the gather (kind 1: the events 4, 9, 15,
    /// 21, 32, 33, 59, then every stack of the item taken; a failed deletion asserts and ends the slot)
    /// and kill (kind 2: event 4) missions; another kind asserts and the loop goes on. Then the
    /// achievement (CountAchievement), status 6, QNO_KT_ACCESSORY_2 / _3 back to status 4, saved,
    /// logged 202. 0.
    /// </summary>
    /// <remarks>Without the player's quest data the handlers are skipped (the original reads them through NULL).</remarks>
    public override int DropQuest(Game game, PlayerCharacter pc, int nArg)
    {
        if (Ready != 0 && pc.GetQuestData(ID) is { } entry)
        {
            foreach (QuestMission head in Missions)
            {
                if (head.Kind == QuestMissionKind.GatherFromMonster && head is QuestMission1 gather)
                {
                    UnregisterMissionHandler(pc, QuestMissionKind.GatherFromMonster, entry);
                    if (!DeleteItemStacks(game, pc, gather.ItemCodeName, 0))
                    {
                        Diagnostics.AssertFail("CQNO_KT_SMITH_2::DropQuest: the items of " + CodeName);
                        return 0;
                    }
                }
                else if (head.Kind == QuestMissionKind.KillMonster)
                {
                    pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event04));
                }
                else
                {
                    Diagnostics.AssertFail("CQNO_KT_SMITH_2::DropQuest: mission kind " + head.Kind);
                }
            }
        }
        if (Condition is { CountAchievement: 1 })
            pc.AddQuestAchievementCount(game, ID);
        pc.UpdateQuestStatus(game, ID, 6, false, true);
        pc.SaveQuestNow(game, ID);
        uint dwAccessory2 = game.Quests.Server.GetQuestIDByCodeName("QNO_KT_ACCESSORY_2");
        uint dwAccessory3 = game.Quests.Server.GetQuestIDByCodeName("QNO_KT_ACCESSORY_3");
        pc.UpdateQuestStatus(game, dwAccessory2, 4, false, true);
        pc.SaveQuestNow(game, dwAccessory2);
        pc.UpdateQuestStatus(game, dwAccessory3, 4, false, true);
        pc.SaveQuestNow(game, dwAccessory3);
        game.Quests.Server.LogChar(pc, 202, ID, 0);
        return 0;
    }

    /// <summary>
    /// Smith2Reopen (inlined in vf22): a closed quest of the player reopened: when
    /// PrepareClosedQuestData gives 1, the quest data of <paramref name="dwDataQuest"/> must exist
    /// (else the assert ends the talk: false), then status 5 is stored (flag 1) and saved.
    /// <paramref name="nResult"/>: the last call's result.
    /// </summary>
    private static bool Smith2Reopen(Game game, PlayerCharacter pc, uint dwQuest, uint dwDataQuest, ref int nResult)
    {
        nResult = pc.PrepareClosedQuestData(game, dwQuest);
        if (nResult != 1)
            return true;
        if (pc.GetQuestData(dwDataQuest) == null)
        {
            Diagnostics.AssertFail("CQNO_KT_SMITH_2: no quest data of " + dwDataQuest);
            nResult = 0;
            return false;
        }
        pc.UpdateQuestStatus(game, dwQuest, 5, false, true);
        nResult = pc.SaveQuestNow(game, dwQuest) ? 1 : 0;
        return true;
    }
}
