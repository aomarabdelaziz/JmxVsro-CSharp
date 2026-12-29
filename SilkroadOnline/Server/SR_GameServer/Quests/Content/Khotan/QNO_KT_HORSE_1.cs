using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Khotan;

/// <summary>
/// CQNO_KT_HORSE_1 (QNO_KT_SMITH_3.h/.cpp, C127; the global g_QNO_KT_HORSE_1 0xD3A5D8, dynamic
/// initializer sub_8A6450, template Q001): level 69 (party level 79) at the three horse NPCs
/// NPC_KT_HORSE / NPC_WC_HORSE / NPC_CH_HORSE. Three gather missions (kind 1) of
/// MOB_TK_BONEGENERAL_CLON / MOB_TK_BONEGENERAL, one per NPC: 250 x _01 (50 %) paid at the KT horse;
/// 150 x _02 / _03 (4 %, GoldPerItem 200 / 400, TakeAll 0) paid at the WC / CH horse. The KT horse
/// gives the quest; the other two only pay.
/// </summary>
public sealed class QNO_KT_HORSE_1() : BasicQuest("QNO_KT_HORSE_1")
{
    // sHorse1Gather s_aHorse1Gather[3]: NPC, item, count, drop ratio (both monsters), gold per item (0: not set).
    private static readonly (string Npc, string Item, int ItemNeed, float DropRatio, int GoldPerItem)[] s_gather =
    [
        ("NPC_KT_HORSE", "ITEM_QNO_KT_HORSE_1_01", 250, 50.0f, 0),
        ("NPC_WC_HORSE", "ITEM_QNO_KT_HORSE_1_02", 150, 4.0f, 200),
        ("NPC_CH_HORSE", "ITEM_QNO_KT_HORSE_1_03", 150, 4.0f, 400),
    ];

