using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Basic;

// CBasicQuest's quest slots 55 .. 102 (79 .. 82 and 89 are in BasicQuest.cs) and the helpers the
// quest classes share.
//
// The original's slots return what eax holds at their end; where that is an address (a vector, the
// condition block, an NPC) the port returns 1 (a non-zero value: no caller reads these results)
// and says so in the slot's remarks. A player without the quest's data, which the original
// dereferences, ends a slot with 0.
public abstract partial class BasicQuest
{
    /// <summary>Slot 55 (pure): the quest's set-up (missions, reward, NPCs) from its own class.</summary>
    public abstract int SetupConfig(Game game);

    /// <summary>
    /// Slot 17 (vf17 0x91E7F0, CBasicQuest::Slot17 "Initialize"): the quest ID of the code name, the
    /// condition / NPC / catch blocks, SetupConfig (a failure asserts and logs "Quest SetupConfig fail
    /// : %d"), the mission handlers by mission kind (the code names checked), then the reward flags,
    /// the NPCs and the repeat timer (FinishSetup). 1 when ready, 0 on a failure.
    /// </summary>
    public override int Initialize(Game game)
    {
        QuestServer server = game.Quests.Server;
        ID = server.GetQuestIDByCodeName(CodeName);
        if (ID == 0)
            return 0;
        CreateSetupBlocks();
        if (SetupConfig(game) == 0)
        {
            Diagnostics.AssertFail("CBasicQuest::Slot17: SetupConfig " + CodeName);
            server.Log(0x2000000, $"Quest SetupConfig fail : {(int)ID}");
            return 0;
        }
        if (!SetupMissionHandlers(game, true))
            return 0;
        return FinishSetup(game);
    }

    /// <summary>
    /// Slot 19 (vf19 0x927BA0, CBasicQuest::Slot19): slot 17 with the missions built from the code
    /// name (BuildMissions) instead of SetupConfig; the script block gets the quest ID first.
    /// </summary>
    public override int InitializeFromQuestList(Game game)
    {
        ID = game.Quests.Server.GetQuestIDByCodeName(CodeName);
        game.Quests.Scripts.QuestData.Block.QuestID = ID;
        if (ID == 0)
            return 0;
        CreateSetupBlocks();
        BuildMissions(game, CodeName);
        if (!SetupMissionHandlers(game, false))
            return 0;
        return FinishSetup(game);
    }

    /// <summary>Slot 56 (ReturnConst_1_3: mov eax, 1 / ret): 1.</summary>
    public virtual int Slot56() => 1;

    /// <summary>
    /// Slot 57 (vf57 0x91F7D0, CBasicQuest::SetRewardKey): the reward key from the reward's index
    /// list (with a reward index count: the key cleared, then the bit of each index), else the bits 0
    /// .. RewardChoices - 1 added (the key is not cleared first). The original returns the quest.
    /// </summary>
    public virtual void SetRewardKey(QuestReward reward)
    {
        if (RewardIndexCount != 0)
        {
            RewardKey = 0;
            for (int i = 0; i < RewardIndexCount; ++i)
                RewardKey |= MissionBit(unchecked((int)reward.Indexes[i & 7]));
            return;
        }
        for (int i = 0; i < (int)RewardChoices; ++i)
            RewardKey |= MissionBit(i);
    }

    /// <summary>
    /// CBasicQuest::AddReward (BasicQuest.cpp): the reward key of the reward (slot 57), then the reward
    /// added under it (std::map::insert: a key already there keeps its reward).
    /// </summary>
    public void AddReward(QuestReward reward)
    {
        SetRewardKey(reward);
        Rewards.TryAdd(RewardKey, reward);
    }

