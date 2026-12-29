using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.Lua;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Scripting;

// The event script functions (NormalEvent.cpp, C130 and the templates Q019 .. Q054): the event
// block of the event script data (+0x30 .. +0x7A8), the player (+0x770) and the object (+0x774).
internal sealed partial class EventScriptFunctions
{
    /// <summary>sub_931BE0 "LuaTerminateMenu": IGObj::TerminateMenu of the player.</summary>
    private int LuaTerminateMenu(LuaArgs args)
    {
        Pc(args).TerminateMenu(Game);
        return 0;
    }

    /// <summary>
    /// sub_9322A0 "LuaDeleteObject": the object dies (SetLifeState 3) and drops the registration 0
    /// (none: nothing). Deviation: without the object (the original calls through NULL) nothing.
    /// </summary>
    private int LuaDeleteObject(LuaArgs args)
    {
        if (Data.Object is CharacterObject obj)
        {
            obj.SetLifeState(3);
            obj.UnregisterEventHandler(null);
        }
        return 0;
    }

    /// <summary>sub_932260 "LuaOtherEventFlag" (template Q019): the number argument 1 (as int) into +0x7A0. 0 results.</summary>
    private int LuaOtherEventFlag(LuaArgs args)
    {
        Data.OtherEventFlag = EvInt(args, 1);
        return 0;
    }

    /// <summary>sub_930D50 "LuaGetCurPage" (template Q020): the page of the player's menu context (signed). 1 result.</summary>
    private int LuaGetCurPage(LuaArgs args)
    {
        args.Push((double)unchecked((int)Pc(args).Menu.Page));
        return 1;
    }

    /// <summary>sub_931830 "LuaGetEventMenuResponse" (template Q020): the answer of the player's menu context (signed). 1 result.</summary>
    private int LuaGetEventMenuResponse(LuaArgs args)
    {
        args.Push((double)unchecked((int)Pc(args).Menu.Response));
        return 1;
    }

    /// <summary>sub_931130 "LuaGetPlayerLevel" (template Q021): the player's level (slot 73). 1 result.</summary>
    private int LuaGetPlayerLevel(LuaArgs args)
    {
        args.Push((double)Pc(args).Level);
        return 1;
    }

    /// <summary>sub_931490 "LuaGetPlayerGender" (template Q021): the player's gender (slot 147). 1 result.</summary>
    private int LuaGetPlayerGender(LuaArgs args)
    {
        args.Push((double)Pc(args).GetGender());
        return 1;
    }

    /// <summary>
    /// sub_930A30 "SetEventOne" (event ID, talk menu item, global flag, auto (1.0: on), drop item
    /// count): the event block's head; the function and ratio counts zero.
    /// </summary>
    private int SetEventOne(LuaArgs args)
    {
        QuestScriptData data = Data;
        data.Dw758 = unchecked((uint)(long)EvNum(args, 1));
        data.TalkMenuItem = EvStr(args, 2);
        data.GlobalEvent = (byte)EvInt(args, 3);
        data.DropItemCount = EvInt(args, 5);
        double dAuto = EvNum(args, 4);
        data.AutoQuest = dAuto == 1.0 ? 1 : 0;
        data.FunctionCount = 0;
        data.RatioCount = 0;
        return 0;
    }

    /// <summary>sub_930B70 "SetEventTwo" (count, texts): the menu answers (no bound).</summary>
    private int SetEventTwo(LuaArgs args)
    {
        int nCount = EvInt(args, 1);
        for (int i = 0; i < nCount; ++i)
            Data.Answers[i] = EvStr(args, i + 2);
        return 0;
    }

    /// <summary>sub_930BE0 "InsertPayItemCodeName" (count, code names).</summary>
    private int InsertPayItemCodeName(LuaArgs args)
    {
        int nCount = EvInt(args, 1);
        Data.PayItemCount = nCount;
        for (int i = 0; i < nCount; ++i)
            Data.PayItems[i] = EvStr(args, i + 2);
        return 0;
    }

    /// <summary>sub_930C50 "LuaInsertNpc" (count, code names): the NPC list; the menu NPC back to 0.</summary>
    private int LuaInsertNpc(LuaArgs args)
    {
        int nCount = EvInt(args, 1);
        QuestScriptData data = Data;
        data.NpcCount = nCount;
        data.MenuNpc = 0;
        for (int i = 0; i < nCount; ++i)
            data.Npcs[i] = EvStr(args, i + 2);
        return 0;
    }

