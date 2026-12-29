using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// The texts of the next tutorial step slot 85 of CQTUTORIAL2_CH_1 / EU_1 starts (sTutorialTalk,
/// QTUTORIAL2_CH_1.h).
/// </summary>
/// <param name="Quest">This quest's code name (its achievement count).</param>
/// <param name="NextQuest">The next step (status 4: not taken yet).</param>
/// <param name="PaidTalk">The menu after the paid dialog mission.</param>
/// <param name="NextTalk">The menu after the next step was given.</param>
public sealed record TutorialTalk(string Quest, string NextQuest, string PaidTalk, string NextTalk);

/// <summary>
/// CQTUTORIAL2_CH_1 (QTUTORIAL2_CH_1.h / .cpp; vftable 0xB2C354, the object 0xD29EB8, dynamic
/// initializer sub_87C520, template Q001): the Chinese tutorial step 1, only for the Chinese
/// characters (another country gets "SN_TALK_QTUTORIAL2_CH_0_01" and no marks). NPC_CH_GENARAL gives
/// the quest; event 38 with an object of type 1.2.2 completes the dialog mission of
/// NPC_CH_SOLDIER_SO1, whose talk pays the quest (300 exp) and may start QTUTORIAL2_CH_2 with 1000
/// gold. Overrides 22, 49, 55, 58, 61, 62, 63, 70 and 85.
/// </summary>
/// <remarks>
/// The slots 61 / 62 / 63 (sub_882BD0 / sub_882B10 / sub_882AC0, folded with CQTUTORIAL2_EU_1) and
/// 58 (0x87C7E0, group Q055) are <see cref="TutorialEventQuest"/>'s with event 38.
/// CQTUTORIAL2_EU_1 derives from this class (C127) with its own contents and texts.
/// </remarks>
public class QTUTORIAL2_CH_1 : TutorialEventQuest
{
    /// <summary>The contents string of the quest.</summary>
    private const string CH1Contents = "SN_CON_QTUTORIAL2_CH_1";

    /// <summary>The texts of slot 85 (vf85 0x87D480).</summary>
    private static readonly TutorialTalk Talk = new("QTUTORIAL2_CH_1", "QTUTORIAL2_CH_2",
        "SN_TALK_QTUTORIAL2_CH_2_01", "SN_TALK_QTUTORIAL2_CH_2_02");

    /// <summary>sub_87C520: CBasicQuest::ctor with "QTUTORIAL2_CH_1".</summary>
    public QTUTORIAL2_CH_1() : this("QTUTORIAL2_CH_1", CH1Contents, Talk)
    {
    }

    /// <summary>The quest of the code name with the contents of its slots 49 / 58 and the texts of slot 85 (CQTUTORIAL2_EU_1).</summary>
    protected QTUTORIAL2_CH_1(string codeName, string contents, TutorialTalk talk)
        : base(codeName, 38, BasicQuestHandlerSlot.Event38, contents)
    {
        NextStepTalk = talk;
    }

    /// <summary>The texts of the next step slot 85 uses.</summary>
    protected TutorialTalk NextStepTalk { get; }

