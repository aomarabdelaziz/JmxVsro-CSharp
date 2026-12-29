using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_GENERAL_1 (QNO_EU_GENERAL_1.cpp, C132; object g_QNO_EU_GENERAL_1 0xD43EF8, dynamic
/// initializer sub_8B7920, template Q001): CQNO_EU_EASTEU_14_1's timed item quest at
/// NPC_EU_GENERAL (level 13, party level 23): five ITEM_QNO_EU_GENERAL_1_01 (catch mission, kind 8)
/// fetched, MOB_AM_ROGUE drops ITEM_QNO_EU_GENERAL_1_02 (20 seconds to bring it). The pay removes
/// _01 and _02. The handlers of its RTTI namespace (C137): OnSetupQuest (event 17), OnAbortQuest
/// (event 18), OnPreUseItem (event 12 of the player).
/// </summary>
public sealed class QNO_EU_GENERAL_1() : BasicQuest("QNO_EU_GENERAL_1")
{
    private const string General1Fetch = "ITEM_QNO_EU_GENERAL_1_01";
    private const string General1Item = "ITEM_QNO_EU_GENERAL_1_02";

    /// <summary>The once-a-day answer of page 10.</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_EU_GENERAL_1_06"];

    /// <summary>
    /// The RTTI namespace QNO_EU_GENERAL_1 (0xC8270C g_pQuestServer, 0xC82710 g_dwQuestID) and its
    /// OnPreUseItem (vftable 0xb33f2c, slot 1 0x8B7570: QUEST_ON_PRE_USE_ITEM).
    /// </summary>
    private sealed class HandlerNs() : QuestNamespace("QNO_EU_GENERAL_1")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnPreUseItem(Game game) =>
            new OnPreUseItemHandler(game, this, General1Fetch, "SN_TALK_QNO_EU_GENERAL_1_12", General1Item,
                                    "SN_TALK_QNO_EU_GENERAL_1_17");
    }

    private readonly HandlerNs _ns = new();

    /// <summary>
    /// vf55 (0x8B7990): the stores in the binary's order (CQNO_EU_EASTEU_14_1's set-up without the
    /// previous quest): the handler server, OnSetupQuest (0x8B7690, event 17) and OnAbortQuest
    /// (0x8B7870, event 18) added before the global events, one catch mission (kind 8: five _01 at
    /// NPC_EU_GENERAL, 20 seconds, the catch item _02), the texts, the reward (slot 95 with 0): 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_GENERAL_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        BlockOperation = 0;
        cond.PartyLevel = 23;
        cond.MinLevel = 13;
        cond.Flags |= 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_EU_GENERAL";
        _ns.Server = game.Quests.Server;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupPreUseItemHandler(game, _ns), HandlerLinks);
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(18, new OnAbortPreUseItemHandler(game, _ns, General1Fetch, General1Item),
                                                         HandlerLinks);
        Npcs2.Add("NPC_EU_GENERAL");
        RewardChoices = 1;
        QuestMission8 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_GENERAL",
            Contents = "SN_CON_QNO_EU_GENERAL_1",
            Dw6D = 20,
            By79 = 1,
            CatchItemCodeName = General1Item,
        };
        mission.Dw19[0] = 1;
        mission.Dw19[1] = 5;
        mission.Items[0] = General1Fetch;
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_GENERAL_1_01";
        TalkAccept = "SN_TALK_QNO_EU_GENERAL_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_GENERAL_1_03";
        TalkFail = "SN_TALK_QNO_EU_GENERAL_1_09";
        TalkCannot = "SN_TALK_QNO_EU_GENERAL_1_04";
        TalkReward = "SN_TALK_QNO_EU_GENERAL_1_10";
        ChatComplete = "SN_TALK_QNO_EU_GENERAL_1_11";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>vf32 (0x8B7C40; event 14, group Q079): QuestScript::TimedItemTick (_14, _15, _16).</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.TimedItemTick(game, this, pc, General1Item, "SN_TALK_QNO_EU_GENERAL_1_14",
                                            "SN_TALK_QNO_EU_GENERAL_1_15", "SN_TALK_QNO_EU_GENERAL_1_16")
            : 0;

    /// <summary>vf39 (0x8B7D50; event 25): QuestScript::HandInTimedItem (_13).</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.HandInTimedItem(game, this, pc, other as GameObject, General1Item, "SN_TALK_QNO_EU_GENERAL_1_13")
            : 0;

    /// <summary>
    /// vf41 (0x8B8520; event 29: the killed monster in the fourth argument): QuestScript::
    /// TryTimedItemDrop of MOB_AM_ROGUE (20 seconds) without the running test and the hit text.
    /// </summary>
    public override int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.TryTimedItemDrop(game, this, pc, nKind, other as GameObject, "MOB_AM_ROGUE", General1Item, 20,
                                               "SN_TALK_QNO_EU_GENERAL_1_12", null, "SN_TALK_QNO_EU_GENERAL_1_19", null)
            : 0;

    /// <summary>sub_8AEC40 (slot 23, folded; QNO_EU_EASTEU_12.cpp): CQNO_EU_EASTEU_5::SaveGameDayEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        SharedEAST.SaveGameDayEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>sub_8BA940 (slot 42, folded; QNO_EU_IVY_1.cpp): QuestScript::ResendCatchTime.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResendCatchTime(game, this, pc) : 0;

    /// <summary>
    /// vf22 (0x8B7E30; the NPC, the event, the answer kind, the player): CQNO_EU_EASTEU_14_1::
    /// OnEvent01 with the general's texts; the give-again page is 10 at once (the page 20 text
    /// "_13" is not reached from the talk), the page 3 pay removes _01 and _02. The pay path's
    /// order (the item test after the save) is the binary's.
    /// </summary>
    /// <remarks>
    /// The status 1 / 7 / 8 path and page 10 use the quest data read at the start without a test in
    /// the original (a NULL write); 0 here without it.
    /// </remarks>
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
                if (entry == null)
                    return 0;
                int nCount = QuestScriptUtil.InquireItem(game, pc, General1Item, 2, -1);
                if (HasReward(game, pc) != 0 && nCount > 0)
                {
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (QuestScriptUtil.InquireItem(game, pc, General1Item, 2, -1) == 0)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                    }
                    if (CanPayQuest(game, pc) == 0)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                    }
                    int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nResult;
                }
                if (QuestScriptUtil.InquireItem(game, pc, General1Fetch, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                ushort wDay = unchecked((ushort)game.Quests.Server.GetGameDay());
                if (new BasicQuestData(entry.Data).W0C == wDay)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_GENERAL_1_08", 0, 1, handler);
                }
                menu.Page = 10;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_GENERAL_1_05", FetchAnswer, 1, handler);
                new BasicQuestData(entry.Data).W0C = wDay;
                return pc.SaveQuestNow(game, ID) ? 1 : 0;
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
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
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            byte byKinds = GetMissionKinds(pc);
            if ((byKinds & 8) != 0 && GiveMissionItems(game, pc, handler, byKinds) == 2)
                return 2;
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            if (pc.GetQuestData(ID) is not { } newEntry)
                return 0;
            new BasicQuestData(newEntry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
            return pc.SaveQuestNow(game, ID) ? 1 : 0;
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
            {
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                    break;
                }
                if (QuestScriptUtil.InquireItem(game, pc, General1Item, 2, -1) == 0)
                {
                    // The menu stays.
                    return game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have Catch Mob : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                {
                    QuestTemplates.RemoveItems(game, pc, General1Fetch);
                    QuestTemplates.RemoveItems(game, pc, General1Item);
                    bPaid = true;
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                }
                break;
            }
            case 10:
                if (GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
            case 20:
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_GENERAL_1_13", 0, 1, handler);
        }
        return HelpersEUR.EndTalk(game, this, pc, obj, bPaid);
    }
}
