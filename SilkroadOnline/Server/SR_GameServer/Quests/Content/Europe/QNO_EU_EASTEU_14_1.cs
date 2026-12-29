using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_14_1 (QNO_EU_EASTEU_14_1.cpp, C127; object g_QNO_EU_EASTEU_14_1 0xD40DC0, dynamic
/// initializer sub_8AF770, template Q001): after QNO_EU_EASTEU_14 (level 6, party level 17) at
/// NPC_EU_WITCH; a catch-style mission (kind 8) without a COS: killing MOB_EU_LION_CLON (event 29)
/// with a free slot and no timer running gives a chance of ITEM_QNO_EU_EASTEU_14_1_02 and 20
/// seconds to bring it (m_w0A 10; event 14 removes it at 0, event 25 hands it in). The fetch item
/// ITEM_QNO_EU_EASTEU_14_02 once a game day (m_w0C). The handlers OnSetupQuest (17) and
/// OnAbortQuest (18) are registered by the setup.
/// </summary>
public sealed class QNO_EU_EASTEU_14_1() : BasicQuest("QNO_EU_EASTEU_14_1")
{
    /// <summary>The fetch item.</summary>
    private const string Fetch = "ITEM_QNO_EU_EASTEU_14_02";

    /// <summary>The made item.</summary>
    private const string Item = "ITEM_QNO_EU_EASTEU_14_1_02";

    /// <summary>EASTEU14_SECONDS: the seconds to bring the item (m_byRemainTime).</summary>
    private const byte Seconds = 20;

    /// <summary>The answer of the fetch page (20).</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_EU_EASTEU_14_1_12"];

    /// <summary>
    /// The RTTI namespace QNO_EU_EASTEU_14_1 (0xC82700 g_pQuestServer, 0xC82704 g_dwQuestID) and its
    /// OnPreUseItem (vftable 0xb32ff4, slot 1 0x8AF3C0: QUEST_ON_PRE_USE_ITEM).
    /// </summary>
    private sealed class HandlerNs() : QuestNamespace("QNO_EU_EASTEU_14_1")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnPreUseItem(Game game) =>
            new OnPreUseItemHandler(game, this, Fetch, "SN_TALK_QNO_EU_EASTEU_14_1_10", Item,
                                    "SN_TALK_QNO_EU_EASTEU_14_1_18");
    }

    private readonly HandlerNs _ns = new();

    /// <summary>
    /// vf55 (0x8AF7E0): the stores in the binary's order: the handler server, OnSetupQuest (0x8AF4E0,
    /// event 17) and OnAbortQuest (0x8AF6C0, event 18; ITEM_QNO_EU_EASTEU_14_02, _14_1_02) added
    /// before the global events, the catch mission (kind 8), the texts and the reward (slot 95 with
    /// 0): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_14_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_EASTEU_14");
        cond.Flags |= 1;
        cond.PartyLevel = 17;
        cond.MinLevel = 6;
        BlockOperation = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        _ns.Server = game.Quests.Server;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupPreUseItemHandler(game, _ns), HandlerLinks);
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(18, new OnAbortPreUseItemHandler(game, _ns, Fetch, Item), HandlerLinks);
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission8 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_EASTEU_14_1",
            Dw6D = 20,
            By79 = 1,
            CatchItemCodeName = Item,
        };
        mission.Dw19[0] = 1;
        mission.Dw19[1] = 5;
        mission.Items[0] = Fetch;
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_14_1_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_14_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_14_1_03";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_14_1_06";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_14_1_04";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_14_1_07";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_14_1_08";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf32 (0x8AFB00, event 14): the seconds counted down; at 0 the made item removed
    /// (QuestScript_RemoveItems), the status 1 (1, 1), "_15", m_w0A 5 and slot 69; at 10 / 5 "_16" /
    /// "_17"; every 10 seconds the time resent; the save's result. 0 without data or time left.
    /// </summary>
    /// <remarks>The binary returns the save's low byte (a char): 1 / 0 here.</remarks>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.RemainTime == 0)
            return 0;
        byte byLeft = --data.RemainTime;
        if (byLeft == 0)
        {
            QuestTemplates.RemoveItems(game, pc, Item);
            pc.UpdateQuestStatus(game, ID, 1, true, true);
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_14_1_15");
            data.W0A = 5;
            CheckComplete(game, pc, 0, 0, null, 0);
        }
        else if (byLeft == 10)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_14_1_16");
        }
        else if (byLeft == 5)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_14_1_17");
        }
        byte byTime = data.RemainTime;
        if (byTime % 10 == 0)
            pc.UpdateQuestTimeLimit(game, ID, (uint)(byTime / 60), (uint)(byTime % 60), 0);
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>vf39 (0x8AFC00, event 25, group Q041): QuestScript::HandInTimedItem ("_11").</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.HandInTimedItem(game, this, pc, other as GameObject, Item, "SN_TALK_QNO_EU_EASTEU_14_1_11")
            : 0;

    /// <summary>
    /// vf22 (0x8AFCE0; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page (1); running: with a reward and the made item pay step 1, saved,
    /// then (the item asked again) m_pszTalkCannot (page 0), m_pszTalkFail (page 0) or the reward
    /// window (page 3); holding the fetch item m_pszTalkCannot (page 0); fetched today "_14" (page
    /// 0); else the fetch page "_05" (answer "_12", page 20), the game day stamped and saved; status 2
    /// the reward window. Kind 1: the spots. Kind 2, status 4: page 1 the catch accept, page 2
    /// closes. Kind 2, another status: page 0 closes, page 2 closes and returns the spots at once, 3
    /// pays (the made item checked: "don`t have Catch Mob" without it), 10 fetches the item, 20
    /// shows "_13" (page 10); then the close.
    /// </summary>
    /// <remarks>The original writes the pay step and the fetch day through the data read at the start without a test (skipped without data here).</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                int nCount = QuestScriptUtil.InquireItem(game, pc, Item, 2, -1);
                if (HasReward(game, pc) != 0 && nCount > 0)
                {
                    if (entry != null)
                        new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (QuestScriptUtil.InquireItem(game, pc, Item, 2, -1) == 0)
                    {
                        int nShown = QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                        menu.Page = 0;
                        return nShown;
                    }
                    if (CanPayQuest(game, pc) == 0)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                    }
                    int nResult = HelpersEAST.RewardWindow(pc, this, handler);
                    menu.Page = 3;
                    return nResult;
                }
                if (QuestScriptUtil.InquireItem(game, pc, Fetch, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                ushort wDay = HelpersEAST.GameDay(game);
                if (entry != null && new BasicQuestData(entry.Data).W0C == wDay)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_14_1_14", 0, 1, handler);
                }
                menu.Page = 20;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_EASTEU_14_1_05", FetchAnswer, 1, handler);
                if (entry != null)
                    new BasicQuestData(entry.Data).W0C = wDay;
                return pc.SaveQuestNow(game, ID) ? 1 : 0;
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return HelpersEAST.RewardWindow(pc, this, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)(menu.Page - 2));
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            return HelpersEAST.CatchAcceptPage(game, this, pc, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 2:
                // The binary goes to the status 4 page 2 code: one TerminateMenu, then slot 70.
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 3:
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    HelpersEAST.LogNoQuestData(game, this, pc);
                    break;
                }
                if (QuestScriptUtil.InquireItem(game, pc, Item, 2, -1) == 0)
                    return HelpersEAST.LogNoCatchMob(game, this, pc);   // the menu stays
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                    bPaid = true;
                else
                    HelpersEAST.LogPayFailed(game, this, pc);
                break;
            case 10:
                HelpersEAST.FetchPage(game, this, pc, obj, handler);
                break;
            case 20:
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_14_1_13", 0, 1, handler);
        }
        return HelpersEAST.CloseTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>Slot 23 (sub_8AEC40, QNO_EU_EASTEU_12.cpp by address): <see cref="SharedEAST.SaveGameDayEvent05"/>.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        SharedEAST.SaveGameDayEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>
    /// vf41 (0x8B03D0, event 29: the killed monster; group Q077): QuestScript::TryTimedItemDrop
    /// (MOB_EU_LION_CLON, the made item, 20 seconds; "_10" no slot, "_18" running, "_20" missed).
    /// </summary>
    public override int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.TryTimedItemDrop(game, this, pc, nKind, other as GameObject, "MOB_EU_LION_CLON", Item, Seconds,
                                               "SN_TALK_QNO_EU_EASTEU_14_1_10", "SN_TALK_QNO_EU_EASTEU_14_1_18",
                                               "SN_TALK_QNO_EU_EASTEU_14_1_20", null)
            : 0;

    /// <summary>Slot 42 (sub_8BA940, QNO_EU_IVY_1.cpp by address): QuestScript::ResendCatchTime.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResendCatchTime(game, this, pc) : 0;

    /// <summary>
    /// vf01 (0x8B05B0, group Q078; the player, the item): the fetch item used with quest data:
    /// without a free slot "_10"; holding the made item "_18". Always false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (Engine.QuestServer.CompareText(Fetch, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) == null)
            return false;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_14_1_10");
            return false;
        }
        if (QuestScriptUtil.InquireItem(game, pc, Item, 2, -1) != 0)
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_14_1_18");
        return false;
    }
}
