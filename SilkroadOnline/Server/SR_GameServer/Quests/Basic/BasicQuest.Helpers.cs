using System.Globalization;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Basic;

// CBasicQuest's helpers (BasicQuest.cpp: the inlined parts the slots share, and the mission set-up
// of slots 17 / 19).
public abstract partial class BasicQuest
{
    /// <summary>
    /// MissionBit (BasicQuest.cpp): the bit of a mission index; x86 SHL uses the low five bits of CL
    /// even for a byte destination, so indexes from 8 give 0.
    /// </summary>
    public static byte MissionBit(int nIndex) => unchecked((byte)(1u << (nIndex & 31)));

    /// <summary>
    /// The code name of the "other" object of an event (IGObj::GetCodeName): a game object's reference
    /// row, an inventory item's, or the code name itself when the event passes the string (events 21
    /// and 61). Null for anything else.
    /// </summary>
    public static string? CodeNameOf(object? obj) => obj switch
    {
        GameObject gameObject => gameObject.Ref?.CodeName128,
        InventoryItem item => item.Record.RefObj?.CodeName128,
        string text => text,
        _ => null,
    };

    /// <summary>
    /// CompareStringA(LOCALE_USER_DEFAULT, NORM_IGNORECASE | NORM_IGNOREKANATYPE) == CSTR_EQUAL, the
    /// comparison of FindNPCIndex and the events 15 (the current culture stands for the user locale).
    /// </summary>
    public static bool EqualsIgnoreCase(string? text1, string? text2) =>
        CultureInfo.CurrentCulture.CompareInfo.Compare(text1 ?? string.Empty, text2 ?? string.Empty,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType) == 0;

    /// <summary>Quest::CGameServer::CompareText (slot 12) as the slots test it: 0 (equal, case-sensitive) is true.</summary>
    internal static bool SameText(string? text1, string? text2) =>
        Engine.QuestServer.CompareText(text1 ?? string.Empty, text2 ?? string.Empty) == 0;

    /// <summary>IsQuestRunning (BasicQuest.cpp): the quest is in progress for the player (status 1, 7 or 8).</summary>
    protected static bool IsQuestRunning(PlayerCharacter pc, uint dwQuestID) =>
        PlayerQuestManager.IsActiveStatus(pc.Quests.GetQuestStatus(dwQuestID));

    /// <summary>The player's handler of a slot of the volatile quest data (sBasicQuestHandlers).</summary>
    protected static QuestEventRegistration? GetHandler(QuestEntry entry, int nSlot) =>
        entry.Volatile[nSlot] as QuestEventRegistration;

    /// <summary>
    /// The head of the slots that run a quest script function (CBasicQuest::PrepareScriptData, inlined
    /// in the original): the player, the object, the kind and as many NPC handlers as the script block
    /// asks for.
    /// </summary>
    protected QuestScriptBlock PrepareScriptData(Game game, GameObject? player, GameObject? obj, int nKind)
    {
        QuestScriptBlock block = game.Quests.Scripts.QuestData.Block;
        block.Player = player;
        block.Object = obj;
        block.Kind = nKind;
        CopyNpcHandlers(block, block.NpcHandlerCount);
        return block;
    }

    /// <summary>The quest's event 1 handlers copied into the script block (m_adwNPCHandler); at most the 8 of the block.</summary>
    protected void CopyNpcHandlers(QuestScriptBlock block, int nCount)
    {
        int nLimit = Math.Min(nCount, Math.Min(block.NpcHandlers.Length, NpcHandlers01.Length));
        for (int i = 0; i < nLimit; ++i)
            block.NpcHandlers[i] = NpcHandlers01[i];
    }

    /// <summary>CBasicQuest::RunScript: "%s()" of the script function in the quest scripts' state; a failure asserts.</summary>
    protected bool RunScript(Game game, int nFunc)
    {
        bool bResult = game.Quests.Scripts.QuestState.DoString($"{ScriptFunctions[nFunc]}()");
        if (!bResult)
            Diagnostics.AssertFail("CBasicQuest::RunScript: " + ScriptFunctions[nFunc]);
        return bResult;
    }

