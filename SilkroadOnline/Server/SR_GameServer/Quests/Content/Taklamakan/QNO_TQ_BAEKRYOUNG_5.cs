using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_5 (QNO_TQ_BAEKRYOUNG_5.cpp, C135 porter; object g_QNO_TQ_BAEKRYOUNG_5
/// 0xD52F98, dynamic initializer sub_8E16A0, template Q001): after QNO_TQ_BAEKRYOUNG_4 (level 88,
/// party level 98) at NPC_CH_POTION: the accept gives ITEM_QNO_TQ_BAEKRYEONG_5_01, delivered to
/// NPC_CH_BEGGARBOY (kind 3) and paid there. The talk goes through QuestScript::TwoNPCTalk to the
/// own slots 103 / 104 (the texts and the item are spelt BAEKRYEONG).
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_5() : BasicQuest("QNO_TQ_BAEKRYOUNG_5"), IQuestTwoNpcTalk
{
    /// <summary>s_pszBaek5Item: the item of the quest.</summary>
    private const string Baek5Item = "ITEM_QNO_TQ_BAEKRYEONG_5_01";

    /// <summary>The single answer of vf104's kind 0 page.</summary>
    private static readonly string[] AnswerGive = ["SN_TALK_QNO_TQ_BAEKRYEONG_5_07"];

    /// <summary>
    /// vf55 (0x8E1710). The stores in the binary's order; the deliver mission (kind 3): the item
    /// taken at NPC_CH_BEGGARBOY and given back once (both lists one item), the reward window flag.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_4");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_POTION";
        npcList.Npcs[1] = "NPC_CH_BEGGARBOY";
        MissionNpcs.Add("NPC_CH_BEGGARBOY");
        Npcs2.Add("NPC_CH_POTION");
        RewardChoices = 1;
        QuestMission3 pDeliver = new() { Server = game.Quests.Server };
        pDeliver.QuestID = ID;
        pDeliver.DeliverItemCounts[0] = 1;
        pDeliver.Deliver2ItemCounts[0] = 1;
        pDeliver.Index = 0;
        pDeliver.NpcCodeName = "NPC_CH_BEGGARBOY";
        pDeliver.Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_5_01";
        pDeliver.PayFlag = 1;
        pDeliver.DeliverCount = 1;
        pDeliver.DeliverItems[0] = Baek5Item;
        pDeliver.Deliver2Count = 1;
        pDeliver.Deliver2Items[0] = Baek5Item;
        Missions.Add(pDeliver);
        TalkMenuTitles[0] = "SN_NPC_CH_POTION_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_BEGGARBOY_QS";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_5_02";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (sub_8E6440, folded; QNO_TQ_BAEKRYOUNG_16.cpp): QuestScript::TwoNPCTalk (slots 103 / 104). Without a player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.TwoNPCTalk(game, this, obj, nEvent, nKind, pc) : 0;

    /// <summary>
    /// Slot 103 (vf103 0x8E19A0): the talk of NPC_CH_POTION (handler 0). Kind 0: status 4 the offer
    /// "_01" with accept / deny (page 1); running: the first talk only marks the data started (menu
    /// closed, spots), later "_04" with OK (page 0); another status is returned. Kind 1: the spots.
    /// Kind 2, status 4: page 1 (page 2) with the answer 5 needs a free inventory slot ("_05"
    /// without one), gives the item (AddItem_EXT), prepares the quest data and starts the quest with
    /// "_02"; another answer "_03"; page 2 closes. Kind 2 otherwise: page 2 sends the chat "_09",
    /// then page 0 or 2 closes the menu and updates the spots; other pages return the status.
    /// </summary>
    /// <remarks>Running without quest data (the original reads through NULL): 0. A failed AddItem_EXT returns its BOOL as 1 / 0.</remarks>
    public int OnFirstNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_BAEKRYEONG_5_01", 1, 2, handler);
            }
            if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8)
                return pc.GetQuestStatus(ID);
            if (pc.GetQuestData(ID) is not { } entry)
                return 0;
            BasicQuestData data = new(entry.Data);
            if (data.Started != 1)
            {
                data.Started = 1;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, npc);
            }
            menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_BAEKRYEONG_5_04", 0, 1, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 4)
        {
            uint dwPage = menu.Page;
            if (dwPage != 0)
            {
                if (dwPage != 2)
                    return byStatus;
                pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_5_09");
            }
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        if (menu.Page != 1)
        {
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        int nAnswer = unchecked((int)menu.Response - 5);
        menu.Page = 2;
        if (nAnswer != 0)
            return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_BAEKRYEONG_5_03", 0, 1, handler);
        if (pc.FindEmptySlotNum(0, out _) == 0)
            return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_BAEKRYEONG_5_05", 0, 1, handler);
        bool bAdded = pc.AddItemExt(game, 0, Baek5Item, 1, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult != 1)
            return bAdded ? 1 : 0;
        int nResult = pc.PrepareQuestData(game, ID);
        if (nResult != 1)
            return nResult;
        StartQuest(game, pc);
        return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_BAEKRYEONG_5_02", 0, 1, handler);
    }

    /// <summary>
    /// Slot 104 (vf104 0x8E1C30): the talk of NPC_CH_BEGGARBOY (handler 1). Kind 0: a started quest
    /// with the item shows "_06" with the answer "_07" (page 1). Kind 1: the spots. Kind 2: page 1
    /// the reward window "_08" (page 3); page 3 sets the reward key 1 and the pay step 1 (saved) and
    /// pays (slot 65 with 1; else the pay log); then the menu closes, COMMON_END after a pay
    /// (m_dw48C) and the spots.
    /// </summary>
    /// <remarks>
    /// Without quest data (the original reads / writes through NULL): kind 0 returns the item count,
    /// page 3 is not paid. The binary returns void at the end: the spots' result here.
    /// </remarks>
    public int OnSecondNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[1];
        if (nKind == 0)
        {
            int nItems = pc.InquireSameItem(game, 0, Baek5Item, 2, -1, true);
            if (pc.GetQuestData(ID) is not { } entry || new BasicQuestData(entry.Data).Started != 1 || nItems == 0)
                return nItems;
            menu.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_BAEKRYEONG_5_06", AnswerGive, 1, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (menu.Page == 1)
        {
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_TQ_BAEKRYEONG_5_08", handler);
        }
        bool bPaid = false;
        if (menu.Page == 3 && pc.GetQuestData(ID) is { } pay)
        {
            BasicQuestData payData = new(pay.Data);
            payData.RewardKey = 1;
            payData.PayStep = 1;
            pc.SaveQuestNow(game, ID);
            if (PayQuest(game, pc, npc, 1) != 0)
                bPaid = true;
            else
                game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
        }
        return HelpersTQB.EndTalk(game, this, pc, npc, bPaid);
    }
}