    /// <summary>
    /// Slot 55 (vf55 0x87C590): level 1, the NPCs NPC_CH_GENARAL / NPC_CH_SOLDIER_SO1, one dialog
    /// mission at the soldier, the talk texts (the answer [1] replaced) and the reward of 300 exp
    /// built here (no LoadReward). 1; 0 (asserted) without the set-up blocks.
    /// </summary>
    /// <remarks>The country flag is set without a country (the condition's default 3, every country).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTUTORIAL2_CH_1::SetupConfig: no set-up blocks " + CodeName);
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
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL";
        npcList.Npcs[1] = "NPC_CH_SOLDIER_SO1";
        Npcs2.Add("NPC_CH_SOLDIER_SO1");
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = EventContents,
            NpcCodeName = "NPC_CH_SOLDIER_SO1",
            PayFlag = 1,
        };
        mission.Talks[0] = "SN_TALK_QTUTORIAL2_CH_1_05";
        mission.Talks[1] = "SN_TALK_QTUTORIAL2_CH_1_08";
        mission.Dw11 = 1;
        Missions.Add(mission);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_SOLDIER_SO1_QS";
        TalkProgress = "SN_TALK_QTUTORIAL2_CH_1_01";
        TalkAccept = "SN_TALK_QTUTORIAL2_CH_1_03";
        TalkNoReward = "SN_TALK_QTUTORIAL2_CH_1_04";
        TalkCannot = "SN_TALK_QTUTORIAL2_CH_1_07";
        // the second answer ("SN_TALK_COMMON_ACCEPT") replaced
        Answers[1] = "SN_TALK_QTUTORIAL2_CH_1_02";
        RewardIndexCount = 0;
        AddReward(new QuestReward { Exp = 300 });
        return 1;
    }

    /// <summary>
    /// Slot 49 (vf49 0x87CC00, group Q056; event 38, the player first, the object's ID last): an
    /// object of type 1.2.2 marks the dialog mission done and updates the contents (not sent; the
    /// result). The object (1 / 0) when the quest is not ready or there is none; 0 for another type
    /// or without quest data.
    /// </summary>
    /// <remarks>
    /// The original takes the object's game ID (CGame::FindObjectByID); the port also takes the
    /// object itself, as the C# raises may pass it.
    /// </remarks>
    public override int OnEvent38(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        GameObject? target = other switch
        {
            GameObject gameObject => gameObject,
            uint dwGameID => game.FindObject(dwGameID),
            int nGameID => game.FindObject(unchecked((uint)nGameID)),
            _ => null,
        };
        if (Ready == 0 || target == null)
            return target != null ? 1 : 0;
        if (!RefTypeID.Is(target.TypeID, 1, 1, 2, 2))
            return 0;
        if (obj is not PlayerCharacter pc || pc.Quests.Find(ID) is not { } entry)
            return 0;
        return MarkDialogMissionDone(game, pc, entry, EventContents, true) ? 1 : 0;
    }

    /// <summary>
    /// Slot 70 (vf70 0x87C860): a player of another country than 0 gets no marks; else
    /// CBasicQuest::UpdateTutorialSpots. 0 when the quest is not ready.
    /// </summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0)
            return 0;
        if (PlayerCountry(game, pc) != 0)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        return UpdateTutorialSpots(game, pc, npc);
    }

    /// <summary>
    /// Slot 22 (vf22 0x87CCA0; the NPC, the event, the answer kind, the player): as
    /// CQTUTORIAL2_CH_2's talk with the country check first (another country:
    /// "SN_TALK_QTUTORIAL2_CH_0_01", or for an answer the menu closed and the spots) and the base
    /// accept: the mission items given (slots 84 / 83; result 2 ends the talk with 2), then the
    /// quest data and the start. The REWARD page of a running quest returns 1 (the original: the
    /// menu context).
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc || NpcList is not { } list || Condition is not { } condition)
            return 0;
        QuestEventRegistration? handler = NpcHandlerAt(FindNPCIndex(obj));
        QuestMenuContext menu = pc.Menu;
        if (PlayerCountry(game, pc) != 0)
        {
            if (nKind != 0)
            {
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            return ShowQuestMenu(pc, "SN_TALK_QTUTORIAL2_CH_0_01", 0, 1, handler);
        }
        if (OnMissionTalk(game, obj, nEvent, nKind, pc) == 0)
            return UpdateSpots(game, pc, obj);
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
        {
            if (pc.Quests.GetQuestStatus(ID) != 4)
                return ShowAnswerClosePage(game, pc, obj, false);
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
            if (GiveAcceptMissionItems(game, pc) == 2)
                return 2;
            if (pc.Quests.PrepareQuestData(game, ID) != 1)
                return 0;
            StartQuest(game, pc);
            return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
        }
        if (nKind != 0)
            return 0;
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus == 4)
            return ShowOfferPage(game, pc, condition, handler);
        if (byStatus is 1 or 7 or 8)
        {
            if (HasReward(game, pc) != 0 && !EqualsIgnoreCase(obj?.Ref?.CodeName128, list.Npcs[0]))
                return ShowPayPage(game, pc, handler, 1);
            menu.Page = 0;
            return ShowQuestMenu(pc, TalkCannot, 0, 1, handler);
        }
        if (byStatus != 2)
            return 0;
        menu.Page = 3;
        return ShowQuestMenu(pc, TalkReward, 5, 1, handler);
    }

    /// <summary>
    /// The mission items of the accept (CBasicQuest::OnEvent01's, in slot 22 of CH_1 / EU_1): the
    /// deliver / gather kinds of slot 84 handed out by slot 83 with the first NPC's handler; given
    /// deliver items send the deliver chat. Slot 83's result (2: the inventory is full, the talk
    /// ends), 0 without such missions.
    /// </summary>
    protected int GiveAcceptMissionItems(Game game, PlayerCharacter pc)
    {
        byte byKinds = GetMissionKinds(pc);
        bool bDeliver = (byKinds & 1) != 0;
        if ((byKinds & 1) == 0 && (byKinds & 0xA) == 0)
            return 0;
        byte byResult = GiveMissionItems(game, pc, NpcHandlers01[0], byKinds);
        if (byResult == 1 && bDeliver && ChatDeliver != null)
            pc.SendQuestEventMessage(ChatDeliver);
        return byResult;
    }

    /// <summary>
    /// Slot 85 (vf85 0x87D480 / EU_1 0x884210; the NPC, the event, the kind, the player): the dialog
    /// missions (6) of the NPC (sub_87D910, <see cref="TutorialQuest.TalkDialogMission"/>). A done
    /// mission of a taken quest pays it (pay flag 1: the paid talk) or marks it started. Otherwise,
    /// when this quest was achieved once, the next step is not taken and the kind is not 1, the
    /// next step is given (at 33 quests "SN_TALK_COMMON_MAXQUEST" instead) with 1000 gold and its
    /// talk; else the talk closes unless the page is 9, 10 or 40. 0 when the NPC is not one of the
    /// quest's or a mission took the talk; 1 when no dialog mission of the NPC exists.
    /// </summary>
    public override int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        if (pc == null)
            return 0;
        int nNPC = FindTalkNpc(npc);
        if (nNPC < 0)
            return 0;
        TutorialTalk talk = NextStepTalk;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (DialogMissionOf(i, npc) is not { } mission)
                continue;
            mission.NpcHandler = NpcHandlerAt(mission.Index + 1);
            if (pc.Quests.GetQuestStatus(mission.QuestID) != 4 &&
                TalkDialogMission(game, pc, mission, MissionHandlerList[i], npc, nKind) != 0)
            {
                if (mission.PayFlag == 1)
                    return PayDialogMission(game, pc, npc, mission, talk.PaidTalk);
                return StartAtDialogMission(game, pc, npc);
            }
            if (pc.GetAchievementCountByName(game, talk.Quest) != 1 ||
                pc.GetQuestStatusByName(game, talk.NextQuest) != 4 || nKind == 1)
                return CloseMissionTalk(game, pc, npc);
            if (pc.GetRecvQuestCount() >= 0x21)
            {
                pc.SendQuestEventMessage("SN_TALK_COMMON_MAXQUEST");
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                return 0;
            }
            GiveNextQuest(game, pc, talk.NextQuest);
            pc.QuestOffsetGold(game, 1000, 1, 1, 1);
            ShowQuestMenu(pc, talk.NextTalk, 0, 1, NpcHandlerAt(nNPC));
            return 0;
        }
        return 1;
    }
}
