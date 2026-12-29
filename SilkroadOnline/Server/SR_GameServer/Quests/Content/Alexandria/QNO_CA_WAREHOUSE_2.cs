using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_WAREHOUSE_2 (QNO_CA_WAREHOUSE_2.cpp, C133 porter / C131; object g_QNO_CA_WAREHOUSE_2
/// 0xD49BF0, dynamic initializer sub_8C8A30, template Q001): after QNO_CA_WAREHOUSE_1 (level 19,
/// party level 29) at NPC_CA_WAREHOUSE; the accept gives ITEM_QNO_CA_WAREHOUSE_2_01, then two
/// dialog missions (kind 6) in order: NPC_CA_POTION takes _01 and gives _02 (data m_w0C 1),
/// NPC_CA_HORSE takes _02 and pays the quest at once. The mission NPC the client gets
/// (<see cref="BasicQuest.MissionNpcs"/>) follows the step (<see cref="RefreshMissionNPC"/>). Own
/// slot 103.
/// </summary>
/// <remarks>
/// <see cref="RefreshMissionNPC"/> rewrites the quest object's MissionNpcs list (shared by every
/// player) around slot 75, as the original does.
/// </remarks>
public sealed class QNO_CA_WAREHOUSE_2() : BasicQuest("QNO_CA_WAREHOUSE_2")
{
    private const string Item1 = "ITEM_QNO_CA_WAREHOUSE_2_01";
    private const string Item2 = "ITEM_QNO_CA_WAREHOUSE_2_02";
    private const string WarehouseNpc = "NPC_CA_WAREHOUSE";
    private const string PotionNpc = "NPC_CA_POTION";
    private const string HorseNpc = "NPC_CA_HORSE";

    private static readonly string[] OfferAnswer = ["SN_TALK_QNO_CA_WAREHOUSE_2_02"];

    /// <summary>vf55 (0x8C8AA0): the stores in the binary's order; two dialog missions (sub_872110, kind 6), then the reward: 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_WAREHOUSE_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_WAREHOUSE_1");
        cond.Flags |= 1;
        cond.PartyLevel = 29;
        cond.MinLevel = 19;
        npcList.Flags |= 1;
        npcList.Count = 3;
        npcList.Npcs[0] = WarehouseNpc;
        npcList.Npcs[1] = PotionNpc;
        npcList.Npcs[2] = HorseNpc;
        MissionNpcs.Add(WarehouseNpc);
        MissionNpcs.Add(PotionNpc);
        Npcs2.Add(HorseNpc);
        RewardChoices = 2;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = PotionNpc,
            TalkCount = 2,
            Contents = "SN_CON_QNO_CA_WAREHOUSE_2",
        };
        mission.Talks[0] = "SN_TALK_QNO_CA_WAREHOUSE_2_08";
        mission.Talks[1] = "SN_TALK_QNO_CA_WAREHOUSE_2_09";
        mission.Talks[2] = "SN_TALK_QNO_CA_WAREHOUSE_2_10";
        mission.Talks[3] = "SN_TALK_QNO_CA_WAREHOUSE_2_12";
        mission.Talks[10] = "SN_TALK_QNO_CA_WAREHOUSE_2_09";
        mission.Talks[11] = "SN_TALK_QNO_CA_WAREHOUSE_2_11";
        mission.Talks[12] = "SN_TALK_COMMON_ACCEPT";
        Missions.Add(mission);
        mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = HorseNpc,
            Contents = "SN_CON_QNO_CA_WAREHOUSE_2_1",
        };
        mission.Talks[0] = "SN_TALK_QNO_CA_WAREHOUSE_2_14";
        mission.Talks[1] = "SN_TALK_QNO_CA_WAREHOUSE_2_14";
        mission.Dw6B = 0;
        Missions.Add(mission);
        TalkMenuTitles[0] = "SN_NPC_CA_WAREHOUSE_QS";
        TalkMenuTitles[1] = "SN_NPC_CA_POTION_QS";
        TalkMenuTitles[2] = "SN_NPC_CA_HORSE_QS";
        TalkProgress = "SN_TALK_QNO_CA_WAREHOUSE_2_03";
        TalkAccept = "SN_TALK_QNO_CA_WAREHOUSE_2_04";
        TalkNoReward = "SN_TALK_QNO_CA_WAREHOUSE_2_05";
        TalkFail = "SN_TALK_QNO_CA_WAREHOUSE_2_07";
        TalkCannot = "SN_TALK_QNO_CA_WAREHOUSE_2_06";
        TalkReward = "SN_TALK_QNO_CA_WAREHOUSE_2_14";
        ChatDeliver = "SN_TALK_QNO_CA_WAREHOUSE_2_15";
        ChatComplete = "SN_TALK_QNO_CA_WAREHOUSE_2_16";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>vf103 (0x8C96E0; retn 4, this is not read): _01 and _02 removed. True.</summary>
    public bool TakeQuestItems(Game game, PlayerCharacter pc)
    {
        QuestTemplates.RemoveItems(game, pc, Item1);
        QuestTemplates.RemoveItems(game, pc, Item2);
        return true;
    }

    /// <summary>
    /// vf31 (0x8C9710, event 11; the NPC, event, kind, the player): the quest's talk menu item at
    /// the NPC. The NPC not interactable, or QNO_CA_WAREHOUSE_1 never achieved, or this quest
    /// achieved: off. Status 4 / 6: on at NPC_CA_WAREHOUSE (a dropped quest goes back to status 4
    /// first), off elsewhere. Running: on at the warehouse, at the potion before the first step
    /// (m_w0C 0), at the horse after it while the player holds _02. A missing reference row of the
    /// player asserts and ends the slot (0). EnableTalkMenuItem's result.
    /// </summary>
    /// <remarks>Not ready: the original leaves eax unset (0 here).</remarks>
    public override int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestServer server = game.Quests.Server;
        string npcCode = CodeNameOf(obj) ?? string.Empty;
        if (!pc.Quests.IsInteractionAble(npcCode))
            return pc.EnableTalkMenuItem(server.GetQuestName(ID), false) ? 1 : 0;
        if (pc.Ref == null)
        {
            Diagnostics.AssertFail("CQNO_CA_WAREHOUSE_2::OnEvent11: no reference object of the player");
            return 0;
        }
        if (pc.GetQuestAchievementCount(server.GetQuestIDByCodeName("QNO_CA_WAREHOUSE_1")) == 0 ||
            pc.GetQuestAchievementCount(ID) >= 1)
            return pc.EnableTalkMenuItem(server.GetQuestName(ID), false) ? 1 : 0;
        if (pc.GetQuestStatus(ID) == 4 || pc.GetQuestStatus(ID) == 6)
        {
            bool bOn;
            if (QuestServer.CompareText(npcCode, WarehouseNpc) != 0)
            {
                bOn = false;
            }
            else
            {
                if (pc.GetQuestStatus(ID) == 6)
                {
                    pc.GetQuestData(ID);
                    pc.UpdateQuestStatus(game, ID, 4, true, true);
                    pc.SaveQuestNow(game, ID);
                }
                bOn = true;
            }
            return pc.EnableTalkMenuItem(server.GetQuestName(ID), bOn) ? 1 : 0;
        }
        if (pc.GetQuestData(ID) is not { } entry)
            return pc.EnableTalkMenuItem(server.GetQuestName(ID), false) ? 1 : 0;
        bool bEnable = false;
        if (QuestServer.CompareText(npcCode, WarehouseNpc) == 0 && QuestScriptUtil.IsInProgress(pc, ID))
            bEnable = true;
        if (QuestServer.CompareText(npcCode, PotionNpc) == 0)
        {
            if (QuestScriptUtil.IsInProgress(pc, ID) && new BasicQuestData(entry.Data).W0C == 0)
                bEnable = true;
        }
        else if (QuestServer.CompareText(npcCode, HorseNpc) == 0 && QuestScriptUtil.IsInProgress(pc, ID) &&
                 new BasicQuestData(entry.Data).W0C == 1 &&
                 unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item2, 2, -1)) > 0)
        {
            bEnable = true;
        }
        return pc.EnableTalkMenuItem(server.GetQuestName(ID), bEnable) ? 1 : 0;
    }

    /// <summary>
    /// vf70 (0x8C9B20; the player, the NPC or null): not dropped-for-good (status 5): the spots
    /// removed; with an NPC and QNO_CA_WAREHOUSE_1 achieved, the NPC of the step (no quest data or
    /// status 6: the warehouse; m_w0C 0: the potion; else the horse) gets the offer spot (kind 1)
    /// unless the level grade is 4.
    /// </summary>
    /// <remarks>The original returns the value it compared last (the quest data's address: 1 here).</remarks>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        QuestEntry? entry = pc.GetQuestData(ID);
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus == 5)
            return byStatus;
        int nResult = pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        if (npc == null)
            return nResult;
        ushort wDone = pc.GetAchievementCountByName(game, "QNO_CA_WAREHOUSE_1");
        if (wDone == 0)
            return wDone;
        int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)(Condition?.PartyLevel ?? 0)));
        string npcName;
        if (entry == null)
        {
            nResult = nGrade;
            npcName = WarehouseNpc;
        }
        else if ((nResult = pc.GetQuestStatus(ID)) == 6)
        {
            npcName = WarehouseNpc;
        }
        else
        {
            nResult = 1;
            npcName = new BasicQuestData(entry.Data).W0C != 0 ? HorseNpc : PotionNpc;
        }
        if (nGrade == 4)
            return nResult;
        nResult = QuestServer.CompareText(CodeNameOf(npc) ?? string.Empty, npcName);
        if (nResult != 0)
            return nResult;
        return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 1, true));
    }

    /// <summary>
    /// sub_8C9C60 (usercall: the player in edi, the quest in esi): running (not 4 / 5) with quest
    /// data, the MissionNpcs list holds only the NPC of the step (POTION, HORSE once m_w0C is set)
    /// while slot 75 sends it, then it is emptied; the contents string of the step is sent. The
    /// status (4 / 5), 0 without quest data, else UpdateQuestContentsString's.
    /// </summary>
    public int RefreshMissionNPC(Game game, PlayerCharacter pc)
    {
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus == 4)
            return byStatus;
        byStatus = pc.GetQuestStatus(ID);
        if (byStatus == 5)
            return byStatus;
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        string contents;
        if (new BasicQuestData(entry.Data).W0C == 0)
        {
            MissionNpcs.Clear();
            MissionNpcs.Add(PotionNpc);
            SendMissionNpcIDs(game, pc);
            MissionNpcs.Clear();
            contents = "SN_CON_QNO_CA_WAREHOUSE_2";
        }
        else
        {
            MissionNpcs.Clear();
            MissionNpcs.Add(HorseNpc);
            SendMissionNpcIDs(game, pc);
            MissionNpcs.Clear();
            contents = "SN_CON_QNO_CA_WAREHOUSE_2_1";
        }
        return pc.UpdateQuestContentsString(game, ID, 1, contents, 0, 0, 0, 0, 1, false) ? 1 : 0;
    }

    /// <summary>vf58 (0x8C9DC0): CBasicQuest::ResumeQuest, then <see cref="RefreshMissionNPC"/>; the base result.</summary>
    public override int ResumeQuest(Game game, PlayerCharacter pc)
    {
        int nResult = base.ResumeQuest(game, pc);
        RefreshMissionNPC(game, pc);
        return nResult;
    }

    /// <summary>
    /// vf85 (0x8C8E60; the NPC, event, kind, the player): the first dialog mission of the NPC (1
    /// when none or no quest data): a page 150 closes the menu and updates the spots first; the
    /// mission's handler (its NpcHandler the NPC's) runs. Potion counted: _01 exchanged for _02
    /// (m_w0C 1, the text _16), then saved, closed, the spots and the mission NPC refreshed; a
    /// failed exchange restores the pending dialog bit, keeps _01 and shows "_13" (page 150).
    /// Horse (after the first step) counted: _02 removed, paid at once (pay step 1, reward key 3,
    /// CanPayQuest, PayQuest; a failure logged), the spots, achieved, status 4, the menu closed,
    /// CloseQuest, "SN_TALK_COMMON_END". Not counted: pages 10 / 9 / 40 keep the menu, else closed
    /// and the spots. 0 then.
    /// </summary>
    public override int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        if (pc == null || pc.GetQuestData(ID) is not { } entry)
            return 1;
        QuestMenuContext menu = pc.Menu;
        string npcCode = CodeNameOf(npc) ?? string.Empty;
        int nMission = 0;
        QuestMission6? mission = null;
        for (; ; ++nMission)
        {
            if (nMission >= MissionHandlerList.Count)
                return 1;
            if (Missions[nMission].Kind != QuestMissionKind.Dialog || Missions[nMission] is not QuestMission6 m6)
                continue;
            mission = m6;
            if (QuestServer.CompareText(m6.NpcCodeName ?? string.Empty, npcCode) == 0)
                break;
        }
        MissionHandler handler = MissionHandlerList[nMission];
        if (menu.Page == 150)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, npc);
        }
        QuestEventRegistration? npcHandler = NpcHandlers01[mission.Index + 1];
        mission.NpcHandler = npcHandler;
        if (QuestServer.CompareText(mission.NpcCodeName ?? string.Empty, PotionNpc) == 0)
        {
            BasicQuestData data = new(entry.Data);
            byte byStarted = data.Started;
            byte byMask = data.MissionMask;
            if (handler.OnEvent(game, mission, npc, nEvent, nKind, pc) != 0)
            {
                ushort wResult = 0;
                if (pc.FindEmptySlotNum(0, out _) != 0)
                    pc.AddItemExt(game, 0, Item2, 1, out wResult, 0, 0, 0, 0, true);
                data = new BasicQuestData(entry.Data);
                if (wResult != 1)
                {
                    data.Started = byStarted;
                    data.MissionMask = byMask;
                    pc.SaveQuestNow(game, ID);
                    handler.UpdateContents(game, mission, pc, 0, false, 0);
                    menu.Page = 150;
                    QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_WAREHOUSE_2_13", 0, 1, npcHandler);
                    return 0;
                }
                QuestTemplates.RemoveItems(game, pc, Item1);
                data.W0C = 1;
                pc.SaveQuestNow(game, ID);
                pc.SendQuestEventMessage("SN_TALK_QNO_CA_WAREHOUSE_2_16");
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                RefreshMissionNPC(game, pc);
                return 0;
            }
        }
        else
        {
            if (QuestServer.CompareText(mission.NpcCodeName ?? string.Empty, HorseNpc) != 0 ||
                new BasicQuestData(entry.Data).W0C == 0)
                return 0;
            if (handler.OnEvent(game, mission, npc, nEvent, nKind, pc) != 0)
            {
                QuestTemplates.RemoveItems(game, pc, Item2);
                BasicQuestData data = new(entry.Data);
                data.PayStep = 1;
                data.RewardKey = 3;
                pc.SaveQuestNow(game, ID);
                CanPayQuest(game, pc);
                if (PayQuest(game, pc, npc, 1) == 0)
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                UpdateSpots(game, pc, null);
                pc.AddQuestAchievementCount(game, ID);
                pc.UpdateQuestStatus(game, ID, 4, true, true);
                pc.SaveQuestNow(game, ID);
                pc.TerminateMenu(game);
                CloseQuest(game, pc);
                pc.SendQuestEventMessage("SN_TALK_COMMON_END");
                return 0;
            }
        }
        uint dwPage = menu.Page;
        if (dwPage == 10 || dwPage == 9 || dwPage == 40)
            return 0;
        pc.TerminateMenu(game);
        UpdateSpots(game, pc, npc);
        return 0;
    }

    /// <summary>
    /// vf22 (0x8C9300; the NPC, event, the answer kind, the player). Not ready or the mission talk
    /// (slot 85) took it: nothing. Kind 0: status 4 offers (the repeat count used up, the party
    /// condition, else the offer "_01" with the answer "_02"); running without a reward the
    /// "cannot" page. Kind 1: the spots. Kind 2, status 4: page 0 the progress / counted-start text
    /// with accept / deny (page 1); page 1 accept (response 5) gives _01 and starts the quest (the
    /// accept page; the fail page without a free slot), another answer the no-reward page; page 2
    /// closes. Kind 2 running: page 2 the deliver text "_15" and RefreshMissionNPC; then closed and
    /// the spots (twice on pages 0 / 2, as the binary). The last call's result.
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc || Condition is not { } cond)
            return 0;
        QuestMenuContext menu = pc.Menu;
        pc.GetQuestData(ID);
        int nResult = OnMissionTalk(game, obj, nEvent, nKind, pc);
        if (nResult == 0)
            return 0;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                if (cond.RepeatMax > 0 && cond.RepeatLeft == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkRepeat, 0, 1, handler);
                }
                if (DivideType == 1 && CheckParty(game, pc) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkParty, 0, 1, handler);
                }
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_WAREHOUSE_2_01", OfferAnswer, 1, handler);
            }
            if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
            {
                byte byStatus = pc.GetQuestStatus(ID);
                if (byStatus != 8)
                    return byStatus;
            }
            nResult = HasReward(game, pc);
            if (nResult != 0)
                return nResult;
            menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            uint dwPage = menu.Page;
            if (dwPage == 0)
            {
                menu.Page = 1;
                if (cond.AcceptTextCounted == 1)
                {
                    int nCount = pc.GetQuestAchievementCount(ID);
                    if (nCount != 0)
                    {
                        if (nCount <= 0)
                            return nCount;
                        Diagnostics.AssertFail("CQNO_CA_WAREHOUSE_2::OnEvent01: a counted start");
                        return QuestScriptUtil.ShowMenu(pc, this, TalkStarted, 1, 2, handler);
                    }
                }
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (dwPage == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                if (pc.FindEmptySlotNum(0, out _) == 0)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, NpcHandlers01[0]);
                nResult = pc.AddItemExt(game, 0, Item1, 1, out ushort wResult, 0, 0, 0, 0, true) ? 1 : 0;
                if (wResult != 1)
                    return nResult;
                nResult = pc.PrepareQuestData(game, ID);
                if (nResult != 1)
                    return nResult;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, NpcHandlers01[0]);
            }
            if (dwPage != 2)
                return unchecked((int)(dwPage - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        uint dwPage2 = menu.Page;
        if (dwPage2 == 0)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (dwPage2 == 2)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_WAREHOUSE_2_15");
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
            RefreshMissionNPC(game, pc);
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, obj);
    }
}
