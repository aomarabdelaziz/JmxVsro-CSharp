using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_ORNAMENT_3 (QNO_TQ_ORNAMENT_4.cpp, C131; object g_QNO_TQ_ORNAMENT_3 0xD50950, dynamic
/// initializer sub_8D6240, template Q001): the time bar item quest after QNO_TQ_ORNAMENT_2 (level
/// 84, party level 94) at NPC_CH_ACCESSORY: the accept gives 30 ITEM_QNO_TQ_ORNAMENT_3_01 (once a
/// game day again, page 10); each used within 300 of one of four places (region 0x8005) starts a
/// 10-second time bar, then a 50 % chance of one _02 (10 needed, change-item mission kind 10). The
/// pay takes _01 and _02.
/// </summary>
public sealed class QNO_TQ_ORNAMENT_3() : BasicQuest("QNO_TQ_ORNAMENT_3")
{
    private const string Source = "ITEM_QNO_TQ_ORNAMENT_3_01";
    private const string Item = "ITEM_QNO_TQ_ORNAMENT_3_02";
    private static readonly string[] AnswersGiveAgain = ["SN_TALK_QNO_TQ_ORNAMENT_3_06"];

    /// <summary>The four places of vf01 (region 0x8005; x / y / z).</summary>
    private static readonly Vector3[] Places =
    [
        new(-16604.0f, 1150.0f, 9113.0f),
        new(8497.0f, 1171.0f, 16664.0f),
        new(16754.0f, 1163.0f, -8286.0f),
        new(-8440.0f, 1204.0f, -17074.0f),
    ];

    /// <summary>vf55 (0x8D62B0): the stores in the binary's order (the talk menu title is NPC_CA_WAREHOUSE's, as the binary); the reward with index count 1.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_ORNAMENT_2");
        cond.Flags |= 1;
        cond.PartyLevel = 94;
        cond.MinLevel = 84;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_ACCESSORY";
        Text518 = "SN_TALK_QNO_TQ_ORNAMENT_3_06";
        Npcs2.Add("NPC_CH_ACCESSORY");
        RewardChoices = 1;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_TQ_ORNAMENT_3_01",
            Item2CodeName = Source,
            Item2Count = 10,
            ItemCodeName = Item,
        };
        Missions.Add(change);
        TalkMenuTitle = "SN_NPC_CA_WAREHOUSE_QS";
        TalkProgress = "SN_TALK_QNO_TQ_ORNAMENT_3_01";
        TalkAccept = "SN_TALK_QNO_TQ_ORNAMENT_3_02";
        TalkNoReward = "SN_TALK_QNO_TQ_ORNAMENT_3_03";
        TalkCannot = "SN_TALK_QNO_TQ_ORNAMENT_3_04";
        TalkGiveAgain = "SN_TALK_QNO_TQ_ORNAMENT_3_05";
        TalkFail = "SN_TALK_QNO_TQ_ORNAMENT_3_08";
        TalkReward = "SN_TALK_QNO_TQ_ORNAMENT_3_10";
        ChatComplete = "SN_TALK_QNO_TQ_ORNAMENT_3_11";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8D6510; the NPC, the player last). Kind 0: status 4 the progress page 1; running
    /// without a reward: holding _01 the "cannot" text (page 0); else page 2 with "_09" when the
    /// WORD m_w06 is the game day, or page 10, the give-again text with the answer "_06"; with a
    /// reward pay step 1, saved, the reward window (page 3) or the fail text (page 0); status 2 the
    /// reward window. Kind 1: the spots. Kind 2, status 4: page 1 accepts with a free slot (30 _01
    /// given), page 2 closes; otherwise page 3 pays and removes _01 / _02, page 10 gives 30 _01
    /// again ("_07", the BYTE of the game day in m_w06), pages 0 / 2 close and update the spots;
    /// then the menu closed, COMMON_END after a pay and the spots.
    /// </summary>
    /// <remarks>
    /// The binary does not check the quest data it reads at the top (the day test, the pay step of
    /// kind 0 and the day store of page 10): 0 here without it on those paths. The AddItem_EXT
    /// result returned on a failed add is the bool as 1 / 0.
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
                if (HasReward(game, pc) == 0)
                {
                    if (QuestScriptUtil.InquireItem(game, pc, Source, 2, -1) != 0)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                    }
                    menu.Page = 2;
                    if (entry == null)
                        return 0;
                    if (unchecked((ushort)game.Quests.Server.GetGameDay()) == new BasicQuestData(entry.Data).W06)
                        return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_ORNAMENT_3_09", 0, 1, handler);
                    menu.Page = 10;
                    return QuestScriptUtil.ShowMenu(pc, ID, TalkGiveAgain, AnswersGiveAgain, 1, handler);
                }
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) != 0)
                {
                    int nShown = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nShown;
                }
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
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
            uint dwPage = menu.Page;
            if (dwPage != 1)
            {
                if (dwPage != 2)
                    return unchecked((int)(dwPage - 2));
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            if (pc.FindEmptySlotNum(0, out _) < 1)
                return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
            bool bAdded = pc.AddItemExt(game, 0, Source, 30, out ushort wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
                return bAdded ? 1 : 0;
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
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
                if (!HelpersTQB.PayPage3(game, this, pc, obj))
                    break;
                bPaid = true;
                QuestTemplates.RemoveItems(game, pc, Source);
                QuestTemplates.RemoveItems(game, pc, Item);
                break;
            case 10:
            {
                menu.Page = 2;
                if (pc.FindEmptySlotNum(0, out _) == 0)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                bool bAdded = pc.AddItemExt(game, 0, Source, 30, out ushort wResult, 0, 0, 0, 0, true);
                if (wResult != 1)
                    return bAdded ? 1 : 0;
                if (pc.PrepareQuestData(game, ID) == 1)
                {
                    QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_ORNAMENT_3_07", 0, 1, handler);
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).W06 = unchecked((byte)game.Quests.Server.GetGameDay());
                    return pc.SaveQuestNow(game, ID) ? 1 : 0;
                }
                break;
            }
        }
        return HelpersTQB.EndTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>Slot 3 (sub_8C8620, folded; QNO_CA_WAREHOUSE_1.cpp): QuestScript::ResumeWithoutTimeBar.</summary>
    public override int OnAccepted(Game game, PlayerCharacter pc) => QuestScriptUtil.ResumeWithoutTimeBar(game, this, pc);

    /// <summary>Slot 29 (vf29 0x8D6F20, template Q012 QUEST_DROP_TAKE_ITEMS): _01 / _02 taken at the drop.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.DropResetTakeItems(game, this, obj, false, Source, Item);

    /// <summary>Slot 37 (sub_8C8770, folded; QNO_CA_WAREHOUSE_1.cpp): QuestScript::ClearTimeBar.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>Slot 38 (vf38 0x8D6B10, event 24, group Q073): QuestScript::TimeBarItemRoll (50 %, _02, "_13").</summary>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TimeBarItemRoll(game, this, pc, 50, Item, "SN_TALK_QNO_TQ_ORNAMENT_3_13") : 0;

    /// <summary>
    /// vf01 (0x8D6BE0; the player, the item): _01 used with quest data while running (7 / 1) and
    /// never achieved (else "cannot use"), below 10 _02, within 300 of one of the four places (the
    /// tests stop at the first in range; else "_12"), below 10 _02 again, with a free slot (else
    /// "_14"): the time bar of 10 seconds (slot 117) and the remaining time 10, saved. True when
    /// it started.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Source, BasicQuest.CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) is not { } entry)
            return false;
        if ((pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1) || pc.GetQuestAchievementCount(ID) != 0)
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
            return false;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item, 2, -1)) >= 10)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        bool bNear = false;
        for (int i = 0; i < Places.Length && !bNear; ++i)
        {
            NavPlace place = new((RegionId)0x8005, Places[i]);
            bNear = QuestServer.IsInRange(placePlayer, place, 300);
        }
        if (!bNear)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_ORNAMENT_3_12");
            return false;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item, 2, -1)) >= 10)
            return false;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_ORNAMENT_3_14");
            return false;
        }
        pc.SendQuestStartTimeBar(ID, 10);
        new BasicQuestData(entry.Data).RemainTime = 10;
        pc.SaveQuestNow(game, ID);
        return true;
    }
}
