using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Events;

// CNormalEvent's own slots 17 .. 45 and its helpers (NormalEvent.cpp).
public abstract partial class NormalEvent
{
    /// <summary>The most gold an event reward gives (GiveReward).</summary>
    public const int MaxRewardGold = 10000000;

    /// <summary>
    /// Slot 17 (vf17 0x92E380): the event set up after its script: one drop item, an event,
    /// automatic, global; SetupConfig (a failure asserted and logged "Quest SetupConfig fail : %d",
    /// 0), the pay items checked (0), the NPCs, the cumulative ratios and the first drop item
    /// registered at its reference object (a failure asserted, 0). 1.
    /// </summary>
    public override int Initialize(Game game)
    {
        DropItemCount = 1;
        IsEvent = 1;
        AutoQuest = 1;
        GlobalEvent = 1;
        if (SetupConfig(game) == 0)
        {
            Diagnostics.AssertFail("CNormalEvent::Slot17: SetupConfig");
            game.Quests.Server.Log(0x2000001, $"Quest SetupConfig fail : {ID}");
            return 0;
        }
        if (CheckPayItems(game) == 0)
            return 0;
        SetupNPCs(game);
        BuildCumulativeRatios();
        if (DropItems[0] is { } drop && CheckItemCodeName(game, drop) == 0)
        {
            Diagnostics.AssertFail("CNormalEvent::Slot17: drop item " + drop);
            return 0;
        }
        return 1;
    }

    /// <summary>
    /// Slot 18 (vf18 0x92E540): the event set up from its script function: one drop item, an
    /// event, automatic, global, no functions; InsertScriptData (0 on failure), the pay items
    /// checked (0), the NPCs, the cumulative ratios; with drop items the first one registered at its
    /// reference object (a failure asserted, 0). 1.
    /// </summary>
    public override int InitializeFromEventList(Game game, string scriptName)
    {
        DropItemCount = 1;
        IsEvent = 1;
        AutoQuest = 1;
        GlobalEvent = 1;
        FunctionCount = 0;
        if (InsertScriptData(game, scriptName) == 0)
            return 0;
        if (CheckPayItems(game) == 0)
            return 0;
        SetupNPCs(game);
        BuildCumulativeRatios();
        if (DropItemCount2 <= 0 || DropItems[0] is not { } drop || CheckItemCodeName(game, drop) != 0)
            return 1;
        Diagnostics.AssertFail("CNormalEvent::Slot18: drop item " + drop);
        return 0;
    }

    /// <summary>Slot 21 (pure): the set-up of the derived event (CEventAType: 1).</summary>
    public abstract int SetupConfig(Game game);

    /// <summary>Slot 22 (0x529760, mov eax, 1 / ret 0xC): 1.</summary>
    public virtual int Slot22(Game game, uint dwArg1, uint dwArg2, uint dwArg3) => 1;

    /// <summary>Slot 23 (0x677A00, ret 4): 1.</summary>
    public virtual int Slot23(Game game, uint dwArg1) => 1;

    /// <summary>Slot 24 (0x9856E0, ret 8): 1.</summary>
    public virtual int Slot24(Game game, uint dwArg1, uint dwArg2) => 1;

    /// <summary>
    /// Slot 25 (vf25 0x92F130): for every drop item (the first code name) the player has, one pay
    /// item (picked by <see cref="PickPayItemIndex"/>; index 0 gives 10 of the first) is added and
    /// one drop item taken. 1; 0 when an item is not added, or (asserted, logged " don`t have
    /// EventItem! CharName[%s] QuestID[%d] code[%d]") not taken.
    /// </summary>
    /// <remarks>
    /// The original passes the slot of the drop item in the low byte of a DWORD whose upper bytes
    /// are the player pointer's; the slot BYTE is passed here.
    /// </remarks>
    public virtual int GiveEventItems(Game game, PlayerCharacter pc)
    {
        int nCount = pc.InquireSameItem(game, 0, DropItems[0], 2, -1, true);
        if (nCount <= 0)
            return 1;
        int i = 0;
        for (;;)
        {
            byte byIndex = (byte)PickPayItemIndex(game, pc);
            ushort wResult;
            if (byIndex != 0)
                pc.AddItemExt(game, 0, PayItems[byIndex], 1, out wResult, 1, 0, 0, 0, true, 0, null, null);
            else
                pc.AddItemExt(game, 0, PayItems[0], 10, out wResult, 1, 0, 0, 0, true, 0, null, null);
            if (wResult != 1)
                return 0;
            byte bySlot = (byte)pc.InquireSameItem(game, 0, DropItems[0], 0, 0, true);
            pc.DelItemExt(game, 0, bySlot, 1, out wResult, 0, 0);
            if (wResult != 1)
            {
                Diagnostics.AssertFail("CNormalEvent::GiveEventItems: no event item");
                game.Quests.Server.Log(0x1000000, $" don`t have EventItem! CharName[{pc.Name}] QuestID[{ID}] code[{wResult}]");
                return 0;
            }
            if (++i >= nCount)
                return 1;
        }
    }

