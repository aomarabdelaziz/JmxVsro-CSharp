using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

// The quest script functions that act on the player of the block and its quests (QuestBase.cpp,
// C124 / C126 / C129): menus, quest data, quest slots, items.
internal sealed partial class QuestScriptFunctions
{
    /// <summary>sub_86CCB0 "LuaTerminateQuestMenu": IGObj::TerminateMenu of the player.</summary>
    private int LuaTerminateQuestMenu(LuaArgs args)
    {
        Pc(args).TerminateMenu(Game);
        return 0;
    }

    /// <summary>sub_86B150 "LuaGetQuestAchievementCount": the achievement count of the block's quest. 1 result.</summary>
    private int LuaGetQuestAchievementCount(LuaArgs args)
    {
        uint dwQuestID = Block.QuestID;
        ushort wCount = Pc(args).GetQuestAchievementCount(dwQuestID);
        args.Push((double)wCount);
        return 1;
    }

    /// <summary>
    /// sub_86B6C0 "LuaGetStep": the first BYTE of the player's quest data of the block's quest. 1
    /// result. Deviation: without the quest data (the original reads through NULL) 0.
    /// </summary>
    private int LuaGetStep(LuaArgs args)
    {
        QuestEntry? entry = Pc(args).GetQuestData(Block.QuestID);
        args.Push(entry != null ? (double)entry.Data[0] : 0.0);
        return 1;
    }

    /// <summary>
    /// sub_86B910 "LuaQuestGiveEventPoint_EXP_Gold" (exp, SP exp, gold): the player gets them; when
    /// anything was given its data is backed up (BackupData 0x80).
    /// </summary>
    private int LuaQuestGiveEventPoint_EXP_Gold(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        bool bGiven = false;
        int nExp = ArgInt(args, 1);
        int nSP = ArgInt(args, 2);
        int nGold = ArgInt(args, 3);
        if (nExp != 0 || nSP != 0)
        {
            pc.OffsetExpPoint(Game, pc.GameID, nExp, nSP, false);
            bGiven = true;
        }
        if (nGold != 0)
            pc.QuestOffsetGold(Game, nGold, 1, 1, 1);
        else if (!bGiven)
            return 0;
        Game.BackupPlayer(pc, 0x80);
        return 0;
    }

    /// <summary>sub_86CB50 "LuaGetQuestCurPage": the page of the player's menu context (signed). 1 result.</summary>
    private int LuaGetQuestCurPage(LuaArgs args)
    {
        args.Push((double)unchecked((int)Pc(args).Menu.Page));
        return 1;
    }

    /// <summary>sub_8704E0 "LuaSetQuestCurPage" (page): the page of the player's menu context.</summary>
    private int LuaSetQuestCurPage(LuaArgs args)
    {
        Pc(args).Menu.Page = unchecked((uint)ArgInt(args, 1));
        return 0;
    }

    /// <summary>sub_86D6C0 "LuaGetMenuResponse" / "LuaGetQuestMenuResponse": the answer of the player's menu context (signed). 1 result.</summary>
    private int LuaGetMenuResponse(LuaArgs args)
    {
        args.Push((double)unchecked((int)Pc(args).Menu.Response));
        return 1;
    }

    /// <summary>sub_86CB90 "LuaSaveLocalQuestNow" (quest ID): IGObj::SaveQuestNow.</summary>
    private int LuaSaveLocalQuestNow(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        double dID = ArgNum(args, 1);
        pc.SaveQuestNow(Game, unchecked((uint)(int)dID));
        return 0;
    }

    /// <summary>
    /// sub_86CBE0 "LuaSaveQuestNow" (quest ID): when the clear is saved (SaveClearQuestNow), the
    /// achievement count goes up, the quest is saved and closed (sub_928690: CloseQuest, slot 62).
    /// </summary>
    private int LuaSaveQuestNow(LuaArgs args)
    {
        double dID = ArgNum(args, 1);
        uint dwID = unchecked((uint)(int)dID);
        PlayerCharacter pc = Pc(args);
        if (FindQuestByID(dwID) is not { } quest)
            return 0;
        if (pc.SaveClearQuestNow(Game, dwID) != 0)
        {
            pc.AddQuestAchievementCount(Game, dwID);
            pc.SaveQuestNow(Game, dwID);
            quest.CloseQuest(Game, pc);
        }
        return 0;
    }

    /// <summary>sub_86CCD0 "LuaSendQuestEventMessage" (text).</summary>
    private int LuaSendQuestEventMessage(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        pc.SendQuestEventMessage(ArgStr(args, 1));
        return 0;
    }

