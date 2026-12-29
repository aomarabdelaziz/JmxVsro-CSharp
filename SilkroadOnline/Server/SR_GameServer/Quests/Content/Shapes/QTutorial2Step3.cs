using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>sQTutorial2Step3Text (QTutorial2Step3.h): the texts of a step 3 quest (the CH_3 values in the docs).</summary>
/// <param name="CodeName">"QTUTORIAL2_CH_3".</param>
/// <param name="PreQuest">"QTUTORIAL2_CH_2".</param>
/// <param name="NextQuest">"QTUTORIAL2_CH_4".</param>
/// <param name="Necklace">"ITEM_CH_NECKLACE_01_A".</param>
/// <param name="Contents">"SN_CON_QTUTORIAL2_CH_3".</param>
/// <param name="FirstNpc">"NPC_CH_ACCESSORY".</param>
/// <param name="SecondNpc">"NPC_CH_SOLDIER_SO1" (EU: "NPC_EU_ADVICE3").</param>
/// <param name="FirstTitle">"SN_NPC_CH_ACCESSORY_QS".</param>
/// <param name="SecondTitle">"SN_NPC_CH_SOLDIER_SO1_QS".</param>
/// <param name="Talks">[n]: "SN_TALK_QTUTORIAL2_CH_3_0&lt;n&gt;" (10 entries, the used ones set).</param>
/// <param name="NextTalks">[n]: "SN_TALK_QTUTORIAL2_CH_4_&lt;n&gt;" (11 entries, the used ones set).</param>
/// <param name="Country">The start condition's country (CH 0, EU 1).</param>
public sealed record QTutorial2Step3Text(
    string CodeName, string PreQuest, string NextQuest, string Necklace, string Contents, string FirstNpc,
    string SecondNpc, string FirstTitle, string SecondTitle, string?[] Talks, string?[] NextTalks, byte Country);

/// <summary>
/// CQTutorial2Step3&lt;TQuest&gt; (QTutorial2Step3.h / .inl, C130): the tutorial step 3 quests
/// CQTUTORIAL2_CH_3 and CQTUTORIAL2_EU_3. The accessory trader gives the quest with the necklace;
/// picking the necklace up (event 12) completes the dialog mission of the second NPC; the reward
/// is the reward block's slot items, the helmet of the quest (<see cref="GiveHelmet"/>), exp,
/// gold and the inventory expansion. The dialog mission talk leads to the step 4 (potions, its
/// start). Overrides 22, 52, 55, 58, 61, 62, 63, 66, 67, 70 and 85.
/// </summary>
/// <remarks>
/// The addresses (CH_3 / EU_3): 22 0x87F930 / 0x885C40, 52 0x87F4F0 / 0x885B60, 55 0x87ED30 /
/// 0x885500, 58 0x87F430 / 0x885AE0, 67 0x87EFF0 / 0x8857C0, 85 0x87FFC0 / 0x8862D0,
/// TalkDialogMission sub_880500 / sub_886810; folded: 61 sub_87F4B0, 62 sub_87F3F0, 63 sub_885A90,
/// 66 sub_87F2C0, 70 sub_87F5D0. The slots 58 / 61 / 62 / 63 are <see cref="TutorialEventQuest"/>'s
/// (event 12).
/// </remarks>
public abstract class QTutorial2Step3 : TutorialEventQuest
{
    /// <summary>The quest of the code name with its texts.</summary>
    protected QTutorial2Step3(string codeName, QTutorial2Step3Text text)
        : base(codeName, 12, BasicQuestHandlerSlot.Event12, text.Contents)
    {
        Text = text;
    }

    /// <summary>The texts of the quest (TQuest::s_Text).</summary>
    public QTutorial2Step3Text Text { get; }

    /// <summary>
    /// TQuest::GiveHelmet (CH_3 sub_87F200, EU_3 sub_8859D0): the helmet of the player's gender and
    /// armour type given; true when the WORD result is 1.
    /// </summary>
    protected abstract bool GiveHelmet(Game game, ref ushort wResult, PlayerCharacter pc);