    /// <summary>sub_930CD0 "InsertPayItemRatio" (count, ratios as floats).</summary>
    private int InsertPayItemRatio(LuaArgs args)
    {
        int nCount = EvInt(args, 1);
        Data.RatioCount = nCount;
        for (int i = 0; i < nCount; ++i)
            Data.Ratios[i] = (float)EvNum(args, i + 2);
        return 0;
    }

    /// <summary>sub_930D90 "LuabChkHiSilkEvent" / "LuaChkCurTimeEventItem" / "LuabEnableTalkMenu": 0. 1 result.</summary>
    private int LuabChkHiSilkEvent(LuaArgs args)
    {
        args.Push(0.0);
        return 1;
    }

    /// <summary>sub_930DC0 "LuaDisPlayEnableTalkMenuItem" (item, 1: on): slot 164 of the player.</summary>
    private int LuaDisPlayEnableTalkMenuItem(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        string? item = EvStr(args, 1);
        bool bOn = EvInt(args, 2) == 1;
        pc.EnableTalkMenuItem(item ?? string.Empty, bOn);
        return 0;
    }

    /// <summary>sub_930E30 "LuaNpcHandlerNum": the NPC's index of the talk. 1 result.</summary>
    private int LuaNpcHandlerNum(LuaArgs args)
    {
        args.Push((double)Data.NpcIndex);
        return 1;
    }

    // The EVENT_MENUSTRING_* keys of InsertMenuStringList and their menu slots.
    private static readonly (string Name, int Slot)[] s_aMenuKey =
    [
        ("EVENT_MENUSTRING_GREETING", 0),
        ("EVENT_MENUSTRING_REQUEST_ACCEPT_QUEST", 5),
        ("EVENT_MENUSTRING_NOT_ACHIEVED", 1),
        ("EVENT_MENUSTRING_INVENTORY_FULL", 2),
        ("EVENT_MENUSTRING_ACHIEVED", 3),
    ];

    /// <summary>
    /// sub_930E60 "InsertMenuStringList" (NPC code name, count, count pairs of key and text): the
    /// menu texts of the next NPC by key (CompareStringA 0x400, 0); the text is read again per match.
    /// </summary>
    private int InsertMenuStringList(LuaArgs args)
    {
        QuestScriptData data = Data;
        int nNpc = data.MenuNpc;
        data.Npcs[nNpc] = EvStr(args, 1);
        int nCount = EvInt(args, 2);
        int nArg = 3;
        for (int i = 0; i < nCount; ++i)
        {
            string? name = EvStr(args, i + nArg++);
            foreach ((string key, int nSlot) in s_aMenuKey)
            {
                if (IsEventKey(key, name))
                    data.Menu[nNpc, nSlot] = EvStr(args, i + nArg);
            }
        }
        ++data.MenuNpc;
        return 0;
    }

    /// <summary>
    /// sub_931070 "LuaInquirSameItem" (kind, drop item index, mode): slot 137 of the player with the
    /// drop item code name, -1 and the DB flag (unsigned). 1 result.
    /// </summary>
    private int LuaInquirSameItem(LuaArgs args)
    {
        int nKind = EvInt(args, 1);
        int nItem = EvInt(args, 2);
        double dCount = EvNum(args, 3);
        PlayerCharacter pc = Pc(args);
        int nResult = pc.InquireSameItem(Game, nKind, Data.DropItems[nItem], (int)dCount, -1, true);
        args.Push((double)unchecked((uint)nResult));
        return 1;
    }

    /// <summary>
    /// ShowEventMenu: the answers nFirst .. nFirst + nCount - 1 of the event (+0x878), slot 84 with
    /// the text and the first handler of the NPC of the index; at most five answers; a bad range or
    /// handler index shows nothing.
    /// </summary>
    private static int ShowEventMenu(PlayerCharacter pc, NormalEvent evt, uint dwID, string? text, int nFirst, int nCount,
                                     double dHandlerIndex)
    {
        if (nCount > 5)
            nCount = 5;
        if (nCount < 0 || (nCount != 0 && (nFirst < 0 || nFirst > evt.Answers.Length - nCount)) ||
            unchecked((uint)(int)dHandlerIndex) >= NormalEvent.MaxNpcs)
            return 0;
        string[] answers = new string[nCount];
        for (int i = 0; i < nCount; ++i)
            answers[i] = evt.GetValue878(i + nFirst) ?? string.Empty;
        QuestEventRegistration? handler = evt.GetNPCHandler((int)dHandlerIndex);
        return pc.ShowMenu(dwID, 4, text ?? string.Empty, answers, nCount, handler, null, 0);
    }