    /// <summary>
    /// sub_86CD10 "LuaQuestShowMenu" (page, quest ID, text, answer, -): a menu with one answer and
    /// the first NPC handler.
    /// </summary>
    private int LuaQuestShowMenu(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nPage = ArgInt(args, 1);
        uint dwQuestID = ArgI64(args, 2);
        string? text = ArgStr(args, 3);
        string? answer = ArgStr(args, 4);
        ArgNum(args, 5);
        pc.Menu.Page = unchecked((uint)nPage);
        pc.ShowMenu(dwQuestID, 4, text ?? string.Empty, [answer ?? string.Empty], 1, Block.NpcHandlers[0], null, 0);
        return 0;
    }

    /// <summary>
    /// sub_86CE00 "LuaQuestShowMenuCommon" (page, quest ID, text, first answer, answer count, NPC
    /// handler): a menu with the quest's common answers (m_apszAnswer, sub_928680), at most five.
    /// </summary>
    private int LuaQuestShowMenuCommon(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nPage = ArgInt(args, 1);
        uint dwQuestID = ArgI64(args, 2);
        string? text = ArgStr(args, 3);
        int nFirst = ArgInt(args, 4);
        int nCount = ArgInt(args, 5);
        double dHandler = ArgNum(args, 6);
        if (FindQuestByID(dwQuestID) is not { } quest)
            return 0;
        pc.Menu.Page = unchecked((uint)nPage);
        if (nCount > 5)
            nCount = 5;
        string[] answers = new string[Math.Max(nCount, 0)];
        for (int i = 0; i < nCount; ++i)
            answers[i] = quest.Answers[i + nFirst];
        pc.ShowMenu(dwQuestID, 4, text ?? string.Empty, answers, nCount, Block.NpcHandlers[(int)dHandler], null, 0);
        return 0;
    }

    /// <summary>sub_86CFB0 "LuaQuestShowRewardWindow" (page, quest ID, text, NPC handler).</summary>
    private int LuaQuestShowRewardWindow(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nPage = ArgInt(args, 1);
        uint dwQuestID = ArgI64(args, 2);
        string? text = ArgStr(args, 3);
        int nHandler = ArgInt(args, 4);
        pc.Menu.Page = unchecked((uint)nPage);
        pc.ShowRewardWindow(dwQuestID, 4, text ?? string.Empty, Block.NpcHandlers[nHandler]);
        return 0;
    }

    /// <summary>sub_86D290 "LuaGetJobState". 1 result.</summary>
    private int LuaGetJobState(LuaArgs args)
    {
        args.Push((double)Pc(args).JobState);
        return 1;
    }

    /// <summary>
    /// sub_86D2E0 "LuaCheckEntranceCondition" (quest ID): slot 93 (GetStartState, party 1) of the
    /// quest for the player (sub_928720). 1 result (unsigned); 0 without the quest.
    /// </summary>
    private int LuaCheckEntranceCondition(LuaArgs args)
    {
        double dID = ArgNum(args, 1);
        PlayerCharacter pc = Pc(args);
        if (FindQuestByID(unchecked((uint)(int)dID)) is not { } quest)
        {
            args.Push(0.0);
            return 1;
        }
        uint dwState = unchecked((uint)quest.GetStartState(Game, pc, 1));
        args.Push((double)dwState);
        return 1;
    }

    /// <summary>
    /// sub_86D3A0 "LuaSetInstanceWorldConfig" (seven values): the world request of the script data:
    /// the world / layer of the block's quest (Get570: the value, the set) and the parameters (the
    /// player's JID first). Nothing without the quest.
    /// </summary>
    private int LuaSetInstanceWorldConfig(LuaArgs args)
    {
        byte by4 = (byte)ArgInt(args, 1);
        uint dw8 = ArgI64(args, 2);
        byte byC = (byte)ArgInt(args, 3);
        byte byD = (byte)ArgInt(args, 4);
        uint dwDuration = ArgI64(args, 5);
        uint dwEmpty = ArgI64(args, 6);
        double d18 = ArgNum(args, 7);
        PlayerCharacter pc = Pc(args);
        if (FindQuestByID(Block.QuestID) is not { } quest)
            return 0;
        ServerCommon.Shard.GameWorldCreateParam param = new()
        {
            Dw0 = pc.JID,
            B4 = by4,
            Dw8 = dw8,
            B12 = byC,
            B13 = byD,
            Duration = dwDuration,
            EmptyRemainTime = dwEmpty,
            B24 = (byte)(int)d18,
        };
        QuestWorldRequest request = Data.WorldRequest;
        request.WorldID = quest.Value570;
        request.Layer = quest.Value570Set;
        param.CopyTo(request.Param);
        return 0;
    }

