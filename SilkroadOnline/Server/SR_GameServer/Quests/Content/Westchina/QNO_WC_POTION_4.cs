using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_POTION_4 (QNO_WC_POTION_4.h/.cpp; the global g_QNO_WC_POTION_4 0xD34B98, dynamic
/// initializer sub_897310, template Q001; C134): after QNO_WC_POTION_3 (level 22, party level 32;
/// the items ITEM_QNO_WC_POTION_3_01 / _02 needed) at NPC_CH_ACCESSORY: _01 / _02 are exchanged for
/// ITEM_QNO_WC_POTION_3_03 (a deliver mission, kind 3), which NPC_WC_SPECIAL takes for the pay. A
/// dropped quest may start again. Own slots 103 / 104.
/// </summary>
public sealed class QNO_WC_POTION_4() : BasicQuest("QNO_WC_POTION_4"), IQuestTwoNpcTalk
{
    private const string Item01 = "ITEM_QNO_WC_POTION_3_01";
    private const string Item02 = "ITEM_QNO_WC_POTION_3_02";
    private const string Item03 = "ITEM_QNO_WC_POTION_3_03";

    /// <summary>
    /// vf55 (0x897380): the quest lists flag, the achievement limit 1, the pre-quest
    /// QNO_WC_POTION_3, level 22 (party level 32), the items _01 and _02 needed (flag 4), the NPCs
    /// NPC_CH_ACCESSORY / NPC_WC_SPECIAL, RetryAfterDrop, the mission NPC NPC_WC_SPECIAL, one reward
    /// choice, the deliver mission (1 x _03 at NPC_CH_ACCESSORY; the pay flag 1), the talk menu
    /// titles and texts, then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_POTION_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_WC_POTION_3");
        cond.Flags |= 1;
        cond.PartyLevel = 32;
        cond.MinLevel = 22;
        cond.Flags |= 4;
        cond.AllItems.Add(Item01);
        cond.AllItems.Add(Item02);
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_ACCESSORY";
        npcList.Npcs[1] = "NPC_WC_SPECIAL";
        RetryAfterDrop = 1;
        MissionNpcs.Add("NPC_WC_SPECIAL");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_ACCESSORY",
            Contents = "SN_CON_QNO_WC_POTION_4",
            DeliverCount = 1,
            PayFlag = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = Item03;
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CH_ACCESSORY_QS";
        TalkMenuTitles[1] = "SN_NPC_WC_SPECIAL_QS";
        TalkFail = "SN_TALK_QNO_WC_POTION_4_04";
        TalkAccept = "SN_TALK_QNO_WC_POTION_4_02";
        ChatDeliver = "SN_TALK_QNO_WC_POTION_4_07";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (sub_8E6440, folded; QNO_TQ_BAEKRYOUNG_16.cpp's .obj): <see cref="QuestScriptUtil.TwoNPCTalk"/> (103 / 104).</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.TwoNPCTalk(game, this, obj, nEvent, nKind, other);

    // TakeOnePotion4Item (QNO_WC_POTION_4.cpp): one stack of the item deleted (InquireSameItem 0,
    // -1; the result is not read) when the player holds it (InquireSameItem 2, 0); else an assert.
    private static void TakeOnePotion4Item(Game game, PlayerCharacter pc, string item)
    {
        if (QuestScriptUtil.InquireItem(game, pc, item, 2, 0) != 0)
            QuestScriptUtil.DeleteItem(game, pc, QuestScriptUtil.InquireItem(game, pc, item, 0, -1), 1, 0);
        else
            Diagnostics.AssertFail("CQNO_WC_POTION_4: no " + item);
    }

    /// <summary>
    /// vf103 (0x897680): the talk of NPC_CH_ACCESSORY (the offer and the accept), handler 0. Kind 0:
    /// status 4 the offer "_01" with NEXT (page 10); running: the first talk only marks the data
    /// started (menu closed, spots), later "_03" (page 0); status 2 "_02" (page 0). Kind 1: the menu
    /// closed, the spots. Kind 2, status 4: pages 0 / 2 close; page 1 (page 0) with the answer 5
    /// gives the deliver items (slot 83, handler 0, 1: given -> the deliver chat, 2 -> page 2 and
    /// the end) and starts the quest with its configured accept text; another answer "_04" (page
    /// 2); page 10 (page 0) takes one _01 and one _02 (a missing one asserts), gives the deliver
    /// items and starts the quest with "_02". Kind 2 otherwise: the menu closed, the spots.
    /// </summary>
    /// <remarks>
    /// The binary returns void: the last call's result here (0 on the paths that end on a test). A
    /// running quest without quest data (the original dereferences it) gives 0.
    /// </remarks>
    public int OnFirstNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? data = pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_4_01", Answers, 4, 1, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (data == null)
                    return 0;
                BasicQuestData quest = new(data.Data);
                if (quest.Started == 1)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_4_03", Answers, 0, 1, handler);
                }
                quest.Started = 1;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, npc);
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_4_02", Answers, 0, 1, handler);
        }
        if (nKind == 2 && pc.GetQuestStatus(ID) == 4)
        {
            string? accept;
            switch (menu.Page)
            {
                case 0:
                case 2:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                case 1:
                    if (menu.Response != 5)
                    {
                        menu.Page = 2;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_4_04", Answers, 0, 1, handler);
                    }
                    menu.Page = 0;
                    accept = TalkAccept;
                    break;
                case 10:
                    menu.Page = 0;
                    TakeOnePotion4Item(game, pc, Item01);
                    TakeOnePotion4Item(game, pc, Item02);
                    accept = "SN_TALK_QNO_WC_POTION_4_02";
                    break;
                default:
                    return 0;
            }
            byte byResult = GiveMissionItems(game, pc, handler, 1);
            if (byResult == 1)
            {
                pc.SendQuestEventMessage(ChatDeliver);
            }
            else if (byResult == 2)
            {
                menu.Page = 2;
                return 0;
            }
            int nResult = pc.PrepareQuestData(game, ID);
            if (nResult != 1)
                return nResult;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, ID, accept, Answers, 0, 1, handler);
        }
        if (nKind != 1 && nKind != 2)
            return 0;
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// vf104 (0x897A40): the talk of NPC_WC_SPECIAL (the item taken and the pay), handler 1. Kind 0:
    /// running (the first talk only marks the data started: menu closed, spots) or status 2: "_05"
    /// with NEXT (page 10). Kind 1: the menu closed, the spots. Kind 2, not status 4: page 10 the
    /// reward window "_06" (page 0) and the end; page 0 takes every _03 (InquireSameItem 2, 0 for the
    /// count, 0, 0 for the slot): deleted (WORD result 1): the reward key 1, status 8 (1, 1), the
    /// pay step 1, saved and slot 65 with 1 (COMMON_END, or logged); then (pages 0 / 2) the menu
    /// closed and the spots.
    /// </summary>
    /// <remarks>
    /// The binary returns void: the last call's result here (0 on the paths that end on a test). The
    /// original writes the quest data without a NULL check; a running quest without it gives 0 at
    /// kind 0, and the pay writes are skipped without it.
    /// </remarks>
    public int OnSecondNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? data = pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[1];
        if (nKind == 0)
        {
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (data == null)
                    return 0;
                BasicQuestData quest = new(data.Data);
                if (quest.Started != 1)
                {
                    quest.Started = 1;
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                }
            }
            else if (pc.GetQuestStatus(ID) != 2)
            {
                return 0;
            }
            menu.Page = 10;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_4_05", Answers, 4, 1, handler);
        }
        if (nKind == 2)
        {
            if (pc.GetQuestStatus(ID) == 4)
                return 0;
            uint dwPage = menu.Page;
            if (dwPage == 10)
            {
                menu.Page = 0;
                return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_WC_POTION_4_06", handler);
            }
            if (dwPage != 0 && dwPage != 2)
                return 0;
            if (dwPage == 0)
            {
                int nCount = QuestScriptUtil.InquireItem(game, pc, Item03, 2, 0);
                if (nCount >= 1)
                {
                    int nSlot = QuestScriptUtil.InquireItem(game, pc, Item03, 0, 0);
                    if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nCount, 0) == 1)
                    {
                        if (data != null)
                            new BasicQuestData(data.Data).RewardKey = 1;
                        pc.UpdateQuestStatus(game, ID, 8, true, true);
                        if (data != null)
                            new BasicQuestData(data.Data).PayStep = 1;
                        pc.SaveQuestNow(game, ID);
                        if (PayQuest(game, pc, npc, 1) != 0)
                            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
                        else
                            game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                    }
                }
            }
        }
        else if (nKind != 1)
        {
            return 0;
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, npc);
    }
}
