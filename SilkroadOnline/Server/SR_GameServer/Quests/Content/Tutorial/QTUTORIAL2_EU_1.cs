using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_EU_1 (QTUTORIAL2_EU_1.h / .cpp; the object 0xD2BF88, dynamic initializer sub_8827E0,
/// template Q001; C127): the European copy of CQTUTORIAL2_CH_1, only for the European characters
/// (country 1; another country gets "SN_TALK_QTUTORIAL2_EU_0_01" and no marks), three NPCs
/// (NPC_EU_ADVICE / 2 / 3); event 38 with an object of type 1.2.2 completes the dialog mission of
/// NPC_EU_ADVICE3, whose talk pays the quest (300 exp) and may start QTUTORIAL2_EU_2 with 1000
/// gold. Overrides 22, 23, 55, 70 and 71; 49 (0x883900), 58 (0x882B50) and 85 (0x884210) are
/// CQTUTORIAL2_CH_1's bodies with the EU contents and texts; 61 / 62 / 63 are folded with it.
/// </summary>
public sealed class QTUTORIAL2_EU_1() : QTUTORIAL2_CH_1("QTUTORIAL2_EU_1", "SN_CON_QTUTORIAL2_EU_1",
    new TutorialTalk("QTUTORIAL2_EU_1", "QTUTORIAL2_EU_2", "SN_TALK_QTUTORIAL2_EU_2_01", "SN_TALK_QTUTORIAL2_EU_2_02"))
{
    /// <summary>
    /// Slot 55 (vf55 0x882850): level 1, the three NPCs, one dialog mission at NPC_EU_ADVICE3, the
    /// talk texts (the answer [1] replaced) and the reward of 300 exp built here (no LoadReward).
    /// 1; 0 (asserted) without the set-up blocks.
    /// </summary>
    /// <remarks>The country flag is set without a country (the condition's default 3, every country).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTUTORIAL2_EU_1::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= QuestCondition.FlagQuestLists;
        AchievementLimit = 1;
        cond.Flags |= QuestCondition.FlagCountry;
        cond.Flags |= QuestCondition.FlagMinLevel;
        cond.PartyLevel = 1;
        cond.MinLevel = 1;
        RetryAfterDrop = 1;
        npcList.Flags |= 1;
        npcList.Count = 3;
        npcList.Npcs[0] = "NPC_EU_ADVICE";
        npcList.Npcs[1] = "NPC_EU_ADVICE2";
        npcList.Npcs[2] = "NPC_EU_ADVICE3";
        Npcs2.Add("NPC_EU_ADVICE3");
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = EventContents,
            NpcCodeName = "NPC_EU_ADVICE3",
            PayFlag = 1,
        };
        mission.Talks[0] = "SN_TALK_QTUTORIAL2_EU_1_06";
        mission.Talks[1] = "SN_TALK_QTUTORIAL2_EU_1_09";
        mission.Dw11 = 1;
        Missions.Add(mission);
        TalkMenuTitles[0] = "SN_NPC_EU_ADVICE_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_ADVICE2_QS";
        TalkMenuTitles[2] = "SN_NPC_EU_ADVICE3_QS";
        TalkProgress = "SN_TALK_QTUTORIAL2_EU_1_01";
        TalkAccept = "SN_TALK_QTUTORIAL2_EU_1_04";
        TalkNoReward = "SN_TALK_QTUTORIAL2_EU_1_05";
        TalkCannot = "SN_TALK_QTUTORIAL2_EU_1_08";
        // the second answer ("SN_TALK_COMMON_ACCEPT") replaced
        Answers[1] = "SN_TALK_QTUTORIAL2_EU_1_03";
        RewardIndexCount = 0;
        AddReward(new QuestReward { Exp = 300 });
        return 1;
    }

    /// <summary>Slot 71 (vf71 0x882C10): CBasicQuest::CanStartTutorial2 with the first two NPCs as quest givers.</summary>
    public override int CanStart(Game game, PlayerCharacter pc, GameObject? npc, int bTimerFree) =>
        CanStartTutorial2(game, pc, npc, bTimerFree, 2);

    /// <summary>
    /// Slot 23 (vf23 0x8833F0; event 5, the player last): as CBasicQuest::OnEvent05 without the
    /// accept text: kind 0 starts the quest, 1 / 2 set the status 5 / 4 (saved; without quest data
    /// asserted, 0); the quest block reset for the mission kinds 1 / 4 / 8 or the condition's
    /// ResetBlock (0). Else 1 (the original returns the condition block). Not ready: asserted, 0.
    /// </summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
        {
            Diagnostics.AssertFail("CQTUTORIAL2_EU_1::OnEvent05: not ready " + CodeName);
            return 0;
        }
        if (other is not PlayerCharacter pc)
            return 0;
        if (nKind is 1 or 2)
        {
            if (pc.Quests.Find(ID) == null)
            {
                Diagnostics.AssertFail("CQTUTORIAL2_EU_1::OnEvent05: no quest data " + CodeName);
                return 0;
            }
            pc.Quests.UpdateQuestStatus(game, ID, nKind == 1 ? (byte)5 : (byte)4, false, true);
            pc.Quests.SaveQuestNow(game, ID);
        }
        else if (nKind == 0)
        {
            StartQuest(game, pc);
        }
        if ((GetMissionKinds(pc) & 1) != 0 || (GetMissionKinds(pc) & 4) != 0 ||
            (GetMissionKinds(pc) & 8) != 0 || Condition?.ResetBlock == 1)
        {
            pc.Quests.ResetQuestBlock(game);
            return 0;
        }
        return 1;
    }

    /// <summary>
    /// Slot 70 (vf70 0x883500; the player, the NPC or null): another country than 1: no marks.
    /// Status 4: the first two NPCs get the start mark (1, or 4 below the party level) while the
    /// quest can start; another NPC the reward mark (3) with a reward. In progress: the first two
    /// NPCs mark 2, the third 2 / 3 (reward). Dropped (6, no retry): back to status 4 and the first
    /// NPC's start mark. 0 when the quest is not ready.
    /// </summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0 || Condition is not { } condition || NpcList is not { } list)
            return 0;
        if (PlayerCountry(game, pc) != 1)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus == 4)
        {
            int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)condition.PartyLevel));
            if (CanStart(game, pc, npc, 1) == 0 || nGrade == 4)
                return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
            CharacterObject? first = Npcs[0];
            if (first != null && ReferenceEquals(first, npc))
                return RegisterStartSpot(game, pc, first, condition);
            CharacterObject? second = Npcs[1];
            if (second != null && ReferenceEquals(second, npc))
                return RegisterStartSpot(game, pc, second, condition);
            if (npc == null || ReferenceEquals(first, npc))
                return second != null ? 1 : 0;     // the original returns the second NPC
            if (HasReward(game, pc) == 0)
                return 0;
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 3, true));
        }
        if (byStatus is 1 or 7 or 8)
        {
            if (npc == null)
                return byStatus;
            bool bReward = HasReward(game, pc) != 0;
            string code = npc.Ref?.CodeName128 ?? string.Empty;
            if (QuestServer.CompareText(code, list.Npcs[0] ?? string.Empty) == 0 ||
                QuestServer.CompareText(code, list.Npcs[1] ?? string.Empty) == 0)
                return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 2, true));
            int nResult = QuestServer.CompareText(code, list.Npcs[2] ?? string.Empty);
            if (nResult != 0)
                return nResult;
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, bReward ? 3u : 2u, true));
        }
        if (byStatus == 6 && RetryAfterDrop == 0)
        {
            pc.Quests.UpdateQuestStatus(game, ID, 4, true, true);
            pc.Quests.SaveQuestNow(game, ID);
            int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)condition.PartyLevel));
            if (CanStart(game, pc, npc, 1) != 0 && nGrade != 4 && Npcs[0] is { } first)
                return RegisterStartSpot(game, pc, first, condition);
        }
        return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
    }

    // RegisterFirstSpot (QTUTORIAL2_EU_1.cpp): the start mark of one of the first NPCs (status 4): 1,
    // or 4 below the party level.
    private int RegisterStartSpot(Game game, PlayerCharacter pc, CharacterObject npc, QuestCondition condition)
    {
        uint dwKind = pc.Level >= (int)condition.PartyLevel ? 1u : 4u;
        return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, dwKind, true));
    }

    /// <summary>
    /// Slot 22 (vf22 0x8839A0; the NPC, the event, the answer kind, the player): as
    /// CQTUTORIAL2_CH_1's talk with these differences: the country must be 1; the accept prepares
    /// the quest data without a check and without StartQuest (event 5 starts it); the kind 0 offer
    /// away from NPC_EU_ADVICE2 is "SN_TALK_QTUTORIAL2_EU_1_02" when the counted text is not used;
    /// only an NPC other than the first two pays; an unknown kind or page returns its value minus 2,
    /// an unknown status the status.
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc || NpcList is not { } list || Condition is not { } condition)
            return 0;
        QuestEventRegistration? handler = NpcHandlerAt(FindNPCIndex(obj));
        QuestMenuContext menu = pc.Menu;
        if (PlayerCountry(game, pc) != 1)
        {
            if (nKind != 0)
            {
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            return ShowQuestMenu(pc, "SN_TALK_QTUTORIAL2_EU_0_01", 0, 1, handler);
        }
        if (OnMissionTalk(game, obj, nEvent, nKind, pc) == 0)
            return UpdateSpots(game, pc, obj);
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
        {
            if (pc.Quests.GetQuestStatus(ID) != 4)
                return ShowAnswerClosePage(game, pc, obj, true);
            uint dwPage = menu.Page;
            if (dwPage != 1)
            {
                if (dwPage != 2)
                    return unchecked((int)(dwPage - 2));
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return ShowQuestMenu(pc, TalkNoReward, 0, 1, handler);
            if (GiveAcceptMissionItems(game, pc) == 2)
                return 2;
            pc.Quests.PrepareQuestData(game, ID);
            return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
        }
        if (nKind != 0)
            return nKind - 2;
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus == 4)
        {
            if (condition.RepeatMax > 0 && condition.RepeatLeft == 0)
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
            if (condition.AcceptTextCounted == 1)
            {
                if (pc.Quests.GetAchievementCount(ID) != 0)
                    return ShowQuestMenu(pc, TalkStarted, 1, 2, handler);
                return ShowQuestMenu(pc, TalkProgress, 1, 2, handler);
            }
            if (!EqualsIgnoreCase(obj?.Ref?.CodeName128, "NPC_EU_ADVICE2"))
                return ShowQuestMenu(pc, "SN_TALK_QTUTORIAL2_EU_1_02", 1, 2, handler);
            return ShowQuestMenu(pc, TalkProgress, 1, 2, handler);
        }
        if (byStatus is 1 or 7 or 8)
        {
            string? code = obj?.Ref?.CodeName128;
            if (HasReward(game, pc) != 0 && !EqualsIgnoreCase(code, list.Npcs[0]) && !EqualsIgnoreCase(code, list.Npcs[1]))
                return ShowPayPage(game, pc, handler, 1);
            menu.Page = 0;
            return ShowQuestMenu(pc, TalkCannot, 0, 1, handler);
        }
        if (byStatus != 2)
            return byStatus;
        menu.Page = 3;
        return ShowQuestMenu(pc, TalkReward, 5, 1, handler);
    }
}
