using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_OLDWOMAN_4 (QNO_RM_OLDWOMAN_4.cpp; object g_QNO_RM_OLDWOMAN_4 0xD37A18, dynamic
/// initializer sub_89F060, template Q001; C134): after QNO_RM_OLDWOMAN_3 (level 79, party level 89,
/// job 2) at NPC_RM_VILLAGECHIEF; three dialog missions (kind 6) at NPC_RM_SLAVE2 (it pays the quest:
/// pay flag 1), NPC_RM_SLAVE1 and NPC_RM_SLAVE3 (two pages each). Its talk (slot 22) is an older copy
/// of CBasicQuest::OnEvent01 (no script, no real-time repeat test; the reward is a menu with the
/// REWARD answer); its dialog missions run in its own slots 85 / 103 (a copy of
/// CMissionDialog::OnEvent01 without the NPC list and the reward window of the last page).
/// </summary>
public sealed class QNO_RM_OLDWOMAN_4() : BasicQuest("QNO_RM_OLDWOMAN_4")
{
    /// <summary>s_pszOldwoman4OK: the only answer of the not-ready and the last pages.</summary>
    private const string Oldwoman4Ok = "SN_TALK_COMMON_OK";

    /// <summary>vf55 (0x89F0D0): the stores in the binary's order; the three dialog missions in a loop over RewardChoices (3).</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_OLDWOMAN_3");
        cond.Flags |= 1;
        cond.PartyLevel = 89;
        cond.MinLevel = 79;
        cond.Flags |= 0x1000;
        cond.Job = 2;
        npcList.Flags |= 1;
        npcList.Count = 4;
        npcList.Npcs[0] = "NPC_RM_VILLAGECHIEF";
        npcList.Npcs[1] = "NPC_RM_SLAVE2";
        npcList.Npcs[2] = "NPC_RM_SLAVE1";
        npcList.Npcs[3] = "NPC_RM_SLAVE3";
        MissionNpcs.Add("NPC_RM_SLAVE2");
        MissionNpcs.Add("NPC_RM_SLAVE1");
        MissionNpcs.Add("NPC_RM_SLAVE3");
        RewardChoices = 3;
        for (int i = 0; i < (int)RewardChoices; ++i)
        {
            QuestMission6 dialog = new()
            {
                Server = game.Quests.Server,
                Index = (byte)i,
                QuestID = ID,
            };
            if (i == 0)
            {
                dialog.PayFlag = 1;
                dialog.NpcCodeName = "NPC_RM_SLAVE2";
                dialog.Talks[0] = "SN_TALK_QNO_RM_OLDWOMAN_4_09";
                dialog.Dw6B = 1;
            }
            else if (i == 1)
            {
                dialog.Talks[0] = "SN_TALK_QNO_RM_OLDWOMAN_4_05";
                dialog.Talks[1] = "SN_TALK_QNO_RM_OLDWOMAN_4_06";
                dialog.Dw6B = 0;
                dialog.NpcCodeName = "NPC_RM_SLAVE1";
            }
            else
            {
                dialog.Talks[0] = "SN_TALK_QNO_RM_OLDWOMAN_4_07";
                dialog.Talks[1] = "SN_TALK_QNO_RM_OLDWOMAN_4_08";
                dialog.Dw6B = 0;
                dialog.NpcCodeName = "NPC_RM_SLAVE3";
            }
            dialog.Contents = "SN_CON_QNO_RM_OLDWOMAN_4";
            Missions.Add(dialog);
        }
        TalkMenuTitles[0] = "SN_NPC_RM_VILLAGECHIEF_QS";
        TalkMenuTitles[1] = "SN_NPC_RM_SLAVE2_QS";
        TalkMenuTitles[2] = "SN_NPC_RM_SLAVE1_QS";
        TalkMenuTitles[3] = "SN_NPC_RM_SLAVE3_QS";
        TalkProgress = "SN_TALK_QNO_RM_OLDWOMAN_4_01";
        TalkAccept = "SN_TALK_QNO_RM_OLDWOMAN_4_02";
        TalkNoReward = "SN_TALK_QNO_RM_OLDWOMAN_4_03";
        TalkCannot = "SN_TALK_QNO_RM_OLDWOMAN_4_04";
        ChatDeliver = "SN_TALK_QNO_RM_OLDWOMAN_4_10";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>Slot 36 (nullsub_6 0x92F270): eax is not set in the original; 0 here.</summary>
    public override int OnEvent20(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 22 (vf22 0x89F470; the NPC, event, the answer kind, the player). CBasicQuest::OnEvent01
    /// without the script talk and without the real-time repeat test (0x100000): the NPC's index
    /// picks the handler; the mission talks (slot 85) first. Kind 0: status 4 the repeat text (page
    /// 2) when the repeat count is used up, the party text (page 2) when the party condition fails,
    /// else the progress (or counted accept) text with ACCEPT / DENY (page 1); running: with a reward
    /// the pay step 1, saved, and the reward text as a menu with REWARD (page 3) when CanPayQuest
    /// passes, else the fail text (page 0); without one the "cannot" text (page 0); status 2 the
    /// reward menu (page 3). Kind 1: the spots. Kind 2: as CBasicQuest (page 2 sends the deliver
    /// chat and closes the menu and refreshes the spots twice, as the original).
    /// </summary>
    /// <remarks>
    /// The original returns void (eax is the last call's result; 0 on the paths that end on a test).
    /// It writes the pay step without a test on the quest data: 0 here without it. Without a player: 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc || NpcList is not { } npcList || Condition is not { } cond)
            return 0;
        int nNPC = 0;
        if (npcList.Count > 0)
            nNPC = FindNPCIndex(obj);
        QuestMenuContext menu = pc.Menu;
        if (OnMissionTalk(game, obj, nEvent, nKind, pc) == 0)
            return 0;
        QuestEventRegistration? handler = NpcHandlerAt(nNPC);
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                if (cond.RepeatMax > 0 && cond.RepeatLeft == 0)
                {
                    menu.Page = 2;
                    return ShowQuestMenu(pc, TalkRepeat, 0, 1, handler);
                }
                if (DivideType == 1 && CheckParty(game, pc) == 0)
                {
                    menu.Page = 2;
                    return ShowQuestMenu(pc, TalkParty, 0, 1, handler);
                }
                menu.Page = 1;
                if (cond.AcceptTextCounted == 1 && pc.GetQuestAchievementCount(ID) != 0)
                    return ShowQuestMenu(pc, TalkStarted, 1, 2, handler);
                return ShowQuestMenu(pc, TalkProgress, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return ShowQuestMenu(pc, TalkCannot, 0, 1, handler);
                }
                if (pc.GetQuestData(ID) is not { } entry)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return ShowQuestMenu(pc, TalkFail, 0, 1, handler);
                }
                int nResult = ShowQuestMenu(pc, TalkReward, 5, 1, handler);
                menu.Page = 3;
                return nResult;
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            menu.Page = 3;
            return ShowQuestMenu(pc, TalkReward, 5, 1, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return 0;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return ShowQuestMenu(pc, TalkNoReward, 0, 1, handler);
            byte byKinds = GetMissionKinds(pc);
            bool bDeliver = (byKinds & 1) != 0;
            if ((byKinds & 1) != 0 || (byKinds & 0xA) != 0)
            {
                byte byResult = GiveMissionItems(game, pc, NpcHandlers01[0], byKinds);
                if (byResult == 1)
                {
                    if (bDeliver && ChatDeliver != null)
                        pc.SendQuestEventMessage(ChatDeliver);
                }
                else if (byResult == 2)
                {
                    return 0;
                }
            }
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 2:
                if (ChatDeliver != null)
                    pc.SendQuestEventMessage(ChatDeliver);
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
            {
                if (pc.GetQuestData(ID) is { } payEntry)
                {
                    new BasicQuestData(payEntry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (PayQuest(game, pc, obj, 1) != 0)
                        bPaid = true;
                    else
                        game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{ID}] - >{pc.Name}");
                }
                break;
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// Slot 85 (vf85 0x89FA50; the NPC, event, kind, the player). 0 when the NPC is none of the
    /// quest's. The first dialog mission (kind 6) of the NPC (CompareText) gets the NPC's handler
    /// (NpcHandlers01[Index + 1]) and slot 103. Not done: the menu closed and the spots unless the
    /// page is 9, 10 or 40. Done: the paying mission (pay flag 1) sets the pay step 1, saves and pays
    /// (slot 65 with 1; COMMON_END, the menu closed, the spots; a failure is logged); another marks
    /// the data started (1), saves, closes the menu, the spots and slot 69 (0, 1). 0 after a dialog
    /// mission, 1 when none of the NPC was found.
    /// </summary>
    /// <remarks>The original does not test the quest data of a done mission; 0 here without it.</remarks>
    public override int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        if (pc == null || NpcList is not { } npcList)
            return 0;
        QuestMenuContext menu = pc.Menu;
        if (npcList.Count <= 0 || FindNPCIndex(npc) >= npcList.Count)
            return 0;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            if (Missions[nMission].Kind != QuestMissionKind.Dialog || Missions[nMission] is not QuestMission6 mission)
                continue;
            if (QuestServer.CompareText(mission.NpcCodeName ?? string.Empty, CodeNameOf(npc) ?? string.Empty) != 0)
                continue;
            mission.NpcHandler = NpcHandlerAt(mission.Index + 1);
            if (OnDialogMission(game, mission, npc, nEvent, nKind, pc) == 0)
            {
                uint dwPage = menu.Page;
                if (dwPage != 10 && dwPage != 9 && dwPage != 40)
                {
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, npc);
                }
                return 0;
            }
            if (pc.GetQuestData(ID) is not { } entry)
                return 0;
            if (mission.PayFlag == 1)
            {
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, npc, 1) != 0)
                {
                    pc.SendQuestEventMessage("SN_TALK_COMMON_END");
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, npc);
                    return 0;
                }
                game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                return 0;
            }
            new BasicQuestData(entry.Data).Started = 1;
            pc.SaveQuestNow(game, ID);
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, npc);
            CheckComplete(game, pc, 0, 1, null, 0);
            return 0;
        }
        return 1;
    }

    /// <summary>
    /// Slot 103 (vf103 0x89FDA0; the mission, the NPC, event, kind, the player). Closed (status 4),
    /// without quest data or at another NPC: 0. Kind 0: the mission's bit not set the not-ready text
    /// Talks[1] with OK (page 9); set: page 10 and the first page Talks[0] as a menu (with pages: page
    /// 40, the page counter 1, the answer Talks[10]) or, without pages, the reward window of this
    /// quest's ID. Kind 2: page 40 the next page (the last one, Talks[1 + n] with OK, sets page 10; a
    /// counter beyond the page count asserts); page 10 the mission done: page 20, the data marked 2,
    /// the bit cleared, saved, and for mission 0 slot 69; 1. Another page: 21. 0 otherwise.
    /// </summary>
    /// <remarks>Slot 103 is past CBasicQuest's slots: a private method here.</remarks>
    private int OnDialogMission(Game game, QuestMission6 mission, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        _ = nEvent;
        if (pc.GetQuestStatus(mission.QuestID) == 4)
            return 0;
        if (pc.GetQuestData(mission.QuestID) is not { } entry)
            return 0;
        if (QuestServer.CompareText(CodeNameOf(npc) ?? string.Empty, mission.NpcCodeName ?? string.Empty) != 0)
            return 0;
        BasicQuestData data = new(entry.Data);
        QuestMenuContext menu = pc.Menu;
        byte byBit = (byte)(1 << mission.Index);
        if (nKind == 0)
        {
            if ((byBit & data.MissionMask) == 0)
            {
                menu.Page = 9;
                pc.ShowMenu(mission.QuestID, 4, mission.Talks[1] ?? string.Empty, [Oldwoman4Ok], 1, mission.NpcHandler, null, 0);
                return 0;
            }
            menu.Page = 10;
            if (mission.TalkCount != 0)
            {
                menu.Page = 40;
                menu.Flag = 1;
                pc.ShowMenu(0, 4, mission.Talks[0] ?? string.Empty, [mission.Talks[10] ?? string.Empty], 1, mission.NpcHandler, null, 0);
            }
            else
            {
                pc.ShowRewardWindow(ID, 4, mission.Talks[0] ?? string.Empty, mission.NpcHandler);
            }
            return 0;
        }
        if (nKind != 2)
            return 0;
        if (menu.Page == 40)
        {
            byte byPage = menu.Flag;
            if (byPage == mission.TalkCount)
            {
                menu.Page = 10;
                pc.ShowMenu(0, 4, mission.Talks[1 + byPage] ?? string.Empty, [Oldwoman4Ok], 1, mission.NpcHandler, null, 0);
                return 0;
            }
            if (byPage >= mission.TalkCount)
            {
                Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_4::OnDialogMission: page beyond the talk count");
                return 0;
            }
            ++byPage;
            menu.Flag = byPage;
            menu.Page = 40;
            pc.ShowMenu(0, 4, mission.Talks[byPage] ?? string.Empty, [mission.Talks[9 + byPage] ?? string.Empty], 1, mission.NpcHandler, null, 0);
            return 0;
        }
        if (menu.Page != 10)
        {
            menu.Page = 21;
            return 0;
        }
        menu.Page = 20;
        data.Started = 2;
        data.MissionMask &= unchecked((byte)~(1 << mission.Index));
        pc.SaveQuestNow(game, mission.QuestID);
        if (mission.Index == 0)
            CheckComplete(game, pc, 0, 0, null, 0);
        return 1;
    }
}
