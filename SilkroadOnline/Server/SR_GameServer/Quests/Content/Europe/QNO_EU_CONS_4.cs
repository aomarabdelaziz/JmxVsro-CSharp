using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_CONS_4 (QNO_EU_CONS_4.cpp, C137; object g_QNO_EU_CONS_4 0xD3C130, dynamic initializer
/// sub_8A8B10): a party quest (level 1, party level 5) at NPC_EU_SPECIAL: one dialog mission (kind
/// 6) at the same NPC; the talk pays at once (the reward window right after the accept talk when
/// the party condition holds).
/// </summary>
public sealed class QNO_EU_CONS_4() : BasicQuest("QNO_EU_CONS_4")
{
    /// <summary>
    /// vf55 (0x8A8B80): the stores in the binary's order (flag 0x10000, m_by2E 1, the one NPC, one
    /// dialog mission), then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_CONS_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 5;
        cond.MinLevel = 1;
        cond.Flags |= 0x10000;
        DivideType = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_SPECIAL";
        MissionNpcs.Add("NPC_EU_SPECIAL");
        Npcs2.Add("NPC_EU_SPECIAL");
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_SPECIAL",
            Contents = "SN_CON_QNO_EU_CONS_4",
        };
        mission.Talks[0] = "SN_TALK_QNO_EU_CONS_4_05";
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_EU_SPECIAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_CONS_4_01";
        TalkAccept = "SN_TALK_QNO_EU_CONS_4_02";
        TalkNoReward = "SN_TALK_QNO_EU_CONS_4_03";
        TalkCannot = "SN_TALK_QNO_EU_CONS_4_04";
        TalkReward = "SN_TALK_QNO_EU_CONS_4_06";
        ChatDeliver = "SN_TALK_QNO_EU_CONS_4_07";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8A8DB0; the NPC, the event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress text with accept / deny (page 1); running (1 / 7 / 8): a party quest
    /// (m_by2E 1) whose party condition (slot 90) fails shows the "cannot" text (page 0); else the
    /// reward key bit 1 set, pay step 1, saved, the reward window (page 3); status 2: the reward
    /// window (page 3). Kind 1: the spots. Kind 2, status 4: page 1 (page 2 first): the deny shows
    /// the no-reward text; the accept starts the quest when PrepareQuestData gives 1 (slot 61, the
    /// accept text), then the deliver chat either way; page 2 closes the menu and updates the
    /// spots. Kind 2, another status: pages 0 / 2 close the menu and update the spots first; page 3
    /// pays; then the menu closed, COMMON_END after a pay and the spots.
    /// </summary>
    /// <remarks>
    /// The running branch writes the quest data without a test in the original (a NULL write); 0
    /// here without it. The original's early results (the status, the kind / page subtractions) are
    /// kept.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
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
                if (DivideType == 1 && CheckParty(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                if (entry == null)
                    return 0;
                BasicQuestData data = new(entry.Data);
                if ((data.RewardKey & 1) == 0)
                    data.RewardKey |= 1;
                data.PayStep = 1;
                pc.SaveQuestNow(game, ID);
                int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                menu.Page = 3;
                return nResult;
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
                if (pc.PrepareQuestData(game, ID) == 1)
                {
                    StartQuest(game, pc);
                    QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
                }
                return pc.SendQuestEventMessage(ChatDeliver) ? 1 : 0;
            }
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        bool bPaid = false;
        uint dwPage = menu.Page;
        if (dwPage == 0 || dwPage == 2)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (dwPage == 3)
        {
            bPaid = HelpersEUR.PayPage(game, this, pc, obj);
        }
        return HelpersEUR.EndTalk(game, this, pc, obj, bPaid);
    }
}