    /// <summary>
    /// sub_931180 "LuaShowMenu" (menu text index, event ID, first answer, answer count, handler
    /// index): slot 84 with the event's menu text of the index.
    /// </summary>
    private int LuaShowMenu(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nMenu = EvInt(args, 1);
        uint dwID = unchecked((uint)(long)EvNum(args, 2));
        int nFirst = EvInt(args, 3);
        int nCount = EvInt(args, 4);
        double dHandler = EvNum(args, 5);
        if (FindEventByID(dwID) is not { } evt || unchecked((uint)nMenu) >= evt.Menus.Length)
            return 0;
        ShowEventMenu(pc, evt, dwID, evt.Menus[nMenu], nFirst, nCount, dHandler);
        return 0;
    }

    /// <summary>
    /// sub_931300 "LuaShowMenuCommon" (unused, event ID, text, first answer, answer count, handler
    /// index): as LuaShowMenu with the given text.
    /// </summary>
    private int LuaShowMenuCommon(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        EvNum(args, 1);
        uint dwID = unchecked((uint)(long)EvNum(args, 2));
        string? text = EvStr(args, 3);
        int nFirst = EvInt(args, 4);
        int nCount = EvInt(args, 5);
        double dHandler = EvNum(args, 6);
        if (FindEventByID(dwID) is not { } evt)
            return 0;
        ShowEventMenu(pc, evt, dwID, text, nFirst, nCount, dHandler);
        return 0;
    }

    /// <summary>
    /// sub_9314E0 "LuaShowEventRewardWindow" (menu text index, event ID, handler index): slot 206 of
    /// the player.
    /// </summary>
    private int LuaShowEventRewardWindow(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nMenu = EvInt(args, 1);
        uint dwID = unchecked((uint)(long)EvNum(args, 2));
        double dHandler = EvNum(args, 3);
        if (FindEventByID(dwID) is not { } evt || unchecked((uint)nMenu) >= evt.Menus.Length)
            return 0;
        if (unchecked((uint)(int)dHandler) >= NormalEvent.MaxNpcs)
            return 0;
        pc.ShowRewardWindow(dwID, 4, evt.Menus[nMenu] ?? string.Empty, evt.GetNPCHandler((int)dHandler));
        return 0;
    }

    /// <summary>sub_9315F0 "LuabSetPayEvent" (event ID): the event's reward to the player (GiveRewardOk with the object). 1 / 0.</summary>
    private int LuabSetPayEvent(LuaArgs args)
    {
        bool bResult = false;
        PlayerCharacter pc = Pc(args);
        GameObject? obj = Data.Object;
        double dID = EvNum(args, 1);
        if (FindEventByID(unchecked((uint)(long)dID)) is { } evt)
            bResult = evt.GiveRewardOk(Game, obj, pc);
        args.Push(bResult ? 1.0 : 0.0);
        return 1;
    }

    /// <summary>
    /// sub_9316E0 "LuaEngageBuffSkill" (two code names): slot 200 of the player. Returns 1 without
    /// pushing a result (as the original).
    /// </summary>
    private int LuaEngageBuffSkill(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        string? name1 = EvStr(args, 1);
        string? name2 = EvStr(args, 2);
        pc.EngageBuffSkill(Game, name1, name2);
        return 1;
    }

    /// <summary>sub_931730 "LuaIsActiveBuff" (code name): slot 204 of the player == 1. 1 result.</summary>
    private int LuaIsActiveBuff(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        string? name = EvStr(args, 1);
        args.Push(pc.IsActiveBuff(Game, name) == 1 ? 1.0 : 0.0);
        return 1;
    }

