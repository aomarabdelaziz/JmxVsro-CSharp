using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Basic;

// CBasicQuest's event handlers, slots 21 .. 54 (RaiseEvent's targets).
//
// The original's handlers return what eax holds at their end; where that is an address (the
// handler vector, the condition block, the script data) the port returns 1 and says so. The
// objects of the event are typed by the event (the player is a PlayerCharacter; a handler whose
// player is missing gives 0 where the original would dereference it).
public abstract partial class BasicQuest
{
    /// <summary>
    /// Slot 21 (vf21 0x91FBA0, CBasicQuest::OnEvent02): event 2, the hour changed. Real-time quests
    /// use the local hour, the others the game hour. The step 19 -> 20 (time kind 1) or 3 -> 4 (time
    /// kind 2) refills the repeat count. 0 when the quest is not ready, else the hour.
    /// </summary>
    public virtual int OnEvent02(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || Condition == null)
            return 0;
        int nHour = (Condition.Flags & QuestCondition.FlagRealTime) != 0
            ? DateTime.Now.Hour
            : game.Quests.Server.GetGameHour();
        if (Condition.LastHour == nHour)
            return nHour;
        if ((Condition.TimeKind == 1 && Condition.LastHour == 19 && nHour == 20) ||
            (Condition.TimeKind == 2 && Condition.LastHour == 3 && nHour == 4))
            Condition.RepeatLeft = Condition.RepeatMax;
        Condition.LastHour = nHour;
        return nHour;
    }

    /// <summary>
    /// Slot 22 (vf22, CBasicQuest::OnEvent01): event 1, the talk of a quest NPC (the NPC, the answer
    /// kind, the player last). A quest with a talk script function leaves the talk to the script.
    /// Else the mission talks (slot 85), then the menu pages: kind 1 the spots; kind 2 an answer (a
    /// quest to take: the accept with the mission items, the status, slot 61; a running one: the pay
    /// page 3 pays, the pages 0 / 2 close); kind 0 the talk opened (the offer: repeat, party, daily
    /// limit, the started / progress text; running: the cannot / reward / fail pages; status 2: the
    /// reward window).
    /// </summary>
    public virtual int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
            return 0;
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = other as GameObject;
        block.Object = obj;
        block.Kind = nKind;
        CopyNpcHandlers(block, 8);
        if (ScriptFunctionCount > 0)
            return RunScript(game, QuestScriptFunction.Talk, nKind, obj) ? 1 : 0;
        if (other is not PlayerCharacter pc || NpcList is not { } list || Condition is not { } condition)
            return 0;
        // the index of the NPC (the count when it is none: the handler read then is the first
        // entry of the event 10 handlers in the original; null here)
        int nNPC = list.Count > 0 ? FindNPCIndex(obj) : 0;
        QuestEventRegistration? handler = NpcHandlerAt(nNPC);
        QuestMenuContext menu = pc.Menu;
        if (OnMissionTalk(game, obj, nEvent, nKind, pc) == 0)
            return 0;
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
            return OnTalkAnswer(game, pc, obj, handler);
        if (nKind != 0)
            return nKind - 2;
        if (pc.Quests.GetQuestStatus(ID) == 4)
        {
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
            if ((condition.Flags & QuestCondition.FlagRealTime) != 0 && AchievementLimit <= pc.Quests.GetAchievementCount(ID))
            {
                menu.Page = 2;
                return ShowQuestMenu(pc, TalkRepeat, 0, 1, handler);
            }
            menu.Page = 1;
            if (condition.AcceptTextCounted == 1 && pc.Quests.GetAchievementCount(ID) != 0)
                return ShowQuestMenu(pc, TalkStarted, 1, 2, handler);
            return ShowQuestMenu(pc, TalkProgress, 1, 2, handler);
        }
        if (IsQuestRunning(pc, ID))
        {
            if (HasReward(game, pc) == 0)
            {
                menu.Page = 0;
                return ShowQuestMenu(pc, TalkCannot, 0, 1, handler);
            }
            if (pc.Quests.Find(ID) is { } entry)
                new BasicQuestData(entry.Data).PayStep = 1;
            pc.Quests.SaveQuestNow(game, ID);
            if (CanPayQuest(game, pc) != 0)
            {
                int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                menu.Page = 3;
                return nResult;
            }
            menu.Page = 0;
            return ShowQuestMenu(pc, TalkFail, 0, 1, handler);
        }
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus != 2)
            return byStatus;
        menu.Page = 3;
        return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
    }

    // The answer part (kind 2) of slot 22.
    private int OnTalkAnswer(Game game, PlayerCharacter pc, GameObject? npc, QuestEventRegistration? handler)
    {
        QuestMenuContext menu = pc.Menu;
        if (pc.Quests.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page == 2)
                {
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                }
                return unchecked((int)(menu.Page - 2));
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return ShowQuestMenu(pc, TalkNoReward, 0, 1, handler);
            byte byKinds = GetMissionKinds(pc);
            bool bDeliver = (byKinds & 1) != 0;
            if ((byKinds & 1) != 0 || (byKinds & 0xA) != 0)
            {
                byte byResult = GiveMissionItems(game, pc, NpcHandlers01[0], byKinds);
                if (byResult == 1)
                {
                    if (bDeliver && ChatDeliver != null)
                        pc.SendQuestEventMessage(ChatDeliver);
                }
                else if (byResult == 2)
                {
                    return byResult;
                }
            }
            int nPrepare = pc.Quests.PrepareQuestData(game, ID);
            if (nPrepare != 1)
                return nPrepare;
            StartQuest(game, pc);
            return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                break;
            case 2:
                if (ChatDeliver != null)
                    pc.SendQuestEventMessage(ChatDeliver);
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                break;
            case 3:
                if (pc.Quests.Find(ID) is { } entry)
                {
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.Quests.SaveQuestNow(game, ID);
                    if (PayQuest(game, pc, npc, 1) != 0)
                        bPaid = true;
                    else
                        game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                }
                else
                {
                    // %s for the code name (the original formats it with %d)
                    game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
                }
                break;
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// Slot 23 (vf23, CBasicQuest::OnEvent05): event 5, the quest given (the player last). Kind 1 sets
    /// the status 5, kind 2 the status 4 (both need the quest data, else an assert ends the slot),
    /// kind 0 starts the quest and shows the accept text. Then a deliver / dialog / catch mission or
    /// the condition's ResetBlock resets the player's quest block (0); else the mission kinds.
    /// </summary>
    public virtual int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
        {
            Diagnostics.AssertFail("CBasicQuest::OnEvent05: not ready " + CodeName);
            return 0;
        }
        if (other is not PlayerCharacter pc)
            return 0;
        if (nKind is 1 or 2)
        {
            if (pc.Quests.Find(ID) == null)
            {
                Diagnostics.AssertFail("CBasicQuest::OnEvent05: no quest data " + CodeName);
                return 0;
            }
            pc.Quests.UpdateQuestStatus(game, ID, nKind == 1 ? (byte)5 : (byte)4, false, true);
            pc.Quests.SaveQuestNow(game, ID);
        }
        else if (nKind == 0)
        {
            StartQuest(game, pc);
            ShowQuestMenu(pc, TalkAccept, 0, 1, NpcHandlers01[0]);
        }
        if ((GetMissionKinds(pc) & 1) != 0 || (GetMissionKinds(pc) & 4) != 0)
        {
            pc.Quests.ResetQuestBlock(game);
            return 0;
        }
        byte byKinds = GetMissionKinds(pc);
        if ((byKinds & 8) != 0 || Condition?.ResetBlock == 1)
        {
            pc.Quests.ResetQuestBlock(game);
            return 0;
        }
        return byKinds;
    }

    /// <summary>
    /// Slot 24 (vf24, CBasicQuest::OnEvent04): event 4, a monster killed (the player, the monster
    /// last). The result info of the quest is reset; without the party condition 0. A kill mission
    /// (2) that counts sends the contents and its result bit; the first gather mission (1) that
    /// counts sends the contents. 1 (the original returns the handler vector).
    /// </summary>
    public virtual int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        pc.Quests.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        bool bGathered = false;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            QuestMission mission = Missions[i];
            if (mission.Kind == QuestMissionKind.KillMonster &&
                MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other) != 0)
            {
                CheckComplete(game, pc, 0, 1, null, 0);
                UpdateMissionResult(game, pc, 4, mission.Index, 1);
            }
            if (mission.Kind == QuestMissionKind.GatherFromMonster && !bGathered &&
                MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other) != 0)
            {
                CheckComplete(game, pc, 0, 1, null, 0);
                bGathered = true;
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 25 (vf25, CBasicQuest::OnEvent53): event 53, a player killed (the killer, the victim
    /// last): the kill-player missions (12), as slot 24. 1 (the original returns the handler vector).
    /// </summary>
    public virtual int OnEvent53(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        pc.Quests.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            QuestMission mission = Missions[i];
            if (mission.Kind != QuestMissionKind.KillPlayer)
                continue;
            if (MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other) != 0)
            {
                CheckComplete(game, pc, 0, 1, null, 0);
                UpdateMissionResult(game, pc, 53, mission.Index, 1);
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 26 (vf26, CBasicQuest::OnEvent06): event 6, a monster drops (the monster, the player
    /// last): every gather mission (1) whose monster is the dying one gets the event; a counted drop
    /// sets the mission's result, and without OneKillPerEvent the slot ends there (its result). 1
    /// at the end (the original returns the handler vector).
    /// </summary>
    public virtual int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc)
            return 0;
        pc.Quests.SetEventResultInfo(ID, 0, 0);
        string? monster = obj?.Ref?.CodeName128;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (Missions[i] is not QuestMission1 { Kind: QuestMissionKind.GatherFromMonster } mission)
                continue;
            for (int k = 0; k < mission.MonsterCount; ++k)
            {
                if (!SameText(monster, mission.Monsters[k]))
                    continue;
                if (MissionHandlerList[i].OnEvent(game, mission, obj, nEvent, nKind, pc) == 0)
                    continue;
                int nResult = UpdateMissionResult(game, pc, 6, mission.Index, 1);
                if (OneKillPerEvent == 0)
                    return nResult;
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 27 (vf27, CBasicQuest::OnEvent09): event 9, an item picked up (the player, the item
    /// last): the first gather mission (1) of the item gets the event, then the contents. 1 without
    /// one (the original returns the handler vector).
    /// </summary>
    public virtual int OnEvent09(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        string? item = CodeNameOf(other);
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (Missions[i] is not QuestMission1 { Kind: QuestMissionKind.GatherFromMonster } mission)
                continue;
            if (!SameText(item, mission.ItemCodeName))
                continue;
            MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other);
            return CheckComplete(game, pc, 0, 1, null, 0);
        }
        return 1;
    }

    /// <summary>Slot 28 (nullsub_6): event 7; 0.</summary>
    public virtual int OnEvent07(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 29 (vf29, CBasicQuest::OnEvent08): event 8 (the request 0x70D9, the player first): the
    /// quest is dropped (slot 63 with 1); a ready quest updates the spots and gives a repeat back.
    /// The drop's result when not ready, else 1 (the original returns the condition block).
    /// </summary>
    public virtual int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        int nResult = DropQuest(game, pc, 1);
        if (Ready == 0 || Condition is not { } condition)
            return nResult;
        UpdateSpots(game, pc, null);
        if (condition.RepeatMax > 0 && condition.RepeatLeft < condition.RepeatMax)
            ++condition.RepeatLeft;
        return 1;
    }

    /// <summary>Slot 30 (vf30, CBasicQuest::OnEvent10): event 10, the talk at an NPC ends (the NPC, the player last): the spots of a ready quest.</summary>
    public virtual int OnEvent10(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready != 0 && other is PlayerCharacter pc)
            return UpdateSpots(game, pc, obj);
        return 0;
    }

    /// <summary>
    /// Slot 31 (vf31, CBasicQuest::OnEvent11): event 11, the talk menu of the NPC (the NPC, the player
    /// last): the quest's talk menu item enabled or disabled for the player. A teenage shard disables
    /// a quest with Dw304 1; an NPC the player may not interact with disables it; else it is enabled
    /// when the quest can start (status 4, slot 71 timer-free), is running, or was dropped without
    /// RetryAfterDrop (back to status 4, saved). The menu call's result.
    /// </summary>
    public virtual int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        Engine.QuestServer server = game.Quests.Server;
        string name = server.GetQuestName(ID);
        if (server.GetShardInfo().Teenage == 1 && Dw304 == 1)
            return pc.EnableTalkMenuItem(name, false) ? 1 : 0;
        if (!pc.Quests.IsInteractionAble(NpcList?.Npcs[0] ?? string.Empty))
            return pc.EnableTalkMenuItem(name, false) ? 1 : 0;
        bool bEnable = false;
        if (pc.Quests.GetQuestStatus(ID) == 4)
        {
            if (CanStart(game, pc, obj, 1) != 0)
                bEnable = true;
        }
        else if (IsQuestRunning(pc, ID))
        {
            bEnable = true;
        }
        else if (pc.Quests.GetQuestStatus(ID) == 6 && RetryAfterDrop == 0)
        {
            pc.Quests.UpdateQuestStatus(game, ID, 4, true, true);
            pc.Quests.SaveQuestNow(game, ID);
            bEnable = true;
        }
        return pc.EnableTalkMenuItem(name, bEnable) ? 1 : 0;
    }

    /// <summary>
    /// Slot 32 (vf32, CBasicQuest::OnEvent14): event 14, the second timer (the player first). A quest
    /// with the start script function (more than three functions) leaves the second to the script.
    /// Else the time limit counts down: every 10 seconds the time bar, at 0 the quest is dropped and
    /// the time-over chat sent. 1 without a time limit (the original returns the condition block).
    /// </summary>
    public virtual int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = other as GameObject;
        block.Object = obj;
        block.Kind = nKind;
        CopyNpcHandlers(block, block.NpcHandlerCount);
        if (ScriptFunctionCount > 3)
            return RunScript(game, QuestScriptFunction.Start, nKind, obj) ? 1 : 0;
        if (Condition is not { TimeLimit: > 0 })
            return 1;
        if (obj is not PlayerCharacter pc || pc.Quests.Find(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.RemainTime != 0)
            --data.RemainTime;
        byte byRemain = data.RemainTime;
        if (byRemain != 0)
        {
            int nSecond = byRemain % 60;
            if (nSecond % 10 == 0)
                pc.Quests.UpdateTimeLimit(game, ID, byRemain / 60, (uint)nSecond, false);
            return pc.Quests.SaveQuestNow(game, ID) ? 1 : 0;
        }
        DropQuest(game, pc, 0);
        UpdateSpots(game, pc, null);
        return pc.SendQuestEventMessage(ChatTimeOver) ? 1 : 0;
    }

    /// <summary>
    /// Slot 33 (vf33, CBasicQuest::OnEvent15): event 15, an item used (the player, the item last):
    /// every gather mission (1) and mission of kind 5 whose item is the used one (CompareStringA, case
    /// insensitive) gets the event. 1 (the original returns the handler vector).
    /// </summary>
    public virtual int OnEvent15(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        string? item = CodeNameOf(other);
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            QuestMission mission = Missions[i];
            if (mission.Kind is not (QuestMissionKind.GatherFromMonster or QuestMissionKind.Kind5))
                continue;
            // kind 5 keeps its item at the same offset as kind 1
            if (mission is QuestMission1 m1 && EqualsIgnoreCase(m1.ItemCodeName, item))
                MissionHandlerList[i].OnEvent(game, mission, obj, nEvent, nKind, other);
        }
        return 1;
    }

    /// <summary>Slot 34 (vf34, CBasicQuest::OnEvent21): event 21, the contents of the code name (the string last): slot 69 with it.</summary>
    public virtual int OnEvent21(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? CheckComplete(game, pc, 0, 0, CodeNameOf(other), 0) : 0;

    /// <summary>Slot 35 (nullsub_6): event 17; 0.</summary>
    public virtual int OnEvent17(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 36 (vf36, CBasicQuest::OnEvent20): event 20, the block operation (the player first): a
    /// quest with deliver / dialog / catch missions in progress (1 / 7 / 8, with quest data) blocks
    /// 0x60000 once per mission whose Dw11 is not 1 when it has dialog missions; a quest with
    /// BlockOperation blocks it always. Such a quest not in progress ends with the status (0 without
    /// quest data) before the BlockOperation test.
    /// </summary>
    public virtual int OnEvent20(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        byte byDeliver = (byte)(GetMissionKinds(pc) & 1);
        byte byDialog = (byte)(GetMissionKinds(pc) & 4);
        byte byCatch = (byte)(GetMissionKinds(pc) & 8);
        int nResult = byCatch;
        if (byDeliver != 0 || byDialog != 0 || byCatch != 0)
        {
            byte byStatus = pc.Quests.GetQuestStatus(ID);
            if (byStatus is not (1 or 7 or 8))
                return byStatus;
            if (pc.Quests.Find(ID) == null)
                return 0;
            nResult = GetMissionKinds(pc);
            if ((nResult & 4) != 0)
            {
                nResult = MissionHandlerList.Count;
                for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
                {
                    if (Missions[i].Dw11 != 1)
                        pc.QbForceBlockOperation(0x60000);
                }
            }
        }
        if (BlockOperation != 0)
            return unchecked((int)pc.QbForceBlockOperation(0x60000));
        return nResult;
    }

    /// <summary>Slot 37 (nullsub_6): event 23; 0.</summary>
    public virtual int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 38 (nullsub_6): event 24; 0.</summary>
    public virtual int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 39 (nullsub_6): event 25; 0.</summary>
    public virtual int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 40 (vf40, CBasicQuest::OnEvent54): event 54, a unique died (the player first): the
    /// UNIQUE_DEAD script function ("%s()", more than one function), the script block with the quest
    /// ID. Without a script 1 (the original returns an address).
    /// </summary>
    public virtual int OnEvent54(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = obj;
        block.Object = other as GameObject;
        block.Kind = nKind;
        block.QuestID = ID;
        CopyNpcHandlers(block, block.NpcHandlerCount);
        if (ScriptFunctionCount > 1)
            return RunScript(game, QuestScriptFunction.Event54) ? 1 : 0;
        return 1;
    }

    /// <summary>Slot 41 (nullsub_6): event 29; 0.</summary>
    public virtual int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 42 (nullsub_6): event 30; 0.</summary>
    public virtual int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 43 (vf43, CBasicQuest::OnEvent26): event 26 (the object, the player last): the script
    /// function of index 1 (ABORTQUEST) with the kind and the object's name (more than one function).
    /// Without a script 1 (the original returns an address).
    /// </summary>
    public virtual int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        PrepareScriptData(game, other as GameObject, obj, nKind);
        if (ScriptFunctionCount > 1)
            return RunScript(game, QuestScriptFunction.Drop, nKind, obj) ? 1 : 0;
        return 1;
    }

    /// <summary>Slot 44 (nullsub_6): event 27; 0.</summary>
    public virtual int OnEvent27(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 45 (nullsub_6): event 28; 0.</summary>
    public virtual int OnEvent28(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 46 (vf46, CBasicQuest::OnEvent32): the events 32, 33 and 59 (one body; the player, the
    /// item last): the contents of the item's code name (slot 69).
    /// </summary>
    public virtual int OnEvent32(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? CheckComplete(game, pc, 0, 0, CodeNameOf(other), 0) : 0;

    /// <summary>Slot 47 (vf46, the body of slot 46): event 33.</summary>
    public virtual int OnEvent33(Game game, GameObject? obj, int nEvent, int nKind, object? other) => OnEvent32(game, obj, nEvent, nKind, other);

    /// <summary>Slot 48 (vf46, the body of slot 46): event 59.</summary>
    public virtual int OnEvent59(Game game, GameObject? obj, int nEvent, int nKind, object? other) => OnEvent32(game, obj, nEvent, nKind, other);

    /// <summary>Slot 49 (nullsub_6): event 38; 0.</summary>
    public virtual int OnEvent38(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 50 (nullsub_6): event 39; 0.</summary>
    public virtual int OnEvent39(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 51 (nullsub_6): event 40; 0.</summary>
    public virtual int OnEvent40(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 52 (nullsub_6): event 12; 0.</summary>
    public virtual int OnEvent12(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>
    /// Slot 53 (vf53, CBasicQuest::OnEvent60): event 60, the reward item chosen (the item ID as the
    /// kind, the player last): the item is marked in a choice reward (type 1); the scan ends at the
    /// first match (1). 0 without a choice reward or match.
    /// </summary>
    public virtual int OnEvent60(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc || GetReward(pc) is not { Type: 1 } reward)
            return 0;
        foreach (QuestRewardItem item in reward.Items.Values)
        {
            if (unchecked((uint)nKind) == item.ItemObjID)
            {
                item.Filled = 1;
                return 1;
            }
        }
        return 0;
    }

    /// <summary>
    /// Slot 54 (vf54, CBasicQuest::OnEvent61): event 61, a talisman picked up (the player, the item
    /// code name last): the talisman missions (13) of the item's collection book theme get the event,
    /// then the contents. An item that is no collection book item logs "OnEVENT_TALISMANITEM_PICK :
    /// %d, %s" (0x2000000).
    /// </summary>
    public virtual int OnEvent61(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        string source = CodeNameOf(other) ?? string.Empty;
        if (!game.RefData.CollectionBookItems.TryGetValue(source, out RefCollectionBookItem? bookItem))
            return game.Quests.Server.Log(0x2000000, $"OnEVENT_TALISMANITEM_PICK : {(int)ID}, {source}");
        RefCollectionBookTheme? theme = game.RefData.FindCollectionBookThemeByID(bookItem.ThemeID);
        if (obj is not PlayerCharacter pc)
            return 0;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (Missions[i] is not QuestMission13 { Kind: QuestMissionKind.Talisman } mission)
                continue;
            if (SameText(theme?.CodeName, mission.ThemeCodeName))
            {
                MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other);
                return CheckComplete(game, pc, 0, 1, null, 0);
            }
        }
        return 1;
    }
}