    /// <summary>
    /// CBasicQuest::RunScript: "%s(%d,%d,\"%s\")" of the script function (the quest ID, the kind and
    /// the object's character name); a failure asserts.
    /// </summary>
    protected bool RunScript(Game game, int nFunc, int nKind, GameObject? obj)
    {
        string name = obj is PlayerCharacter pc ? pc.Name : string.Empty;
        bool bResult = game.Quests.Scripts.QuestState.DoString(
            $"{ScriptFunctions[nFunc]}({(int)ID},{nKind},\"{name}\")");
        if (!bResult)
            Diagnostics.AssertFail("CBasicQuest::RunScript: " + ScriptFunctions[nFunc]);
        return bResult;
    }

    /// <summary>
    /// CBasicQuest::FindNPCIndex: the index of the NPC in the NPC list (CompareStringA, case
    /// insensitive); the count when it is none.
    /// </summary>
    protected int FindNPCIndex(GameObject? npc)
    {
        QuestNpcList? list = NpcList;
        if (list == null)
            return 0;
        string? code = npc?.Ref?.CodeName128;
        int i = 0;
        for (; i < list.Count; ++i)
        {
            if (EqualsIgnoreCase(code, list.Npcs[i]))
                break;
        }
        return i;
    }

    /// <summary>The event 1 handler of the NPC index (m_adwNPCHandler01[nNPC]; the index may be the count of a missing NPC).</summary>
    protected QuestEventRegistration? NpcHandlerAt(int nNPC) =>
        nNPC >= 0 && nNPC < NpcHandlers01.Length ? NpcHandlers01[nNPC] : null;

    /// <summary>
    /// ShowQuestMenu (BasicQuest.cpp): IGObj::ShowMenu of the quest (kind 4) with the text, the
    /// answers of <see cref="Answers"/> from <paramref name="nFirstAnswer"/> and the NPC handler.
    /// </summary>
    protected int ShowQuestMenu(PlayerCharacter pc, string? text, int nFirstAnswer, int nAnswerCount, QuestEventRegistration? handler) =>
        pc.ShowMenu(ID, 4, text ?? string.Empty, new ArraySegment<string>(Answers, nFirstAnswer, Answers.Length - nFirstAnswer),
            nAnswerCount, handler, null, 0);

    /// <summary>
    /// CBasicQuest::DeleteItemStacks: every stack of the code name in the inventory deleted
    /// (DelItem_EXT; <paramref name="dwMode"/> 1 only checks). False when a deletion's result is not 1.
    /// </summary>
    protected static bool DeleteItemStacks(Game game, PlayerCharacter pc, string? codeName, uint dwMode) =>
        DeleteItemStacks(game, pc, codeName, dwMode, pc.InquireSameItem(game, 0, codeName, 2, -1, true), bCheckFirst: true);

    /// <summary>CBasicQuest::DeleteItemStacks with the total the caller already asked for (the loop runs at least once).</summary>
    protected static bool DeleteItemStacks(Game game, PlayerCharacter pc, string? codeName, uint dwMode, int nTotal) =>
        DeleteItemStacks(game, pc, codeName, dwMode, nTotal, bCheckFirst: false);

