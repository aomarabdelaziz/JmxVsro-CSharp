using System.Globalization;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// The common base of the tutorial quests CQTUTORIAL2_CH_1 .. 7 / EU_1 .. 7 (QTUTORIAL2_*.cpp,
/// QTutorial2Step3 .. 7): the pieces their slot 22 (the talk pages), slot 85 (the dialog
/// missions) and their dialog mission page helpers (sub_87D910, sub_8850D0, sub_880500 /
/// sub_886810) share.
/// </summary>
/// <remarks>
/// The original has one copy of these bodies per quest (and per .obj); the port keeps the shared
/// parts here once and each quest class or shape keeps its own differences. The class is a
/// refactor of the port (no C++ class of its own).
/// </remarks>
public abstract class TutorialQuest : BasicQuest
{
    /// <summary>The quest of the code name (the BASIC_QUEST_OBJECT constructor).</summary>
    protected TutorialQuest(string codeName) : base(codeName)
    {
    }

    /// <summary>
    /// CompareStringA(0x400, NORM_IGNORECASE | NORM_IGNOREKANATYPE, ..) - CSTR_EQUAL as the event
    /// slots 50 / 52 return it: 0 equal, -1 less, 1 greater.
    /// </summary>
    protected static int CompareNoCase(string? text1, string? text2) =>
        Math.Sign(CultureInfo.CurrentCulture.CompareInfo.Compare(text1 ?? string.Empty, text2 ?? string.Empty,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType));

    /// <summary>
    /// IGObj::ShowMenu (kind 4) with one answer: the original passes the address of one answer
    /// string (a local, a mission talk string or m_apszAnswer) with the count 1.
    /// </summary>
    protected static int ShowMenu1(PlayerCharacter pc, uint dwQuestID, string? text, string? answer,
                                   QuestEventRegistration? handler) =>
        pc.ShowMenu(dwQuestID, 4, text ?? string.Empty, [answer ?? string.Empty], 1, handler, null, 0);

    /// <summary>
    /// The country of the player's reference object (the hash lookup CReferenceData::FindRefObj the
    /// slots 22 / 70 of CQTUTORIAL2_CH_1 / EU_1 make). A missing row counts as another country (0xFF).
    /// </summary>
    protected static byte PlayerCountry(Game game, PlayerCharacter pc) =>
        game.RefData.FindRefObj(pc.Ref?.ID ?? 0) is { } refObj ? refObj.Country : (byte)0xFF;

    /// <summary>
    /// The offer pages of slot 22, kind 0, status 4 (every tutorial talk; CBasicQuest::OnEvent01's
    /// without the daily limit): the repeat count used up or the party condition failed: page 2
    /// with the repeat / party text; else page 1 with the counted (TalkStarted) or the progress
    /// text and the two answers from [1].
    /// </summary>
    protected int ShowOfferPage(Game game, PlayerCharacter pc, QuestCondition condition, QuestEventRegistration? handler)
    {
        QuestMenuContext menu = pc.Menu;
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
        if (condition.AcceptTextCounted == 1 && pc.Quests.GetAchievementCount(ID) != 0)
            return ShowQuestMenu(pc, TalkStarted, 1, 2, handler);
        return ShowQuestMenu(pc, TalkProgress, 1, 2, handler);
    }