    /// <summary>
    /// sub_86D700 "LuaQuestSetDeleteHandler" (quest ID, kind): for "UNIQUE_DEAD" the player's
    /// handler of the quest (the volatile data +0x54) is unregistered.
    /// </summary>
    private int LuaQuestSetDeleteHandler(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        string? kind = ArgStr(args, 2);
        PlayerCharacter pc = Pc(args);
        object?[]? handlers = pc.GetVolatileQuestData(dwQuestID);
        if (IsKey("UNIQUE_DEAD", kind))
            pc.UnregisterEventHandler(handlers?[BasicQuestHandlerSlot.Slot54] as QuestEventRegistration);
        return 0;
    }

    /// <summary>
    /// sub_86D7C0 "LuaQuestSetStartHandler" (quest ID, kind, event, value): for "UNIQUE_DEAD" the
    /// player's handler of the event is registered into the volatile data +0x54. Deviation: without
    /// the quest data (the original writes through NULL) the registration is not kept.
    /// </summary>
    private int LuaQuestSetStartHandler(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        string? kind = ArgStr(args, 2);
        int nEvent = ArgInt(args, 3);
        double dValue = ArgNum(args, 4);
        PlayerCharacter pc = Pc(args);
        object?[]? handlers = pc.GetVolatileQuestData(dwQuestID);
        if (IsKey("UNIQUE_DEAD", kind))
        {
            QuestEventRegistration? registration =
                pc.RegisterEventHandler(unchecked((uint)nEvent), dwQuestID, unchecked((uint)(long)dValue));
            if (handlers != null)
                handlers[BasicQuestHandlerSlot.Slot54] = registration;
        }
        return 0;
    }

    /// <summary>
    /// sub_86D8F0 "LuaGetCurRegionID" (a number, the kind): for "PLAYER" the region of the player's
    /// position (its signed WORD). 1 result. Another kind pushes the uninitialised WORD of the
    /// binary's stack block (0 here).
    /// </summary>
    private int LuaGetCurRegionID(LuaArgs args)
    {
        ArgNum(args, 1);
        string? kind = ArgStr(args, 2);
        ushort wRegion = 0;
        if (IsKey("PLAYER", kind))
            wRegion = Pc(args).Place.Region.Value;
        args.Push((double)unchecked((short)wRegion));
        return 1;
    }

