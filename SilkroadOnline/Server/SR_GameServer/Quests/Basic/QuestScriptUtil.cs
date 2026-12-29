using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// QuestScript (QuestScriptUtil.h): the shapes the C++ quest objects of the quest scripts repeat
/// (CQNO_WC_SOLDIER_SO_1, CQNO_WC_PRIEST3_1, CQSP_ALL_POTION_*, the tutorial, item and Hwan
/// quests). Each quest .obj of the original has its own copy of these bodies (no shared function);
/// here they are shared helpers taking the game and the player.
/// </summary>
/// <remarks>
/// <para>
/// The accessors of the header (GetQuestData, GetPlayerHandlers, GetMenuContext, ShowMenu,
/// InquireItem, DeleteItem, IsInProgress) are the player's own members in the port
/// (<see cref="PlayerCharacter.Quests"/>, <see cref="PlayerCharacter.Menu"/>,
/// <see cref="PlayerCharacter.ShowMenu"/>, <see cref="PlayerCharacter.InquireSameItem"/>,
/// <see cref="InventoryOps.DelItemExt"/>).
/// </para>
/// <para>
/// The helpers of the instance, catch, tomb and Hwan quests (CreatePartyInstance, CatchTimerTick,
/// CatchOnEvent25, HandInTimedItem, TombTalk, HwanItemTalk, DialogChainTalk and the others from
/// line 400 of the header) belong to the content classes that use them and are ported with them.
/// </para>
/// </remarks>
public static partial class QuestScriptUtil
{
    /// <summary>QuestScript::CopyQuestReward: the reward filled from the _RefQuestReward row (the head of every LoadReward).</summary>
    public static void CopyQuestReward(QuestReward reward, RefQuestReward row)
    {
        reward.Gold = unchecked((int)row.Dw08);
        reward.Exp = unchecked((int)row.Dw0C);
        reward.SPExp = unchecked((int)row.Dw10);
        reward.By3DB = row.B39;
        reward.Type = row.B04;
        reward.ItemCount = row.B05;
        reward.SkillPoint = row.Dw14;
        reward.N30 = row.N18;
        reward.QuestCodeName = row.QuestCodeName;
        reward.By50 = row.B38;
    }

    /// <summary>QuestScript::NewRewardGroupItem: a reward group item from a _RefQuestRewardItems row.</summary>
    public static QuestRewardGroupItem NewRewardGroupItem(RefQuestRewardItem row) => new()
    {
        Str00 = row.Str0C,
        Dw1C = row.Dw28,
        Dw20 = row.Dw2C,
        ItemObjID = unchecked((uint)row.ItemObjID),
        RentCodeName = row.Str30,
    };

    /// <summary>
    /// The group part of LoadReward / LoadRewardGroups: a missing group is made from every row; an
    /// existing one gets the rows whose name (Str0C) and unit (Dw28) none of its items has.
    /// </summary>
    public static void AddRewardGroupRows(QuestReward reward, byte byGroup, List<RefQuestRewardItem> rows)
    {
        if (!reward.Groups.TryGetValue(byGroup, out List<QuestRewardGroupItem>? items))
        {
            items = new List<QuestRewardGroupItem>(rows.Count);
            foreach (RefQuestRewardItem row in rows)
                items.Add(NewRewardGroupItem(row));
            reward.Groups.Add(byGroup, items);
            return;
        }
        foreach (RefQuestRewardItem row in rows)
        {
            bool bFound = false;
            foreach (QuestRewardGroupItem item in items)
            {
                if (item.Str00 == row.Str0C && item.Dw1C == row.Dw28)
                {
                    bFound = true;
                    break;
                }
            }
            if (!bFound)
                items.Add(NewRewardGroupItem(row));
        }
    }

    /// <summary>
    /// QuestScript::LoadRewardGroups (the reward loaders of the CQSP_ALL_POTION_* quests, 0x88C4A0 /
    /// 0x88FD70): the reward from _RefQuestReward and every row of _RefQuestRewardItems into the
    /// groups 1 .. 5 (group 0 too with <paramref name="bIncludeGroupZero"/>: only POTION_2). A group
    /// above 5 ends the load with 0 (the reward stays as filled so far). 1, or 0 without a
    /// _RefQuestReward row.
    /// </summary>
    public static int LoadRewardGroups(Game game, uint dwQuestID, QuestReward reward, bool bIncludeGroupZero = false)
    {
        if (game.RefData.FindQuestReward(dwQuestID) is not { } row)
            return 0;
        CopyQuestReward(reward, row);
        if (game.RefData.FindQuestRewardItems(dwQuestID) is not { } groups)
            return 1;
        foreach ((byte byGroup, List<RefQuestRewardItem> rows) in groups)
        {
            if (byGroup == 0 && !bIncludeGroupZero)
                continue;
            if (byGroup > 5)
                return 0;
            AddRewardGroupRows(reward, byGroup, rows);
        }
        return 1;
    }