    /// <summary>
    /// The pay of the menu page 3 (slot 22, kind 2): without quest data "fail pay quest. because
    /// don`t have QuestData" is logged; else the pay step 1, saved, slot 65 (the NPC, 1); a failed
    /// pay logs "fail pay quest". True when it paid.
    /// </summary>
    protected bool PayAtPage(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (pc.Quests.Find(ID) is not { } entry)
        {
            // %s for the code name (the original formats it with %d)
            game.Quests.Server.Log(0x2000000,
                $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
            return false;
        }
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.Quests.SaveQuestNow(game, ID);
        if (PayQuest(game, pc, npc, 1) != 0)
            return true;
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
        return false;
    }

    /// <summary>
    /// The answer of a quest that is not offered (slot 22, kind 2, status other than 4): page 3
    /// pays (<see cref="PayAtPage"/>); the pages 0 and 2 (2: the deliver chat first) close the
    /// menu and refresh the spots (with the NPC when <paramref name="bPageSpotsWithNpc"/>; the
    /// CH_1 / CH_2 / step 3 copies pass their paid flag, i.e. no NPC). Then the menu is closed,
    /// a paid quest with Dw48C sends "SN_TALK_COMMON_END" and the spots are refreshed (the result).
    /// </summary>
    protected int ShowAnswerClosePage(Game game, PlayerCharacter pc, GameObject? npc, bool bPageSpotsWithNpc)
    {
        QuestMenuContext menu = pc.Menu;
        bool bPaid = false;
        uint dwPage = menu.Page;
        if (dwPage == 3)
        {
            bPaid = PayAtPage(game, pc, npc);
        }
        else if (dwPage == 0 || dwPage == 2)
        {
            if (dwPage == 2 && ChatDeliver != null)
                pc.SendQuestEventMessage(ChatDeliver);
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, bPageSpotsWithNpc ? npc : null);
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// The pay page of the steps 4 / 5 (slot 22, kind 2, page 3 of a running quest): with quest data
    /// the pay step 1, saved, slot 65; a paid quest shows the next step's talk
    /// <paramref name="nextTalk"/> (page 3, the answer [1]), "SN_TALK_COMMON_END" with Dw48C and
    /// returns the spots. Else the failure is logged, the menu closed and the spots returned.
    /// </summary>
    protected int PayAndShowNextTalk(Game game, PlayerCharacter pc, GameObject? npc, QuestEventRegistration? handler,
                                     string? nextTalk)
    {
        if (PayAtPage(game, pc, npc))
        {
            pc.Menu.Page = 3;
            ShowQuestMenu(pc, nextTalk, 1, 1, handler);
            if (Dw48C != 0)
                pc.SendQuestEventMessage("SN_TALK_COMMON_END");
            return UpdateSpots(game, pc, npc);
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// The answer pages of a running quest in the slot 22 of the steps 4 / 5: page 3 pays and shows
    /// the next step's talk (<see cref="TutorialQuest.PayAndShowNextTalk"/>); page 2 the deliver
    /// chat, then (2 and 0) the menu closed and the spots; every page then closes the menu and
    /// returns the spots.
    /// </summary>
    protected int ShowPaidNextTalkPage(Game game, PlayerCharacter pc, GameObject? npc, QuestEventRegistration? handler,
                                      string? nextTalk)
    {
        switch (pc.Menu.Page)
        {
            case 3:
                return PayAndShowNextTalk(game, pc, npc, handler, nextTalk);
            case 2:
                if (ChatDeliver != null)
                    pc.SendQuestEventMessage(ChatDeliver);
                goto case 0;
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                break;
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// The talk of a running quest in the slot 22 of the steps 4 / 5 (kind 0): without a reward the
    /// cannot text (page 0); else the pay step 1, saved; not payable: the fail text (page 0); with
    /// <paramref name="noArmorTalk"/> (step 4) no armour worn: that text (page 0); else the REWARD
    /// page (3) and the menu's result.
    /// </summary>
    protected int ShowRewardPage(Game game, PlayerCharacter pc, QuestEventRegistration? handler, string? noArmorTalk)
    {
        QuestMenuContext menu = pc.Menu;
        if (HasReward(game, pc) == 0)
        {
            menu.Page = 0;
            return ShowQuestMenu(pc, TalkCannot, 0, 1, handler);
        }
        if (pc.Quests.Find(ID) is { } entry)
            new BasicQuestData(entry.Data).PayStep = 1;
        pc.Quests.SaveQuestNow(game, ID);
        if (CanPayQuest(game, pc) == 0)
        {
            menu.Page = 0;
            return ShowQuestMenu(pc, TalkFail, 0, 1, handler);
        }
        if (noArmorTalk != null && pc.GetCurArmorType(null) == 0)
        {
            menu.Page = 0;
            return ShowQuestMenu(pc, noArmorTalk, 0, 1, handler);
        }
        int nResult = ShowQuestMenu(pc, TalkReward, 5, 1, handler);
        menu.Page = 3;
        return nResult;
    }

    /// <summary>
    /// The pay page of a running quest with a reward away from the first NPC (slot 22 of CH_1 /
    /// CH_2 / EU_1 and the step 3 quests, kind 0): the pay step 1, saved; payable: the REWARD page
    /// (3) and <paramref name="nShownResult"/> (CH_1 / CH_2 / EU_1 return the menu context, 1 here;
    /// the step 3 quests 0); else the fail text (page 0).
    /// </summary>
    protected int ShowPayPage(Game game, PlayerCharacter pc, QuestEventRegistration? handler, int nShownResult)
    {
        QuestMenuContext menu = pc.Menu;
        if (pc.Quests.Find(ID) is { } entry)
            new BasicQuestData(entry.Data).PayStep = 1;
        pc.Quests.SaveQuestNow(game, ID);
        if (CanPayQuest(game, pc) != 0)
        {
            ShowQuestMenu(pc, TalkReward, 5, 1, handler);
            menu.Page = 3;
            return nShownResult;
        }
        menu.Page = 0;
        return ShowQuestMenu(pc, TalkFail, 0, 1, handler);
    }

    /// <summary>
    /// The mission talk loop head of slot 85 (CQTUTORIAL2_CH_1 / CH_2 / step 3): the NPC's index in
    /// the NPC list (-1 when the list is empty or the NPC is none of it: the slot returns 0 then).
    /// </summary>
    protected int FindTalkNpc(GameObject? npc)
    {
        if (NpcList is not { } list || list.Count <= 0)
            return -1;
        int nNPC = FindNPCIndex(npc);
        return nNPC < list.Count ? nNPC : -1;
    }

    /// <summary>
    /// The dialog mission (kind 6) of the index for the NPC (slot 85's test: the mission's NPC
    /// compared with CompareText); null for another kind or NPC.
    /// </summary>
    protected QuestMission6? DialogMissionOf(int nMission, GameObject? npc)
    {
        if (Missions[nMission] is not QuestMission6 { Kind: QuestMissionKind.Dialog } mission)
            return null;
        return SameText(mission.NpcCodeName, npc?.Ref?.CodeName128) ? mission : null;
    }

    /// <summary>
    /// The pay of a done dialog mission with pay flag 1 (slot 85): the pay step 1, saved, slot 65;
    /// paid: <paramref name="afterPay"/> (CH_2 takes a potion there), "SN_TALK_COMMON_END" and the
    /// menu <paramref name="paidTalk"/> with "SN_TALK_COMMON_ACCEPT" from quest ID 0 with the
    /// mission's handler. A failed pay logs "fail pay quest". 0.
    /// </summary>
    protected int PayDialogMission(Game game, PlayerCharacter pc, GameObject? npc, QuestMission6 mission, string? paidTalk,
                                   Action<Game, PlayerCharacter>? afterPay = null)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.Quests.SaveQuestNow(game, ID);
        if (PayQuest(game, pc, npc, 1) != 0)
        {
            afterPay?.Invoke(game, pc);
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
            ShowMenu1(pc, 0, paidTalk, "SN_TALK_COMMON_ACCEPT", mission.NpcHandler);
            return 0;
        }
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
        return 0;
    }

    /// <summary>
    /// A done dialog mission without pay flag (slot 85): the quest data started (1), saved, the menu
    /// closed, the spots, the contents (slot 69 with 0, 1). 0.
    /// </summary>
    protected int StartAtDialogMission(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        new BasicQuestData(entry.Data).Started = 1;
        pc.Quests.SaveQuestNow(game, ID);
        pc.TerminateMenu(game);
        UpdateSpots(game, pc, npc);
        CheckComplete(game, pc, 0, 1, null, 0);
        return 0;
    }

    /// <summary>
    /// The mission talk that did not count (slot 85): the pages 10, 9 and 40 stay open (0); else
    /// the menu is closed and the spots refreshed (0).
    /// </summary>
    protected int CloseMissionTalk(Game game, PlayerCharacter pc, GameObject? npc)
    {
        uint dwPage = pc.Menu.Page;
        if (dwPage is 10 or 9 or 40)
            return 0;
        pc.TerminateMenu(game);
        UpdateSpots(game, pc, npc);
        return 0;
    }

    /// <summary>
    /// The pages of a dialog mission (6) of the NPC (sub_87D910 CQTUTORIAL2_CH_1, sub_8850D0
    /// CQTUTORIAL2_CH_2, sub_880500 / sub_886810 the step 3 quests; the player, the mission, the
    /// handler, the NPC, the kind). The mission's NPC list (UsesNpcList) or its NPC must be the
    /// talking one (CompareText). Kind 0 opens it: a mission whose bit is not in the mask or whose
    /// W0A is not 1 shows its "not yet" text Talks[1] with OK from the mission's quest (page 9); one
    /// with pages shows Talks[0] with the first page answer Talks[10] (page 40, page index 1); one
    /// without pages asks <see cref="CanOpenDialogReward"/> and shows Talks[0] with
    /// "SN_TALK_COMMON_REWARD" (page 10). Kind 2 turns the pages (40) and page 10 marks the mission
    /// done (with Dw6B: the data started 2, the bit cleared, saved, the contents): 1. 0 otherwise
    /// (also without quest data).
    /// </summary>
    protected int TalkDialogMission(Game game, PlayerCharacter pc, QuestMission6 mission, MissionHandler handler,
                                    GameObject? npc, int nKind)
    {
        if (pc.Quests.Find(mission.QuestID) is not { } entry)
            return 0;
        string code = npc?.Ref?.CodeName128 ?? string.Empty;
        if (mission.UsesNpcList != 0)
        {
            bool bFound = false;
            for (int i = 0; i < mission.NpcCodeNames.Length; ++i)
            {
                string? name = mission.NpcCodeNames[i];
                if (name != null && QuestServer.CompareText(code, name) == 0)
                    bFound = true;
            }
            if (!bFound)
                return 0;
        }
        else if (QuestServer.CompareText(code, mission.NpcCodeName ?? string.Empty) != 0)
        {
            return 0;
        }
        QuestMenuContext menu = pc.Menu;
        if (nKind == 0)
        {
            BasicQuestData data = new(entry.Data);
            if ((MissionBit(mission.Index) & data.MissionMask) == 0 || data.W0A != 1)
            {
                menu.Page = 9;
                ShowMenu1(pc, mission.QuestID, mission.Talks[1], "SN_TALK_COMMON_OK", mission.NpcHandler);
                return 0;
            }
            string? answer;
            if (mission.TalkCount != 0)
            {
                menu.Page = 40;
                menu.Flag = 1;
                answer = mission.Talks[10];
            }
            else
            {
                if (!CanOpenDialogReward(game, pc, mission))
                    return 0;
                menu.Page = 10;
                answer = "SN_TALK_COMMON_REWARD";
            }
            ShowMenu1(pc, 0, mission.Talks[0], answer, mission.NpcHandler);
            return 0;
        }
        if (nKind != 2)
            return 0;
        uint dwPage = menu.Page;
        if (dwPage == 40)
        {
            byte byPage = menu.Flag;
            byte byCount = mission.TalkCount;
            if (byPage == byCount)
            {
                menu.Page = 10;
                ShowMenu1(pc, 0, TalkAt(mission, byPage + 1), "SN_TALK_COMMON_OK", mission.NpcHandler);
                return 0;
            }
            if (byPage >= byCount)
            {
                Diagnostics.AssertFail("TalkDialogMission: page " + byPage + " of " + byCount);
                return 0;
            }
            menu.Flag = unchecked((byte)(byPage + 1));
            menu.Page = 40;
            ShowMenu1(pc, 0, TalkAt(mission, byPage + 1), TalkAt(mission, 10 + byPage), mission.NpcHandler);
            return 0;
        }
        if (dwPage == 10)
        {
            menu.Page = 20;
            if (mission.Dw6B != 0)
            {
                BasicQuestData data = new(entry.Data);
                data.Started = 2;
                data.MissionMask &= unchecked((byte)~MissionBit(mission.Index));
                pc.Quests.SaveQuestNow(game, mission.QuestID);
                handler.UpdateContents(game, mission, pc, 0, false, 0);
            }
            return 1;
        }
        menu.Page = 21;
        return 0;
    }

    /// <summary>
    /// The kind 0 open of a dialog mission without pages before its REWARD page (true: shown).
    /// CQTUTORIAL2_CH_1 (sub_87D910) opens it at once; CQTUTORIAL2_CH_2 and the step 3 quests check
    /// first (they show their refusal page and return false).
    /// </summary>
    protected virtual bool CanOpenDialogReward(Game game, PlayerCharacter pc, QuestMission6 mission) => true;

    // m_adw1E[nIndex] (the original reads past the 19 DWORDs into the next members; null here).
    private static string? TalkAt(QuestMission6 mission, int nIndex) =>
        nIndex >= 0 && nIndex < mission.Talks.Length ? mission.Talks[nIndex] : null;

    /// <summary>
    /// The dialog mission done by an event of the player (the slots 49 / 50 / 51 / 52 of the
    /// tutorial quests): the mission mask 1, W0A 1, the reward key 1, saved, then the contents
    /// string of the quest (index 1, one value 1; <paramref name="bNoSend"/> the original's 2). The
    /// contents update's result.
    /// </summary>
    protected bool MarkDialogMissionDone(Game game, PlayerCharacter pc, QuestEntry entry, string contents, bool bNoSend)
    {
        BasicQuestData data = new(entry.Data);
        data.MissionMask = 1;
        data.W0A = 1;
        data.RewardKey = 1;
        pc.Quests.SaveQuestNow(game, ID);
        return pc.UpdateQuestContentsString(game, ID, 1, contents, 1, 1, 0, 0, 0, bNoSend);
    }

    /// <summary>
    /// The next tutorial step given in a talk (slot 85 / slot 22 of the steps 3 .. 5): the next
    /// quest's data prepared and, when that answers 1, its event 5 raised at the player (kind 0,
    /// the player as the argument: the start).
    /// </summary>
    protected static void GiveNextQuest(Game game, PlayerCharacter pc, string nextQuest)
    {
        uint dwNext = game.Quests.Server.GetQuestIDByCodeName(nextQuest);
        if (pc.Quests.PrepareQuestData(game, dwNext) == 1)
            pc.RaiseEvent(dwNext, 5, 0, pc);
    }
}
