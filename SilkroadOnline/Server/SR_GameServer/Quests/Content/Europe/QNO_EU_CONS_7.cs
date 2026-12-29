using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_CONS_7 (QNO_EU_CONS_7.cpp, C137; object g_QNO_EU_CONS_7 0xD3CC20, dynamic initializer
/// sub_8A9540): after QNO_EU_CONS_6 (level 1, party level 7) at NPC_EU_UNION1: one dialog mission
/// (kind 6) at NPC_EU_WITCH (two talk pairs); the pay goes through a confirmation page (10).
/// </summary>
public sealed class QNO_EU_CONS_7() : BasicQuest("QNO_EU_CONS_7")
{
    /// <summary>The answer of the confirmation page 10.</summary>
    private static readonly string[] ConfirmAnswer = ["SN_TALK_QNO_EU_CONS_7_12"];

    /// <summary>vf55 (0x8A95B0): the stores in the binary's order; the reward (slot 95 with 0): 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_CONS_7::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_CONS_6");
        cond.Flags |= 1;
        cond.PartyLevel = 7;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_UNION1";
        npcList.Npcs[1] = "NPC_EU_WITCH";
        MissionNpcs.Add("NPC_EU_WITCH");
        Npcs2.Add("NPC_EU_UNION1");
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_CONS_7",
            TalkCount = 2,
        };
        mission.Talks[0] = "SN_TALK_QNO_EU_CONS_7_06";
        mission.Talks[1] = "SN_TALK_QNO_EU_CONS_7_16";
        mission.Talks[2] = "SN_TALK_QNO_EU_CONS_7_08";
        mission.Talks[3] = "SN_TALK_QNO_EU_CONS_7_10";
        mission.Talks[10] = "SN_TALK_QNO_EU_CONS_7_07";
        mission.Talks[11] = "SN_TALK_QNO_EU_CONS_7_09";
        Missions.Add(mission);
        TalkMenuTitles[0] = "SN_NPC_EU_UNION1_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_CONS_7_01";
        TalkAccept = "SN_TALK_QNO_EU_CONS_7_02";
        TalkNoReward = "SN_TALK_QNO_EU_CONS_7_03";
        TalkCannot = "SN_TALK_QNO_EU_CONS_7_04";
        TalkFail = "SN_TALK_QNO_EU_CONS_7_05";
        TalkReward = "SN_TALK_QNO_EU_CONS_7_13";
        ChatDeliver = "SN_TALK_QNO_EU_CONS_7_14";
        ChatComplete = "SN_TALK_QNO_EU_CONS_7_15";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8A9890; the NPC, the event, the answer kind, the player). The mission talk (slot 85)
    /// first: 0 ends the slot. Handler 0 for every menu. Kind 0: status 4 the progress text with
    /// accept / deny (page 1); running (1 / 7 / 8): without a reward (slot 59) the "cannot" text
    /// (page 0), else the confirmation "_11" (the answer "_12", page 10); status 2: the reward window
    /// (page 3). Kind 1: the spots. Kind 2, status 4: page 1 (page 2 first): the deny shows the
    /// no-reward text, the accept starts the quest when PrepareQuestData gives 1 (slot 61, the accept
    /// text); page 2 closes the menu and updates the spots. Kind 2, another status: page 0 closes
    /// the menu and updates the spots; page 2 sends the deliver chat, then the same; page 3 pays;
    /// page 10: pay step 1, saved, then (slot 66) the reward window (page 3) or the fail text (page
    /// 0); then the menu closed, COMMON_END after a pay and the spots.
    /// </summary>
    /// <remarks>Page 10 writes the quest data without a test in the original (a NULL write); 0 here without it.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        int nMission = OnMissionTalk(game, obj, nEvent, nKind, pc);
        if (nMission == 0)
            return 0;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_CONS_7_11", ConfirmAnswer, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                int nPrepared = pc.PrepareQuestData(game, ID);
                if (nPrepared != 1)
                    return nPrepared;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            }
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 2:
                pc.SendQuestEventMessage(ChatDeliver);
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
                bPaid = HelpersEUR.PayPage(game, this, pc, obj);
                break;
            case 10:
            {
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                menu.Page = 3;
                return nResult;
            }
        }
        return HelpersEUR.EndTalk(game, this, pc, obj, bPaid);
    }
}