    /// <summary>sub_931790 "LuaRanged_rand_n" (min, max): (int)(random float 0 .. 1 * (max - min) + min). 1 result.</summary>
    private int LuaRanged_rand_n(LuaArgs args)
    {
        int nMin = EvInt(args, 1);
        int nMax = EvInt(args, 2);
        float fUnit = (float)(_manager.Server.Rand() / 32767.0);
        int nValue = (int)(fUnit * (double)(nMax - nMin) + nMin);
        args.Push((double)nValue);
        return 1;
    }

    /// <summary>sub_931870 "LuaGetItemSize": 5. 1 result.</summary>
    private int LuaGetItemSize(LuaArgs args)
    {
        args.Push(5.0);
        return 1;
    }

    /// <summary>sub_9318A0 "LuaSetCurPage" (page, template Q054): the page of the player's menu context.</summary>
    private int LuaSetCurPage(LuaArgs args)
    {
        Pc(args).Menu.Page = unchecked((uint)EvInt(args, 1));
        return 0;
    }

    /// <summary>sub_9318F0 "LuaFindEmptySlotNum" (kind): slot 138 of the player; the result WORD it wrote. 1 result.</summary>
    private int LuaFindEmptySlotNum(LuaArgs args)
    {
        double dKind = EvNum(args, 1);
        PlayerCharacter pc = Pc(args);
        pc.FindEmptySlotNum((int)dKind, out ushort wResult);
        args.Push((double)wResult);
        return 1;
    }

