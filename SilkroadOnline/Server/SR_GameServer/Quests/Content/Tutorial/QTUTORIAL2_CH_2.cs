using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>sQTutorial2Step2Text (QTUTORIAL2_CH_2.h, C134): the texts of a step 2 quest (the CH_2 values in the docs).</summary>
/// <param name="CodeName">"QTUTORIAL2_CH_2".</param>
/// <param name="PreQuest">"QTUTORIAL2_CH_1".</param>
/// <param name="NextQuest">"QTUTORIAL2_CH_3".</param>
/// <param name="Necklace">"ITEM_CH_NECKLACE_01_A".</param>
/// <param name="Contents">"SN_CON_QTUTORIAL2_CH_2".</param>
/// <param name="FirstNpc">"NPC_CH_SOLDIER_SO1" (EU: "NPC_EU_ADVICE3").</param>
/// <param name="SecondNpc">"NPC_CH_ACCESSORY".</param>
/// <param name="FirstTitle">"SN_NPC_CH_SOLDIER_SO1_QS".</param>
/// <param name="SecondTitle">"SN_NPC_CH_ACCESSORY_QS".</param>
/// <param name="Talks">[n]: "SN_TALK_QTUTORIAL2_CH_2_0&lt;n&gt;" (10 entries, the used ones set).</param>
/// <param name="NextTalks">[n]: "SN_TALK_QTUTORIAL2_CH_3_0&lt;n&gt;" (7 entries: 01, 02, 06).</param>
/// <param name="Country">The start condition's country (CH 0, EU 1).</param>
public sealed record QTutorial2Step2Text(
    string CodeName, string PreQuest, string NextQuest, string Necklace, string Contents, string FirstNpc,
    string SecondNpc, string FirstTitle, string SecondTitle, string?[] Talks, string?[] NextTalks, byte Country);

/// <summary>
/// CQTUTORIAL2_CH_2 (QTUTORIAL2_CH_2.h / .cpp; vftable 0xB2C4F4, the object 0xD2A430, dynamic
/// initializer sub_87DC30, template Q001): the Chinese tutorial step 2 (after QTUTORIAL2_CH_1).
/// NPC_CH_SOLDIER_SO1 gives the quest and 1000 gold; using the HP potion ITEM_ETC_HP_POTION_01
/// (event 39) completes the dialog mission of NPC_CH_ACCESSORY, whose talk takes one potion, pays
/// the quest and may start QTUTORIAL2_CH_3 with its necklace. Overrides 22, 50, 55, 58, 61, 62,
/// 63, 70 and 85.
/// </summary>
/// <remarks>
/// The slots 22 (sub_87E0E0), 61 (sub_884A50), 62 (sub_87DF40), 63 (sub_87DEF0) and 70
/// (sub_87F5D0) are folded with CQTUTORIAL2_EU_2, which derives from this class (C134) with its
/// texts; 50 (0x87E000), 55 (0x87DCA0), 58 (0x87DF80) and 85 (0x87E6F0) are copied per quest with
/// the texts. The slots 58 / 61 / 62 / 63 are <see cref="TutorialEventQuest"/>'s (event 39).
/// </remarks>
public class QTUTORIAL2_CH_2 : TutorialEventQuest
{
    /// <summary>The potion of the dialog mission (s_pszCH2Potion).</summary>
    private const string Potion = "ITEM_ETC_HP_POTION_01";