    /// <summary>
    /// Slot 26 (vf26 0x92EE90): the reward of the event to the player: the items (every one, or the
    /// selected ones of the types 1 / 2; a random one is selected first for type 2), experience and
    /// SP experience (with the source's game ID), gold (at most 10,000,000, written back),
    /// inventory expansion, skill points, the Hwan level; then a backup (0x80) and the log line 204.
    /// 1; 0 without room or when an item fails.
    /// </summary>
    /// <remarks>Without a source (the original reads its game ID through NULL) the experience comes from the player.</remarks>
    public virtual int GiveReward(Game game, PlayerCharacter pc, GameObject? source)
    {
        EventReward reward = Reward;
        if (reward.Type == 2)
            PickRandomReward(game);
        if (HasRewardSlots(game, pc) == 0)
            return 0;
        foreach (EventRewardItem item in reward.Items.Values)
        {
            if ((byte)(reward.Type - 1) > 1 || item.Selected != 0)
            {
                if (game.RefData.FindRefObj(unchecked((int)item.RefItemID)) is not { } refObj)
                    return 0;
                string codeName = refObj.CodeName128;
                ushort wResult;
                if (game.RefData.FindRentItem(item.RentCodeName) != null)
                    pc.AddItemExt(game, 0, codeName, unchecked((int)item.Count), out wResult, 1, 0, 0, 0, true, 0, item.RentCodeName, null);
                else
                    pc.AddItemExt(game, 0, codeName, unchecked((int)item.Count), out wResult, 1, 0, 0, 0, true, 0, null, null);
                if (wResult != 1)
                    return 0;
            }
        }
        ClearRewardSelection(game);
        int nExp = reward.Exp;
        if (nExp > 0 || reward.SPExp > 0)
            pc.OffsetExpPoint(game, (source ?? pc).GameID, nExp, reward.SPExp, false);
        int nGold = reward.Gold;
        if (nGold > 0)
        {
            if (nGold >= MaxRewardGold)
                nGold = MaxRewardGold;
            reward.Gold = nGold;
            pc.QuestOffsetGold(game, nGold, 1, 1, 1);
        }
        if (reward.InventoryExpand != 0)
            pc.ExpandInventory2(game, reward.InventoryExpand);
        if (reward.SkillPoint > 0)
            pc.OffsetSkillPoint(reward.SkillPoint, 1);
        if (reward.HwanLevel != 0)
            pc.UpdateHwanLevel(game, reward.HwanLevel);
        game.BackupPlayer(pc, 0x80);
        game.Quests.Server.LogChar(pc, 204, ID, 0, null);
        return 1;
    }

    /// <summary>Slot 27 (vf27 0x92E9A0; CQuestBase::RegisterAtItemObj): the event registered at the reference object of the drop item code name, in the map the use of an item reads.</summary>
    public virtual int CheckItemCodeName(Game game, string codeName) => RegisterAtItemObj(game, codeName);