    /// <summary>
    /// Slot 55 (vf55; CH_3 0x87ED30, EU_3 0x885500): the start conditions (the previous step,
    /// country, level 1), the two NPCs (the accessory trader and the second NPC), the dialog mission
    /// at the second NPC, the talk texts and the reward (500 exp, slot 0: 10 newbie return scrolls).
    /// 1; 0 (asserted) without the set-up blocks.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTutorial2Step3::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        QTutorial2Step3Text t = Text;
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
            QuestID = ID,
            Index = 0,
            Contents = t.Contents,
            NpcCodeName = t.SecondNpc,
            PayFlag = 1,
        };
        mission.Talks[0] = t.Talks[4];
        mission.Talks[1] = t.Talks[8];
        mission.Dw11 = 1;
        Missions.Add(mission);
        TalkMenuTitles[0] = t.FirstTitle;
        TalkMenuTitles[1] = t.SecondTitle;
        TalkProgress = t.Talks[1];
        TalkAccept = t.Talks[2];
        TalkNoReward = t.Talks[3];
        TalkCannot = t.Talks[9];
        TalkFail = t.Talks[7];
        RewardIndexCount = 0;
        QuestReward reward = new() { Exp = 500 };
        reward.SlotKinds[0] = 1;
        reward.SlotItemCodeNames[0, 0] = "ITEM_ETC_SCROLL_RETURN_NEWBIE_01";
        reward.SlotCounts[0] = 10;
        AddReward(reward);
        return 1;
    }

    /// <summary>
    /// Slot 52 (vf52; event 12, the player, the item picked up last): the necklace marks the dialog
    /// mission of the second NPC done (<see cref="TutorialQuest.MarkDialogMissionDone"/>, sent),
    /// then the spots with the object the second NPC's reference ID finds. Another item: the
    /// comparison's result (CompareStringA - 2); without quest data 0.
    /// </summary>
    /// <remarks>
    /// The original looks the NPC up with Quest::CGameServer slot 6 (CGame::FindObjectByID) by its
    /// reference object ID, as the port does.
    /// </remarks>
    public override int OnEvent12(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        int nResult = CompareNoCase(CodeNameOf(other), Text.Necklace);
        if (nResult != 0)
            return nResult;
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        GameObject? soldier = game.Quests.Server.FindObject(game.Quests.Server.GetRefObjIDByCodeName(Text.SecondNpc));
        MarkDialogMissionDone(game, pc, entry, Text.Contents, false);
        return UpdateSpots(game, pc, soldier);
    }

    /// <summary>
    /// Slot 22 (vf22; the NPC, the event, the answer kind, the player): CBasicQuest::OnEvent01's
    /// pages without the script function. A talk the missions keep (slot 85 returned 0) still
    /// refreshes the spots; the accept gives the necklace (a dry run first: without a free slot the
    /// talk [6] menu); the offer has no daily check; a running quest with a reward pays at an NPC
    /// other than the first one (its REWARD page 3, the slot returns 0).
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
            byte byFree = pc.FindEmptySlotNum(0, out _);
            pc.AddItemExt(game, 0, Text.Necklace, 1, out _, 0, 0, 1, 0, true);
            if (byFree < 1)
                return ShowQuestMenu(pc, Text.Talks[6], 0, 1, handler);
            pc.AddItemExt(game, 0, Text.Necklace, 1, out _, 0, 0, 0, 0, true);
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
                return ShowPayPage(game, pc, handler, 0);
            menu.Page = 0;
            return ShowQuestMenu(pc, TalkCannot, 0, 1, handler);
        }
        if (byStatus != 2)
            return 0;
        menu.Page = 3;
        return ShowQuestMenu(pc, TalkReward, 5, 1, handler);
    }

    /// <summary>Slot 66 (sub_87F2C0): QTutorial2::CanPayReward (the slot items and one more free slot for the helmet).</summary>
    public override int CanPayQuest(Game game, PlayerCharacter pc) => QTutorial2.CanPayReward(game, this, pc);

    /// <summary>Slot 67 (vf67): QTutorial2::GiveReward with the helmet of the quest.</summary>
    public override int GiveReward(Game game, PlayerCharacter pc, GameObject? npc) =>
        QTutorial2.GiveReward(game, this, pc, npc, GiveHelmet);

    /// <summary>Slot 70 (sub_87F5D0, C125): CBasicQuest::UpdateTutorialSpots.</summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc) => UpdateTutorialSpots(game, pc, npc);

    /// <summary>
    /// Slot 85 (vf85; the NPC, the event, the kind, the player): the dialog missions (6) of the NPC
    /// (<see cref="TutorialQuest.TalkDialogMission"/>). A talk that does not complete one (or an
    /// offered quest) may give the next step when this quest was achieved once and the next one is
    /// not taken (not for kind 1): "SN_TALK_COMMON_MAXQUEST" at 33 quests; with two free slots 20 HP
    /// and 20 MP potions, the next step (event 5) and its talk [2]; else its talk [8] (page 9). A
    /// completed mission with pay flag 1 pays the quest (the next step's talk [1]); else the quest
    /// is marked started. 0 when the NPC is not one of the quest's or a mission took the talk; 1
    /// when no dialog mission of the NPC exists.
    /// </summary>
    public override int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        if (pc == null)
            return 0;
        int nNPC = FindTalkNpc(npc);
        if (nNPC < 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (DialogMissionOf(i, npc) is not { } mission)
                continue;
            mission.NpcHandler = NpcHandlerAt(mission.Index + 1);
            if (pc.Quests.GetQuestStatus(mission.QuestID) == 4 ||
                TalkDialogMission(game, pc, mission, MissionHandlerList[i], npc, nKind) == 0)
            {
                if (pc.GetAchievementCountByName(game, Text.CodeName) == 1 &&
                    pc.GetQuestStatusByName(game, Text.NextQuest) == 4 && nKind != 1)
                {
                    if (pc.GetRecvQuestCount() >= 0x21)
                    {
                        pc.SendQuestEventMessage("SN_TALK_COMMON_MAXQUEST");
                    }
                    else
                    {
                        bool bNotPage9 = menu.Page != 9;
                        if (pc.FindEmptySlotNum(0, out _) >= 2)
                        {
                            pc.AddItemExt(game, 0, "ITEM_ETC_HP_POTION_01", 20, out _, 0, 0, 0, 0, true);
                            pc.AddItemExt(game, 0, "ITEM_ETC_MP_POTION_01", 20, out _, 0, 0, 0, 0, true);
                            GiveNextQuest(game, pc, Text.NextQuest);
                            ShowQuestMenu(pc, Text.NextTalks[2], 0, 1, NpcHandlerAt(nNPC));
                        }
                        else
                        {
                            ShowQuestMenu(pc, Text.NextTalks[8], 0, 1, NpcHandlerAt(nNPC));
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
                return PayDialogMission(game, pc, npc, mission, Text.NextTalks[1]);
            return StartAtDialogMission(game, pc, npc);
        }
        return 1;
    }

    /// <summary>
    /// The REWARD page check of sub_880500 / sub_886810 (page 9 first): the quest must be payable
    /// (else its fail text with OK from quest ID 0) and an armour worn (GetCurArmorType; else the
    /// next step's talk [10]).
    /// </summary>
    protected override bool CanOpenDialogReward(Game game, PlayerCharacter pc, QuestMission6 mission)
    {
        pc.Menu.Page = 9;
        if (CanPayQuest(game, pc) == 0)
        {
            ShowMenu1(pc, 0, TalkFail, Answers[0], mission.NpcHandler);
            return false;
        }
        if (pc.GetCurArmorType(null) == 0)
        {
            ShowMenu1(pc, 0, Text.NextTalks[10], Answers[0], mission.NpcHandler);
            return false;
        }
        return true;
    }
}