    // The two loops of the original: the first one tests the total before the first deletion, the
    // second one after it.
    private static bool DeleteItemStacks(Game game, PlayerCharacter pc, string? codeName, uint dwMode, int nTotal, bool bCheckFirst)
    {
        if (bCheckFirst && nTotal <= 0)
            return true;
        do
        {
            int nCount = pc.InquireSameItem(game, 0, codeName, 1, -1, true);
            if (nCount == 0)
                break;
            int nSlot = pc.InquireSameItem(game, 0, codeName, 0, -1, true);
            InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, dwMode);
            if (wResult != 1)
                return false;
            nTotal -= nCount;
        }
        while (nTotal > 0);
        return true;
    }

    /// <summary>
    /// TakeItemStacks (sub_929540; CBasicQuest slot 100 and, folded, CNormalEvent slot 34):
    /// <paramref name="nCount"/> items of the code name taken stack by stack. True when the count is
    /// not above 0 or all are taken; false when the player has no more stacks (no assert) or a
    /// deletion's result is not 1 (asserted).
    /// </summary>
    public static bool TakeItemStacks(Game game, PlayerCharacter pc, string? codeName, int nCount)
    {
        while (nCount > 0)
        {
            int nStack = pc.InquireSameItem(game, 0, codeName, 1, -1, true);
            if (nStack == 0)
                return false;
            int nSlot = pc.InquireSameItem(game, 0, codeName, 0, -1, true);
            if (nCount < nStack)
            {
                InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nCount, out ushort wPart, 0, 0);
                if (wPart == 1)
                    return true;
                Diagnostics.AssertFail("TakeItemStacks: " + codeName);
                return false;
            }
            InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nStack, out ushort wResult, 0, 0);
            if (wResult != 1)
            {
                Diagnostics.AssertFail("TakeItemStacks: " + codeName);
                return false;
            }
            nCount -= nStack;
        }
        return true;
    }

    /// <summary>CapRewardGold (BasicQuest.cpp): the gold of a reward capped as the quests cap it (0 .. 10000000).</summary>
    public static int CapRewardGold(int nGold) => nGold < 0 ? 0 : Math.Min(nGold, 10000000);

    /// <summary>
    /// CBasicQuest::RegisterMissionHandlers: the player event handlers of the missions (the switch
    /// slots 58 and 61 share; slot 61 also marks the dialog missions in the quest data). The kinds 4,
    /// 9 and 10 register nothing; 5, 7 and unknown kinds assert.
    /// </summary>
    protected void RegisterMissionHandlers(PlayerCharacter pc, QuestEntry entry, bool bMarkMissions)
    {
        object?[] handlers = entry.Volatile;
        foreach (QuestMission mission in Missions)
        {
            switch (mission.Kind)
            {
                case QuestMissionKind.GatherFromMonster:
                {
                    QuestEventRegistration? r04 = pc.RegisterEventHandler(1, ID, 4);
                    QuestEventRegistration? r09 = pc.RegisterEventHandler(1, ID, 9);
                    QuestEventRegistration? r15 = pc.RegisterEventHandler(1, ID, 15);
                    QuestEventRegistration? r21 = pc.RegisterEventHandler(1, ID, 21);
                    QuestEventRegistration? r32 = pc.RegisterEventHandler(1, ID, 32);
                    QuestEventRegistration? r33 = pc.RegisterEventHandler(1, ID, 33);
                    QuestEventRegistration? r59 = pc.RegisterEventHandler(1, ID, 59);
                    if (r04 != null && r09 != null && r15 != null && r21 != null && r32 != null && r33 != null && r59 != null)
                    {
                        handlers[BasicQuestHandlerSlot.Event04] = r04;
                        handlers[BasicQuestHandlerSlot.Event09] = r09;
                        handlers[BasicQuestHandlerSlot.Event15] = r15;
                        handlers[BasicQuestHandlerSlot.Event21] = r21;
                        handlers[BasicQuestHandlerSlot.Event32] = r32;
                        handlers[BasicQuestHandlerSlot.Event33] = r33;
                        handlers[BasicQuestHandlerSlot.Event59] = r59;
                    }
                    break;
                }
                case QuestMissionKind.KillMonster:
                    if (pc.RegisterEventHandler(1, ID, 4) is { } r4)
                        handlers[BasicQuestHandlerSlot.Event04] = r4;
                    break;
                case QuestMissionKind.DeliverItem:
                    if (pc.RegisterEventHandler(1, ID, 21) is { } r21b)
                        handlers[BasicQuestHandlerSlot.Event21] = r21b;
                    break;
                case QuestMissionKind.GatherFromNpc:
                case QuestMissionKind.DifferentQuestClear:
                case QuestMissionKind.ChangeItem:
                    break;
                case QuestMissionKind.Dialog:
                    if (bMarkMissions)
                    {
                        BasicQuestData data = new(entry.Data);
                        data.MissionMask |= MissionBit(mission.Index);
                    }
                    break;
                case QuestMissionKind.CatchMonster:
                {
                    QuestEventRegistration? r25 = pc.RegisterEventHandler(1, ID, 25);
                    QuestEventRegistration? r29 = pc.RegisterEventHandler(1, ID, 29);
                    QuestEventRegistration? r30 = pc.RegisterEventHandler(1, ID, 30);
                    if (r25 != null && r29 != null && r30 != null)
                    {
                        handlers[BasicQuestHandlerSlot.Event25] = r25;
                        handlers[BasicQuestHandlerSlot.Event29] = r29;
                        handlers[BasicQuestHandlerSlot.Event30] = r30;
                    }
                    break;
                }
                case QuestMissionKind.TimeCheck:
                    handlers[BasicQuestHandlerSlot.Event14] = pc.RegisterEventHandler(1, ID, 14);
                    break;
                case QuestMissionKind.KillPlayer:
                    if (pc.RegisterEventHandler(1, ID, 53) is { } r53)
                        handlers[BasicQuestHandlerSlot.Event53] = r53;
                    break;
                case QuestMissionKind.Talisman:
                    handlers[BasicQuestHandlerSlot.Event61] = pc.RegisterEventHandler(1, ID, 61);
                    break;
                default:
                    Diagnostics.AssertFail($"CBasicQuest::RegisterMissionHandlers: mission kind {mission.Kind}");
                    break;
            }
        }
    }

    /// <summary>
    /// UnregisterMissionHandler (BasicQuest.cpp, slots 62 / 63): the player event handlers of a
    /// mission kind unregistered; the kinds 4, 6, 9 and 10 have none, 5, 7 and unknown kinds assert.
    /// </summary>
    protected static void UnregisterMissionHandler(PlayerCharacter pc, int nKind, QuestEntry entry)
    {
        switch (nKind)
        {
            case QuestMissionKind.GatherFromMonster:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event04));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event09));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event15));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event21));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event32));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event33));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event59));
                break;
            case QuestMissionKind.KillMonster:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event04));
                break;
            case QuestMissionKind.DeliverItem:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event21));
                break;
            case QuestMissionKind.GatherFromNpc:
            case QuestMissionKind.Dialog:
            case QuestMissionKind.DifferentQuestClear:
            case QuestMissionKind.ChangeItem:
                break;
            case QuestMissionKind.CatchMonster:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event25));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event29));
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event30));
                break;
            case QuestMissionKind.TimeCheck:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event14));
                break;
            case QuestMissionKind.KillPlayer:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event53));
                break;
            case QuestMissionKind.Talisman:
                pc.UnregisterEventHandler(GetHandler(entry, BasicQuestHandlerSlot.Event61));
                break;
            default:
                Diagnostics.AssertFail($"CBasicQuest::UnregisterMissionHandler: mission kind {nKind}");
                break;
        }
    }

    /// <summary>
    /// The condition, NPC list and catch blocks slots 17 / 19 make (new ones in the original; the
    /// NPC list's flags and count and the catch block's values 0).
    /// </summary>
    private void CreateSetupBlocks()
    {
        Condition = new QuestCondition();
        NpcList = new QuestNpcList();
        CatchMonster = new QuestCatchMonster();
    }

    /// <summary>
    /// CBasicQuest::SetupMissionHandlers (inlined in slots 17 and 19; <paramref name="bInit"/>: slot
    /// 17's variant, which knows no talisman missions and reports a sellable deliver item
    /// differently). Every code name must be a reference object; the monsters are registered (slot
    /// 78), the items too (slot 89), and the shared handler of the kind is added. False (logged /
    /// asserted) on the first failure.
    /// </summary>
    /// <remarks>
    /// Slot 17 reads the flags of a deliver item's reference row without a null check; the port
    /// skips the test for a missing row (IsRefObjCodeName passed just before, so it is there).
    /// </remarks>
    protected bool SetupMissionHandlers(Game game, bool bInit)
    {
        Engine.QuestServer server = game.Quests.Server;
        for (int nMission = 0; nMission < Missions.Count; ++nMission)
        {
            QuestMission mission = Missions[nMission];
            switch (mission.Kind)
            {
                case QuestMissionKind.GatherFromMonster when mission is QuestMission1 m1:
                    for (int i = 0; i < m1.MonsterCount; ++i)
                    {
                        if (!CheckMonsterCodeName(game, m1.Monsters[i]) || !CheckRegisterAtMob(game, nMission, i))
                            return false;
                    }
                    if (!CheckItemCodeName(game, m1.ItemCodeName) || !CheckRegisterAtItem(game, m1.ItemCodeName))
                        return false;
                    MissionHandlerList.Add(MissionHandlers.GatherItemFromMonster);
                    break;
                case QuestMissionKind.KillMonster when mission is QuestMission2 m2:
                    for (int i = 0; i < m2.MonsterCount; ++i)
                    {
                        if (!CheckMonsterCodeName(game, m2.Monsters[i]) || !CheckRegisterAtMob(game, nMission, i))
                            return false;
                    }
                    MissionHandlerList.Add(MissionHandlers.KillMonster);
                    break;
                case QuestMissionKind.DeliverItem when mission is QuestMission3 m3:
                    for (int i = 0; i < m3.DeliverCount; ++i)
                    {
                        string? item = m3.DeliverItems[i];
                        if (!CheckItemCodeName(game, item))
                            return false;
                        if (game.RefData.FindRefObjByCodeName(item!) is { } refRow && (refRow.Flags & RefObjFlags.CanSell) != 0)
                        {
                            if (bInit)
                            {
                                server.Log(0x1000000, $"codename[ ITEM] in Deliver Quest : {CodeName}[{(int)ID}] -> {item} can Sell");
                            }
                            else
                            {
                                Diagnostics.AssertFail("CBasicQuest::SetupMissionHandlers: deliver item can sell " + item);
                                server.Log(0x2000001, $"[{CodeName}] Cannot sell DeliverItem[{item}]");
                            }
                        }
                        if (!CheckRegisterAtItem(game, item))
                            return false;
                    }
                    for (int i = 0; i < m3.Deliver2Count; ++i)
                    {
                        string? item = m3.Deliver2Items[i];
                        if (!CheckItemCodeName(game, item))
                            return false;
                        if (game.RefData.FindRefObjByCodeName(item!) is { } refRow2 && (refRow2.Flags & RefObjFlags.CanSell) != 0)
                        {
                            Diagnostics.AssertFail("CBasicQuest::SetupMissionHandlers: second item can sell " + item);
                            if (!bInit)
                                server.Log(0x2000001, $"[{CodeName}] Cannot sell DeliverItem[{item}]");
                        }
                        if (!CheckRegisterAtItem(game, item))
                            return false;
                    }
                    MissionHandlerList.Add(MissionHandlers.DeliverItem);
                    break;
                case QuestMissionKind.GatherFromNpc when mission is QuestMission4 m4:
                    for (int i = 0; i < (int)m4.Dw19[0]; ++i)
                    {
                        if (!CheckItemCodeName(game, m4.Items[i]) || !CheckRegisterAtItem(game, m4.Items[i]))
                            return false;
                    }
                    MissionHandlerList.Add(MissionHandlers.GatherItemFromNpc);
                    break;
                case QuestMissionKind.Dialog:
                    MissionHandlerList.Add(MissionHandlers.Dialog);
                    break;
                case QuestMissionKind.CatchMonster when mission is QuestMission8 m8:
                    for (int i = 0; i < (int)m8.Dw19[0]; ++i)
                    {
                        if (!CheckItemCodeName(game, m8.Items[i]) || !CheckRegisterAtItem(game, m8.Items[i]))
                            return false;
                    }
                    if (m8.By79 == 1 && !CheckItemCodeName(game, m8.CatchItemCodeName))
                        return false;
                    MissionHandlerList.Add(MissionHandlers.CatchMonster);
                    break;
                case QuestMissionKind.DifferentQuestClear:
                    MissionHandlerList.Add(MissionHandlers.DifferentQuestClear);
                    break;
                case QuestMissionKind.ChangeItem when mission is QuestMission10 m10:
                    if (!CheckItemCodeName(game, m10.ItemCodeName) || !CheckRegisterAtItem(game, m10.ItemCodeName) ||
                        !CheckItemCodeName(game, m10.Item2CodeName) || !CheckRegisterAtItem(game, m10.Item2CodeName))
                        return false;
                    MissionHandlerList.Add(MissionHandlers.ChangeItem);
                    break;
                case QuestMissionKind.TimeCheck:
                    MissionHandlerList.Add(MissionHandlers.TimeCheck);
                    break;
                case QuestMissionKind.KillPlayer when mission is QuestMission12 m12:
                    if (m12.KillsNeeded == 0)
                    {
                        server.Log(0x2000000, $"false KillPlayer count in Quest : {CodeName}[{(int)ID}] -> {m12.KillsNeeded}");
                        return false;
                    }
                    AddToKillPlayerSet(game);
                    MissionHandlerList.Add(MissionHandlers.KillPlayer);
                    break;
                case QuestMissionKind.Talisman when !bInit && mission is QuestMission13 m13:
                    if (game.RefData.FindCollectionBookTheme(m13.ThemeCodeName ?? string.Empty) == null)
                    {
                        server.Log(0x2000000, $"false Talisman Code in Quest : {CodeName}[{(int)ID}] -> {m13.ThemeCodeName}");
                        return false;
                    }
                    MissionHandlerList.Add(MissionHandlers.TalismanCollection);
                    break;
                default:
                    // slot 17 knows no talisman missions
                    Diagnostics.AssertFail($"CBasicQuest::SetupMissionHandlers: mission kind {mission.Kind}");
                    break;
            }
        }
        return true;
    }

    // "false codename[ MONSTER] in Quest" (asserted, logged) for a monster that is no reference object.
    private bool CheckMonsterCodeName(Game game, string? codeName)
    {
        if (codeName != null && game.Quests.Server.IsRefObjCodeName(codeName))
            return true;
        Diagnostics.AssertFail("CBasicQuest: false codename[ MONSTER] " + codeName);
        game.Quests.Server.Log(0x2000000, $"false codename[ MONSTER] in Quest : {CodeName}[{(int)ID}] -> {codeName}");
        return false;
    }

    // "false codename[ ITEM] in Quest" (asserted, logged) for an item that is no reference object.
    private bool CheckItemCodeName(Game game, string? codeName)
    {
        if (codeName != null && game.Quests.Server.IsRefObjCodeName(codeName))
            return true;
        Diagnostics.AssertFail("CBasicQuest: false codename[ ITEM] " + codeName);
        game.Quests.Server.Log(0x2000000, $"false codename[ ITEM] in Quest : {CodeName}[{(int)ID}] -> {codeName}");
        return false;
    }

    // Slot 78 for the mission's monster; a failure asserts.
    private bool CheckRegisterAtMob(Game game, int nMission, int nIndex)
    {
        if (RegisterAtMob(game, nMission, nIndex) != 0)
            return true;
        Diagnostics.AssertFail("CBasicQuest: RegisterAtMob");
        return false;
    }

    // Slot 89 for the item; a failure asserts.
    private bool CheckRegisterAtItem(Game game, string? codeName)
    {
        if (codeName != null && RegisterAtItem(game, codeName) != 0)
            return true;
        Diagnostics.AssertFail("CBasicQuest: RegisterAtItem " + codeName);
        return false;
    }

    /// <summary>
    /// CBasicQuest::FinishSetup (the tail of slots 17 / 19): every reward with a reputation adds the
    /// quest to the reputation quests (slot 81), the NPCs are set up (slot 72), a repeat count starts
    /// the quest timer (5000) and fills the repeats; the quest is ready. 1.
    /// </summary>
    protected int FinishSetup(Game game)
    {
        foreach (QuestReward reward in Rewards.Values)
        {
            if (reward.N30 > 0)
                AddToReputationSet(game);
        }
        SetupNPCs(game);
        if (Condition is { RepeatMax: > 0 } condition)
        {
            game.Quests.Server.AddTimer(ID, 5000);
            condition.RepeatLeft = condition.RepeatMax;
        }
        Ready = 1;
        return 1;
    }

    /// <summary>
    /// CBasicQuest::PayPerItem (inlined twice in PayQuest): the gold / exp / SP per item of a gather
    /// mission for <paramref name="nCount"/> items (the experience with the NPC's game ID), then the
    /// backup (128).
    /// </summary>
    protected static void PayPerItem(Game game, PlayerCharacter pc, GameObject? npc, QuestMission1 mission, int nCount)
    {
        if (mission.GoldPerItem > 0)
            pc.OffsetGold(game.Services.Log, CapRewardGold(unchecked(nCount * mission.GoldPerItem)), 1, 1, 1);
        if (mission.ExpPerItem > 0)
            pc.OffsetExpPoint(game, npc?.GameID ?? 0, unchecked(nCount * mission.ExpPerItem), 0, false);
        if (mission.SPExpPerItem > 0)
            pc.OffsetExpPoint(game, npc?.GameID ?? 0, 0, unchecked(nCount * mission.SPExpPerItem), false);
        game.BackupPlayer(pc, 128);
    }
}
