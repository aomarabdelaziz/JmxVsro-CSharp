using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Europe;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_GORIA_6 (QNO_CA_THIEF_2.cpp, C132; object g_QNO_CA_GORIA_6 0xD47030, dynamic initializer
/// sub_8C0E90, template Q001): CQNO_EU_EASTEU_14_1's timed item quest at NPC_CA_HUNTER after
/// QNO_CA_GORIA_5 (level 29, party level 40): five ITEM_QNO_CA_GORIA_6_01 fetched (catch mission,
/// kind 8), MOB_QT_01_HUNARCHER_CLON drops ITEM_QNO_CA_GORIA_6_02 (20 seconds to bring it). The
/// handlers of its RTTI namespace, OnSetupQuest (event 17) and OnAbortQuest (event 18), keep
/// CEVENTHandler's slot 1 (0x63CCA0; their vftables have no slot of their own): plain
/// <see cref="GameEventHandler"/>s here.
/// </summary>
public sealed class QNO_CA_GORIA_6() : BasicQuest("QNO_CA_GORIA_6")
{
    private const string Fetch = "ITEM_QNO_CA_GORIA_6_01";
    private const string Item = "ITEM_QNO_CA_GORIA_6_02";

    /// <summary>The once-a-day answer of page 20.</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_CA_GORIA_6_06"];

    /// <summary>The RTTI namespace QNO_CA_GORIA_6 (0xC82720 g_pQuestServer, set by the setup).</summary>
    private readonly QuestNamespace _ns = new("QNO_CA_GORIA_6");

    /// <summary>
    /// vf55 (0x8C0F00): the stores in the binary's order (CQNO_EU_EASTEU_14_1's setup): the handler
    /// server, OnSetupQuest (event 17) and OnAbortQuest (event 18) added before the global events,
    /// one catch mission (kind 8: five _01 at NPC_CA_HUNTER, 20 seconds, the catch item _02), the
    /// texts (the menu title "SN_NPC_EU_HUNTER_QS", sic, the binary's), the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_GORIA_6::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_GORIA_5");
        cond.Flags |= 1;
        cond.PartyLevel = 40;
        cond.MinLevel = 29;
        BlockOperation = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_CA_HUNTER";
        _ns.Server = game.Quests.Server;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new GameEventHandler(), HandlerLinks);
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(18, new GameEventHandler(), HandlerLinks);
        Npcs2.Add("NPC_CA_HUNTER");
        RewardChoices = 1;
        QuestMission8 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CA_HUNTER",
            Contents = "SN_CON_QNO_CA_GORIA_6",
            Dw6D = 20,
            By79 = 1,
            CatchItemCodeName = Item,
        };
        mission.Dw19[0] = 1;
        mission.Dw19[1] = 5;
        mission.Items[0] = Fetch;
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_EU_HUNTER_QS";
        TalkProgress = "SN_TALK_QNO_CA_GORIA_6_01";
        TalkAccept = "SN_TALK_QNO_CA_GORIA_6_02";
        TalkNoReward = "SN_TALK_QNO_CA_GORIA_6_03";
        TalkFail = "SN_TALK_QNO_CA_GORIA_6_09";
        TalkCannot = "SN_TALK_QNO_CA_GORIA_6_04";
        TalkReward = "SN_TALK_QNO_CA_GORIA_6_11";
        ChatComplete = "SN_TALK_QNO_CA_GORIA_6_12";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>vf32 (0x8C1220; event 14, group Q079): QuestScript::TimedItemTick (_15, _16, _17).</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.TimedItemTick(game, this, pc, Item, "SN_TALK_QNO_CA_GORIA_6_15",
                                            "SN_TALK_QNO_CA_GORIA_6_16", "SN_TALK_QNO_CA_GORIA_6_17")
            : 0;

    /// <summary>vf39 (0x8C1330; event 25, group Q041): QuestScript::HandInTimedItem (_14; the timer stops on a hand-in).</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.HandInTimedItem(game, this, pc, other as GameObject, Item, "SN_TALK_QNO_CA_GORIA_6_14")
            : 0;

    /// <summary>
    /// vf22 (0x8C1410; the NPC, event, the answer kind, the player). Kind 0: status 4 the progress
    /// page 1; running: with a reward and the made item the pay step 1 (saved), then the reward
    /// window (page 3) or the fail text "_10" (page 0); else holding the fetch item the "cannot"
    /// text, the same game day "_08" (page 0), otherwise page 20 with "_05" (the answer "_06"; the
    /// day in m_w0C, saved). Kind 1: the spots. Kind 2, status 4: page 1 accepts (answer 5; the
    /// mission items of kind 8 first, the day in m_w0C), page 2 closes. Otherwise: pages 0 / 2
    /// close and update the spots, page 3 pays when the made item is held, page 10 gives the fetch
    /// items again (2: page 0; else the day, saved, closed, the spots), page 20 shows "_07" (page
    /// 10); then the menu closed, COMMON_END after a pay and the spots.
    /// </summary>
    /// <remarks>
    /// The original uses the quest data read at the start without a test (the running path, pages 3
    /// and 10: NULL writes); 0 here without it. Not ready: 0.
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
                int nCount = QuestScriptUtil.InquireItem(game, pc, Item, 2, -1);
                if (HasReward(game, pc) != 0 && nCount > 0)
                {
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (CanPayQuest(game, pc) != 0)
                    {
                        int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                        menu.Page = 3;
                        return nResult;
                    }
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_GORIA_6_10", 0, 1, handler);
                }
                if (QuestScriptUtil.InquireItem(game, pc, Fetch, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                ushort wDay = unchecked((ushort)game.Quests.Server.GetGameDay());
                if (new BasicQuestData(entry.Data).W0C == wDay)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_GORIA_6_08", 0, 1, handler);
                }
                menu.Page = 20;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_GORIA_6_05", FetchAnswer, 1, handler);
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
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
                if (QuestScriptUtil.InquireItem(game, pc, Item, 2, -1) != 0)
                {
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (PayQuest(game, pc, obj, 1) != 0)
                        bPaid = true;
                    else
                        game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                }
                break;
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
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_GORIA_6_07", 0, 1, handler);
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf41 (0x8C19E0; event 29: the killed monster in the fourth argument; group Q077 with
    /// CQNO_EU_EASTEU_14_1): QuestScript::TryTimedItemDrop of MOB_QT_01_HUNARCHER_CLON (20 seconds;
    /// _13, _18, _20, no hit text).
    /// </summary>
    public override int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.TryTimedItemDrop(game, this, pc, nKind, other as GameObject, "MOB_QT_01_HUNARCHER_CLON", Item, 20,
                                               "SN_TALK_QNO_CA_GORIA_6_13", "SN_TALK_QNO_CA_GORIA_6_18",
                                               "SN_TALK_QNO_CA_GORIA_6_20", null)
            : 0;

    /// <summary>sub_8AEC40 (slot 23, folded; QNO_EU_EASTEU_12.cpp): CQNO_EU_EASTEU_5::SaveGameDayEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        SharedEAST.SaveGameDayEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>sub_8BA940 (slot 42, folded; QNO_EU_IVY_1.cpp): QuestScript::ResendCatchTime.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResendCatchTime(game, this, pc) : 0;
}