    /// <summary>
    /// Slot 28 (vf28 0x92F740): every NPC of the first code name (Quest::CGameServer slot 8) gets the
    /// handlers of the events 1, 11 and 60 (its row of the handler table), the interaction 2, the
    /// talk menu title and the talk menu item. The count of the search; 0 without a code name.
    /// </summary>
    /// <remarks>An NPC past the fifth has no row in the handler table (the original writes past it); its handlers are not kept.</remarks>
    public virtual int SetupNPCs(Game game)
    {
        if (NpcCodeNames[0] is not { } codeName)
            return 0;
        int nResult = game.Quests.Server.FindNPCsByCodeName(codeName, NpcObjects);
        if (nResult <= 0)
            return nResult;
        for (int n = 0; n < NpcObjects.Count; ++n)
        {
            CharacterObject npc = NpcObjects[n];
            QuestEventRegistration? h1 = npc.RegisterEventHandler(1, ID, 1);
            QuestEventRegistration? h11 = npc.RegisterEventHandler(1, ID, 11);
            QuestEventRegistration? h60 = npc.RegisterEventHandler(1, ID, 60);
            if (n < MaxNpcs)
            {
                NpcHandlers[n, 0] = h1;
                NpcHandlers[n, 1] = h11;
                NpcHandlers[n, 2] = h60;
            }
            (npc as NpcObject)?.AddAvailableInteraction(2);
            if (npc is NpcNpcObject npcNpc)
            {
                npcNpc.SetTalkMenuTitle(FirstNpcMenus[0]);
                npcNpc.RegisterTalkMenuItem(TalkMenuItem ?? string.Empty, h1, false);
            }
        }
        return nResult;
    }