    /// <summary>
    /// vf55 (0x8A64C0): the stores in the binary's order: the three NPCs, OneKillPerEvent 2, three
    /// gather missions, the NPC menu titles and the talk texts; the reward (slot 95 with 1): 1 when it
    /// loaded.
    /// </summary>
    /// <remarks>
    /// Without the set-up blocks (made by slot 17) the set-up asserts and fails (0). The original's
    /// assert for an index above 2 cannot fire (three missions) and is left out.
    /// </remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_KT_HORSE_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 3;
        cond.Flags |= 1;
        cond.PartyLevel = 79;
        cond.MinLevel = 69;
        npcList.Flags |= 1;
        npcList.Count = 3;
        npcList.Npcs[0] = "NPC_KT_HORSE";
        npcList.Npcs[1] = "NPC_WC_HORSE";
        npcList.Npcs[2] = "NPC_CH_HORSE";
        Npcs2.Add("NPC_KT_HORSE");
        OneKillPerEvent = 2;
        RewardChoices = 3;
        for (int i = 0; i < (int)RewardChoices; ++i)
        {
            var g = s_gather[i];
            QuestMission1 gather = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = (byte)i,
                Contents = "SN_CON_QNO_KT_HORSE_1",
                MonsterCount = 2,
                NpcCodeName = g.Npc,
                ItemNeed = g.ItemNeed,
            };
            gather.Monsters[0] = "MOB_TK_BONEGENERAL_CLON";
            gather.Monsters[1] = "MOB_TK_BONEGENERAL";
            if (i != 0)
            {
                gather.TakeAll = 0;
                gather.GoldPerItem = g.GoldPerItem;
            }
            gather.ItemCodeName = g.Item;
            gather.DropRatios[0] = g.DropRatio;
            gather.DropRatios[1] = g.DropRatio;
            Missions.Add(gather);
        }
        TalkMenuTitles[0] = "SN_NPC_KT_HORSE_QS";
        TalkMenuTitle = "SN_NPC_KT_HORSE_QS";
        TalkMenuTitles[1] = "SN_NPC_WC_HORSE_QS";
        TalkMenuTitles[2] = "SN_NPC_CH_HORSE_QS";
        TalkProgress = "SN_TALK_QNO_KT_HORSE_1_01";
        TalkAccept = "SN_TALK_QNO_KT_HORSE_1_02";
        TalkNoReward = "SN_TALK_QNO_KT_HORSE_1_03";
        TalkCannot = "SN_TALK_QNO_KT_HORSE_1_04";
        TalkReward = "SN_TALK_QNO_KT_HORSE_1_05";
        ChatComplete = "SN_TALK_QNO_KT_HORSE_1_06";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf31 (0x8A67E0, event 11: the NPC, the player in the fourth argument). For each gather mission
    /// paid at this NPC: at the WC / CH horse the item counts (InquireSameItem 0, -1: a slot other
    /// than 0xFF); at the KT horse, when it can interact (IsInteractionAble 1), status 4 gives CanStart
    /// (with 1), a running quest 1. The last mission decides; then the talk menu item of the quest
    /// name. The call's result (the binary returns void).
    /// </summary>
    /// <remarks>Without the NPC, the player or the NPC list 0.</remarks>
    public override int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || obj == null || other is not PlayerCharacter pc || NpcList is not { } list)
            return 0;
        string code = CodeNameOf(obj) ?? string.Empty;
        int bEnable = 0;
        foreach (QuestMission head in Missions)
        {
            if (head.Kind != QuestMissionKind.GatherFromMonster || head is not QuestMission1 mission)
                continue;
            if (QuestServer.CompareText(code, mission.NpcCodeName ?? string.Empty) != 0)
                continue;
            if (QuestServer.CompareText(code, list.Npcs[0] ?? string.Empty) != 0)
            {
                bEnable = unchecked((byte)pc.InquireSameItem(game, 0, mission.ItemCodeName, 0, -1, true)) != 0xFF ? 1 : 0;
                continue;
            }
            if (!pc.Quests.IsInteractionAble(list.Npcs[0] ?? string.Empty))
                continue;
            if (pc.GetQuestStatus(ID) == 4)
                bEnable = CanStart(game, pc, obj, 1);
            else if (QuestScriptUtil.IsInProgress(pc, ID))
                bEnable = 1;
        }
        return pc.EnableTalkMenuItem(game.Quests.Server.GetQuestName(ID), bEnable != 0) ? 1 : 0;
    }

    /// <summary>
    /// vf70 (0x8A6A40). Status 4 with an NPC: at the KT horse (CanStart, a level grade other than 4)
    /// the first NPC's spot (kind 1, 4 below PartyLevel); at the WC / CH horse the NPC's spot (kind 3)
    /// while the player holds _02 / _03; another NPC unregisters the spots. Then every NPC other than
    /// the first unregisters the spots again (the KT spot too, as the binary). Running: the NPC's spot
    /// (3 with a reward, else 2). Status 6 (dropped): status 4 saved, then as the base slot the first
    /// NPC's spot or none. The last call's result (the status for another one; 0 not ready).
    /// </summary>
    /// <remarks>
    /// The original does not check m_apNPC[0] at the KT horse nor the NPC of a running quest: without
    /// them this returns 0.
    /// </remarks>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0 || Condition is not { } cond || NpcList is not { } list)
            return 0;
        if (pc.GetQuestStatus(ID) == 4 && npc != null)
        {
            string code = CodeNameOf(npc) ?? string.Empty;
            int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)cond.PartyLevel));
            int nResult;
            if (CanStart(game, pc, npc, 1) != 0 && nGrade != 4 &&
                QuestServer.CompareText(code, list.Npcs[0] ?? string.Empty) == 0)
            {
                if (Npcs[0] is not { } first)
                    return 0;
                uint dwKind = pc.Level >= (int)cond.PartyLevel ? 1u : 4u;
                nResult = unchecked((int)pc.RegisterSpotObject(game, ID, first.GameID, true, dwKind, true));
            }
            else if (QuestServer.CompareText(code, list.Npcs[1] ?? string.Empty) == 0)
            {
                nResult = unchecked((byte)pc.InquireSameItem(game, 0, "ITEM_QNO_KT_HORSE_1_02", 0, -1, true)) != 0xFF ? 1 : 0;
                if (nResult != 0)
                    return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 3, true));
            }
            else if (QuestServer.CompareText(code, list.Npcs[2] ?? string.Empty) == 0)
            {
                nResult = unchecked((byte)pc.InquireSameItem(game, 0, "ITEM_QNO_KT_HORSE_1_03", 0, -1, true)) != 0xFF ? 1 : 0;
                if (nResult != 0)
                    return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 3, true));
            }
            else
            {
                nResult = pc.UnregisterSpotByQuest(ID) ? 1 : 0;
            }
            if (ReferenceEquals(npc, Npcs[0]))
                return nResult;
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        }
        if (QuestScriptUtil.IsInProgress(pc, ID))
        {
            if (npc == null)
                return 0;
            uint dwKind = HasReward(game, pc) != 0 ? 3u : 2u;
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, dwKind, true));
        }
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 6)
            return byStatus;
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        int nGrade2 = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)cond.PartyLevel));
        if (CanStart(game, pc, npc, 1) == 0 || nGrade2 == 4 || Npcs[0] is not { } first2)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        uint dwKind2 = pc.Level >= (int)cond.PartyLevel ? 1u : 4u;
        return unchecked((int)pc.RegisterSpotObject(game, ID, first2.GameID, true, dwKind2, true));
    }

    /// <summary>
    /// vf22 (0x8A6D90; the NPC, the event, the kind, the player): the talk of the NPC whose code name
    /// matches (CompareText against the three NPC names in turn); not ready: 0. The talk's result, else
    /// the last compare's.
    /// </summary>
    /// <remarks>Without the NPC, the player or the NPC list 0.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj == null || other is not PlayerCharacter pc || NpcList is not { } list)
            return 0;
        string code = CodeNameOf(obj) ?? string.Empty;
        int nResult = QuestServer.CompareText(code, list.Npcs[0] ?? string.Empty);
        if (nResult == 0)
            return Ready != 0 ? OnTalkKT(game, pc, obj, nKind) : 0;
        nResult = QuestServer.CompareText(code, list.Npcs[1] ?? string.Empty);
        if (nResult == 0)
            return Ready != 0 ? OnTalkWC(game, obj, pc, nKind) : 0;
        nResult = QuestServer.CompareText(code, list.Npcs[2] ?? string.Empty);
        if (nResult == 0 && Ready != 0)
            return OnTalkCH(game, obj, pc, nKind);
        return nResult;
    }

    /// <summary>
    /// sub_8A6E60: the talk of NPC_KT_HORSE. Kind 0: status 4 the progress page 1 (no party check);
    /// running: the first talk only marks Started (not saved) and closes the menu; then with a reward
    /// the reward window (page 3) or the fail text, without one the "cannot" text; status 2 the reward
    /// window. Kind 2: status 4 page 1 accepts (the answer 5), page 2 closes; else page 3 pays (slot 65
    /// with 1; logged on failures) and every page closes the menu (COMMON_END after a pay). The call
    /// results; kind - 2 for another kind, page - 2 for another status-4 page, the status otherwise.
    /// </summary>
    /// <remarks>A running quest without quest data (the original writes through NULL) returns 0.</remarks>
    public int OnTalkKT(Game game, PlayerCharacter pc, GameObject npc, int nKind)
    {
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, TalkProgress, Answers, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (pc.GetQuestData(ID) is not { } entry)
                    return 0;
                BasicQuestData data = new(entry.Data);
                if (data.Started != 1)
                {
                    data.Started = 1;
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                }
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, TalkCannot, Answers, 0, 1, handler);
                }
                data.PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, TalkFail, Answers, 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                menu.Page = 3;
                return nResult;
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)menu.Page) - 2;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, npc);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, ID, TalkNoReward, Answers, 0, 1, handler);
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, ID, TalkAccept, Answers, 0, 1, handler);
        }
        bool bPaid = false;
        if (menu.Page == 3)
        {
            if (pc.GetQuestData(ID) is not { } pay)
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
            }
            else
            {
                new BasicQuestData(pay.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, npc, 1) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>sub_8A7240 (group Q071): the pay talk of NPC_WC_HORSE ("_07", handler 1).</summary>
    public int OnTalkWC(Game game, GameObject npc, PlayerCharacter pc, int nKind) =>
        Horse1PayTalk(game, npc, pc, nKind, "SN_TALK_QNO_KT_HORSE_1_07", NpcHandlers01[1]);

    /// <summary>sub_8A7330 (group Q071): the pay talk of NPC_CH_HORSE ("_08", handler 2).</summary>
    public int OnTalkCH(Game game, GameObject npc, PlayerCharacter pc, int nKind) =>
        Horse1PayTalk(game, npc, pc, nKind, "SN_TALK_QNO_KT_HORSE_1_08", NpcHandlers01[2]);

    /// <summary>
    /// Horse1PayTalk (group Q071; one copy per NPC in the binary): kind 0: the text with the answer
    /// SN_TALK_COMMON_REWARD (Answers[5]) and the NPC's handler; kind 2: the pay step 1 and saved,
    /// then the pay (slot 65 with 1): the menu closed and the spots, else the log.
    /// </summary>
    /// <remarks>
    /// Another kind: 1 when the quest data exists, else 0 (the original returns the quest data
    /// pointer). Kind 2 without quest data (the original writes through NULL): 0.
    /// </remarks>
    private int Horse1PayTalk(Game game, GameObject npc, PlayerCharacter pc, int nKind, string text,
                              QuestEventRegistration? handler)
    {
        QuestEntry? entry = pc.GetQuestData(ID);
        if (nKind == 0)
            return QuestScriptUtil.ShowMenu(pc, ID, text, Answers, 5, 1, handler);
        if (nKind != 2)
            return entry != null ? 1 : 0;
        if (entry == null)
            return 0;
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.SaveQuestNow(game, ID);
        if (PayQuest(game, pc, npc, 1) == 0)
            return game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, npc);
    }
}