    /// <summary>
    /// Slot 58 (vf58 0x922800, CBasicQuest::ResumeQuest): the quest resumes for the player (after a
    /// login): the resume script function (more than one function), the quest data started, the
    /// timers (a time limit: the time bar and event 14; event 17; the timer kind 1 / 4: event 14, 2:
    /// event 24 in the event 14 slot), the mission handlers, the events 26 / 27, the mission NPC IDs
    /// (not when paid), the contents (CheckComplete 2) and the quest block reset. 1.
    /// </summary>
    public virtual int ResumeQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = pc;
        block.QuestID = ID;
        CopyNpcHandlers(block, block.NpcHandlerCount);
        if (ScriptFunctionCount > 1)
            RunScript(game, QuestScriptFunction.Resume);
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        object?[] handlers = entry.Volatile;
        BasicQuestData data = new(entry.Data);
        if (data.Started == 0)
            data.Started = 1;
        if (Ready != 0 && Condition is { } condition)
        {
            if (condition.TimeLimit > 0)
            {
                pc.Quests.UpdateTimeLimit(game, ID, data.RemainTime / 60, (uint)(data.RemainTime % 60), false);
                handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 14);
            }
            if (UsesEvent17 != 0)
                handlers[BasicQuestHandlerSlot.Event17] = pc.RegisterEventHandler(1, ID, 17);
            byte byKind = condition.TimerKind;
            if (byKind is 1 or 4)
                handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 14);
            else if (byKind == 2)
                handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 24);
        }
        RegisterMissionHandlers(pc, entry, false);
        if (By56C == 1)
        {
            handlers[BasicQuestHandlerSlot.Event26] = pc.RegisterEventHandler(1, ID, 26);
            handlers[BasicQuestHandlerSlot.Event27] = pc.RegisterEventHandler(1, ID, 27);
        }
        if (pc.Quests.GetQuestStatus(ID) != 8)
            SendMissionNpcIDs(game, pc);
        CheckComplete(game, pc, 2, 0, null, 0);
        pc.Quests.ResetQuestBlock(game);
        return 1;
    }

    /// <summary>Slot 59 (vf59 0x922CF0, CBasicQuest::HasReward): a reward exists for the player's reward key; 0 without quest data.</summary>
    public virtual int HasReward(Game game, PlayerCharacter pc)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        return Rewards.ContainsKey(new BasicQuestData(entry.Data).RewardKey) ? 1 : 0;
    }

    /// <summary>Slot 60 (vf60 0x922D60, CBasicQuest::GetReward): the reward of the player's reward key; null without quest data or reward.</summary>
    public virtual QuestReward? GetReward(PlayerCharacter pc)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return null;
        return Rewards.GetValueOrDefault(new BasicQuestData(entry.Data).RewardKey);
    }

    /// <summary>
    /// Slot 61 (vf61 0x922DE0, CBasicQuest::StartQuest): the start script function (more than one
    /// function), the quest data started, status 1, the timers, the mission handlers (the dialog
    /// missions marked), then the global event 17 (before). Unless a handler refuses (3): the events
    /// 26 / 27, the contents (CheckComplete 1), the mission NPC IDs (not when paid), the start data,
    /// one repeat used, saved, logged 200, the quest block reset, the AP icon and the global event 17
    /// (after). The result of the last event.
    /// </summary>
    public virtual int StartQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = pc;
        block.QuestID = ID;
        CopyNpcHandlers(block, block.NpcHandlerCount);
        if (ScriptFunctionCount > 1)
            RunScript(game, QuestScriptFunction.Start);
        if (pc.Quests.Find(ID) is not { } entry || Condition is not { } condition)
            return 0;
        object?[] handlers = entry.Volatile;
        new BasicQuestData(entry.Data).Started = 1;
        pc.Quests.UpdateQuestStatus(game, ID, 1, false, true);
        if (condition.TimeLimit > 0)
        {
            byte byTime = unchecked((byte)condition.TimeLimit);
            new BasicQuestData(entry.Data).RemainTime = byTime;
            pc.Quests.UpdateTimeLimit(game, ID, byTime / 60, (uint)(byTime % 60), true);
            handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 14);
        }
        byte byKind = condition.TimerKind;
        if (byKind == 1)
        {
            pc.Quests.UpdateTimeLimit(game, ID, 0, 0, true);
            handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 14);
        }
        else if (byKind == 4)
        {
            handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 14);
        }
        else if (byKind == 2)
        {
            handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 24);
        }
        if (UsesEvent17 != 0)
            handlers[BasicQuestHandlerSlot.Event17] = pc.RegisterEventHandler(1, ID, 17);
        RegisterMissionHandlers(pc, entry, true);

        EventHandlers global = game.Worlds.GlobalEventHandlers;
        GameEventArg before = new();
        before.WriteObject(pc).WriteUInt32(ID);
        int nResult = global.FireChecked(GameEvents.KindBefore, 17, before);
        if (nResult == 3)
            return nResult;
        if (By56C == 1)
        {
            handlers[BasicQuestHandlerSlot.Event26] = pc.RegisterEventHandler(1, ID, 26);
            handlers[BasicQuestHandlerSlot.Event27] = pc.RegisterEventHandler(1, ID, 27);
        }
        CheckComplete(game, pc, 1, 0, null, 0);
        if (pc.Quests.GetQuestStatus(ID) != 8)
            SendMissionNpcIDs(game, pc);
        pc.Quests.UpdateStartDataAll(game, ID);
        if (condition.RepeatMax > 0 && condition.RepeatLeft > 0)
            --condition.RepeatLeft;
        pc.Quests.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 200, ID, 0);
        pc.Quests.ResetQuestBlock(game);
        RefreshAPIcon(game, pc);
        GameEventArg after = new();
        after.WriteObject(pc).WriteUInt32(ID);
        return global.FireChecked(GameEvents.KindAfter, 17, after);
    }

    /// <summary>
    /// Slot 62 (vf62 0x9235C0, CBasicQuest::CloseQuest): the close script function (more than one
    /// function), every player handler of the quest off, the spots off, logged 201 with the
    /// achievement count, the quest block reset, the AP icon. 0.
    /// </summary>
    public virtual int CloseQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = pc;
        block.QuestID = ID;
        CopyNpcHandlers(block, block.NpcHandlerCount);
        if (ScriptFunctionCount > 1)
            RunScript(game, QuestScriptFunction.Close);
        if (pc.Quests.Find(ID) is { } entry && Condition is { } condition)
        {
            UnregisterTimerHandlers(pc, entry, condition);
            foreach (QuestMission mission in Missions)
                UnregisterMissionHandler(pc, mission.Kind, entry);
            if (By56C == 1)
            {
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event26));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event27));
            }
        }
        pc.UnregisterSpotByQuest(ID);
        ushort wCount = pc.Quests.GetAchievementCount(ID);
        game.Quests.Server.LogChar(pc, 201, ID, wCount);
        pc.Quests.ResetQuestBlock(game);
        RefreshAPIcon(game, pc);
        return 0;
    }

    // The timer handlers slots 62 / 63 and sub_9108B0 take off: the time limit's event 14, event 17,
    // and the timer kind's (event 14 / 24, kept in the event 14 slot) when it is set.
    private void UnregisterTimerHandlers(PlayerCharacter pc, QuestEntry entry, QuestCondition condition)
    {
        if (condition.TimeLimit > 0)
            pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event14));
        if (UsesEvent17 != 0)
            pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event17));
        if (condition.TimerKind != 0 && GetHandler(entry, BasicQuestHandlerSlot.Event14) is { } timer)
            pc.UnregisterEventHandler(timer);
    }

    /// <summary>
    /// Slot 63 (vf63 0x923930, CBasicQuest::DropQuest; nArg is not read): the drop script function
    /// (more than one function); a ready quest unregisters the player handlers and takes the mission
    /// items (a failed deletion asserts and ends the slot with 0; a catch mission without catch item
    /// removes a caught monster); an achievement is counted when the condition asks; status 6, saved,
    /// logged 202, the quest block reset. 0.
    /// </summary>
    public virtual int DropQuest(Game game, PlayerCharacter pc, int nArg)
    {
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = pc;
        block.QuestID = ID;
        CopyNpcHandlers(block, block.NpcHandlerCount);
        if (ScriptFunctionCount > 1)
            RunScript(game, QuestScriptFunction.Drop);
        if (Condition is not { } condition)
            return 0;
        if (Ready != 0 && pc.Quests.Find(ID) is { } entry)
        {
            UnregisterTimerHandlers(pc, entry, condition);
            foreach (QuestMission mission in Missions)
            {
                if (!DropMission(game, pc, entry, mission))
                {
                    Diagnostics.AssertFail("CBasicQuest::DropQuest: the items of " + CodeName);
                    return 0;
                }
            }
            if (By56C == 1)
            {
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event26));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event27));
            }
        }
        if (condition.CountAchievement == 1)
            pc.Quests.AddAchievementCount(game, ID);
        pc.Quests.UpdateQuestStatus(game, ID, 6, false, true);
        pc.Quests.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 202, ID, 0);
        pc.Quests.ResetQuestBlock(game);
        return 0;
    }

    // The mission switch of slot 63: the handlers off and the items of the mission deleted. False
    // when a deletion fails.
    private bool DropMission(Game game, PlayerCharacter pc, QuestEntry entry, QuestMission mission)
    {
        switch (mission)
        {
            case QuestMission1 m1 when m1.Kind == QuestMissionKind.GatherFromMonster:
                UnregisterMissionHandler(pc, m1.Kind, entry);
                return DeleteItemStacks(game, pc, m1.ItemCodeName, 0);
            case QuestMission2:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event04));
                return true;
            case QuestMission3 m3:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event21));
                for (int i = 0; i < m3.DeliverCount; ++i)
                {
                    if (!DeleteItemStacks(game, pc, m3.DeliverItems[i], 0))
                        return false;
                }
                for (int i = 0; i < m3.Deliver2Count; ++i)
                {
                    if (!DeleteItemStacks(game, pc, m3.Deliver2Items[i], 0))
                        return false;
                }
                return true;
            case QuestMission8 m8:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event25));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event29));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event30));
                for (int i = 0; i < (int)m8.Dw19[0]; ++i)
                {
                    if (!DeleteItemStacks(game, pc, m8.Items[i], 0))
                        return false;
                }
                if (m8.By79 == 1)
                    return DeleteItemStacks(game, pc, m8.CatchItemCodeName, 0);
                if (CatchMonster is { } caught && pc.CosMgr.FindMonster(caught.RefObjID) != null)
                    pc.CosMgr.RemoveMonster(game, caught.RefObjID);
                return true;
            case QuestMission4 m4:
                for (int i = 0; i < (int)m4.Dw19[0]; ++i)
                {
                    if (!DeleteItemStacks(game, pc, m4.Items[i], 0))
                        return false;
                }
                return true;
            case QuestMission6:
            case QuestMission9:
                return true;
            case QuestMission10 m10:
                return DeleteItemStacks(game, pc, m10.ItemCodeName, 0);
            default:
                UnregisterMissionHandler(pc, mission.Kind, entry);
                return true;
        }
    }

    /// <summary>Slot 64 (nullsub_4, ret 4).</summary>
    public virtual void Slot64(uint dwArg)
    {
    }

    /// <summary>
    /// Slot 65 (vf65 0x924250, CBasicQuest::PayQuest; the player, the NPC, the notify flag of the
    /// close): the missions paid at the NPC. A gather mission (1) of this NPC in the pay step takes
    /// its items (everything with TakeAll: the items above ItemNeed pay gold / exp / SP per item
    /// first; else all items with the rewards per item); kind 3 takes its second item list, kind 8
    /// its items (and the catch item), kind 10 its item; the other kinds count as paid. When
    /// something was paid: the reward (slot 67); a quest in pay step 8 counts an achievement, is
    /// closed (status 4, slot 62) and its spots refreshed. 1; 0 when an item could not be taken or
    /// the reward failed (the reward choices cleared, logged).
    /// </summary>
    public virtual int PayQuest(Game game, PlayerCharacter pc, GameObject? npc, int nArg)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        bool bPaid = false;
        string? npcCode = npc?.Ref?.CodeName128;
        foreach (QuestMission mission in Missions)
        {
            byte byPayStep = new BasicQuestData(entry.Data).PayStep;
            switch (mission.Kind)
            {
                case QuestMissionKind.GatherFromMonster when mission is QuestMission1 m1:
                {
                    string? item = m1.ItemCodeName;
                    if (!SameText(m1.NpcCodeName, npcCode))
                        break;
                    byte byPayKind = m1.PayKind;
                    bool bPerItem = m1.ExpPerItem > 0 || m1.GoldPerItem > 0 || m1.SPExpPerItem > 0;
                    if (byPayKind != 0 || byPayStep != 1)
                    {
                        if (byPayKind != 1 || byPayStep != 1 || !bPerItem || !SameText(m1.NpcCodeName, npcCode))
                            break;
                        int nTotal = pc.InquireSameItem(game, 0, item, 2, -1, true);
                        if (m1.TakeAll != 0)
                        {
                            if (nTotal > m1.ItemNeed)
                            {
                                int nExtra = nTotal - m1.ItemNeed;
                                if (m1.GoldPerItem > 0)
                                    pc.OffsetGold(game.Services.Log, CapRewardGold(unchecked(m1.GoldPerItem * nExtra)), 1, 1, 1);
                                if (m1.ExpPerItem > 0)
                                    pc.OffsetExpPoint(game, npc?.GameID ?? 0, unchecked(m1.ExpPerItem * nExtra), 0, false);
                                if (m1.SPExpPerItem > 0)
                                    pc.OffsetExpPoint(game, npc?.GameID ?? 0, 0, unchecked(m1.SPExpPerItem * nExtra), false);
                                game.BackupPlayer(pc, 128);
                            }
                            if (nTotal > 0 && !DeleteItemStacks(game, pc, item, 0, nTotal))
                                return 0;
                            bPaid = true;
                            break;
                        }
                        PayPerItem(game, pc, npc, m1, nTotal);
                        if (nTotal > 0 && !DeleteItemStacks(game, pc, item, 0, nTotal))
                            return 0;
                        break;
                    }
                    if (m1.TakeAll != 0)
                    {
                        if (!DeleteItemStacks(game, pc, item, 0))
                            return 0;
                        bPaid = true;
                        break;
                    }
                    if (bPerItem && !SameText(m1.NpcCodeName, npcCode))
                        break;
                    int nCount = pc.InquireSameItem(game, 0, item, 2, -1, true);
                    PayPerItem(game, pc, npc, m1, nCount);
                    if (nCount > 0 && !DeleteItemStacks(game, pc, item, 0, nCount))
                        return 0;
                    break;
                }
                case QuestMissionKind.KillMonster:
                case QuestMissionKind.GatherFromNpc:
                case QuestMissionKind.Dialog:
                case QuestMissionKind.DifferentQuestClear:
                case QuestMissionKind.TimeCheck:
                case QuestMissionKind.KillPlayer:
                case QuestMissionKind.Talisman:
                    bPaid = true;
                    break;
                case QuestMissionKind.DeliverItem when mission is QuestMission3 m3:
                    if (byPayStep != 1)
                        break;
                    for (int i = 0; i < m3.Deliver2Count; ++i)
                    {
                        if (!DeleteItemStacks(game, pc, m3.Deliver2Items[i], 0))
                            return 0;
                    }
                    bPaid = true;
                    break;
                case QuestMissionKind.CatchMonster when mission is QuestMission8 m8:
                    if (byPayStep != 1)
                        break;
                    for (int i = 0; i < (int)m8.Dw19[0]; ++i)
                    {
                        if (!DeleteItemStacks(game, pc, m8.Items[i], 0))
                            return 0;
                    }
                    if (m8.By79 == 1 && !DeleteItemStacks(game, pc, m8.CatchItemCodeName, 0))
                        return 0;
                    bPaid = true;
                    break;
                case QuestMissionKind.ChangeItem when mission is QuestMission10 m10:
                {
                    if (byPayStep != 1)
                        break;
                    int nTotal = pc.InquireSameItem(game, 0, m10.ItemCodeName, 2, -1, true);
                    if (nTotal > 0 && !DeleteItemStacks(game, pc, m10.ItemCodeName, 0, nTotal))
                        return 0;
                    bPaid = true;
                    break;
                }
                default:
                    Diagnostics.AssertFail($"CBasicQuest::PayQuest: mission kind {mission.Kind}");
                    break;
            }
        }
        if (!bPaid)
            return 1;
        if (GiveReward(game, pc, npc) != 0)
        {
            if (new BasicQuestData(entry.Data).PayStep == 8)
            {
                pc.Quests.AddAchievementCount(game, ID);
                pc.Quests.UpdateQuestStatus(game, ID, 4, true, nArg != 0);
                pc.Quests.SaveQuestNow(game, ID);
                CloseQuest(game, pc);
                UpdateSpots(game, pc, npc);
            }
            return 1;
        }
        ClearRewardSelection(game, pc);
        game.Quests.Server.Log(0x2000001,
            $"##CBasicQuest::PayQuest 3838## Can not PayQuestItem [QuestID : {(int)ID}] [CharName : {pc.Name}]!");
        return 0;
    }

    /// <summary>
    /// Slot 66 (vf66 0x925130, CBasicQuest::CanPayQuest): the dry run of the pay: every reward item
    /// stack can be given (slot 99 with the test flag; a choice reward only its chosen items; a max
    /// stack 0 is logged), the free slots suffice (a choice reward: also for its item count), and the
    /// mission items of the pay step can be taken (the deletions with the test flag). 1 / 0.
    /// </summary>
    public virtual int CanPayQuest(Game game, PlayerCharacter pc)
    {
        if (pc.Quests.Find(ID) is not { } entry || GetReward(pc) is not { } reward)
            return 0;
        byte byStacks = 0;
        foreach (QuestRewardItem item in reward.Items.Values)
        {
            if (reward.Type == 1 && item.Filled == 0)
                continue;
            if (game.RefData.FindRefObj(unchecked((int)item.ItemObjID)) is not RefObjItem refItem)
                return 0;
            int nMaxStack = refItem.MaxStack;
            if (nMaxStack == 0)
            {
                game.Quests.Server.Log(0x2000001, $"QuestRewardItem({refItem.CodeName128}) MaxStack is 0. Cannot Pay Quest Item");
                return 0;
            }
            int nFull = unchecked((int)item.Count) / nMaxStack;
            int nRest = unchecked((int)item.Count) % nMaxStack;
            for (int i = 0; i < nFull; ++i)
            {
                if (GiveItem(game, pc, refItem.CodeName128, nMaxStack, item.RentCodeName, 1) == 0)
                    return 0;
                ++byStacks;
            }
            if (nRest != 0)
            {
                if (GiveItem(game, pc, refItem.CodeName128, nRest, item.RentCodeName, 1) == 0)
                    return 0;
                ++byStacks;
            }
        }
        byte byFree = pc.FindEmptySlotNum(0, out _);
        if (byFree < byStacks || (reward.Type == 1 && byFree < reward.ItemCount))
            return 0;
        byte byPayStep = new BasicQuestData(entry.Data).PayStep;
        foreach (QuestMission mission in Missions)
        {
            switch (mission.Kind)
            {
                case QuestMissionKind.GatherFromMonster when mission is QuestMission1 m1:
                {
                    byte byPayKind = m1.PayKind;
                    if (byPayKind != 0 && !(byPayKind == 1 && byPayStep == 1))
                        break;
                    if (byPayKind == 0 && byPayStep != 1)
                        break;
                    if (!DeleteItemStacks(game, pc, m1.ItemCodeName, 1))
                        return 0;
                    break;
                }
                case QuestMissionKind.KillMonster:
                case QuestMissionKind.GatherFromNpc:
                case QuestMissionKind.Dialog:
                case QuestMissionKind.DifferentQuestClear:
                case QuestMissionKind.TimeCheck:
                case QuestMissionKind.KillPlayer:
                case QuestMissionKind.Talisman:
                    break;
                case QuestMissionKind.DeliverItem when mission is QuestMission3 m3:
                    if (byPayStep != 1)
                        break;
                    for (int i = 0; i < m3.Deliver2Count; ++i)
                    {
                        if (!DeleteItemStacks(game, pc, m3.Deliver2Items[i], 1))
                            return 0;
                    }
                    break;
                case QuestMissionKind.CatchMonster when mission is QuestMission8 m8:
                    if (byPayStep != 1)
                        break;
                    for (int i = 0; i < (int)m8.Dw19[0]; ++i)
                    {
                        if (!DeleteItemStacks(game, pc, m8.Items[i], 1))
                            return 0;
                    }
                    if (m8.By79 == 1 && !DeleteItemStacks(game, pc, m8.CatchItemCodeName, 1))
                        return 0;
                    break;
                case QuestMissionKind.ChangeItem when mission is QuestMission10 m10:
                {
                    if (byPayStep != 1)
                        break;
                    int nTotal = pc.InquireSameItem(game, 0, m10.ItemCodeName, 2, -1, true);
                    if (nTotal > 0 && !DeleteItemStacks(game, pc, m10.ItemCodeName, 1, nTotal))
                        return 0;
                    break;
                }
                default:
                    Diagnostics.AssertFail($"CBasicQuest::CanPayQuest: mission kind {mission.Kind}");
                    break;
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 67 (vf67 0x924CF0, CBasicQuest::GiveReward; the player, the NPC): the reward of the
    /// player's key: the room checked (slot 96), every item stack given (a missing object or a max
    /// stack 0 ends the slot with 0), the choices cleared, then exp / SP (with the NPC's game ID),
    /// the gold (capped and written back), the inventory expansion, the skill points, the temple
    /// reputation, the Hwan level; the quest data's pay step counts 2 .. 8 along. Backup (128),
    /// logged 204. 1 (also without a reward: nothing is given then).
    /// </summary>
    public virtual int GiveReward(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        if (GetReward(pc) is not { } reward)
            return 1;
        if (!HasRewardSlots(game, pc, reward))
            return 0;
        foreach (QuestRewardItem item in reward.Items.Values)
        {
            if (reward.Type == 1 && item.Filled == 0)
                continue;
            if (game.RefData.FindRefObj(unchecked((int)item.ItemObjID)) is not RefObjItem refItem)
                return 0;
            int nMaxStack = refItem.MaxStack;
            if (nMaxStack == 0)
            {
                game.Quests.Server.Log(0x2000001, $"QuestRewardItem({refItem.CodeName128}) MaxStack is 0. Cannot Pay Quest Item");
                return 0;
            }
            int nFull = unchecked((int)item.Count) / nMaxStack;
            int nRest = unchecked((int)item.Count) % nMaxStack;
            for (int i = 0; i < nFull; ++i)
            {
                if (GiveItem(game, pc, refItem.CodeName128, nMaxStack, item.RentCodeName, 0) == 0)
                    return 0;
            }
            if (nRest != 0 && GiveItem(game, pc, refItem.CodeName128, nRest, item.RentCodeName, 0) == 0)
                return 0;
        }
        ClearRewardSelection(game, pc);
        SetPayStep(entry, 2);
        if (reward.Exp > 0 || reward.SPExp > 0)
            pc.OffsetExpPoint(game, npc?.GameID ?? 0, reward.Exp, reward.SPExp, false);
        SetPayStep(entry, 3);
        int nGold = reward.Gold;
        if (nGold > 0)
        {
            if (nGold >= 10000000)
                nGold = 10000000;
            reward.Gold = nGold;
            pc.OffsetGold(game.Services.Log, nGold, 1, 1, 1);
        }
        SetPayStep(entry, 4);
        if (reward.By3DB != 0)
            pc.ExpandInventory2(game, reward.By3DB);
        SetPayStep(entry, 5);
        if (unchecked((int)reward.SkillPoint) > 0)
            pc.OffsetSkillPoint(unchecked((int)reward.SkillPoint), 1);
        SetPayStep(entry, 6);
        if (reward.N30 > 0)
            pc.PostTempleReputationSetReq(game, reward.QuestCodeName, unchecked((uint)reward.N30));
        SetPayStep(entry, 7);
        if (reward.By50 != 0)
            pc.UpdateHwanLevel(game, reward.By50);
        SetPayStep(entry, 8);
        game.BackupPlayer(pc, 128);
        game.Quests.Server.LogChar(pc, 204, ID, 0);
        return 1;
    }

    private static void SetPayStep(QuestEntry entry, byte byStep) => new BasicQuestData(entry.Data).PayStep = byStep;

    /// <summary>
    /// Slot 68 (vf68 0x9250A0, CBasicQuest::RefreshAPIcon): a reward with a temple reputation notices
    /// the player's AP icon (CGObjPC::NotifyClientAPIconStatus, once).
    /// </summary>
    public virtual void RefreshAPIcon(Game game, PlayerCharacter pc)
    {
        foreach (QuestReward reward in Rewards.Values)
        {
            if (reward.N30 > 0)
            {
                pc.NotifyApIconStatus(game.Quests.Server.GetShardInfo().Teenage == 1, game.RefData, game.Quests);
                return;
            }
        }
    }

    /// <summary>
    /// Slot 69 (vf69 0x9259C0, CBasicQuest::CheckComplete; the player, the no-send flag of the
    /// contents and the status, bNoMission, the item code name or null, unread). With a code name: a
    /// mission item of it (kind 1 with TakeAll, the item lists of kind 3, kind 10 with Dw21) resets
    /// the player's reward key and the status to 1, saved (kind 10 also makes the missions below see
    /// the code -1). Without <paramref name="bNoMission"/> every mission handler sends its contents.
    /// Then the quest's contents string; a quest with a reward is completed: the complete chat (not
    /// when paid), the second NPC IDs, status 8, the data's By08 1 -> 2, saved.
    /// </summary>
    public virtual int CheckComplete(Game game, PlayerCharacter pc, int nArg, int bNoMission, string? codeName, int nArg5)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        bool bChangeItem = false;
        if (codeName != null)
        {
            bool bDeliverItem = false;
            foreach (QuestMission mission in Missions)
            {
                bool bReset = false;
                if (mission.Kind == QuestMissionKind.GatherFromMonster && mission is QuestMission1 m1)
                {
                    if (SameText(m1.ItemCodeName, codeName) && m1.TakeAll != 0)
                        bReset = true;
                }
                else if (mission.Kind == QuestMissionKind.DeliverItem && mission is QuestMission3 m3)
                {
                    for (int i = 0; i < m3.DeliverCount; ++i)
                    {
                        if (SameText(m3.DeliverItems[i], codeName))
                        {
                            bDeliverItem = true;    // kept for the later missions (the original's)
                            break;
                        }
                    }
                    for (int i = 0; i < m3.Deliver2Count && !bReset; ++i)
                    {
                        if (SameText(m3.Deliver2Items[i], codeName))
                            bReset = true;
                    }
                    if (bDeliverItem)
                        bReset = true;
                }
                else if (mission.Kind == QuestMissionKind.ChangeItem && mission is QuestMission10 m10)
                {
                    if (SameText(m10.ItemCodeName, codeName) && m10.Dw21 != 0)
                    {
                        bChangeItem = true;
                        bReset = true;
                    }
                }
                if (bReset)
                {
                    new BasicQuestData(entry.Data).RewardKey = 0;
                    pc.Quests.UpdateQuestStatus(game, ID, 1, true, true);
                    pc.Quests.SaveQuestNow(game, ID);
                    break;
                }
            }
        }
        if (bNoMission == 0)
        {
            // the original passes the code name as a DWORD (-1 after a change item); the kinds only test it for 0
            bool bCode = bChangeItem || codeName != null;
            for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
                MissionHandlerList[i].UpdateContents(game, Missions[i], pc, nArg, bCode, 0);
        }
        if (Contents != 0)
            pc.Quests.UpdateContentsString(game, ID, 1, ContentsText ?? string.Empty, 0, 0, 0, 0, 1, nArg != 0);
        if (HasReward(game, pc) == 0)
            return 0;
        if (ChatComplete != null && pc.Quests.GetQuestStatus(ID) != 8)
            pc.SendQuestEventMessage(ChatComplete);
        SendNpcIDs2(game, pc);
        pc.Quests.UpdateQuestStatus(game, ID, 8, unchecked((byte)nArg) == 0, true);
        BasicQuestData data = new(entry.Data);
        if (data.By08 == 1)
            data.By08 = 2;
        return pc.Quests.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 70 (vf70 0x925D20, CBasicQuest::UpdateSpots; the player, the NPC or null): the quest marks
    /// of the NPCs for the player (RegisterSpot_Object kind 1 offer, 4 offer below the party level, 3
    /// reward, 2 progress). Status 4: the offer at the first NPC (or the reward mark at another NPC
    /// with a reward) when the player may start it and the level grade is not 4, else the spots are
    /// removed. A dropped quest (6) without RetryAfterDrop goes back to status 4 first. In progress:
    /// the reward / progress mark at the NPC, and the progress marks of the other NPCs by the
    /// player's key bits. 0 when the quest is not ready; else the last call's result (1 for the
    /// original's addresses).
    /// </summary>
    /// <remarks>The spot calls are CGObjPC_SpotManager's (<see cref="PlayerCharacter.RegisterSpotObject"/>).</remarks>
    public virtual int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0 || Condition is not { } condition || NpcList is not { } list)
            return 0;
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus != 4 && !IsQuestRunning(pc, ID))
            return UpdateDroppedSpots(game, pc, npc, condition);
        if (byStatus == 4)
            return UpdateOfferSpots(game, pc, npc, condition);
        if ((list.Flags & 1) != 0 && list.Count == 1)
        {
            if (HasReward(game, pc) != 0 && SameText(npc?.Ref?.CodeName128, list.Npcs[0]))
                return unchecked((int)pc.RegisterSpotObject(game, ID, npc?.GameID ?? 0, true, 3, true));
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc?.GameID ?? 0, true, 2, true));
        }
        bool bReward = HasReward(game, pc) != 0;
        if (SameText(npc?.Ref?.CodeName128, list.Npcs[0]))
            pc.RegisterSpotObject(game, ID, npc?.GameID ?? 0, true, bReward ? 3u : 2u, true);
        RegisterOtherNpcSpots(game, pc, npc, list);
        return 1;
    }

    // The progress marks of the NPCs 1 .. of the list at the NPC talked to (the tail of slot 70 and of
    // sub_8F4770): 2 when the mission bit i - 1 is in the player's key, else 1.
    private void RegisterOtherNpcSpots(Game game, PlayerCharacter pc, GameObject? npc, QuestNpcList list)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return;
        for (int i = 1; i < list.Count && i < Npcs.Length; ++i)
        {
            if (!(((GetMissionKinds(pc) & 1) != 0) || ((GetMissionKinds(pc) & 4) != 0)) || !ReferenceEquals(Npcs[i], npc))
                continue;
            CharacterObject other = Npcs[i]!;
            uint dwKind = (new BasicQuestData(entry.Data).RewardKey & MissionBit(i - 1)) != 0 ? 2u : 1u;
            pc.RegisterSpotObject(game, ID, other.GameID, true, dwKind, true);
        }
    }

    // The status 4 part of slot 70 (and of sub_87F5D0 / sub_8F4770).
    private int UpdateOfferSpots(Game game, PlayerCharacter pc, GameObject? npc, QuestCondition condition)
    {
        int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)condition.PartyLevel));
        if (CanStart(game, pc, npc, 1) == 0 || nGrade == 4)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        CharacterObject? first = Npcs[0];
        if (first != null && ReferenceEquals(first, npc))
        {
            uint dwKind = pc.Level >= (int)condition.PartyLevel ? 1u : 4u;
            return unchecked((int)pc.RegisterSpotObject(game, ID, first.GameID, true, dwKind, true));
        }
        if (npc == null || ReferenceEquals(first, npc))
            return first != null ? 1 : 0;   // the original returns the first NPC
        if (HasReward(game, pc) == 0)
            return 0;
        return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 3, true));
    }

    // The not-running part of slot 70 (and of sub_87F5D0 / sub_8F4770): a dropped quest without
    // RetryAfterDrop goes back to status 4 and gets the offer mark at the first NPC when it can be
    // started; else the spots are removed.
    private int UpdateDroppedSpots(Game game, PlayerCharacter pc, GameObject? npc, QuestCondition condition)
    {
        if (pc.Quests.GetQuestStatus(ID) != 6 || RetryAfterDrop != 0)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        pc.Quests.UpdateQuestStatus(game, ID, 4, true, true);
        pc.Quests.SaveQuestNow(game, ID);
        int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)condition.PartyLevel));
        if (CanStart(game, pc, npc, 1) == 0 || nGrade == 4 || Npcs[0] is not { } first)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        uint dwKind = pc.Level >= (int)condition.PartyLevel ? 1u : 4u;
        return unchecked((int)pc.RegisterSpotObject(game, ID, first.GameID, true, dwKind, true));
    }

    /// <summary>
    /// sub_87F5D0 (QTUTORIAL2_CH_3.cpp; slot 70 of CQTUTORIAL2_CH_2 / CH_3 / EU_2 / EU_3, one body):
    /// UpdateSpots with other in-progress marks: at the first NPC the progress mark (2), at the second
    /// one the reward mark (3) with a reward, else 2; no marks at the other NPCs. The dropped quest
    /// part is the base one.
    /// </summary>
    public int UpdateTutorialSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0 || Condition is not { } condition || NpcList is not { } list)
            return 0;
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus == 4)
            return UpdateOfferSpots(game, pc, npc, condition);
        if (byStatus is 1 or 7 or 8)
        {
            if (npc == null)
                return byStatus;
            bool bReward = HasReward(game, pc) != 0;
            string? code = npc.Ref?.CodeName128;
            if (SameText(code, list.Npcs[0]))
                return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 2, true));
            int nResult = QuestServer.CompareText(code ?? string.Empty, list.Npcs[1] ?? string.Empty);
            if (nResult != 0)
                return nResult;
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, bReward ? 3u : 2u, true));
        }
        return UpdateDroppedSpots(game, pc, npc, condition);
    }

    /// <summary>
    /// sub_8F4770 (QNO_CH_HWAN_1_4.cpp; slot 70 of CQNO_CH_HWAN_1_3 / 1_3_1 / 1_4_1 and the EU ones,
    /// one body): UpdateSpots whose in-progress mark of a quest with several NPCs goes to the NPC named
    /// second (3) with a reward, else to the one named first (2); then the progress marks of the other
    /// NPCs as in the base.
    /// </summary>
    public int UpdateHwanSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0 || Condition is not { } condition || NpcList is not { } list)
            return 0;
        if (pc.Quests.GetQuestStatus(ID) == 4)
            return UpdateOfferSpots(game, pc, npc, condition);
        if (!IsQuestRunning(pc, ID))
            return UpdateDroppedSpots(game, pc, npc, condition);
        string? code = npc?.Ref?.CodeName128;
        if ((list.Flags & 1) != 0 && list.Count == 1)
        {
            if (HasReward(game, pc) != 0 && SameText(code, list.Npcs[0]))
                return unchecked((int)pc.RegisterSpotObject(game, ID, npc?.GameID ?? 0, true, 3, true));
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc?.GameID ?? 0, true, 2, true));
        }
        if (HasReward(game, pc) != 0)
        {
            if (SameText(code, list.Npcs[1]))
                pc.RegisterSpotObject(game, ID, npc?.GameID ?? 0, true, 3, true);
        }
        else if (SameText(code, list.Npcs[0]))
        {
            pc.RegisterSpotObject(game, ID, npc?.GameID ?? 0, true, 2, true);
        }
        RegisterOtherNpcSpots(game, pc, npc, list);
        return 1;
    }

    /// <summary>
    /// sub_9108B0 (QNO_RM_ARCHEMY_8.cpp; slot 63 of CQNO_RM_MEETROC_ECT_1 .. 3 and CQNO_RM_ARCHEMY_1
    /// .. 8, one body; nArg is not read): DropQuest without the script and the item removal: a ready
    /// quest unregisters the timer and event 17 handlers and the gather handlers of every kind 1
    /// mission (another kind asserts); the achievement (CountAchievement), status 6, saved, logged
    /// 202, the quest block reset. 0.
    /// </summary>
    public int DropGatherQuest(Game game, PlayerCharacter pc, int nArg)
    {
        if (Condition is not { } condition)
            return 0;
        if (Ready != 0 && pc.Quests.Find(ID) is { } entry)
        {
            UnregisterTimerHandlers(pc, entry, condition);
            foreach (QuestMission mission in Missions)
            {
                if (mission.Kind == QuestMissionKind.GatherFromMonster)
                    UnregisterMissionHandler(pc, mission.Kind, entry);
                else
                    Diagnostics.AssertFail($"CBasicQuest::DropGatherQuest: mission kind {mission.Kind}");
            }
        }
        if (condition.CountAchievement == 1)
            pc.Quests.AddAchievementCount(game, ID);
        pc.Quests.UpdateQuestStatus(game, ID, 6, false, true);
        pc.Quests.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 202, ID, 0);
        pc.Quests.ResetQuestBlock(game);
        return 0;
    }

    /// <summary>
    /// Slot 71 (vf71 0x9262A0, CBasicQuest::CanStart; the player, the NPC or null, bTimerFree): the
    /// start conditions: the first NPC (more than one NPC), not dropped, the level, the daily count of
    /// a real-time quest (reset on another day), the quest lists, the item lists, the time limit, the
    /// country, the gender, the job, the time of day and the repeat count. 1 when every check passes.
    /// </summary>
    public virtual int CanStart(Game game, PlayerCharacter pc, GameObject? npc, int bTimerFree)
    {
        if (Condition is not { } condition || NpcList is not { } list)
            return 0;
        if ((list.Flags & 1) != 0 && list.Count > 1 && npc != null && !SameText(list.Npcs[0], npc.Ref?.CodeName128))
            return 0;
        if (pc.Quests.GetQuestStatus(ID) == 6)
            return 0;
        if ((condition.Flags & QuestCondition.FlagMinLevel) != 0 && pc.Level < condition.MinLevel)
            return 0;
        if ((condition.Flags & QuestCondition.FlagRealTime) != 0 && pc.Quests.GetQuestStatus(ID) == 4)
        {
            DateTime now = DateTime.Now;
            bool bOtherDay = pc.Quests.GetQuestEndDate(ID).Day != now.Day ||
                             pc.Quests.GetQuestEndDate(ID).Month != now.Month;
            if (bOtherDay && AchievementLimit <= pc.Quests.GetAchievementCount(ID))
                pc.Quests.SetAchievementCount(game, ID, 0);
        }
        return CanStartChecks(game, pc, bTimerFree, (condition.Flags & QuestCondition.FlagRealTime) == 0);
    }

    /// <summary>
    /// The slot 71 of CQTUTORIAL2_EU_1 (0x882C10, <paramref name="nGivers"/> 2) and CQTUTORIAL2_EU_7
    /// (0x888640, 3) (QTUTORIAL2_EU_1.cpp): a talk at an NPC other than the first
    /// <paramref name="nGivers"/> (more than one NPC) fails; then CanStart's checks without the daily
    /// reset of a real-time quest, the achievement limit applying without the real-time test.
    /// </summary>
    public int CanStartTutorial2(Game game, PlayerCharacter pc, GameObject? npc, int bTimerFree, int nGivers)
    {
        if (Condition is not { } condition || NpcList is not { } list)
            return 0;
        if ((list.Flags & 1) != 0 && list.Count > 1 && npc != null)
        {
            int nNPC = 0;
            for (; nNPC < nGivers; ++nNPC)
            {
                if (SameText(list.Npcs[nNPC], npc.Ref?.CodeName128))
                    break;
            }
            if (nNPC == nGivers)
                return 0;
        }
        if (pc.Quests.GetQuestStatus(ID) == 6)
            return 0;
        if ((condition.Flags & QuestCondition.FlagMinLevel) != 0 && pc.Level < condition.MinLevel)
            return 0;
        return CanStartChecks(game, pc, bTimerFree, true);
    }

    // The checks of slot 71 from the quest lists on (shared with 0x882C10 / 0x888640).
    // bAchievementLimit: the achievement limit applies (slot 71: not for a real-time quest).
    private int CanStartChecks(Game game, PlayerCharacter pc, int bTimerFree, bool bAchievementLimit)
    {
        QuestCondition condition = Condition!;
        QuestServer server = game.Quests.Server;
        PlayerQuestManager quests = pc.Quests;
        if ((condition.Flags & QuestCondition.FlagQuestLists) != 0)
        {
            if (AchievementLimit != 0 && quests.GetAchievementCount(ID) >= AchievementLimit && Repeatable == 0 && bAchievementLimit)
                return 0;
            for (int i = 0; i < PreQuests.Count; ++i)
            {
                if (quests.GetAchievementCount(server.GetQuestIDByCodeName(PreQuests[i])) < (i < 8 ? PreQuestCounts[i] : 1))
                    return 0;
            }
            foreach (string name in FinishedQuests)
            {
                if (quests.GetAchievementCount(server.GetQuestIDByCodeName(name)) != 0)
                    return 0;
                if (pc.GetQuestStatusByName(game, name) != 5)
                    return 0;
            }
            foreach (string name in NoAchievementQuests)
            {
                if (quests.GetAchievementCount(server.GetQuestIDByCodeName(name)) != 0)
                    return 0;
            }
            foreach (string name in RunningQuests)
            {
                if (!IsQuestRunning(pc, server.GetQuestIDByCodeName(name)))
                    return 0;
            }
            if (AnyPreQuests.Count != 0)
            {
                bool bAny = false;
                for (int i = 0; i < AnyPreQuests.Count; ++i)
                {
                    if (quests.GetAchievementCount(server.GetQuestIDByCodeName(AnyPreQuests[i])) >= (i < 8 ? PreQuestCounts[i] : 1))
                        bAny = true;
                }
                if (!bAny)
                    return 0;
            }
        }
        if ((condition.Flags & QuestCondition.FlagItems) != 0)
        {
            foreach (string item in condition.AllItems)
            {
                if (pc.InquireSameItem(game, 0, item, 2, 0, true) == 0)
                    return 0;
            }
            bool bAny = false;
            foreach (string item in condition.AnyItems)
            {
                if (pc.InquireSameItem(game, 0, item, 2, 0, true) != 0)
                    bAny = true;
            }
            if (!bAny && condition.AnyItems.Count != 0)
                return 0;
        }
        if ((condition.Flags & QuestCondition.FlagTimeLimit) != 0 && condition.TimeLimit == 0)
            return 0;
        if ((condition.Flags & QuestCondition.FlagCountry) != 0)
        {
            RefObjCommon? refObj = game.RefData.FindRefObj(pc.Ref?.ID ?? 0);
            if (refObj == null)
                Diagnostics.AssertFail("CBasicQuest::CanStart: no object row of the player");
            if (condition.Country != 3 && condition.Country != (refObj?.Country ?? 0))
                return 0;
        }
        if ((condition.Flags & QuestCondition.FlagGender) != 0 && condition.Gender != pc.GetGender())
            return 0;
        if ((condition.Flags & QuestCondition.FlagJob) != 0)
        {
            byte byJob = pc.GetJobState();
            if (condition.JobEqual != 0)
            {
                if (condition.Job != byJob)
                    return 0;
            }
            else if (condition.Job == byJob)
            {
                return 0;
            }
        }
        if ((condition.Flags & QuestCondition.FlagDayOrNight) != 0)
        {
            int nTimeKind = condition.TimeKind;
            if (nTimeKind != 0)
            {
                if (nTimeKind == 1 && server.GetGameHour() >= 4 && server.GetGameHour() < 20)
                    return 0;
                if (condition.TimeKind == 2 && (server.GetGameHour() < 4 || server.GetGameHour() >= 20))
                    return 0;
            }
            if (condition.RepeatMax > 0 && condition.RepeatLeft == 0 && bTimerFree == 0)
                return 0;
        }
        return 1;
    }

    /// <summary>
    /// Slot 72 (vf72 0x926ED0, CBasicQuest::SetupNPCs): the NPCs of the NPC list (when set up): found by
    /// code name, their handlers of the events 1, 10, 11 and 60, the interaction 2, the talk menu
    /// title (the single title for one NPC, the NPC's own for more) and the quest's talk menu item
    /// (disabled); the quest registered at the NPC (slot 79). 1.
    /// </summary>
    public virtual int SetupNPCs(Game game) => SetupNpcList(game, NpcList, true);

    /// <summary>Slot 73 (vf72 0x926ED0): the body of slot 72.</summary>
    public virtual int SetupNPCs73(Game game) => SetupNPCs(game);

    /// <summary>
    /// Slot 74 (vf74 0x927040, CBasicQuest::SetupNPCs2): slot 72 for the second NPC list (the same NPC
    /// and handler arrays; without the registration of slot 79). 1. The argument is not read.
    /// </summary>
    public virtual int SetupNPCs2(Game game, uint dwUnused) => SetupNpcList(game, NpcList2, false);

    // The body of slots 72 / 74.
    private int SetupNpcList(Game game, QuestNpcList? list, bool bRegister)
    {
        if (list == null || (list.Flags & 1) == 0)
            return 1;
        QuestServer server = game.Quests.Server;
        for (int i = 0; i < list.Count && i < MaxNpcs; ++i)
        {
            CharacterObject? npc = server.FindNPCByCodeName(list.Npcs[i]);
            Npcs[i] = npc;
            if (npc == null)
                continue;
            NpcHandlers01[i] = npc.RegisterEventHandler(1, ID, 1);
            NpcHandlers10[i] = npc.RegisterEventHandler(1, ID, 10);
            NpcHandlers11[i] = npc.RegisterEventHandler(1, ID, 11);
            NpcHandlers60[i] = npc.RegisterEventHandler(1, ID, 60);
            if (npc is NpcObject npcObject)
                npcObject.AddAvailableInteraction(2);
            if (npc is NpcNpcObject talker)
            {
                if (list.Count == 1)
                    talker.SetTalkMenuTitle(TalkMenuTitle);
                else if (list.Count > 1)
                    talker.SetTalkMenuTitle(TalkMenuTitles[i]);
                talker.RegisterTalkMenuItem(server.GetQuestName(ID), NpcHandlers01[i], false);
            }
            if (bRegister && list.Npcs[i] is { } name)
                RegisterAtNPC(game, name);
        }
        return 1;
    }

    /// <summary>
    /// Slot 75 (vf75 0x9271A0, "CBasicQuest::SetupMissionNPC"): the NPC ID of every mission NPC sent
    /// to the player (UpdateQuestNpcID). A code name that is no object is logged ("[Quest ReportLog]
    /// ...", 0x2000001) and asserted, which ends the slot with 0. 1 at the end (the original returns
    /// the vector's end).
    /// </summary>
    public virtual int SendMissionNpcIDs(Game game, PlayerCharacter pc)
    {
        foreach (string name in MissionNpcs)
        {
            if (game.RefData.FindRefObjByCodeName(name) is not { } refObj)
            {
                game.Quests.Server.Log(0x2000001,
                    $"[Quest ReportLog] [CBasicQuest::SetupMissionNPC] [QuestID:{(int)ID}] [MissionNPC:{name}] [CharID:{pc.Name}]");
                Diagnostics.AssertFail("CBasicQuest::SetupMissionNPC: " + name);
                return 0;
            }
            pc.Quests.UpdateNpcID(ID, unchecked((uint)refObj.ID));
        }
        return 1;
    }

    /// <summary>
    /// Slot 76 (vf76 0x9272F0, CBasicQuest::SendNpcIDs2): the NPC IDs of the second NPC names sent; a
    /// missing object asserts and ends the slot (0). 1 at the end.
    /// </summary>
    public virtual int SendNpcIDs2(Game game, PlayerCharacter pc)
    {
        foreach (string name in Npcs2)
        {
            if (game.RefData.FindRefObjByCodeName(name) is not { } refObj)
            {
                Diagnostics.AssertFail("CBasicQuest::SendNpcIDs2: " + name);
                return 0;
            }
            pc.Quests.UpdateNpcID(ID, unchecked((uint)refObj.ID));
        }
        return 1;
    }

    /// <summary>Slot 77 (nullsub_2, ret 8).</summary>
    public virtual void Slot77(uint dwArg1, uint dwArg2)
    {
    }

    /// <summary>
    /// Slot 78 (vf78 0x922450, CBasicQuest::RegisterAtMob; the mission index, the monster index): the
    /// quest ID into <see cref="QuestLookups.RefObjEventIDs"/> at the monster's reference object
    /// (kind 1 / 2 missions), once per quest. A missing object or ID 0 asserts (0); 1 otherwise
    /// (other mission kinds too).
    /// </summary>
    /// <remarks>The original reads a missing object's ID at NULL + 8; the port asserts and returns 0.</remarks>
    public virtual int RegisterAtMob(Game game, int nMission, int nIndex)
    {
        string? mob = Missions[nMission] switch
        {
            QuestMission1 m1 when m1.Kind == QuestMissionKind.GatherFromMonster => m1.Monsters[nIndex],
            QuestMission2 m2 => m2.Monsters[nIndex],
            _ => null,
        };
        if (Missions[nMission].Kind is not (QuestMissionKind.GatherFromMonster or QuestMissionKind.KillMonster))
            return 1;
        if (mob == null || game.RefData.FindRefObjByCodeName(mob) is not { ID: not 0 } refObj)
        {
            Diagnostics.AssertFail("CBasicQuest::RegisterAtMob: " + mob);
            return 0;
        }
        SortedDictionary<uint, List<uint>> map = game.Quests.Lookups.RefObjEventIDs;
        uint dwRefObjID = unchecked((uint)refObj.ID);
        if (!map.TryGetValue(dwRefObjID, out List<uint>? ids))
        {
            map.Add(dwRefObjID, [ID]);
            return 1;
        }
        if (!ids.Contains(ID))
            ids.Add(ID);
        return 1;
    }

    /// <summary>
    /// Slot 83 (vf83 0x9208D0, CBasicQuest::GiveMissionItems; the player, the NPC handler, the kinds of
    /// slot 84): the deliver items (kind 3, bit 1) and the gather items (kinds 4 / 8, bits 2 / 8)
    /// handed to the player. First a dry run (AddItem_EXT mode 1) counts the stacks; when one fails or
    /// the free slots are fewer, the "OK" menu of TalkFail is shown and 2 returned. Then the items
    /// are given (a failure is asserted). 0 without such missions, 1 when given.
    /// </summary>
    /// <remarks>
    /// The original's second argument is an IGObj* but slot 22 passes m_adwNPCHandler01[0] (the
    /// handler of the menu); the port takes the handler (deviation from the skeleton's GameObject).
    /// </remarks>
    public virtual byte GiveMissionItems(Game game, PlayerCharacter pc, QuestEventRegistration? npcHandler, byte byKinds)
    {
        byte byResult = 0;
        byte byStacks = 0;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (!GetMissionGiveItems(Missions[i], byKinds, true, out string?[]? names, out int[]? counts, out int nCountOffset, out int nCount))
                continue;
            byResult = 1;
            for (int n = 0; n < nCount; ++n)
            {
                pc.AddItemExt(game, 0, names![n], counts![nCountOffset + n], out ushort wResult, 0, 0, 1, 0, true);
                if (wResult != 1)
                {
                    byResult = 2;   // the dry run of this mission failed; the scan goes on
                    break;
                }
                ++byStacks;
            }
        }
        if (pc.FindEmptySlotNum(0, out _) < byStacks)
            return ShowGiveFail(pc, npcHandler);
        if (byResult == 0)
            return 0;
        if (byResult == 2)
            return ShowGiveFail(pc, npcHandler);
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (!GetMissionGiveItems(Missions[i], byKinds, false, out string?[]? names, out int[]? counts, out int nCountOffset, out int nCount))
                continue;
            for (int n = 0; n < nCount; ++n)
            {
                pc.AddItemExt(game, 0, names![n], counts![nCountOffset + n], out ushort wResult, 0, 0, 0, 0, true);
                if (wResult != 1)
                {
                    Diagnostics.AssertFail("CBasicQuest::GiveMissionItems: " + names[n]);
                    break;
                }
            }
        }
        return byResult;
    }

    // The "OK" menu of TalkFail (slot 83's full inventory). 2.
    private byte ShowGiveFail(PlayerCharacter pc, QuestEventRegistration? npcHandler)
    {
        pc.ShowMenu(ID, 4, TalkFail ?? string.Empty, [Answers[0]], 1, npcHandler, null, 0);
        return 2;
    }

    // The items slot 83 gives for a mission of the kinds: kind 3 its deliver items, kinds 4 / 8 their
    // items; the first count must be above 0 in the dry run (bCheckFirst).
    private static bool GetMissionGiveItems(QuestMission mission, byte byKinds, bool bCheckFirst, out string?[]? names,
                                            out int[]? counts, out int nCountOffset, out int nCount)
    {
        names = null;
        counts = null;
        nCountOffset = 0;
        nCount = 0;
        if (mission is QuestMission3 m3 && (byKinds & 1) != 0)
        {
            if (bCheckFirst && m3.DeliverItemCounts[0] <= 0)
                return false;
            names = m3.DeliverItems;
            counts = m3.DeliverItemCounts;
            nCount = m3.DeliverCount;
            return true;
        }
        if (mission is QuestMission4 m4 &&
            ((mission.Kind == QuestMissionKind.GatherFromNpc && (byKinds & 2) != 0) ||
             (mission.Kind == QuestMissionKind.CatchMonster && (byKinds & 8) != 0)))
        {
            if (bCheckFirst && unchecked((int)m4.Dw19[1]) <= 0)
                return false;
            names = m4.Items;
            counts = Array.ConvertAll(m4.Dw19, static v => unchecked((int)v));
            nCountOffset = 1;
            nCount = unchecked((int)m4.Dw19[0]);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Slot 84 (vf84 0x920E60, CBasicQuest::GetMissionKinds): the mission kinds as bits (1: kind 3, 2:
    /// kind 4, 4: kind 6, 8: kind 8). The player is not read.
    /// </summary>
    public virtual byte GetMissionKinds(PlayerCharacter pc)
    {
        byte byKinds = 0;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            int nKind = Missions[i].Kind;
            if (nKind == QuestMissionKind.DeliverItem && (byKinds & 1) == 0)
                byKinds |= 1;
            else if (nKind == QuestMissionKind.Dialog && (byKinds & 4) == 0)
                byKinds |= 4;
            else if (nKind == QuestMissionKind.GatherFromNpc && (byKinds & 2) == 0)
                byKinds |= 2;
            else if (nKind == QuestMissionKind.CatchMonster && (byKinds & 8) == 0)
                byKinds |= 8;
        }
        return byKinds;
    }

    /// <summary>
    /// Slot 85 (vf85 0x91FC50, CBasicQuest::OnMissionTalk; the NPC, the event, the kind, the player): a
    /// deliver (3) or dialog (6) mission of the NPC the player talks to gets the event (with the NPC's
    /// handler). A mission that counts pays the quest (its pay flag: slot 65, "SN_TALK_COMMON_END",
    /// the menu closed, the spots) or marks the quest started (the menu closed, the spots, the
    /// contents). One that does not count closes the menu and refreshes the spots unless the menu
    /// page is 9, 10 or 40. 0 when a mission took the talk (or the NPC is not one of the quest's), 1
    /// when none did.
    /// </summary>
    public virtual int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        if (pc == null || NpcList is not { } list)
            return 0;
        int nNPC = FindNPCIndex(npc);
        if (nNPC >= list.Count)
            return 0;
        string? npcCode = npc?.Ref?.CodeName128;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            QuestMission mission = Missions[i];
            byte byPay;
            if (mission.Kind == QuestMissionKind.DeliverItem && mission is QuestMission3 m3)
            {
                if (!SameText(m3.NpcCodeName, npcCode))
                    continue;
                m3.NpcHandler = NpcHandlerAt(nNPC);
                if (MissionHandlerList[i].OnEvent(game, mission, npc, nEvent, nKind, pc) == 0)
                    return OnMissionTalkNotCounted(game, pc, npc);
                byPay = m3.PayFlag;
            }
            else if (mission.Kind == QuestMissionKind.Dialog && mission is QuestMission6 m6)
            {
                if (!SameText(m6.NpcCodeName, npcCode))
                    continue;
                m6.NpcHandler = NpcHandlerAt(mission.Index + 1);
                if (MissionHandlerList[i].OnEvent(game, mission, npc, nEvent, nKind, pc) == 0)
                    return OnMissionTalkNotCounted(game, pc, npc);
                byPay = m6.PayFlag;
            }
            else
            {
                continue;
            }
            if (pc.Quests.Find(ID) is not { } entry)
                return 0;
            if (byPay == 1)
            {
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.Quests.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, npc, 1) == 0)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                    return 0;
                }
                pc.SendQuestEventMessage("SN_TALK_COMMON_END");
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                return 0;
            }
            new BasicQuestData(entry.Data).Started = 1;
            pc.Quests.SaveQuestNow(game, ID);
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, npc);
            CheckComplete(game, pc, 0, 1, null, 0);
            return 0;
        }
        return 1;
    }

    // The NotCounted tail of slot 85: the pages 9, 10 and 40 stay open; else the menu is closed and
    // the spots refreshed. 0.
    private int OnMissionTalkNotCounted(Game game, PlayerCharacter pc, GameObject? npc)
    {
        uint dwPage = pc.Menu.Page;
        if (dwPage is 10 or 9 or 40)
            return 0;
        pc.TerminateMenu(game);
        UpdateSpots(game, pc, npc);
        return 0;
    }

    /// <summary>
    /// Slot 86 (vf86 0x922340, CBasicQuest::GetObjPlace): the position of the object copied into the
    /// place when its region is a known one (the region map of the reference data).
    /// </summary>
    /// <remarks>The game is an added parameter (the original reads the reference data singleton).</remarks>
    public virtual void GetObjPlace(Game game, GameObject obj, ref NavPlace place)
    {
        NavPlace pos = obj.Place;
        if (game.RefData.FindRegion(pos.Region.Value) == null)
            return;
        place.Region = pos.Region;
        place.Position = pos.Position;
    }

    /// <summary>
    /// Slot 87 (vf87 0x9223C0): IGObj::SendQuestNpcChat of the player (0x3026 kind 0x0C with the
    /// speaker's game ID and the text to the player's region).
    /// </summary>
    /// <remarks>
    /// The original passes the speaker and the text as DWORDs; the port takes the object and the
    /// string. An object that is not a player (the base IGObj slot) gives 0.
    /// </remarks>
    public virtual int SendNpcChat(Game game, GameObject obj, GameObject speaker, string? text) =>
        obj is PlayerCharacter pc && pc.SendQuestNpcChat(speaker, text) ? 1 : 0;

    /// <summary>
    /// Slot 88 (vf88 0x9223E0, CBasicQuest::UpdateMissionResult): the event result info of the quest
    /// (the event as the kind) 2 when the mission's bit is set in the player's key, else 1 when
    /// forced. 0 without quest data; otherwise the key (the original's AL) when nothing is set.
    /// </summary>
    public virtual int UpdateMissionResult(Game game, PlayerCharacter pc, uint dwArg, byte byBit, int bForce)
    {
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        byte byKey = new BasicQuestData(entry.Data).RewardKey;
        if ((MissionBit(byBit) & byKey) != 0)
            return pc.Quests.SetEventResultInfo(ID, unchecked((byte)dwArg), 2) ? 1 : 0;
        if (bForce != 0)
            return pc.Quests.SetEventResultInfo(ID, unchecked((byte)dwArg), 1) ? 1 : 0;
        return byKey;
    }

    /// <summary>
    /// Slot 90 (vf90 0x9261D0, CBasicQuest::CheckParty): the divide type 0 / 5: 1; 1: the player is in
    /// a party that shares the experience and the items; any other type 0.
    /// </summary>
    public virtual int CheckParty(Game game, PlayerCharacter pc) => DivideType switch
    {
        0 or 5 => 1,
        1 => IsInSharedParty(game, pc),
        _ => 0,
    };

    /// <summary>
    /// Slot 91 (vf91 0x9273E0, CBasicQuest::SetCatchMonster): the catch-monster target from the
    /// monster's object row (its ID and level) and AI (Quest::CGameServer slot 43). A missing object
    /// leaves the block as it is (0); a missing value asserts (0). 1 when every value is set.
    /// </summary>
    public virtual int SetCatchMonster(Game game, string codeName, byte byArg)
    {
        if (game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return 0;
        QuestCatchMonster target = CatchMonster ??= new QuestCatchMonster();
        target.RefObjID = unchecked((uint)refObj.ID);
        target.Level = (refObj as RefObjChar)?.Lvl ?? 0;
        target.AI = game.Quests.Server.GetAIOfCodeName(codeName, 0);
        target.Arg = byArg;
        if (target.RefObjID != 0 && target.Level != 0 && target.AI != 0 && target.Arg != 0)
            return 1;
        Diagnostics.AssertFail("CBasicQuest::SetCatchMonster: " + codeName);
        return 0;
    }

    /// <summary>Slot 92 (vf92 0x927580, CBasicQuest::AddListValue): the value added once to the list of the key (a new key gets a new list).</summary>
    public virtual void AddListValue(uint dwKey, uint dwValue)
    {
        if (!ValueLists.TryGetValue(dwKey, out List<uint>? values))
        {
            ValueLists.Add(dwKey, [dwValue]);
            return;
        }
        if (!values.Contains(dwValue))
            values.Add(dwValue);
    }

    /// <summary>
    /// Slot 93 (vf93 0x9277C0, CBasicQuest::GetStartState; the player, bParty): 2 teleporting, 5 with
    /// a cart; with <paramref name="byParty"/> 1 the player must be in a shared party (1) and, unless
    /// it leads it, within 1000 of the leader (3). Then 4 dropped, 0 in progress (1 / 7), else 0 with
    /// an achievement and 4 without.
    /// </summary>
    public virtual int GetStartState(Game game, PlayerCharacter pc, byte byParty)
    {
        if (pc.TeleportState != 0)
            return 2;
        if (pc.CosMgr.HasCart)
            return 5;
        if (byParty == 1)
        {
            if (IsInSharedParty(game, pc) == 0)
                return 1;
            if (!pc.GetPartyType(out _, out uint dwLeaderJID))
                return 1;
            NavPlace placeMine = default;
            GetObjPlace(game, pc, ref placeMine);
            if (pc.JID != dwLeaderJID)
            {
                if (!game.Quests.Server.GetPlaceByJID(dwLeaderJID, out NavPlace placeLeader) ||
                    !QuestServer.IsInRange(placeLeader, placeMine, 1000))
                    return 3;
            }
        }
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus == 6)
            return 4;
        if (byStatus is 1 or 7)
            return 0;
        return pc.Quests.GetAchievementCount(ID) != 0 ? 0 : 4;
    }

    /// <summary>Slot 94 (vf94 0x9276F0, CBasicQuest::IsInSharedParty): the player's party shares the experience (bit 0) and the items (bit 1).</summary>
    public virtual byte IsInSharedParty(Game game, PlayerCharacter pc) =>
        pc.GetPartyType(out byte byType, out _) && (byType & 1) != 0 && (byType & 2) != 0 ? (byte)1 : (byte)0;

    /// <summary>
    /// Slot 95 (vf95 0x9287C0, CBasicQuest::LoadReward; the quest ID, the index count): a new reward
    /// from the _RefQuestReward row of the quest: the index list 0 .. the count, the scalars
    /// (QuestScript::CopyQuestReward), then every _RefQuestRewardItems row: group 0 into the item map
    /// (an item already there adds its count), the groups 1 .. 5 into the group map (a row whose name
    /// and unit an item of the group has is skipped); a group above 5 ends the load with 0. The
    /// reward is added under the key of slot 57. Without a reward row: asserted, logged, 0.
    /// </summary>
    public virtual int LoadReward(Game game, uint dwQuestID, byte byIndexCount)
    {
        if (game.RefData.FindQuestReward(dwQuestID) is not { } row)
        {
            Diagnostics.AssertFail("CBasicQuest::LoadReward: " + dwQuestID);
            game.Quests.Server.Log(0x2000000, $"Can not find QuestRewardData : QuestID [{(int)dwQuestID}] ");
            return 0;
        }
        RewardIndexCount = byIndexCount;
        QuestReward reward = new();
        // at most the 8 indexes (the original writes byIndexCount + 1 of them and runs into the
        // scalars above 7, which the copy right after overwrites)
        for (int i = 0; i <= byIndexCount && i < 8; ++i)
            reward.Indexes[i] = (uint)i;
        QuestScriptUtil.CopyQuestReward(reward, row);
        if (game.RefData.FindQuestRewardItems(dwQuestID) is { } groups)
        {
            foreach ((byte byGroup, List<RefQuestRewardItem> rows) in groups)
            {
                if (byGroup == 0)
                {
                    foreach (RefQuestRewardItem itemRow in rows)
                    {
                        uint dwItemID = unchecked((uint)itemRow.ItemObjID);
                        if (reward.Items.TryGetValue(dwItemID, out QuestRewardItem? item))
                        {
                            item.Count += itemRow.Dw2C;
                            continue;
                        }
                        reward.Items.Add(dwItemID, new QuestRewardItem
                        {
                            ItemObjID = dwItemID,
                            Count = itemRow.Dw2C,
                            Filled = 0,
                            RentCodeName = itemRow.Str30,
                        });
                    }
                    continue;
                }
                if (byGroup > 5)
                    return 0;
                QuestScriptUtil.AddRewardGroupRows(reward, byGroup, rows);
            }
        }
        AddReward(reward);
        return 1;
    }

    /// <summary>
    /// Slot 96 (vf96 0x928E80, CBasicQuest::HasRewardSlots): the free inventory slots against the
    /// stacks of the reward items (a choice reward: only the chosen ones). False with a missing object
    /// or a max stack 0 (logged).
    /// </summary>
    public virtual bool HasRewardSlots(Game game, PlayerCharacter pc, QuestReward reward)
    {
        int nStacks = 0;
        foreach (QuestRewardItem item in reward.Items.Values)
        {
            if (reward.Type == 1 && item.Filled == 0)
                continue;
            if (game.RefData.FindRefObj(unchecked((int)item.ItemObjID)) is not RefObjItem refItem)
                return false;
            int nMaxStack = refItem.MaxStack;
            if (nMaxStack == 0)
            {
                game.Quests.Server.Log(0x2000001, $"QuestRewardItem({refItem.CodeName128}) MaxStack is 0. Cannot Pay Quest Item");
                return false;
            }
            int nFull = unchecked((int)item.Count) / nMaxStack;
            nStacks += unchecked((int)item.Count) % nMaxStack != 0 ? nFull + 1 : nFull;
        }
        return pc.FindEmptySlotNum(0, out _) >= nStacks;
    }

    /// <summary>
    /// Slot 97 (vf97 0x929220, CBasicQuest::ExchangeReward; the player, the NPC, the group 1 .. 4, the
    /// count): the group item whose unit is the count is taken from the player (that many) for its
    /// amount: 1 gold (capped and written back), 2 exp, 3 SP, 4 skill points. Backup, logged 204, 1.
    /// 0 when the reward, the group or the item object is missing, the player has fewer items or the
    /// amount is negative; 1 (nothing done) when no item of the group has the count as its unit.
    /// </summary>
    public virtual int ExchangeReward(Game game, PlayerCharacter pc, GameObject? npc, byte byGroup, int nCount)
    {
        if (GetReward(pc) is not { } reward || !reward.Groups.TryGetValue(byGroup, out List<QuestRewardGroupItem>? items))
            return 0;
        QuestRewardGroupItem? item = null;
        foreach (QuestRewardGroupItem candidate in items)
        {
            if (unchecked((int)candidate.Dw1C) == nCount)
            {
                item = candidate;
                break;
            }
        }
        if (item == null)
            return 1;
        if (game.RefData.FindRefObj(unchecked((int)item.ItemObjID)) is not RefObjItem refItem ||
            pc.InquireSameItem(game, 0, item.Str00, 2, -1, true) < nCount)
            return 0;
        TakeItems(game, pc, refItem.CodeName128, nCount);
        int nAmount = unchecked((int)item.Dw20);
        if (nAmount < 0)
            return 0;
        switch (byGroup)
        {
            case 1:
                if (nAmount >= 10000000)
                    nAmount = 10000000;
                item.Dw20 = (uint)nAmount;
                pc.OffsetGold(game.Services.Log, nAmount, 1, 1, 1);
                break;
            case 2:
                pc.OffsetExpPoint(game, npc?.GameID ?? 0, nAmount, 0, false);
                break;
            case 3:
                pc.OffsetExpPoint(game, npc?.GameID ?? 0, 0, nAmount, false);
                break;
            case 4:
                pc.OffsetSkillPoint(nAmount, 1);
                break;
        }
        game.BackupPlayer(pc, 128);
        game.Quests.Server.LogChar(pc, 204, ID, 0);
        return 1;
    }

    /// <summary>
    /// Slot 98 (vf98 0x928FC0, CBasicQuest::ExchangeAll): every item of group 0 of the reward is
    /// exchanged: what the player has of the item in units of Dw1C becomes stacks of the item object
    /// (with the rent code), stack by stack while a free slot exists. 0 when there is no reward or
    /// group 0, an object is missing, the inventory is full or an item cannot be given; 1 at the end.
    /// </summary>
    /// <remarks>A unit or max stack of 0 (a division by zero in the original) gives 0.</remarks>
    public virtual int ExchangeAll(Game game, PlayerCharacter pc)
    {
        if (GetReward(pc) is not { } reward || !reward.Groups.TryGetValue(0, out List<QuestRewardGroupItem>? items))
            return 0;
        foreach (QuestRewardGroupItem item in items)
        {
            if (game.RefData.FindRefObj(unchecked((int)item.ItemObjID)) is not RefObjItem refItem)
                return 0;
            string code = refItem.CodeName128;
            int nMaxStack = refItem.MaxStack;
            int nUnit = unchecked((int)item.Dw1C);
            if (nUnit == 0 || nMaxStack == 0)
                return 0;
            int nHave = pc.InquireSameItem(game, 0, item.Str00, 2, -1, true);
            int nRest = nHave / nUnit % nMaxStack;
            int nFull = nHave / nUnit / nMaxStack;
            for (int i = 0; i < nFull; ++i)
            {
                if (pc.FindEmptySlotNum(0, out _) == 0)
                    return 0;
                TakeItems(game, pc, item.Str00, nMaxStack * nUnit);
                if (GiveItem(game, pc, code, nMaxStack, item.RentCodeName, 0) == 0)
                    return 0;
            }
            if (pc.FindEmptySlotNum(0, out _) == 0)
                return 0;
            TakeItems(game, pc, item.Str00, nUnit * nRest);
            if (GiveItem(game, pc, code, nRest, item.RentCodeName, 0) == 0)
                return 0;
        }
        return 1;
    }

    /// <summary>
    /// Slot 99 (vf99 0x929460, CBasicQuest::GiveItem; the player, the code name, the count, the rent
    /// code name, the AddItem_EXT mode: 1 only checks): the item given (the rent code only when it is
    /// a known rent entry; never onto a stack). 1 given; else " don`t have QuestItem! ..." logged
    /// (0x1000000), 0.
    /// </summary>
    public virtual int GiveItem(Game game, PlayerCharacter pc, string codeName, int nCount, string? rentCodeName, int nArg)
    {
        string? rent = rentCodeName != null && game.RefData.FindRentItem(rentCodeName) != null ? rentCodeName : null;
        pc.AddItemExt(game, 0, codeName, nCount, out ushort wResult, 0, 0, nArg, 0, true, 0, rent);
        if (wResult == 1)
            return 1;
        game.Quests.Server.Log(0x1000000, $" don`t have QuestItem! CharName[{pc.Name}] PayQuestItem code[{wResult}]");
        return 0;
    }

    /// <summary>
    /// Slot 100 (sub_929540, TakeItemStacks; folded with CNormalEvent::TakeItems): the items of the
    /// code name taken from the player stack by stack. 1 when all are taken, 0 otherwise (an object
    /// that is not a player has no items: 0).
    /// </summary>
    public virtual int TakeItems(Game game, GameObject obj, string codeName, int nCount) =>
        obj is PlayerCharacter pc && TakeItemStacks(game, pc, codeName, nCount) ? 1 : 0;

    /// <summary>
    /// Slot 101 (vf101 0x9295F0, CBasicQuest::ClearRewardSelection): the choice marks of the reward
    /// items cleared. 0 without a reward, else 1 (the original returns the item map).
    /// </summary>
    public virtual int ClearRewardSelection(Game game, PlayerCharacter pc)
    {
        if (GetReward(pc) is not { } reward)
            return 0;
        foreach (QuestRewardItem item in reward.Items.Values)
            item.Filled = 0;
        return 1;
    }

    /// <summary>Slot 102 (ReturnConst_0_7: xor eax, eax / ret): 0.</summary>
    public virtual int Slot102() => 0;

    /// <summary>
    /// sub_929660 (CBasicQuest::BuildMissions): the script function "&lt;code name&gt;()" fills the
    /// script block; its values are copied into the quest (the condition, the NPCs, the quest lists,
    /// the time limit, the dependency counts), the missions are built by kind (2, 12, 1, 9, 6, 3, 13;
    /// another kind builds nothing), the reward is loaded (slot 95), the NPC menus copied (the sixteen
    /// talk strings TalkProgress .. TalkParty are the first menu, copied again for every NPC; the talk
    /// menu title of each NPC is its ninth string with more than one start NPC), the script functions
    /// and the disable flag taken, and the block's name lists emptied. A script that fails asserts and
    /// leaves the quest as it is.
    /// </summary>
    public void BuildMissions(Game game, string codeName)
    {
        QuestScriptHost scripts = game.Quests.Scripts;
        if (!scripts.QuestState.DoString(codeName + "()"))
        {
            Diagnostics.AssertFail("CBasicQuest::BuildMissions: " + codeName);
            return;
        }
        QuestCondition condition = Condition ??= new QuestCondition();
        QuestNpcList list = NpcList ??= new QuestNpcList();
        PreQuests.Clear();
        MissionNpcs.Clear();
        Npcs2.Clear();
        AnyPreQuests.Clear();
        condition.AllItems.Clear();

        QuestScriptBlock block = scripts.QuestData.Block;
        condition.Flags = block.Flags;
        AchievementLimit = block.AchievementLimit;
        condition.PartyLevel = block.PartyLevel;
        condition.MinLevel = block.MinLevel;
        condition.Job = block.Job;
        DivideType = block.DivideType;
        condition.JobEqual = block.JobEqual;
        condition.Country = block.Country;
        // only the first needed item is taken
        if (block.NeedItemNames.Count != 0)
            condition.AllItems.Add(block.NeedItemNames[0]);

        list.Flags = block.StartMethod;
        list.Count = block.NpcHandlerCount;
        for (int i = 0; i < list.Count && i < QuestNpcList.MaxNpcs; ++i)
            list.Npcs[i] = block.StartNpcs[i];

        PreQuests.AddRange(block.DependencyQuestNames);
        AnyPreQuests.AddRange(block.DependencyOneClearNames);
        MissionNpcs.AddRange(block.MissionNpcNames);
        Npcs2.AddRange(block.MissionOrCompleteNpcNames);

        condition.TimeLimit = block.TimeLimit;
        condition.AcceptTextCounted = block.DifferentString;
        // at most eight counts fit PreQuestCounts
        for (int i = 0; block.DependencyCount > i && i < 8; ++i)
            PreQuestCounts[i] = unchecked((byte)block.Dependencies[i]);
        condition.TimeKind = block.TimeKind;
        condition.RepeatMax = block.RepeatMax;

        // the missions (RewardChoices is the mission count of LuaSetMissionDataSize)
        RewardChoices = unchecked((uint)block.MissionCount);
        for (int m = 0; m < (int)RewardChoices && m < QuestScriptBlock.MaxMissions; ++m)
        {
            QuestMission? mission = BuildMission(game, block, m);
            if (mission != null)
                Missions.Add(mission);
        }

        RewardIndexCount = unchecked((byte)block.RewardIndexCount);
        LoadReward(game, ID, RewardIndexCount);

        for (int i = 0; i < block.NpcCount && i < NpcCodeNames.Length; ++i)
        {
            NpcCodeNames[i] = block.Npcs[i];
            CopyTalkStrings(block);
            for (int k = 0; k < QuestScriptBlock.MenuStrings; ++k)
                NpcMenus[i, k] = block.Menu[i, k];
            if (block.NpcHandlerCount > 1)
                TalkMenuTitles[i] = block.Menu[i, 8];
        }

        ScriptFunctionCount = block.ScriptFunctionCount;
        if (ScriptFunctionCount <= 0)
        {
            ScriptFunctionCount = 0;
        }
        else
        {
            for (int i = 0; i < ScriptFunctions.Length; ++i)
                ScriptFunctions[i] = block.ScriptFunctions[i];
        }
        Dw304 = block.DisableQuest;

        block.MissionNpcNames.Clear();
        block.DependencyQuestNames.Clear();
        block.DependencyOneClearNames.Clear();
        block.NeedItemNames.Clear();
        block.MissionOrCompleteNpcNames.Clear();
    }

    // The memcpy of BuildMissions: the sixteen strings of the first menu into +4C0 .. +4FF.
    private void CopyTalkStrings(QuestScriptBlock block)
    {
        TalkProgress = block.Menu[0, 0];
        TalkAccept = block.Menu[0, 1];
        TalkNoReward = block.Menu[0, 2];
        TalkCannot = block.Menu[0, 3];
        TalkReward = block.Menu[0, 4];
        TalkGiveAgain = block.Menu[0, 5];
        TalkFail = block.Menu[0, 6];
        Text4DC = block.Menu[0, 7];
        TalkMenuTitle = block.Menu[0, 8];
        ChatComplete = block.Menu[0, 9];
        Text4E8 = block.Menu[0, 10];
        TalkRepeat = block.Menu[0, 11];
        ChatTimeOver = block.Menu[0, 12];
        ChatDeliver = block.Menu[0, 13];
        TalkStarted = block.Menu[0, 14];
        TalkParty = block.Menu[0, 15];
    }

    // One mission of BuildMissions from the script block (null for a kind it does not build).
    private QuestMission? BuildMission(Game game, QuestScriptBlock block, int m)
    {
        QuestServer server = game.Quests.Server;
        switch (block.MissionKind[m])
        {
            case QuestMissionKind.KillMonster:
            {
                QuestMission2 mission = new() { Server = server, QuestID = ID, Index = block.MissionIndex[m], Kind = block.MissionKind[m] };
                mission.Contents = block.Contents[m];
                mission.MonsterCount = block.MonsterCount[m];
                mission.Dw109 = unchecked((uint)block.Mission1780[m]);
                if (block.Extended[m] == 1)
                {
                    for (int i = 0; block.Monster880Count[m] > i && i < mission.B10D.Length; ++i)
                        mission.B10D[i] = unchecked((byte)block.Monster880[m, i]);
                    mission.Dw14E = unchecked((uint)block.Mission1F90[m]);
                }
                else
                {
                    mission.B10D[0] = unchecked((byte)block.Monster880[m, 0]);
                }
                for (int i = 0; block.MonsterCount[m] > i && i < mission.Monsters.Length; ++i)
                    mission.Monsters[i] = block.Monster[m, i];
                mission.Dw149 = unchecked((uint)block.Mission17A0[m]);
                mission.By14D = unchecked((byte)block.Mission17C0[m]);
                return mission;
            }
            case QuestMissionKind.KillPlayer:
            {
                QuestMission12 mission = new() { Server = server, QuestID = ID, Index = block.MissionIndex[m], Kind = block.MissionKind[m] };
                mission.Contents = block.Contents[m];
                mission.KillsNeeded = unchecked((uint)block.Mission17A0[m]);
                mission.Flags = block.KillPlayerFlags[m];
                mission.Regions.Add(block.KillPlayerSet);
                mission.MinLevel = unchecked((byte)block.KillPlayer820[m]);
                mission.JobStateCount = unchecked((byte)block.KillPlayerCount[m]);
                if (mission.JobStateCount > 6)
                    mission.JobStateCount = 6;
                for (int i = 0; i < mission.JobStateCount; ++i)
                    mission.JobStates[i] = block.KillPlayer[m, i];
                return mission;
            }
            case QuestMissionKind.GatherFromMonster:
            {
                QuestMission1 mission = new() { Server = server, QuestID = ID, Index = block.MissionIndex[m], Kind = block.MissionKind[m] };
                mission.NpcCodeName = block.MissionNpc[m];
                if (block.Extended[m] == 1)
                {
                    mission.TakeAll = unchecked((uint)block.Mission1CD4[m]);
                    mission.PayKind = unchecked((byte)block.PayKind[m]);
                    mission.Dw10D = unchecked((uint)block.Mission1780[m]);
                    for (int i = 0; block.Monster880Count[m] > i && i < mission.B111.Length; ++i)
                        mission.B111[i] = unchecked((byte)block.Monster880[m, i]);
                    mission.GoldPerItem = block.GoldPerItem[m];
                    mission.ExpPerItem = block.ExpPerItem[m];
                    mission.SPExpPerItem = block.SPExpPerItem[m];
                }
                mission.Contents = block.Contents[m];
                mission.MonsterCount = block.MonsterCount[m];
                for (int i = 0; i < mission.MonsterCount && i < mission.Monsters.Length; ++i)
                {
                    mission.Monsters[i] = block.DropMonster[m, i];
                    mission.DropRatios[i] = block.DropRatio[m, i];
                }
                mission.ItemNeed = block.ItemNeed[m];
                mission.ItemCodeName = block.ItemCodeName[m];
                return mission;
            }
            case QuestMissionKind.DifferentQuestClear:
                return new QuestMission9
                {
                    Server = server,
                    QuestID = ID,
                    Index = block.MissionIndex[m],
                    Kind = block.MissionKind[m],
                    Contents = block.Contents[m],
                    Count = unchecked((uint)block.DifferentQuest[m]),
                    QuestCodeName = block.DifferentQuestName[m],
                };
            case QuestMissionKind.Dialog:
            {
                QuestMission6 mission = new() { Server = server, QuestID = ID, Index = block.MissionIndex[m] };
                // the second start NPC of the block for every dialog mission (+0xD8, as the original)
                mission.NpcCodeName = block.StartNpcs[1];
                mission.Contents = block.Contents[m];
                mission.PayFlag = 1;
                mission.Talks[0] = block.Talk[m, 0];
                return mission;
            }
            case QuestMissionKind.DeliverItem:
            {
                QuestMission3 mission = new() { Server = server, QuestID = ID, Index = block.MissionIndex[m] };
                mission.NpcCodeName = block.DeliverNpc[m];
                mission.Contents = block.Contents[m];
                mission.PayFlag = 1;
                byte byCount = unchecked((byte)block.DeliverCount[m]);
                mission.DeliverCount = byCount;
                for (int i = 0; i < byCount && i < mission.DeliverItems.Length; ++i)
                {
                    mission.DeliverItemCounts[i] = block.DeliverItemCount[m, i];
                    mission.DeliverItems[i] = block.DeliverItem[m, i];
                }
                if (block.Extended[m] == 1)
                {
                    mission.Deliver2Count = block.Deliver2Count[m];
                    for (int i = 0; block.Deliver2Count[m] > i && i < mission.Deliver2Items.Length; ++i)
                    {
                        mission.Deliver2ItemCounts[i] = block.Deliver2ItemCount[m, i];
                        mission.Deliver2Items[i] = block.Deliver2Item[m, i];
                    }
                    mission.TalkCount = block.DeliverTalkCount[m];
                    for (int i = 0; block.DeliverTalkCount[m] > i && i < mission.DeliverTalks.Length; ++i)
                        mission.DeliverTalks[i] = block.DeliverTalk[m, i];
                    mission.Text108 = block.Mission1CB4[m];
                    mission.Dw10C = unchecked((uint)block.Mission1CD4[m]);
                    mission.PayFlag = block.Mission1CF4[m];
                    mission.Dw111 = unchecked((uint)block.Mission1CFC[m]);
                    mission.Dw115 = unchecked((uint)block.GoldPerItem[m]);
                    mission.Dw119 = unchecked((uint)block.ExpPerItem[m]);
                    mission.Dw11D = unchecked((uint)block.SPExpPerItem[m]);
                    for (int i = 0; block.TalkCount[m] > i && i < mission.Talks.Length; ++i)
                        mission.Talks[i] = block.Talk[m, i];
                }
                else
                {
                    mission.Talks[0] = block.Talk[m, 0];
                }
                return mission;
            }
            case QuestMissionKind.Talisman:
                return new QuestMission13
                {
                    Server = server,
                    QuestID = ID,
                    Index = block.MissionIndex[m],
                    Contents = block.Contents[m],
                    NpcCodeName = block.MissionNpc[m],
                    ThemeCodeName = block.TalismanTheme[m],
                    Dw1D = unchecked((uint)block.Mission1CD4[m]),
                };
            default:
                return null;
        }
    }
}