    /// <summary>
    /// sub_931970 "LuaAddItem_EXT" (event ID, kind, count, the fourth .. sixth values, pay item
    /// number 1 ..): slot 139 of the player with the event's pay item (then a new stack); 1 when the
    /// result WORD is 1. 1 result; 0 without the event or for a pay item number outside 1 .. 100.
    /// </summary>
    private int LuaAddItem_EXT(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nResult = 1;
        int nID = EvInt(args, 1);
        int nKind = EvInt(args, 2);
        int nCount = EvInt(args, 3);
        byte by4 = (byte)EvInt(args, 4);
        int n5 = EvInt(args, 5);
        int n6 = EvInt(args, 6);
        int nItem = EvInt(args, 7);
        if (FindEventByID(unchecked((uint)nID)) is not { } evt || nItem < 1 || nItem > evt.PayItems.Length)
        {
            args.Push(0.0);
            return 1;
        }
        string? codeName = evt.GetPayItem((byte)(nItem - 1));
        pc.AddItemExt(Game, nKind, codeName, nCount, out ushort wResult, by4, n5, n6, 0, true, 0, null, null);
        if (wResult != 1)
            nResult = 0;
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>sub_931B70 "LuaGetEventID" (template Q050): the talk kind (unsigned). 1 result.</summary>
    private int LuaGetEventID(LuaArgs args)
    {
        args.Push((double)Data.EventKind);
        return 1;
    }

    /// <summary>sub_931BB0 "LuaGetDropItemCount" (template Q048). 1 result.</summary>
    private int LuaGetDropItemCount(LuaArgs args)
    {
        args.Push((double)Data.DropItemCount);
        return 1;
    }

    /// <summary>sub_931C00 "LuaRanged_rand_f" (min, max): random float 0 .. 1 * (max - min) + min (stored as a float). 1 result.</summary>
    private int LuaRanged_rand_f(LuaArgs args)
    {
        int nMin = EvInt(args, 1);
        int nMax = EvInt(args, 2);
        float fUnit = (float)(_manager.Server.Rand() / 32767.0);
        float fValue = (float)(fUnit * (double)(nMax - nMin) + nMin);
        args.Push((double)fValue);
        return 1;
    }

    /// <summary>sub_931CA0 "LuaGetPayItemRatio" (index): the ratio of the event block. 1 result.</summary>
    private int LuaGetPayItemRatio(LuaArgs args)
    {
        double dIndex = EvNum(args, 1);
        args.Push((double)Data.Ratios[(int)dIndex]);
        return 1;
    }

    /// <summary>sub_931CF0 "LuaGetPayItemCount" (template Q048). 1 result.</summary>
    private int LuaGetPayItemCount(LuaArgs args)
    {
        args.Push((double)Data.PayItemCount);
        return 1;
    }

    /// <summary>sub_931D20 "LuaDelItem_EXT" (five values; the second as a BYTE): slot 140 of the player == 1. 1 result.</summary>
    private int LuaDelItem_EXT(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int n1 = EvInt(args, 1);
        byte by2 = (byte)EvInt(args, 2);
        int n3 = EvInt(args, 3);
        int n4 = EvInt(args, 4);
        double d5 = EvNum(args, 5);
        bool bResult = pc.DelItemExt(Game, n1, by2, n3, out _, (byte)n4, unchecked((uint)(int)d5));
        args.Push(bResult ? 1.0 : 0.0);
        return 1;
    }

    /// <summary>sub_931E60 "LuaRangedRand": rand() % 101. 1 result.</summary>
    private int LuaRangedRand(LuaArgs args)
    {
        args.Push((double)(_manager.Server.Rand() % 101));
        return 1;
    }

    /// <summary>
    /// sub_931EA0 "LuaRangedRandMinMax" (min, max): min + abs(rand()) % (max - min + 1) (unsigned).
    /// 1 result. Deviation: an empty range (max - min + 1 == 0, a fault in the original) gives min.
    /// </summary>
    private int LuaRangedRandMinMax(LuaArgs args)
    {
        int nMin = EvInt(args, 1);
        int nMax = EvInt(args, 2);
        int nRange = nMax - nMin + 1;
        int nRand = Math.Abs(_manager.Server.Rand());
        uint dwValue = unchecked((uint)(nMin + (nRange != 0 ? nRand % nRange : 0)));
        args.Push((double)dwValue);
        return 1;
    }

    /// <summary>
    /// sub_931F30 "LuaNpcMethodCanAchieveEvent" (event ID, NPC number 1 ..): the object (NPC) gets
    /// the handlers of the events 1 and 11 (into the script data's first two handlers and the
    /// event's), the interaction 2, the NPC's greeting as its talk menu title and the event's name
    /// as its talk menu item. The NPC keeps these after the call.
    /// </summary>
    /// <remarks>An object that is not an NPC NPC (the original calls its slots anyway) gets the handlers only.</remarks>
    private int LuaNpcMethodCanAchieveEvent(LuaArgs args)
    {
        GameObject? npc = Data.Object;
        int nID = EvInt(args, 1);
        double dNpc = EvNum(args, 2);
        if (FindEventByID(unchecked((uint)nID)) is not { } evt || npc == null || (int)dNpc < 1 || (int)dNpc > evt.Menus.Length / 10)
            return 0;
        QuestScriptData data = Data;
        data.NpcHandlers[0, 0] = npc.RegisterEventHandler(1, unchecked((uint)nID), 1);
        data.NpcHandlers[0, 1] = npc.RegisterEventHandler(1, unchecked((uint)nID), 11);
        evt.SetHandlerValue(0, data.NpcHandlers[0, 0]).SetHandlerValue(1, data.NpcHandlers[0, 1]);
        (npc as NpcObject)?.AddAvailableInteraction(2);
        string? title = evt.Menus[10 * (int)dNpc - 10];
        if (npc is NpcNpcObject npcNpc)
        {
            if (title != null)
                npcNpc.SetTalkMenuTitle(title);
            npcNpc.RegisterTalkMenuItem(evt.CodeName, data.NpcHandlers[0, 0], false);
        }
        return 0;
    }

    /// <summary>sub_932110 "LuaInsertDropItem" (count, count pairs of code name and ratio): the drop items (their count comes from SetEventOne).</summary>
    private int LuaInsertDropItem(LuaArgs args)
    {
        int nCount = EvInt(args, 1);
        for (int i = 0; i < nCount; ++i)
        {
            Data.DropItems[i] = EvStr(args, 2 * i + 2);
            Data.DropRatios[i] = (float)EvNum(args, 2 * i + 3);
        }
        return 0;
    }

    /// <summary>
    /// sub_9321A0 "LuaSetEventMultiNpc" (n, the arguments 2 .. n - 1 read and dropped, then the drop
    /// item, its ratio and two answers).
    /// </summary>
    private int LuaSetEventMultiNpc(LuaArgs args)
    {
        int n = EvInt(args, 1);
        for (int i = 2; i < n; ++i)
            EvStr(args, i);
        QuestScriptData data = Data;
        data.DropItems[0] = EvStr(args, n + 2);
        data.DropRatios[0] = (float)EvNum(args, n + 3);
        data.Answers[0] = EvStr(args, n + 4);
        data.Answers[1] = EvStr(args, n + 5);
        return 0;
    }

    /// <summary>sub_932490 "LuaGetCountEmptyInventory" (unused, value): slot 199 of the player (0, a local, 13, the value). 1 result.</summary>
    private int LuaGetCountEmptyInventory(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        EvNum(args, 1);
        double d2 = EvNum(args, 2);
        int nCount = pc.CountEmptyInventory(0, out _, 13, (int)d2);
        args.Push((double)nCount);
        return 1;
    }

    /// <summary>sub_932520 "LuaCompareGold" (gold): slot 90 of the player. 1 result.</summary>
    private int LuaCompareGold(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        double dGold = EvNum(args, 1);
        args.Push((double)pc.CompareGold((int)dGold));
        return 1;
    }

    /// <summary>sub_932580 "LuaOffGold" (amount, three values): slot 91 of the player.</summary>
    private int LuaOffGold(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int nAmount = EvInt(args, 1);
        int n2 = EvInt(args, 2);
        int n3 = EvInt(args, 3);
        double d4 = EvNum(args, 4);
        pc.QuestOffsetGold(Game, nAmount, n2, n3, (int)d4);
        return 0;
    }

    // The keys of LuaInsertFunctionStringList: their index is the slot of the function name.
    private static readonly string[] s_aFunctionKey =
        ["CONVERSATION_SINGLE", "GET_AVAILABLE_INTERACTION", "EVENT_NPC_SPWAN", "EVENT_TIMER"];

    /// <summary>
    /// sub_932640 "LuaInsertFunctionStringList" (count, count pairs of key and function name): the
    /// script functions by key (CompareStringA 0x400, 0).
    /// </summary>
    private int LuaInsertFunctionStringList(LuaArgs args)
    {
        int nCount = EvInt(args, 1);
        Data.FunctionCount = nCount;
        int nArg = 2;
        for (int i = 0; i < nCount; ++i)
        {
            string? name = EvStr(args, i + nArg++);
            for (int k = 0; k < s_aFunctionKey.Length; ++k)
            {
                if (IsEventKey(s_aFunctionKey[k], name))
                    Data.Functions[k] = EvStr(args, i + nArg);
            }
        }
        return 0;
    }

    /// <summary>
    /// sub_9327D0 "LuaSetNpcTalkMenu" (event ID, item, unused, title): for an NPC (slot 9) as the
    /// script's player: the title "SN_TALK_QEV_EVENT_090121_D", the interaction 29, the handler of
    /// event 1, then the title and the talk menu item with that handler.
    /// </summary>
    private int LuaSetNpcTalkMenu(LuaArgs args)
    {
        GameObject? obj = Data.Player;
        uint dwID = unchecked((uint)(long)EvNum(args, 1));
        string? item = EvStr(args, 2);
        EvStr(args, 3);
        string? title = EvStr(args, 4);
        if (obj is NpcNpcObject npc && npc.IsNpcNpc)
        {
            npc.SetTalkMenuTitle("SN_TALK_QEV_EVENT_090121_D");
            npc.AddAvailableInteraction(29);
            QuestEventRegistration? handler = npc.RegisterEventHandler(1, dwID, 1);
            npc.SetTalkMenuTitle(title);
            npc.RegisterTalkMenuItem(item ?? string.Empty, handler, false);
        }
        return 0;
    }

    /// <summary>sub_9328C0 "LuaSetEventTimer" (event ID, interval): Quest::CGameServer slot 2 (AddTimer).</summary>
    private int LuaSetEventTimer(LuaArgs args)
    {
        uint dwID = unchecked((uint)(long)EvNum(args, 1));
        double dInterval = EvNum(args, 2);
        _manager.Server.AddTimer(dwID, unchecked((uint)(long)dInterval));
        return 0;
    }

    /// <summary>
    /// sub_9329A0 "LuaDeleteNpc" (event ID): the script's player (an NPC) gets a handler of event 1,
    /// dies (SetLifeState 3) and drops that handler. Deviation: without the object (the original
    /// calls through NULL) nothing.
    /// </summary>
    private int LuaDeleteNpc(LuaArgs args)
    {
        double dID = EvNum(args, 1);
        if (Data.Player is not CharacterObject npc)
            return 0;
        QuestEventRegistration? handler = npc.RegisterEventHandler(1, unchecked((uint)(int)dID), 1);
        npc.SetLifeState(3);
        npc.UnregisterEventHandler(handler);
        return 0;
    }

    /// <summary>
    /// sub_932A20 "LuaSpawnObject" (code name, -, use the script data's place, x, y, z, -, range, -,
    /// -, -, region, -, tactics ID, nest ID, -, -; the dropped arguments are read): two places (the
    /// given position and region, or both the script data's place), the second moved by
    /// EventScript_RandomizeSpawnPos (range, at least the range away). With a reference object of the
    /// code name's ID or a nest of the ID, or when both places get a cell, ResolveMove (0, 1) runs on
    /// them. Nothing is spawned (as the original). 0 results.
    /// </summary>
    private int LuaSpawnObject(LuaArgs args)
    {
        string? codeName = EvStr(args, 1);
        EvNum(args, 2);
        byte byUseData = (byte)EvInt(args, 3);
        System.Numerics.Vector3 pos = new((float)EvNum(args, 4), (float)EvNum(args, 5), (float)EvNum(args, 6));
        EvNum(args, 7);
        float fRange = (float)EvNum(args, 8);
        EvInt(args, 9);
        EvNum(args, 10);
        EvNum(args, 11);
        ushort wRegionID = (ushort)EvInt(args, 12);
        EvNum(args, 13);
        EvInt(args, 14);
        int nNest = EvInt(args, 15);
        EvNum(args, 16);
        EvInt(args, 17);
        NavPlace placeTo;
        NavPlace placeFrom;
        if (byUseData == 0)
        {
            placeTo = new NavPlace((RegionId)wRegionID, pos);
            placeFrom = new NavPlace((RegionId)wRegionID, pos);
        }
        else
        {
            placeTo = Data.Place;
            placeFrom = Data.Place;
        }
        if (Game.RefData.FindRefObjByCodeName(codeName ?? string.Empty) is not { } refObj)
            return 0;
        Game.RandomOffset(ref placeTo.Position, fRange, ref placeTo.Region, fRange);
        bool bRow = Game.RefData.FindRefObj(refObj.ID) != null;
        bool bNest = Game.RefData.Nests.ContainsKey(unchecked((uint)nNest));
        NavWorld navigation = Game.Map.Navigation;
        navigation.ResolveCell(ref placeFrom);
        navigation.ResolveCell(ref placeTo);
        if (bRow || bNest || (navigation.ResolveCell(ref placeFrom) && navigation.ResolveCell(ref placeTo)))
            navigation.ResolveMove(0, 1, ref placeFrom, ref placeTo);
        return 0;
    }

    /// <summary>
    /// sub_932EF0 "LuaGiveEventPoint_EXP_Gold" (experience, SP experience, gold): slot 92 of the
    /// player (its own game ID), with SP experience above 0 the log 240 (Quest::CGameServer slot 34
    /// with the SP experience and the remaining skill points), slot 91 for the gold (1, 1, 1), then
    /// a backup (0x80) when anything was given.
    /// </summary>
    private int LuaGiveEventPoint_EXP_Gold(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        bool bGiven = false;
        int nExp = EvInt(args, 1);
        int nSPExp = EvInt(args, 2);
        int nGold = EvInt(args, 3);
        if (nExp != 0 || nSPExp != 0)
        {
            pc.OffsetExpPoint(Game, pc.GameID, nExp, nSPExp, false);
            bGiven = true;
            if (nSPExp > 0)
                _manager.Server.LogChar(pc, 240, unchecked((uint)nSPExp), unchecked((uint)pc.GetRemainSkillPoint()), null);
        }
        if (nGold != 0)
        {
            pc.QuestOffsetGold(Game, nGold, 1, 1, 1);
            Game.BackupPlayer(pc, 0x80);
        }
        else if (bGiven)
        {
            Game.BackupPlayer(pc, 0x80);
        }
        return 0;
    }

    /// <summary>
    /// sub_933010 "LuaEventInQuireSameItem" (kind, code name, mode, first slot; template Q053): slot
    /// 137 of the player with the DB flag. 1 result.
    /// </summary>
    private int LuaEventInQuireSameItem(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        int n1 = EvInt(args, 1);
        string? codeName = EvStr(args, 2);
        int n3 = EvInt(args, 3);
        double d4 = EvNum(args, 4);
        args.Push((double)pc.InquireSameItem(Game, n1, codeName, n3, (int)d4, true));
        return 1;
    }
}
