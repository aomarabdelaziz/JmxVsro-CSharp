using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Templates;

/// <summary>
/// The code shapes of QuestTemplates.h that the quest classes of the content share (the binary
/// repeats them per quest with other names / constants; the shape group, Q0xx, is named in each
/// member), as static building blocks over a <see cref="BasicQuest"/>.
/// </summary>
/// <remarks>
/// <para>
/// How to use: a content class (wave 2) derives from <see cref="BasicQuest"/> (or from
/// <see cref="AllBasicEventQuest"/> for the CQEV_ALL_BASIC_* shape) and, where its C++ copy is one
/// of these macros, calls the member with the macro's arguments from the matching slot, e.g.
/// <code>
/// // QUEST_SETUP_GATHER_AT_NPC(CQNO_RM_ARCHEMY_1, "QNO_RM_ARCHEMY_1", Item, NPC, Monster, 10)
/// public override int SetupConfig(Game game) =&gt;
///     QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_ARCHEMY_1", Item, Npc, Monster, 10);
///
/// // QUEST_DROP_TAKE_ITEMS(CQNO_CH_HWAN_1_3_1, Item1, Item2)
/// public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =&gt;
///     QuestTemplates.DropResetTakeItems(game, this, obj, false, Item1, Item2);
/// </code>
/// The C++ string concatenations of the macros ("SN_TALK_" Quest "_01") are built from the quest
/// name argument at set-up time.
/// </para>
/// <para>
/// Not here (with their content classes in wave 2): the event handler shapes (Q003
/// OnInstanceInvitaionAnswered, the C137 / C139 OnSetupQuest / OnAbortQuest / OnPreUseItem item
/// handlers, the leave / enter world, dead, timer and update shapes of the instance, Hwan, soldier
/// and TQ quests). They are <c>GameEventHandler</c>s, whose Handle gets no Game, while their bodies
/// need it (the inventory, the quest data saves, the world layer values, which have no C# member
/// yet); the way they reach the game is a design choice of their port.
/// </para>
/// </remarks>
public static partial class QuestTemplates
{
    /// <summary>
    /// QuestScript_RemoveItems (sub_915530, BasicQuest.cpp): every stack of the item deleted from the
    /// player's inventory (InquireSameItem: the count of the first stack, then its slot), until none
    /// is left or a deletion fails.
    /// </summary>
    public static void RemoveItems(Game game, PlayerCharacter pc, string? itemCodeName)
    {
        int nResult = pc.InquireSameItem(game, 0, itemCodeName, 1, -1, true);
        for (int nCount = nResult; nResult != 0; nCount = nResult)
        {
            int nSlot = pc.InquireSameItem(game, 0, itemCodeName, 0, -1, true);
            InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, 0);
            if (wResult != 1)
                break;
            nResult = pc.InquireSameItem(game, 0, itemCodeName, 1, -1, true);
        }
    }

    /// <summary>
    /// QEV_AllBasicTalkMenu (sub_87BE20, QEV_ALL_BASIC_12.cpp; slot 31 of CQEV_ALL_BASIC_1 .. 12, one
    /// body by identical code folding): event 11. The talk menu item of the quest (its name) is
    /// enabled for the player while the quest is not closed (4): running (1, 7, 8), or dropped (6)
    /// when the quest may not start again (then status 4 (1, 1) and saved first). The result of
    /// EnableTalkMenuItem (1 / 0); 0 when the quest is not ready.
    /// </summary>
    /// <remarks>The original also asks for the quest data before the status change and does not read it.</remarks>
    public static int AllBasicTalkMenu(Game game, BasicQuest quest, PlayerCharacter pc)
    {
        if (quest.Ready == 0)
            return 0;
        uint dwID = quest.ID;
        PlayerQuestManager quests = pc.Quests;
        bool bEnable = false;
        if (quests.GetQuestStatus(dwID) != 4)
        {
            if (quests.GetQuestStatus(dwID) == 1 || quests.GetQuestStatus(dwID) == 7 || quests.GetQuestStatus(dwID) == 8)
            {
                bEnable = true;
            }
            else if (quests.GetQuestStatus(dwID) == 6 && quest.RetryAfterDrop == 0)
            {
                quests.UpdateQuestStatus(game, dwID, 4, true, true);
                quests.SaveQuestNow(game, dwID);
                bEnable = true;
            }
        }
        string name = game.Quests.Server.GetQuestName(dwID);
        return pc.EnableTalkMenuItem(name, bEnable) ? 1 : 0;
    }

    /// <summary>
    /// Q012 (QUEST_DROP_TAKE_ITEMS, 6 copies; 0x8F45A0 of CQNO_CH_HWAN_1_3_1 / CQNO_EU_HWAN_1_3_1) and
    /// Q106 (QUEST_DROP_RESET_TAKE_ITEM; <paramref name="bClearW06"/> true, one item): slot 29
    /// (OnEvent08, the quest dropped; the player first). The player's quest data is reset (W0C 0,
    /// Started 0, the missions 0xFF, the reward key 0, with <paramref name="bClearW06"/> W06 0) and
    /// saved, then slot 63 (DropQuest with 1). A ready quest then updates the spots (slot 70 without
    /// NPC), takes the items from the player (<see cref="RemoveItems"/>, in order) and gives a counted
    /// start back (RepeatLeft below RepeatMax). DropQuest's result, or (ready) 1.
    /// </summary>
    /// <remarks>
    /// The original returns the condition's address when ready (1 here). Q012 reads the quest data
    /// without a check (a NULL write); Q106 returns 0 without it, as both do here.
    /// </remarks>
    public static int DropResetTakeItems(Game game, BasicQuest quest, GameObject? obj, bool bClearW06, params ReadOnlySpan<string> items)
    {
        if (obj is not PlayerCharacter pc || pc.Quests.Find(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.W0C = 0;
        data.Started = 0;
        data.MissionMask = 0xFF;
        data.RewardKey = 0;
        if (bClearW06)
            data.W06 = 0;
        pc.Quests.SaveQuestNow(game, quest.ID);
        int nResult = quest.DropQuest(game, pc, 1);
        if (quest.Ready == 0)
            return nResult;
        quest.UpdateSpots(game, pc, null);
        foreach (string item in items)
            RemoveItems(game, pc, item);
        if (quest.Condition is { } cond && cond.RepeatMax > 0 && cond.RepeatLeft < cond.RepeatMax)
            ++cond.RepeatLeft;
        return 1;
    }

    /// <summary>
    /// Q005 (QUEST_SETUP_GATHER_AT_NPC, 10 copies: CQNO_RM_MEETROC_ECT_1 / 2, CQNO_RM_ARCHEMY_1 .. 8
    /// ::vf55): SetupConfig of a quest with one gather mission (kind 1) at one NPC. The start
    /// conditions (flags 2 | 1, PartyLevel 100, minimum level 80, flag 4 and the item among the any
    /// items), the NPC (NpcList and Npcs2), RewardChoices 1, one monster with the drop ratio 0 (the
    /// item comes from elsewhere), <paramref name="nItemNeed"/> items paid per item (PayKind 1), the
    /// contents "SN_CON_&lt;quest&gt;", the menu title "SN_&lt;npc&gt;_QS" and the talk texts
    /// SN_TALK_&lt;quest&gt;_01 .. 07, then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>
    /// The stores are in the binary's order. The condition and the NPC list are made by slot 17
    /// before SetupConfig; without them (not through slot 17) the set-up asserts and fails (0).
    /// </remarks>
    public static int SetupGatherAtNpc(Game game, BasicQuest quest, string questName, string item, string npc,
                                       string monster, int nItemNeed)
    {
        if (quest.Condition is not { } cond || quest.NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QUEST_SETUP_GATHER_AT_NPC: no set-up blocks " + quest.CodeName);
            return 0;
        }
        cond.Flags |= 2;
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 80;
        cond.Flags |= 4;
        cond.AnyItems.Add(item);
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = npc;
        quest.Npcs2.Add(npc);
        quest.RewardChoices = 1;
        QuestMission1 mission = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            QuestID = quest.ID,
            Index = 0,
            NpcCodeName = npc,
            Contents = "SN_CON_" + questName,
            ItemNeed = nItemNeed,
            ItemCodeName = item,
            PayKind = 1,
        };
        mission.DropRatios[0] = 0.0f;
        mission.Monsters[0] = monster;
        quest.Missions.Add(mission);
        quest.TalkMenuTitle = "SN_" + npc + "_QS";
        quest.TalkProgress = "SN_TALK_" + questName + "_01";
        quest.TalkAccept = "SN_TALK_" + questName + "_02";
        quest.TalkNoReward = "SN_TALK_" + questName + "_03";
        quest.TalkFail = "SN_TALK_" + questName + "_05";
        quest.TalkReward = "SN_TALK_" + questName + "_06";
        quest.TalkCannot = "SN_TALK_" + questName + "_04";
        quest.ChatComplete = "SN_TALK_" + questName + "_07";
        return quest.LoadReward(game, quest.ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Q018 (QUEST_TRADE_ONEVENT01, 5 copies: CQNO_TRADE_CH_SPECIAL2_1 / WC_SPECIAL2_1 / TK / RM /
    /// AM_SPECIAL_1::vf22): slot 22 (OnEvent01, the talk; the NPC first, the player last). The NPC
    /// NpcList[0] gets the quest's own talk (<paramref name="talkFirstNpc"/>, TalkFirstNPC: the
    /// player, the NPC, the kind; 0 when the quest is not ready), the NPC NpcList[1] the shared
    /// <paramref name="talkSecondNpc"/> (CQTradeSpecialBase::TalkSecondNPC sub_8CC8D0, QTradeSpecial.h:
    /// the NPC, the event, the kind, the player); another NPC returns CompareText's non-zero result.
    /// </summary>
    /// <remarks>
    /// The two talks are CQTradeSpecialBase's (QTradeSpecial, ported with its classes); they come in
    /// as delegates (cache them, e.g. as static method groups, to keep the talk free of allocations).
    /// Without the player or the NPC list: 0.
    /// </remarks>
    public static int TradeOnEvent01(Game game, BasicQuest quest, GameObject? npc, int nEvent, int nKind, object? other,
                                     Func<Game, PlayerCharacter, GameObject, int, int> talkFirstNpc,
                                     Func<Game, GameObject, int, int, PlayerCharacter, int> talkSecondNpc)
    {
        if (npc == null || other is not PlayerCharacter pc || quest.NpcList is not { } npcList)
            return 0;
        string codeName = BasicQuest.CodeNameOf(npc) ?? string.Empty;
        int nResult = QuestServer.CompareText(codeName, npcList.Npcs[0] ?? string.Empty);
        if (nResult == 0)
        {
            if (quest.Ready == 0)
                return 0;
            return talkFirstNpc(game, pc, npc, nKind);
        }
        nResult = QuestServer.CompareText(codeName, npcList.Npcs[1] ?? string.Empty);
        if (nResult != 0)
            return nResult;
        return talkSecondNpc(game, npc, nEvent, nKind, pc);
    }

    /// <summary>
    /// QUEST_CHECK_RAISE_ASK_DATA (2 copies, C128: CQNO_CH_HWAN_2_1 / CQNO_EU_HWAN_2_1::vf01): slot 1
    /// (CheckRaise): when the raised item is <paramref name="itemCodeName"/> (CompareText) the
    /// player's quest data is asked (not used). Always false (0).
    /// </summary>
    public static bool CheckRaiseAskData(BasicQuest quest, PlayerCharacter pc, object? item, string itemCodeName)
    {
        if (QuestServer.CompareText(itemCodeName, BasicQuest.CodeNameOf(item) ?? string.Empty) == 0)
            pc.Quests.Find(quest.ID);
        return false;
    }
}
