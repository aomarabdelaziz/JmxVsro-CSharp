using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_OLDWOMAN_2 (QNO_RM_OLDWOMAN_2.cpp; vftable 0xB30054, object g_QNO_RM_OLDWOMAN_2
/// 0xD36F28, dynamic initializer sub_89DD10, template Q001; C127): after QNO_RM_OLDWOMAN_1 (level
/// 79, party level 89) at NPC_RM_VILLAGECHIEF; 100 items ITEM_QNO_RM_OLDWOMAN_2_01 gathered from
/// MOB_RM_ROCKY (drop ratio 15), or, chosen with the second answer, the 30-minute time mission
/// (kind 11): the quest data's RemainTime is 1 and W0C counts the seconds down (slot 32).
/// </summary>
public sealed class QNO_RM_OLDWOMAN_2() : BasicQuest("QNO_RM_OLDWOMAN_2")
{
    private const string Oldwoman2Npc = "NPC_RM_VILLAGECHIEF";

    /// <summary>OLDWOMAN2_TIME: the seconds of the timed choice (30 minutes).</summary>
    private const ushort Oldwoman2Time = 1800;

    /// <summary>The three answers of the progress page (built on the stack in the binary).</summary>
    private static readonly string[] ProgressAnswers =
        ["SN_TALK_QNO_RM_OLDWOMAN_2_02", "SN_TALK_QNO_RM_OLDWOMAN_2_06", "SN_TALK_COMMON_DENY"];

    /// <summary>StartOldwoman2Timer: the timed choice started: RemainTime 1, 1800 seconds (W0C), saved, the time sent.</summary>
    private void StartOldwoman2Timer(Game game, PlayerCharacter pc, Span<byte> questData)
    {
        BasicQuestData data = new(questData);
        data.RemainTime = 1;
        data.W0C = Oldwoman2Time;
        pc.SaveQuestNow(game, ID);
        pc.UpdateQuestTimeLimit(game, ID, (uint)(data.W0C / 60), (uint)(data.W0C % 60), 0);
    }

    /// <summary>vf55 (0x89DD80): the stores in the binary's order (the gather and the time missions), the reward (slot 95 with 1).</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_OLDWOMAN_1");
        cond.Flags |= 1;
        cond.PartyLevel = 89;
        cond.MinLevel = 79;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = Oldwoman2Npc;
        Npcs2.Add(Oldwoman2Npc);
        RewardChoices = 2;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = Oldwoman2Npc,
            Contents = "SN_CON_QNO_RM_OLDWOMAN_2_01",
            MonsterCount = 1,
            ItemNeed = 100,
            ItemCodeName = "ITEM_QNO_RM_OLDWOMAN_2_01",
        };
        gather.DropRatios[0] = 15.0f;
        gather.Monsters[0] = "MOB_RM_ROCKY";
        Missions.Add(gather);
        QuestMission11 time = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_RM_OLDWOMAN_2_02",
            Minutes = 60,
        };
        Missions.Add(time);
        TalkMenuTitle = "SN_NPC_RM_FLYSHIP1_QS";
        TalkProgress = "SN_TALK_QNO_RM_OLDWOMAN_2_01";
        TalkNoReward = "SN_TALK_QNO_RM_OLDWOMAN_2_09";
        TalkReward = "SN_TALK_QNO_RM_FLYSHIP1_1_05";
        ChatComplete = "SN_TALK_QNO_RM_OLDWOMAN_2_12";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 32 (vf32 0x89E050, event 14) of the timed choice (RemainTime 1, W0A 0): the seconds
    /// counted down (the time limit sent when the rest is not a multiple of 10); at 0 W0A 1, the
    /// mission mask 100 and slot 69. The save result.
    /// </summary>
    /// <remarks>The original returns the quest data's address on the early ends (1 here; 0 without it).</remarks>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.RemainTime != 1 || data.W0A != 0)
            return 1;
        if (data.W0C != 0)
        {
            ushort wLeft = --data.W0C;
            if (wLeft % 10 != 0)
                pc.UpdateQuestTimeLimit(game, ID, (uint)(wLeft / 60), (uint)(wLeft % 60), 0);
        }
        else
        {
            data.W0A = 1;
            data.MissionMask = 100;
            CheckComplete(game, pc, 0, 0, null, 0);
        }
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 3 (vf03 0x89E100): a running quest (1 / 7 / 8) resends the time left of the timed
    /// choice, then slot 58. The status otherwise; 0 without quest data.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.RemainTime == 1)
            pc.UpdateQuestTimeLimit(game, ID, (uint)(data.W0C / 60), (uint)(data.W0C % 60), 0);
        return ResumeQuest(game, pc);
    }

    /// <summary>
    /// Slot 24 (vf24 0x89E1A0; the player, event, kind, the monster) without the timed choice: the
    /// event result info reset, then every kill mission that counts (slot 69 with bNoMission 1, the
    /// mission result 4) and the first gather mission that counts (slot 69 with bNoMission 1).
    /// </summary>
    /// <remarks>The original returns the quest data's or the handler vector's address (1 here; 0 without quest data).</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        if (new BasicQuestData(entry.Data).RemainTime == 1)
            return 1;
        pc.SetEventResultInfo(ID, 0, 0);
        bool bGathered = false;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            MissionHandler handler = MissionHandlerList[nMission];
            if (Missions[nMission].Kind == QuestMissionKind.KillMonster)
            {
                QuestMission mission = Missions[nMission];
                if (handler.OnEvent(game, mission, obj, nEvent, nKind, other) != 0)
                {
                    CheckComplete(game, pc, 0, 1, null, 0);
                    UpdateMissionResult(game, pc, 4, mission.Index, 1);
                }
            }
            if (Missions[nMission].Kind == QuestMissionKind.GatherFromMonster && !bGathered)
            {
                if (handler.OnEvent(game, Missions[nMission], obj, nEvent, nKind, other) != 0)
                {
                    CheckComplete(game, pc, 0, 1, null, 0);
                    bGathered = true;
                }
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 69 (vf69 0x89E3B0; the player, the status flag, bNoMission, the item code name or null):
    /// with a code name, the first gather mission of it with TakeAll set resets the reward key and
    /// the status to 1. Without bNoMission the handlers refresh the contents of the chosen missions
    /// (flag 1: not the gather missions after the timed choice (menu flag 2), not the time missions
    /// after the gather choice (1); else by RemainTime: the gather or the time missions skipped). No
    /// contents string. With a reward the quest is completed as in the base ("_13" after the timed
    /// choice). 0 without quest data; HasReward's 0; else the save result.
    /// </summary>
    public override int CheckComplete(Game game, PlayerCharacter pc, int nArg, int bNoMission, string? codeName, int nArg5)
    {
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        QuestMenuContext menu = pc.Menu;
        if (codeName != null)
        {
            foreach (QuestMission head in Missions)
            {
                if (head is QuestMission1 mission &&
                    QuestServer.CompareText(mission.ItemCodeName ?? string.Empty, codeName) == 0 &&
                    mission.TakeAll != 0)
                {
                    data.RewardKey = 0;
                    pc.UpdateQuestStatus(game, ID, 1, true, true);
                    pc.SaveQuestNow(game, ID);
                    break;
                }
            }
        }
        if (bNoMission == 0)
        {
            for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
            {
                QuestMission mission = Missions[nMission];
                int nMissionKind = mission.Kind;
                bool bSkip;
                if (unchecked((byte)nArg) == 1)
                {
                    if (menu.Flag == 2 && nMissionKind == QuestMissionKind.GatherFromMonster)
                        bSkip = true;
                    else
                        bSkip = menu.Flag == 1 && nMissionKind == QuestMissionKind.TimeCheck;
                }
                else if (data.RemainTime == 1)
                {
                    bSkip = nMissionKind == QuestMissionKind.GatherFromMonster;
                }
                else
                {
                    bSkip = nMissionKind == QuestMissionKind.TimeCheck;
                }
                if (!bSkip)
                    MissionHandlerList[nMission].UpdateContents(game, mission, pc, nArg, codeName != null, 0);
            }
        }
        int nReward = HasReward(game, pc);
        if (nReward == 0)
            return nReward;
        string? complete = data.RemainTime == 1 && data.W0A == 1 ? "SN_TALK_QNO_RM_OLDWOMAN_2_13" : ChatComplete;
        if (complete != null && pc.GetQuestStatus(ID) != 8)
            pc.SendQuestEventMessage(complete);
        SendNpcIDs2(game, pc);
        pc.UpdateQuestStatus(game, ID, 8, unchecked((byte)nArg) == 0, true);
        if (data.By08 == 1)
            data.By08 = 2;
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 22 (vf22 0x89E670; one NPC, handler 0). The accept writes the quest's accept text
    /// (TalkAccept, shared by every player) by the choice: 5 the gather ("_03", menu flag 1), 6 the
    /// timed choice ("_07", menu flag 2, page 20). Kind 1: the timer started for the timed choice,
    /// the spots. Kind 2: status 4 the accept pages; else page 20 starts the timer, pages 0 / 2 / 20
    /// close, page 3 pays; COMMON_END after a pay. Kind 0: status 4 the three answers; running: no
    /// reward "_08" / "_04" (page 0); a reward: pay step 1 saved, the timed choice "_15" with
    /// REWARD, a failing CanPayQuest "_05", else the reward window "_14" (page 3); status 2 the
    /// reward window.
    /// </summary>
    /// <remarks>
    /// The original writes through the quest data without a test on the running pages and page 20;
    /// 0 here without it. Without a player: 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 1)
        {
            if (menu.Flag == 2)
            {
                if (pc.GetQuestData(ID) is not { } timed)
                    return 0;
                if (new BasicQuestData(timed.Data).RemainTime != 1)
                    StartOldwoman2Timer(game, pc, timed.Data);
            }
            return UpdateSpots(game, pc, obj);
        }
        if (nKind == 2)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                uint dwPage = menu.Page;
                if (dwPage == 2)
                {
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                if (dwPage != 1)
                    return 0;
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse == 5)
                {
                    menu.Flag = 1;
                    TalkAccept = "SN_TALK_QNO_RM_OLDWOMAN_2_03";
                }
                else if (dwResponse == 6)
                {
                    menu.Page = 20;
                    menu.Flag = 2;
                    TalkAccept = "SN_TALK_QNO_RM_OLDWOMAN_2_07";
                }
                else
                {
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                }
                int nPrepared = pc.PrepareQuestData(game, ID);
                if (nPrepared != 1)
                    return nPrepared;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            }
            bool bPaid = false;
            switch (menu.Page)
            {
                case 20:
                    if (pc.GetQuestData(ID) is not { } timerEntry)
                        return 0;
                    StartOldwoman2Timer(game, pc, timerEntry.Data);
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                case 0:
                case 2:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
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
        if (nKind != 0)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            menu.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, TalkProgress, ProgressAnswers, 3, handler);
        }
        if (QuestScriptUtil.IsInProgress(pc, ID))
        {
            if (pc.GetQuestData(ID) is not { } entry)
                return 0;
            BasicQuestData data = new(entry.Data);
            if (HasReward(game, pc) == 0)
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this,
                    data.RemainTime == 1 ? "SN_TALK_QNO_RM_OLDWOMAN_2_08" : "SN_TALK_QNO_RM_OLDWOMAN_2_04", 0, 1, handler);
            }
            data.PayStep = 1;
            pc.SaveQuestNow(game, ID);
            if (data.RemainTime == 1)
            {
                int nResult = QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_OLDWOMAN_2_15", 5, 1, handler);
                menu.Page = 3;
                return nResult;
            }
            if (CanPayQuest(game, pc) == 0 && TalkFail != null)
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_OLDWOMAN_2_05", 0, 1, handler);
            }
            int nWindow = pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_RM_OLDWOMAN_2_14", handler);
            menu.Page = 3;
            return nWindow;
        }
        if (pc.GetQuestStatus(ID) != 2)
            return 0;
        menu.Page = 3;
        return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
    }
}