    /// <summary>
    /// sub_86D990 "LuaCmpCodeName" (kind, code name): for "UNIQUE_MOB" CompareStringA (0x400, 0)
    /// of the event object's code name and the name, minus 2 (0: equal); else 0. 1 result.
    /// Deviation: without the event object (the original calls through NULL) the code name is "".
    /// </summary>
    private int LuaCmpCodeName(LuaArgs args)
    {
        int nResult = 0;
        string? kind = ArgStr(args, 1);
        string? name = ArgStr(args, 2);
        if (IsKey(kind, "UNIQUE_MOB"))
            nResult = QuestServer.CompareText(Block.Object?.QuestCodeName ?? string.Empty, name ?? string.Empty);
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>
    /// sub_86DA50 "LuaQuestAddItem_EXT" (quest ID, kind, code name, count, the fifth .. eighth
    /// values): IGObj::AddItem_EXT of the player with them (the fifth as a BYTE, then a new stack;
    /// the eighth is read, not used; the quest search has no use). 1 when the result is 1, else 0.
    /// 1 result.
    /// </summary>
    private int LuaQuestAddItem_EXT(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nResult = 1;
        int nID = ArgInt(args, 1);
        int nKind = ArgInt(args, 2);
        string? codeName = ArgStr(args, 3);
        int nCount = ArgInt(args, 4);
        byte by5 = (byte)ArgInt(args, 5);
        int n6 = ArgInt(args, 6);
        int n7 = ArgInt(args, 7);
        ArgNum(args, 8);
        FindQuestByID(unchecked((uint)nID));
        pc.AddItemExt(Game, nKind, codeName, nCount, out ushort wResult, by5, n6, n7, 0, true, 0, null, null);
        if (wResult != 1)
            nResult = 0;
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>
    /// sub_86DCD0 "LuaPrepareQuestData" (quest ID, value): IGObj::PrepareQuestData (CGObjPC uses the
    /// ID only). 1 result.
    /// </summary>
    private int LuaPrepareQuestData(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        ArgInt(args, 2);
        int nResult = Pc(args).PrepareQuestData(Game, dwQuestID);
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>sub_86DD70 "LuaSaveCurPosAsLastTelPosition". 0 results.</summary>
    private int LuaSaveCurPosAsLastTelPosition(LuaArgs args)
    {
        Pc(args).SaveCurPosAsLastTelPosition(Game.Worlds);
        return 0;
    }

    /// <summary>
    /// sub_86DD90 "LuabSetPayQuest" (quest ID): with quest data the pay step 1 (saved), then slot 65
    /// of the quest (sub_9286B0: PayQuest (player, event object, 1)); 1 when it paid. 1 result.
    /// </summary>
    private int LuabSetPayQuest(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        GameObject? obj = Block.Object;
        int nResult = 0;
        uint dwQuestID = ArgI64(args, 1);
        if (FindQuestByID(dwQuestID) is not { } quest)
        {
            args.Push(0.0);
            return 1;
        }
        if (pc.GetQuestData(dwQuestID) is { } entry)
        {
            new BasicQuestData(entry.Data).PayStep = 1;
            pc.SaveQuestNow(Game, dwQuestID);
            if (quest.PayQuest(Game, pc, obj, 1) != 0)
                nResult = 1;
        }
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>
    /// sub_86DEB0 "LuaGObjAppearedInSight" (quest ID): the spots of the quest for the player and
    /// the event object (sub_928760, slot 70). 0 results.
    /// </summary>
    private int LuaGObjAppearedInSight(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        GameObject? obj = Block.Object;
        double dID = ArgNum(args, 1);
        if (FindQuestByID(unchecked((uint)(long)dID)) is not { } quest)
            return 0;
        quest.UpdateSpots(Game, pc, obj);
        return 0;
    }

    /// <summary>sub_86DF70 "LuaGetWorldID": the game world ID of the player (a WORD). 1 result.</summary>
    private int LuaGetWorldID(LuaArgs args)
    {
        args.Push((double)Pc(args).WorldID);
        return 1;
    }

    /// <summary>
    /// sub_86DFC0 "LuaGetInsDungeon": with quest data of the quest m_dw758 whose WORDs +0A and +0C
    /// are 0, the layer goes into +0A and the world into +0C (the WORD order of KeepEvent26Value),
    /// saved.
    /// </summary>
    private int LuaGetInsDungeon(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        uint dwQuestID = Data.Dw758;
        if (pc.GetQuestData(dwQuestID) is { } entry)
        {
            BasicQuestData data = new(entry.Data);
            if (data.W0A == 0 && data.W0C == 0)
            {
                data.W0A = pc.LayerID;
                data.W0C = pc.WorldID;
                pc.SaveQuestNow(Game, dwQuestID);
            }
        }
        return 0;
    }

    /// <summary>sub_86E010 "LuaGetTeleportState". 1 result.</summary>
    private int LuaGetTeleportState(LuaArgs args)
    {
        args.Push((double)Pc(args).TeleportState);
        return 1;
    }

    /// <summary>
    /// sub_86E060 "LuaCheckQuestAchieveCondition" (quest ID): slot 59 (HasReward) of the quest for
    /// the player (sub_928780). 1 result; 0 without the quest.
    /// </summary>
    private int LuaCheckQuestAchieveCondition(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        double dID = ArgNum(args, 1);
        if (FindQuestByID(unchecked((uint)(int)dID)) is not { } quest)
        {
            args.Push(0.0);
            return 1;
        }
        args.Push((double)quest.HasReward(Game, pc));
        return 1;
    }

    /// <summary>
    /// sub_86E120 "LuaSetAbortQuest" (+C, m_bStarted, the mission mask, the reward key): the quest
    /// data of the script data's quest ID (m_dw758) gets the four values (BYTEs, +C a WORD) and is
    /// saved; then slot 63 (DropQuest with 0; sub_928790) and, ready, the spots without an NPC and a
    /// counted start given back. 0 results.
    /// </summary>
    private int LuaSetAbortQuest(LuaArgs args)
    {
        int nW0C = ArgInt(args, 1);
        int nStarted = ArgInt(args, 2);
        int nMask = ArgInt(args, 3);
        int nKey = ArgInt(args, 4);
        PlayerCharacter pc = Pc(args);
        uint dwQuestID = Data.Dw758;
        if (FindQuestByID(dwQuestID) is not { } quest)
            return 0;
        if (pc.GetQuestData(dwQuestID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.MissionMask = (byte)nMask;
        data.RewardKey = (byte)nKey;
        data.W0C = (ushort)nW0C;
        data.Started = (byte)nStarted;
        pc.SaveQuestNow(Game, dwQuestID);
        quest.DropQuest(Game, pc, 0);
        if (quest.Ready != 0)
        {
            quest.UpdateSpots(Game, pc, null);
            if (quest.Condition is { } cond && cond.RepeatMax > 0 && cond.RepeatLeft < cond.RepeatMax)
                ++cond.RepeatLeft;
        }
        return 0;
    }

    /// <summary>
    /// sub_86E2A0 "LuaGetQuestStatus" (quest ID): the ID becomes the block's quest ID; the status.
    /// 1 result.
    /// </summary>
    private int LuaGetQuestStatus(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nID = ArgInt(args, 1);
        Block.QuestID = unchecked((uint)nID);
        args.Push((double)pc.GetQuestStatus(unchecked((uint)nID)));
        return 1;
    }

    /// <summary>
    /// sub_86E310 "LuaQuestStart" (quest ID): slot 61 (StartQuest) of the quest for the player
    /// (sub_927A30). 0 results.
    /// </summary>
    private int LuaQuestStart(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        double dID = ArgNum(args, 1);
        if (FindQuestByID(unchecked((uint)(long)dID)) is not { } quest)
            return 0;
        quest.StartQuest(Game, pc);
        return 0;
    }

    /// <summary>
    /// sub_86E3E0 "LuaInQuireSameItem" (kind, code name, mode, first slot): IGObj::InquireSameItem
    /// with them and the DB flag. 1 result.
    /// </summary>
    private int LuaInQuireSameItem(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int n1 = ArgInt(args, 1);
        string? codeName = ArgStr(args, 2);
        int n3 = ArgInt(args, 3);
        double d4 = ArgNum(args, 4);
        int nResult = pc.InquireSameItem(Game, n1, codeName, n3, (int)d4, true);
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>
    /// sub_86EC70 "LuaQuestTimeSet" (quest ID, divisor): with m_bStarted 2 the time limit of the
    /// seconds left (m_byRemainTime / divisor, % divisor). 0 results. Deviation: without the quest
    /// data (the original reads through NULL) nothing; a divisor 0 (the original faults) nothing.
    /// </summary>
    private int LuaQuestTimeSet(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        int nDivisor = ArgInt(args, 2);
        PlayerCharacter pc = Pc(args);
        if (pc.GetQuestData(dwQuestID) is not { } entry || nDivisor == 0)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.Started == 2)
            pc.UpdateQuestTimeLimit(Game, dwQuestID, unchecked((uint)(data.RemainTime / nDivisor)),
                                    unchecked((uint)(data.RemainTime % nDivisor)), 0);
        return 0;
    }

    /// <summary>sub_86F450 "LuaSetOrgUpdateTimeLimit" (quest ID, minutes, seconds): IGObj::UpdateQuestTimeLimit.</summary>
    private int LuaSetOrgUpdateTimeLimit(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        uint dwQuestID = ArgI64(args, 1);
        int nMinutes = ArgInt(args, 2);
        double dSeconds = ArgNum(args, 3);
        pc.UpdateQuestTimeLimit(Game, dwQuestID, unchecked((uint)nMinutes), unchecked((uint)(int)dSeconds), 0);
        return 0;
    }

    /// <summary>
    /// sub_86F9B0 "LuaSetUpdateQuestTimeLimit" (step): with quest data of the quest m_dw758 whose
    /// BYTE +0 is the step, in the quest's world (Get570 value): the time left (+4) as minutes /
    /// seconds (UpdateQuestTimeLimit).
    /// </summary>
    private int LuaSetUpdateQuestTimeLimit(LuaArgs args)
    {
        int nStep = ArgInt(args, 1);
        PlayerCharacter pc = Pc(args);
        uint dwQuestID = Data.Dw758;
        if (pc.GetQuestData(dwQuestID) is not { } entry)
            return 0;
        if (FindQuestByID(dwQuestID) is not { } quest)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.Started != nStep)
            return 0;
        if (pc.WorldID == quest.Value570)
            pc.UpdateQuestTimeLimit(Game, dwQuestID, (uint)(data.RemainTime / 60), (uint)(data.RemainTime % 60), 0);
        return 0;
    }

    /// <summary>
    /// sub_86FAB0 "LuaLocalTimer": in the quest's world, the BYTEs +2 and +4 of the quest data of
    /// the quest m_dw758 count down (each saved).
    /// </summary>
    private int LuaLocalTimer(LuaArgs args)
    {
        uint dwQuestID = Data.Dw758;
        PlayerCharacter pc = Pc(args);
        QuestEntry? entry = pc.GetQuestData(dwQuestID);
        if (FindQuestByID(dwQuestID) is not { } quest)
            return 0;
        if (entry == null)
            return 0;
        if (pc.WorldID != quest.Value570)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.MissionMask != 0)
        {
            --data.MissionMask;
            pc.SaveQuestNow(Game, dwQuestID);
        }
        if (data.RemainTime != 0)
        {
            --data.RemainTime;
            pc.SaveQuestNow(Game, dwQuestID);
        }
        return 0;
    }

    /// <summary>
    /// sub_86FBA0 "LuaSetPayStep" (quest ID, step): the pay step of the quest data. Deviation:
    /// without the quest data (the original writes through NULL) nothing.
    /// </summary>
    private int LuaSetPayStep(LuaArgs args)
    {
        int nQuestID = ArgInt(args, 1);
        int nStep = ArgInt(args, 2);
        if (Pc(args).GetQuestData(unchecked((uint)nQuestID)) is { } entry)
            new BasicQuestData(entry.Data).PayStep = (byte)nStep;
        return 0;
    }

    /// <summary>
    /// sub_86FC10 "LuaEnablePayQuestItem" (quest ID): the quest's slot 66 (CanPayQuest, through
    /// sub_9286A0) for the player. 1 result; 0 without the quest.
    /// </summary>
    private int LuaEnablePayQuestItem(LuaArgs args)
    {
        double dID = ArgNum(args, 1);
        PlayerCharacter pc = Pc(args);
        if (FindQuestByID(unchecked((uint)(int)dID)) is not { } quest)
        {
            args.Push(0.0);
            return 1;
        }
        args.Push((double)quest.CanPayQuest(Game, pc));
        return 1;
    }

    /// <summary>
    /// sub_86FCD0 "LuaDelItemEXT" (kind, slot, count, answer, mode): IGObj::DelItem_EXT (the slot as
    /// a BYTE); the result is not read.
    /// </summary>
    private int LuaDelItemEXT(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nArg1 = ArgInt(args, 1);
        byte bySlot = (byte)ArgInt(args, 2);
        int nCount = ArgInt(args, 3);
        int nArg5 = ArgInt(args, 4);
        double dArg6 = ArgNum(args, 5);
        pc.DelItemExt(Game, nArg1, bySlot, nCount, out _, (byte)nArg5, unchecked((uint)(int)dArg6));
        return 0;
    }

    /// <summary>
    /// sub_86FDF0 "LuaPayQuest" (quest ID): the quest's slot 65 (PayQuest(player, object, 1),
    /// through sub_9286B0). 1 result; 0 without the quest.
    /// </summary>
    private int LuaPayQuest(LuaArgs args)
    {
        double dID = ArgNum(args, 1);
        PlayerCharacter pc = Pc(args);
        GameObject? obj = Block.Object;
        if (FindQuestByID(unchecked((uint)(int)dID)) is not { } quest)
        {
            args.Push(0.0);
            return 1;
        }
        args.Push((double)quest.PayQuest(Game, pc, obj, 1));
        return 1;
    }

    /// <summary>sub_86FEB0 "LuaSendAchieveMessage" (quest ID): the quest's +0x48C (Get48C, signed). 1 result; 0 without the quest.</summary>
    private int LuaSendAchieveMessage(LuaArgs args)
    {
        double dID = ArgNum(args, 1);
        if (FindQuestByID(unchecked((uint)(int)dID)) is not { } quest)
        {
            args.Push(0.0);
            return 1;
        }
        args.Push((double)unchecked((int)quest.Dw48C));
        return 1;
    }

    /// <summary>
    /// sub_870330 "LuaSetStep" (quest ID, step): m_bStarted of the player's quest data (nothing
    /// without it).
    /// </summary>
    private int LuaSetStep(LuaArgs args)
    {
        int nQuestID = ArgInt(args, 1);
        int nStep = ArgInt(args, 2);
        if (Pc(args).GetQuestData(unchecked((uint)nQuestID)) is { } entry)
            new BasicQuestData(entry.Data).Started = (byte)nStep;
        return 0;
    }
}