    /// <summary>
    /// QuestScript::SendNpcIDs: the NPC ID of every code name sent to the player
    /// (UpdateQuestNpcID); a missing code name asserts and ends the loop.
    /// </summary>
    public static void SendNpcIDs(Game game, PlayerCharacter pc, uint dwQuestID, IReadOnlyList<string> names)
    {
        foreach (string name in names)
        {
            if (game.RefData.FindRefObjByCodeName(name) is not { } refObj)
            {
                Diagnostics.AssertFail("QuestScript::SendNpcIDs: " + name);
                return;
            }
            pc.Quests.UpdateNpcID(dwQuestID, unchecked((uint)refObj.ID));
        }
    }

    /// <summary>
    /// QuestScript::DeleteAllItems (the drop of the CQSP_ALL_POTION_* quests): every stack of the
    /// code name deleted from the player. True; false (asserted) when a deletion fails.
    /// </summary>
    public static bool DeleteAllItems(Game game, PlayerCharacter pc, string? codeName)
    {
        for (int nTotal = pc.InquireSameItem(game, 0, codeName, 2, -1, true); nTotal > 0;)
        {
            int nCount = pc.InquireSameItem(game, 0, codeName, 1, -1, true);
            if (nCount == 0)
                break;
            int nSlot = pc.InquireSameItem(game, 0, codeName, 0, -1, true);
            InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, 0);
            if (wResult != 1)
            {
                Diagnostics.AssertFail("QuestScript::DeleteAllItems: " + codeName);
                return false;
            }
            nTotal -= nCount;
        }
        return true;
    }

    /// <summary>
    /// QuestScript::ResumeWithoutTimeBar (sub_8C8620; slot 3 of CQNO_EU_EASTEU_1, CQNO_CA_WAREHOUSE_1
    /// / 3, CQNO_EU_EASTEU_19, CQNO_EU_IVY_2, CQNO_TQ_ORNAMENT_3): a running quest (1 / 7 / 8) clears
    /// the time bar (data +4), saves and resumes (slot 58). The status when not running, 0 without
    /// quest data.
    /// </summary>
    public static int ResumeWithoutTimeBar(Game game, BasicQuest quest, PlayerCharacter pc)
    {
        byte byStatus = pc.Quests.GetQuestStatus(quest.ID);
        if (byStatus is not (1 or 7 or 8))
            return byStatus;
        if (pc.Quests.Find(quest.ID) is not { } entry)
            return 0;
        new BasicQuestData(entry.Data).RemainTime = 0;
        pc.Quests.SaveQuestNow(game, quest.ID);
        return quest.ResumeQuest(game, pc);
    }

    /// <summary>
    /// QuestScript::DeleteStacksByCount (slot 103 of CQNO_EU_EASTEU_1 / CQNO_CA_WAREHOUSE_1 / 3):
    /// while a stack of the item has a count, its slot loses that count. True when no stack is left,
    /// false when a deletion fails.
    /// </summary>
    public static bool DeleteStacksByCount(Game game, PlayerCharacter pc, string? codeName)
    {
        int nCount = pc.InquireSameItem(game, 0, codeName, 1, -1, true);
        while (nCount != 0)
        {
            int nSlot = pc.InquireSameItem(game, 0, codeName, 0, -1, true);
            InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, 0);
            if (wResult != 1)
                return false;
            nCount = pc.InquireSameItem(game, 0, codeName, 1, -1, true);
        }
        return true;
    }

    /// <summary>
    /// QuestScript::UpdateKindContents (the handler loop of the kill quests CQNO_RM_MEETROC_6,
    /// CQNO_RM_FLYSHIP1_3, ...): the contents string of every mission of the kind: the index (the
    /// mission's, or the loop index with <paramref name="bByIndex"/>), its contents, one value (its
    /// bit of <paramref name="wMask"/> done), the kind <paramref name="nArg8"/> (-1: 1 when not done,
    /// else 0) and the no-send flag.
    /// </summary>
    public static void UpdateKindContents(Game game, PlayerCharacter pc, BasicQuest quest, int nKind, ushort wMask,
                                          bool bByIndex, int nArg8, uint dwArg9)
    {
        for (int i = 0; i < quest.MissionHandlerList.Count && i < quest.Missions.Count; ++i)
        {
            QuestMission mission = quest.Missions[i];
            if (mission.Kind != nKind)
                continue;
            bool bDone = (wMask & (1 << mission.Index)) != 0;
            byte byKind = nArg8 < 0 ? (byte)(bDone ? 0 : 1) : unchecked((byte)nArg8);
            pc.Quests.UpdateContentsString(game, quest.ID, bByIndex ? unchecked((byte)i) : mission.Index,
                mission.Contents ?? string.Empty, 1, bDone ? 1u : 0u, 0, 0, byKind, dwArg9 != 0);
        }
    }

    /// <summary>
    /// QuestScript::GiveSlotReward (slot 67 of CQTUTORIAL2_CH_3 / CH_6 and the copies of group Q016):
    /// without a reward 1. The slot items are given only in the pay step 1 (a result other than 1 ends
    /// with 0); kind 1 gives entry 0 of the slot, kind 2 the entry of the equipped weapon type. Then
    /// the extra items (<paramref name="giveExtra"/>; false ends with 0), the pay steps 2 (exp / SP
    /// with the NPC's game ID), 3 (gold, at most 10000000), 4 (the inventory expansion) and 8, the
    /// backup (128) and log 204. 0 without quest data.
    /// </summary>
    public static int GiveSlotReward(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc,
                                     Func<Game, PlayerCharacter, bool> giveExtra)
    {
        if (pc.Quests.Find(quest.ID) is not { } entry)
            return 0;
        if (quest.GetReward(pc) is not { } reward)
            return 1;
        for (int nSlot = 0; nSlot < QuestReward.Slots; ++nSlot)
        {
            int nCount = unchecked((int)reward.SlotCounts[nSlot]);
            if (nCount <= 0 || new BasicQuestData(entry.Data).PayStep != 1)
                continue;
            if (reward.SlotKinds[nSlot] is not (1 or 2))
                continue;
            pc.AddItemExt(game, 0, SlotItem(pc, reward, nSlot), nCount, out ushort wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
                return 0;
        }
        if (!giveExtra(game, pc))
            return 0;
        new BasicQuestData(entry.Data).PayStep = 2;
        if (reward.Exp > 0 || reward.SPExp > 0)
            pc.OffsetExpPoint(game, npc?.GameID ?? 0, reward.Exp, reward.SPExp, false);
        new BasicQuestData(entry.Data).PayStep = 3;
        int nGold = reward.Gold;
        if (nGold > 0)
        {
            if (nGold >= 10000000)
                nGold = 10000000;
            reward.Gold = nGold;
            pc.OffsetGold(game.Services.Log, nGold, 1, 1, 1);
        }
        new BasicQuestData(entry.Data).PayStep = 4;
        if (reward.By3DB != 0)
            pc.ExpandInventory2(game, reward.By3DB);
        new BasicQuestData(entry.Data).PayStep = 8;
        game.BackupPlayer(pc, 128);
        game.Quests.Server.LogChar(pc, 204, quest.ID, 0);
        return 1;
    }

    /// <summary>
    /// QuestScript::CanPaySlotReward (slot 66 of the same quests): the dry run of the slot items
    /// (AddItem_EXT mode 1; every slot with a count counts one stack, a failing one ends with 0),
    /// then the free slots against the stacks plus <paramref name="nExtraItems"/>.
    /// </summary>
    public static int CanPaySlotReward(Game game, BasicQuest quest, PlayerCharacter pc, int nExtraItems)
    {
        if (quest.GetReward(pc) is not { } reward)
            return 0;
        int nStacks = 0;
        for (int nSlot = 0; nSlot < QuestReward.Slots; ++nSlot)
        {
            int nCount = unchecked((int)reward.SlotCounts[nSlot]);
            if (nCount <= 0)
                continue;
            if (reward.SlotKinds[nSlot] is not (1 or 2))
            {
                ++nStacks;
                continue;
            }
            pc.AddItemExt(game, 0, SlotItem(pc, reward, nSlot), nCount, out ushort wResult, 0, 0, 1, 0, true);
            if (wResult != 1)
                return 0;
            ++nStacks;
        }
        return pc.FindEmptySlotNum(0, out _) >= nStacks + nExtraItems ? 1 : 0;
    }

    // The item of a reward slot: kind 1 entry 0, kind 2 the entry of the equipped weapon type
    // (CGObjPC::GetEquipedWeaponType: the weapon's TypeID >> 11; kept inside the 20 entries, which
    // the original does not check); null for another kind.
    private static string? SlotItem(PlayerCharacter pc, QuestReward reward, int nSlot) => reward.SlotKinds[nSlot] switch
    {
        1 => reward.SlotItemCodeNames[nSlot, 0],
        2 => reward.SlotItemCodeNames[nSlot, Math.Min(pc.WeaponTypeID >> 11, QuestReward.SlotItems - 1)],
        _ => null,
    };

    /// <summary>
    /// QuestScript::PayAndTakeItems (the pay page of the talk of the item quests CQNO_EU_EASTEU_1,
    /// CQNO_CA_WAREHOUSE_3, ...): without quest data "fail pay quest. because don`t have QuestData"
    /// is logged; else the pay step 1, saved, slot 65 (the NPC, 1): a failure logs "fail pay quest",
    /// a success takes the quest items (<paramref name="takeQuestItems"/>, the class's own slot 103;
    /// a failure logs "fail Delete quest item"). True when slot 65 paid.
    /// </summary>
    public static bool PayAndTakeItems(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc,
                                       Func<Game, PlayerCharacter, bool> takeQuestItems)
    {
        Engine.QuestServer server = game.Quests.Server;
        if (pc.Quests.Find(quest.ID) is not { } entry)
        {
            server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{(int)quest.ID}] - >{pc.Name}");
            return false;
        }
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.Quests.SaveQuestNow(game, quest.ID);
        if (quest.PayQuest(game, pc, npc, 1) == 0)
        {
            server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{(int)quest.ID}] -> {pc.Name}");
            return false;
        }
        if (!takeQuestItems(game, pc))
            server.Log(0x2000000, $"fail Delete quest item : {quest.CodeName}[{(int)quest.ID}] -> {pc.Name}");
        return true;
    }
}