    /// <summary>The texts of the quest (CQTUTORIAL2_CH_2::s_Text).</summary>
    private static readonly QTutorial2Step2Text CH2Text = new(
        "QTUTORIAL2_CH_2", "QTUTORIAL2_CH_1", "QTUTORIAL2_CH_3", "ITEM_CH_NECKLACE_01_A", "SN_CON_QTUTORIAL2_CH_2",
        "NPC_CH_SOLDIER_SO1", "NPC_CH_ACCESSORY", "SN_NPC_CH_SOLDIER_SO1_QS", "SN_NPC_CH_ACCESSORY_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_2_01",
            "SN_TALK_QTUTORIAL2_CH_2_02",
            "SN_TALK_QTUTORIAL2_CH_2_03",
            "SN_TALK_QTUTORIAL2_CH_2_04",
            null,
            null,
            "SN_TALK_QTUTORIAL2_CH_2_07",
            "SN_TALK_QTUTORIAL2_CH_2_08",
            "SN_TALK_QTUTORIAL2_CH_2_09",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_3_01",
            "SN_TALK_QTUTORIAL2_CH_3_02",
            null,
            null,
            null,
            "SN_TALK_QTUTORIAL2_CH_3_06",
        ],
        0);

    /// <summary>sub_87DC30: CBasicQuest::ctor with "QTUTORIAL2_CH_2".</summary>
    public QTUTORIAL2_CH_2() : this("QTUTORIAL2_CH_2", CH2Text)
    {
    }

    /// <summary>The quest of the code name with its texts (CQTUTORIAL2_EU_2).</summary>
    protected QTUTORIAL2_CH_2(string codeName, QTutorial2Step2Text text)
        : base(codeName, 39, BasicQuestHandlerSlot.Event39, text.Contents)
    {
        Text = text;
    }

    /// <summary>The texts of the quest (s_Text).</summary>
    public QTutorial2Step2Text Text { get; }

    /// <summary>
    /// Slot 55 (SetupConfigText; CH_2 vf55 0x87DCA0, EU_2 0x884780): after the previous step;
    /// country; level 1; the two NPCs; one dialog mission at the second; the talk texts; then the
    /// reward (slot 95 with 0): 1 when it loaded. 0 (asserted) without the set-up blocks.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTUTORIAL2_CH_2::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        QTutorial2Step2Text t = Text;
        cond.Flags |= QuestCondition.FlagQuestLists;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= QuestCondition.FlagCountry;
        cond.Country = t.Country;
        cond.Flags |= QuestCondition.FlagMinLevel;
        cond.PartyLevel = 1;
        cond.MinLevel = 1;
        RetryAfterDrop = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = t.FirstNpc;
        npcList.Npcs[1] = t.SecondNpc;
        Npcs2.Add(t.SecondNpc);
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            Dw11 = 1,
            QuestID = ID,
            Index = 0,
            Contents = t.Contents,
            NpcCodeName = t.SecondNpc,
            PayFlag = 1,
        };
        mission.Talks[0] = t.Talks[4];
        mission.Talks[1] = t.Talks[9];
        Missions.Add(mission);
        TalkMenuTitles[0] = t.FirstTitle;
        TalkMenuTitles[1] = t.SecondTitle;
        TalkProgress = t.Talks[1];
        TalkAccept = t.Talks[2];
        TalkNoReward = t.Talks[3];
        TalkCannot = t.Talks[8];
        TalkFail = t.Talks[7];
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 50 (OnEvent39Text; CH_2 vf50 0x87E000, EU_2 0x884A90; event 39, the player, the item
    /// used last): the HP potion marks the dialog mission done (<see cref="TutorialQuest.MarkDialogMissionDone"/>,
    /// sent), then the spots with the object the second NPC's reference ID finds. Another item: the
    /// comparison's result (CompareStringA - 2); without quest data 0.
    /// </summary>
    /// <remarks>
    /// The original looks the NPC up with Quest::CGameServer slot 6 (CGame::FindObjectByID) by its
    /// reference object ID, as the port does.
    /// </remarks>
    public override int OnEvent39(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        int nResult = CompareNoCase(CodeNameOf(other), Potion);
        if (nResult != 0)
            return nResult;
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        GameObject? npc = game.Quests.Server.FindObject(game.Quests.Server.GetRefObjIDByCodeName(Text.SecondNpc));
        MarkDialogMissionDone(game, pc, entry, Text.Contents, false);
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>Slot 70 (sub_87F5D0): CBasicQuest::UpdateTutorialSpots.</summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc) => UpdateTutorialSpots(game, pc, npc);

    /// <summary>
    /// Slot 22 (sub_87E0E0; the NPC, the event, the answer kind, the player): as the step 3 talk;
    /// the accept (page 1, answer 5) gives 1000 gold before the quest data; the REWARD page of a
    /// running quest returns 1 (the original: the menu context); a kind other than 0 .. 2 gives 0
    /// (the original: the caller's eax).
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc || NpcList is not { } list || Condition is not { } condition)
            return 0;
        QuestEventRegistration? handler = NpcHandlerAt(FindNPCIndex(obj));
        QuestMenuContext menu = pc.Menu;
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
            pc.QuestOffsetGold(game, 1000, 1, 1, 1);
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
    /// Slot 85 (OnMissionTalkText; CH_2 vf85 0x87E6F0, EU_2 0x884B70; the NPC, the event, the kind,
    /// the player): the dialog missions (6) of the NPC (sub_8850D0). A talk that does not complete
    /// one (or an offered quest) may give the next step when this quest was achieved once and the
    /// next one is not taken (not for kind 1): "SN_TALK_COMMON_MAXQUEST" at 33 quests; with room for
    /// the necklace (a dry run) the necklace, the next step (event 5) and its talk [2]; else its
    /// talk [6] (page 9). A completed mission with pay flag 1 pays the quest, takes one potion
    /// (DelItem_EXT of the stack's slot) and shows the next step's talk [1]; else the quest is
    /// marked started. 0 when the NPC is not one of the quest's or a mission took the talk; 1 when
    /// no dialog mission of the NPC exists.
    /// </summary>
    public override int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        if (pc == null)
            return 0;
        int nNPC = FindTalkNpc(npc);
        if (nNPC < 0)
            return 0;
        QTutorial2Step2Text t = Text;
        QuestMenuContext menu = pc.Menu;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (DialogMissionOf(i, npc) is not { } mission)
                continue;
            mission.NpcHandler = NpcHandlerAt(mission.Index + 1);
            if (pc.Quests.GetQuestStatus(mission.QuestID) == 4 ||
                TalkDialogMission(game, pc, mission, MissionHandlerList[i], npc, nKind) == 0)
            {
                if (pc.GetAchievementCountByName(game, t.CodeName) == 1 &&
                    pc.GetQuestStatusByName(game, t.NextQuest) == 4 && nKind != 1)
                {
                    if (pc.GetRecvQuestCount() >= 0x21)
                    {
                        pc.SendQuestEventMessage("SN_TALK_COMMON_MAXQUEST");
                    }
                    else
                    {
                        bool bNotPage9 = menu.Page != 9;
                        // the dry run of the necklace (test flag 1)
                        pc.AddItemExt(game, 0, t.Necklace, 1, out ushort wResult, 0, 0, 1, 0, true);
                        if (wResult == 1)
                        {
                            pc.AddItemExt(game, 0, t.Necklace, 1, out _, 0, 0, 0, 0, true);
                            GiveNextQuest(game, pc, t.NextQuest);
                            ShowQuestMenu(pc, t.NextTalks[2], 0, 1, NpcHandlerAt(nNPC));
                        }
                        else
                        {
                            ShowQuestMenu(pc, t.NextTalks[6], 0, 1, NpcHandlerAt(nNPC));
                            menu.Page = 9;
                        }
                        if (bNotPage9)
                            return 0;
                    }
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, npc);
                    return 0;
                }
                return CloseMissionTalk(game, pc, npc);
            }
            if (mission.PayFlag == 1)
                return PayDialogMission(game, pc, npc, mission, t.NextTalks[1], TakePotion);
            return StartAtDialogMission(game, pc, npc);
        }
        return 1;
    }

    // The potion the paid dialog mission takes: one of the first stack (InquireSameItem mode 0,
    // DelItem_EXT 1 with the mode 0).
    private static void TakePotion(Game game, PlayerCharacter pc)
    {
        int nPotion = QuestScriptUtil.InquireItem(game, pc, Potion, 0, -1);
        QuestScriptUtil.DeleteItem(game, pc, nPotion, 1, 0);
    }

    /// <summary>
    /// The REWARD page check of sub_8850D0: the player must have ITEM_ETC_HP_POTION_01
    /// (InquireSameItem mode 0 not 0xFF; else the mission's "not yet" text Talks[1] with OK from
    /// quest ID 0, page 9) and the quest must be payable (else its fail text, page 9).
    /// </summary>
    protected override bool CanOpenDialogReward(Game game, PlayerCharacter pc, QuestMission6 mission)
    {
        if (QuestScriptUtil.InquireItem(game, pc, Potion, 0, -1) == 0xFF)
        {
            ShowMenu1(pc, 0, mission.Talks[1], "SN_TALK_COMMON_OK", mission.NpcHandler);
            pc.Menu.Page = 9;
            return false;
        }
        if (CanPayQuest(game, pc) == 0)
        {
            ShowMenu1(pc, 0, TalkFail, Answers[0], mission.NpcHandler);
            pc.Menu.Page = 9;
            return false;
        }
        return true;
    }
}