    /// <summary>Slot 29 (nullsub_6 0x92F270): event 1 with mode 1; 0.</summary>
    public virtual int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 30 (vf30 0x92EB60): the talk of the event NPC (event 1 with mode 0). The handler table
    /// of the event goes into the script data, with the player, the NPC, the kind and the NPC's
    /// index. With script functions the first (CONVERSATION_SINGLE) runs as
    /// "&lt;function&gt;(&lt;kind&gt;,\"&lt;NPC name&gt;\")" (1; a failure asserts, 0). Else kind 0 shows the
    /// accept text with the two answers (page 10); kind 2 goes by the page: 0 / 3 end the talk, 2
    /// pays (the reward with m_dw8DC 1, else the pay items; a failure shows the inventory text, page
    /// 3), 10 with answer 5 shows the achieved text when the player has the drop item (page 2; the
    /// reward window with m_dw8DC 1) or the not-achieved text (page 0), answer 6 ends the talk,
    /// other answers assert (0). Unhandled pages through 10 return 4, larger pages the page itself.
    /// Other kinds return kind - 2.
    /// </summary>
    /// <remarks>Without a player (the original reads its menu context through NULL) 0.</remarks>
    public virtual int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext context = pc.Menu;
        int nIndex = FindNPCIndex(obj);
        QuestScriptData data = game.Quests.Scripts.EventData;
        data.NpcHandlers[0, 0] = null;
        for (int n = 0; n < MaxNpcs; ++n)
            data.NpcHandlers[n, 0] = NpcHandlers[n, 0];
        data.Player = pc;
        data.Object = obj;
        data.EventKind = unchecked((uint)nKind);
        data.NpcIndex = nIndex;
        if (FunctionCount > 0)
        {
            string name = (obj as CharacterObject)?.GetCharName() ?? string.Empty;
            string call = $"{Functions[0]}({nKind},\"{name}\")";
            if (call.Length > 0xFF)
                call = call[..0xFF];
            if (!game.Quests.Scripts.EventState.DoString(call))
            {
                Diagnostics.AssertFail("CNormalEvent::OnEvent30: " + game.Quests.Scripts.EventState.LastError);
                return 0;
            }
            return 1;
        }
        QuestEventRegistration? handler = nIndex < MaxNpcs ? NpcHandlers[nIndex, 0] : null;
        if (nKind == 0)
        {
            context.Page = 10;
            return pc.ShowMenu(ID, 4, FirstNpcMenus[5] ?? string.Empty, [Answers[0] ?? string.Empty, Answers[1] ?? string.Empty], 2,
                               handler, null, 0);
        }
        if (nKind != 2)
            return nKind - 2;
        switch (context.Page)
        {
            case 0:
            case 3:
                pc.TerminateMenu(game);
                return 0;
            case 2:
                if (RewardFromRefData == 1)
                {
                    if (GiveReward(game, pc, obj) != 0)
                    {
                        pc.TerminateMenu(game);
                        return 0;
                    }
                    ClearRewardSelection(game);
                }
                else if (GiveEventItems(game, pc) != 0)
                {
                    pc.TerminateMenu(game);
                    return 0;
                }
                context.Page = 3;
                return pc.ShowMenu(ID, 4, FirstNpcMenus[2] ?? string.Empty, [Answers[1] ?? string.Empty], 1, handler, null, 0);
            case 10:
                if (context.Response == 5)
                {
                    if (pc.InquireSameItem(game, 0, DropItems[0], 2, -1, true) != 0)
                    {
                        context.Page = 2;
                        if (RewardFromRefData == 1)
                            return pc.ShowRewardWindow(ID, 4, FirstNpcMenus[3] ?? string.Empty, handler);
                        return pc.ShowMenu(ID, 4, FirstNpcMenus[3] ?? string.Empty, [Talk], 1, handler, null, 0);
                    }
                    context.Page = 0;
                    return pc.ShowMenu(ID, 4, FirstNpcMenus[1] ?? string.Empty, [Answers[1] ?? string.Empty], 1, handler, null, 0);
                }
                if (context.Response == 6)
                {
                    pc.TerminateMenu(game);
                    return 0;
                }
                Diagnostics.AssertFail("CNormalEvent::OnEvent30: response " + context.Response);
                return 0;
            default:
                return context.Page <= 10 ? 4 : unchecked((int)context.Page);
        }
    }

    /// <summary>
    /// Slot 31 (vf31 0x92F880): the reward of the event ID from the reference data (_RefEventReward
    /// and its items). 1; 0 without the reward or its items, or for an item that is there already
    /// (logged "Overlapped Event Reward RefItemID : EventID(%d), RefItemID(%d)").
    /// </summary>
    public virtual int LoadReward(Game game, uint dwEventID)
    {
        if (game.RefData.FindEventReward(dwEventID) is not { } row)
            return 0;
        EventReward reward = Reward;
        reward.Gold = unchecked((int)row.Dw08);
        reward.Exp = unchecked((int)row.Dw0C);
        reward.SPExp = unchecked((int)row.Dw10);
        reward.Type = row.B04;
        reward.SkillPoint = unchecked((int)row.Dw14);
        reward.HwanLevel = row.B18;
        reward.InventoryExpand = row.B19;
        reward.ItemCount = row.B05;
        if (game.RefData.FindEventRewardItems(dwEventID) is not { } items)
            return 0;
        foreach (RefEventRewardItem itemRow in items.Values)
        {
            uint dwRefItemID = unchecked((uint)itemRow.ItemObjID);
            if (reward.Items.ContainsKey(dwRefItemID))
            {
                game.Quests.Server.Log(0x2000001, $"Overlapped Event Reward RefItemID : EventID({dwEventID}), RefItemID({dwRefItemID})");
                return 0;
            }
            reward.Items.Add(dwRefItemID, new EventRewardItem
            {
                RefItemID = dwRefItemID,
                Count = itemRow.Dw08,
                Ratio = itemRow.F0C,
                Selected = 0,
                RentCodeName = itemRow.Str10,
            });
        }
        return 1;
    }

    /// <summary>
    /// Slot 32 (vf32 0x92FB20): one reward item selected by a random percentage over the summed
    /// ratios. 1; 0 when none is reached.
    /// </summary>
    public virtual int PickRandomReward(Game game)
    {
        float fRand = (float)(game.Quests.Server.Rand() / 32767.0);
        float fLimit = (float)(fRand * 100.0 + 0.0);
        float fSum = 0.0f;
        foreach (EventRewardItem item in Reward.Items.Values)
        {
            fSum = item.Ratio + fSum;
            if (fSum >= fLimit)
            {
                item.Selected = 1;
                return 1;
            }
        }
        return 0;
    }

    /// <summary>
    /// Slot 33 (vf33 0x92FBE0): the player has an empty slot (slot 138's count) for every item of
    /// type 0, for every selected item of the types 1 / 2. Other types: 0.
    /// </summary>
    public virtual int HasRewardSlots(Game game, PlayerCharacter pc)
    {
        byte byType = Reward.Type;
        if (byType != 0)
        {
            if ((byte)(byType - 1) <= 1)
            {
                byte bySelected = 0;
                foreach (EventRewardItem item in Reward.Items.Values)
                {
                    if (item.Selected == 1)
                        ++bySelected;
                }
                if (pc.FindEmptySlotNum(0, out _) >= bySelected)
                    return 1;
            }
        }
        else if (pc.FindEmptySlotNum(0, out _) >= Reward.Items.Count)
        {
            return 1;
        }
        return 0;
    }

    /// <summary>
    /// Slot 34 (sub_929540; folded with CBasicQuest slot 100): <paramref name="nCount"/> items of the
    /// code name taken from the player stack by stack. 1 when the count is not above 0 or all are
    /// taken; 0 when the player has no more stacks (no assert) or a deletion fails (asserted).
    /// </summary>
    /// <remarks>An object that is not a player has no items: 0 (1 for a count not above 0).</remarks>
    public virtual int TakeItems(Game game, GameObject obj, string codeName, int nCount)
    {
        if (nCount <= 0)
            return 1;
        if (obj is not PlayerCharacter pc)
            return 0;
        while (nCount > 0)
        {
            int nStack = pc.InquireSameItem(game, 0, codeName, 1, -1, true);
            if (nStack == 0)
                return 0;
            int nSlot = pc.InquireSameItem(game, 0, codeName, 0, -1, true);
            if (nCount < nStack)
            {
                pc.DelItemExt(game, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, 0);
                if (wResult == 1)
                    return 1;
                Diagnostics.AssertFail("CNormalEvent::TakeItems: DelItem_EXT");
                return 0;
            }
            pc.DelItemExt(game, 0, unchecked((byte)nSlot), nStack, out ushort wResult2, 0, 0);
            if (wResult2 != 1)
            {
                Diagnostics.AssertFail("CNormalEvent::TakeItems: DelItem_EXT");
                return 0;
            }
            nCount -= nStack;
        }
        return 1;
    }

    /// <summary>Slot 35 (vf35 0x92FCB0): no reward item selected. 1.</summary>
    public virtual int ClearRewardSelection(Game game)
    {
        foreach (EventRewardItem item in Reward.Items.Values)
            item.Selected = 0;
        return 1;
    }

    /// <summary>Slot 36 (vf36): event 1, the talk at an event NPC (slot 29 with mode 1, else slot 30).</summary>
    public virtual int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        Event01Mode == 1 ? OnEvent29(game, obj, nEvent, nKind, other) : OnEvent30(game, obj, nEvent, nKind, other);

    /// <summary>
    /// Slot 37 (vf37): event 4, a monster killed: unless the level grade of the object against the
    /// player is 4, the player gets the handler of event 6 (1 when made; the original returns the
    /// registration). Else 4.
    /// </summary>
    public virtual int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not CharacterObject player || obj is not CharacterObject victim)
            return 0;
        int nGrade = QuestServer.GetLevelGrade(victim.Level, player.Level);
        if (nGrade != 4)
            return player.RegisterEventHandler(1, ID, 6) != null ? 1 : 0;
        return nGrade;
    }

    /// <summary>
    /// Slot 38 (vf38): event 6, a killed monster (asserted otherwise) drops a random drop item for
    /// the player by its ratio (8 times for a party support monster). The drop's result; 0 without
    /// a drop item or when the ratio misses.
    /// </summary>
    public virtual int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (DropItems[0] == null)
            return 0;
        float fRate = 1.0f;
        if (obj is not MonsterObject monster)
        {
            Diagnostics.AssertFail("CNormalEvent::OnEvent06: not a monster");
            return 0;
        }
        if (monster.IsPartyMonster)
            fRate = 8.0f;
        int nIndex = DropItemCount > 0 ? game.Quests.Server.Rand() % DropItemCount : 0;
        float fRatio = DropRatios[nIndex] * fRate;
        if (!game.Quests.Server.CheckPercent(fRatio))
            return 0;
        uint dwOwnerID = (other as GameObject)?.GameID ?? 0;
        return monster.ForceDropItem(game, DropItems[nIndex] ?? string.Empty, 1, dwOwnerID, 0, false, false, 0, null);
    }

    /// <summary>Slot 39 (nullsub_6): event 9; 0.</summary>
    public virtual int OnEvent09(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 40 (vf40 0x92F280): event 11: the player and the object into the script data; with at
    /// most one script function the talk menu item of the event enabled for the player (slot 164;
    /// its result), else "&lt;GET_AVAILABLE_INTERACTION&gt;()" run (1; a failure asserts, 0).
    /// </summary>
    public virtual int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestScriptData data = game.Quests.Scripts.EventData;
        data.Player = other as GameObject;
        data.Object = obj;
        if (FunctionCount <= 1)
            return other is PlayerCharacter pc && pc.EnableTalkMenuItem(TalkMenuItem ?? string.Empty, true) ? 1 : 0;
        string call = $"{Functions[1]}()";
        if (call.Length > 0xFF)
            call = call[..0xFF];
        if (!game.Quests.Scripts.EventState.DoString(call))
        {
            Diagnostics.AssertFail("CNormalEvent::OnEvent11: " + game.Quests.Scripts.EventState.LastError);
            return 0;
        }
        return 1;
    }

    /// <summary>Slot 41 (nullsub_6): event 15; 0.</summary>
    public virtual int OnEvent15(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 42 (nullsub_6): event 21; 0.</summary>
    public virtual int OnEvent21(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 43 (nullsub_6): event 20; 0.</summary>
    public virtual int OnEvent20(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 44 (nullsub_6): event 28; 0.</summary>
    public virtual int OnEvent28(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 45 (vf45): event 60, the reward item of the kind (the RefItemID the player chose) is
    /// selected for type 1. 1 with the item, 0 without it (the original returns the item / the
    /// map's head node; the raise's callers do not read it).
    /// </summary>
    public virtual int OnEvent60(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (!Reward.Items.TryGetValue(unchecked((uint)nKind), out EventRewardItem? item))
            return 0;
        if (Reward.Type == 1)
            item.Selected = 1;
        return 1;
    }

    /// <summary>sub_92F500: the cumulative ratios of the pay items.</summary>
    public void BuildCumulativeRatios()
    {
        CumulativeRatios[0] = Ratios[0];
        for (int i = 1; i < RatioCount; ++i)
            CumulativeRatios[i] = Ratios[i] + CumulativeRatios[i - 1];
    }

    /// <summary>
    /// sub_92F540: a random percentage. Event 10001: the first of the 12 cumulative ratios above it
    /// (12 when none), plus 4 from index 8 on for a player of gender 0. Events 10006 / 10007 /
    /// 10011 / 10012: the first cumulative ratio above it (0 when none). Others: the first index
    /// where the summed ratios reach it (0 when none).
    /// </summary>
    public int PickPayItemIndex(Game game, PlayerCharacter pc)
    {
        float fRand = (float)(game.Quests.Server.Rand() / 32767.0);
        float fLimit = (float)(fRand * 100.0 + 0.0);
        int i;
        switch (ID)
        {
            case 10001:
                for (i = 0; i < 12; ++i)
                {
                    if (CumulativeRatios[i] > fLimit)
                        break;
                }
                if (i >= 8 && pc.GetGender() == 0)
                    return i + 4;
                return i;
            case 10006:
            case 10007:
            case 10011:
            case 10012:
                for (i = 0; i < RatioCount; ++i)
                {
                    if (CumulativeRatios[i] > fLimit)
                        return i;
                }
                return 0;
            default:
                float fSum = 0.0f;
                for (i = 0; i < RatioCount; ++i)
                {
                    fSum += Ratios[i];
                    if (fSum >= fLimit)
                        return i;
                }
                return 0;
        }
    }

    /// <summary>sub_92FD10: GiveReward == 1.</summary>
    public bool GiveRewardOk(Game game, GameObject? source, PlayerCharacter pc) => GiveReward(game, pc, source) == 1;

    /// <summary>
    /// sub_92DFD0: the event script files loaded, the script function "&lt;name&gt;()" run in the event
    /// scripts' state, then the event script data copied into the event (the pay items, the talk
    /// menu item, the flags, the ID, the drop items, the NPCs and their menus, the ratios, the
    /// reward of the ID, the answers, the functions). 1; 0 (logged "%s - Failed Run Script.
    /// Error:%s", asserted) when the script fails.
    /// </summary>
    public int InsertScriptData(Game game, string scriptName)
    {
        QuestScriptHost scripts = game.Quests.Scripts;
        scripts.LoadEventFiles();
        string call = scriptName + "()";
        if (!scripts.EventState.DoString(call))
        {
            game.Quests.Server.Log(0x2000001, $"CNormalEvent::InsertScriptData - Failed Run Script. Error:{scripts.EventState.LastError}");
            Diagnostics.AssertFail("CNormalEvent::InsertScriptData: " + scriptName);
            return 0;
        }
        QuestScriptData data = scripts.EventData;
        data.NpcSpawnCount = 0;
        data.OtherEventFlag = 0;
        PayItemCount = data.PayItemCount;
        for (int i = 0; i < PayItemCount; ++i)
            PayItems[i] = data.PayItems[i];
        TalkMenuItem = data.TalkMenuItem;
        AchievementLimit = data.By768;
        GlobalEvent = data.GlobalEvent;
        AutoQuest = data.AutoQuest;
        ID = data.Dw758;
        RatioCount = data.RatioCount;
        int nDropCount = data.DropItemCount;
        DropItemCount2 = nDropCount;
        NpcCodeNames[0] = data.Npcs[0];
        DropItemCount = nDropCount;
        for (int i = 0; i < DropItemCount; ++i)
        {
            DropItems[i] = data.DropItems[i];
            DropRatios[i] = data.DropRatios[i];
        }
        AutoQuest = data.AutoQuest;
        NpcHandlers[0, 0] = data.NpcHandlers[0, 0];
        NpcHandlers[0, 1] = data.NpcHandlers[0, 1];
        for (int n = 0; n < data.NpcCount; ++n)
        {
            NpcCodeNames[n] = data.Npcs[n];
            for (int k = 0; k < 10; ++k)
            {
                FirstNpcMenus[k] = data.Menu[0, k];
                Menus[10 * n + k] = data.Menu[n, k];
            }
        }
        for (int i = 0; i < RatioCount; ++i)
        {
            Ratios[i] = data.Ratios[i];
            CumulativeRatios[i] = data.CumulativeRatios[i];
        }
        LoadReward(game, ID);
        for (int i = 0; i < 6; ++i)
        {
            if (data.Answers[i] != null)
                Answers[i] = data.Answers[i];
        }
        FunctionCount = data.FunctionCount;
        if (FunctionCount <= 0)
        {
            FunctionCount = 0;
        }
        else
        {
            for (int i = 0; i < 10; ++i)
                Functions[i] = data.Functions[i];
        }
        return 1;
    }

    /// <summary>
    /// CheckPayItems (slots 17 / 18): every pay item code name must name a reference object
    /// ("false codename[ ITEM] in Quest : %s[%d] -> %s") and have a count when counts were given
    /// ("Check each pay item count in Quest : %s[%d]. Item[%s] -> Count[%d]"); a failure is asserted,
    /// logged and 0. 1.
    /// </summary>
    public int CheckPayItems(Game game)
    {
        QuestServer server = game.Quests.Server;
        for (int i = 0; i < PayItemCount; ++i)
        {
            if (!server.IsRefObjCodeName(PayItems[i] ?? string.Empty))
            {
                Diagnostics.AssertFail("CNormalEvent::CheckPayItems: " + PayItems[i]);
                server.Log(0x2000001, $"false codename[ ITEM] in Quest : {CodeName}[{ID}] -> {PayItems[i]}");
                return 0;
            }
            if (PayItemCounts.Count != 0 && PayItemCounts[i] == -1)
            {
                Diagnostics.AssertFail("CNormalEvent::CheckPayItems: count of " + PayItems[i]);
                server.Log(0x2000001, $"Check each pay item count in Quest : {CodeName}[{ID}]. Item[{PayItems[i]}] -> Count[{PayItemCounts[i]}]");
                return 0;
            }
        }
        return 1;
    }
}
