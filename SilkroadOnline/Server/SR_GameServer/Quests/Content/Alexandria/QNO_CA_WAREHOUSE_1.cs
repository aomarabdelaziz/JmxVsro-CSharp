using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_WAREHOUSE_1 (QNO_CA_WAREHOUSE_1.cpp, C131; object g_QNO_CA_WAREHOUSE_1 0xD49678,
/// dynamic initializer sub_8C7DA0, template Q001): after QNO_CA_HORSE_3 (level 19, party level
/// 29) at NPC_CA_WAREHOUSE: 5 ITEM_QNO_CA_WAREHOUSE_1_02 from MOB_QT_01_ARCHER_CLON (paid at
/// NPC_CA_HORSE), each used within 1000 of the place (region 27237, 1057 / 218 / 634) starts a
/// 10-second time bar; then a 67 % chance of one ITEM_QNO_CA_WAREHOUSE_1_01 (10 needed,
/// change-item mission kind 10). Own slot 103 (<see cref="TakeQuestItems"/>).
/// </summary>
/// <remarks>
/// The folded bodies of this .obj (sub_8C8620 slot 3 = QuestScript::ResumeWithoutTimeBar, sub_8C8770
/// slot 37 = QuestScript::ClearTimeBar) are also the slots 3 / 37 of CQNO_EU_EASTEU_1 / 19,
/// CQNO_EU_IVY_2, CQNO_TQ_ORNAMENT_3, CQNO_RM_OLDWOMAN_5 (37): those classes call
/// <see cref="QuestScriptUtil.ResumeWithoutTimeBar"/> / <see cref="QuestScriptUtil.ClearTimeBar"/> directly.
/// </remarks>
public sealed class QNO_CA_WAREHOUSE_1() : BasicQuest("QNO_CA_WAREHOUSE_1")
{
    private const string Source = "ITEM_QNO_CA_WAREHOUSE_1_02";
    private const string Item = "ITEM_QNO_CA_WAREHOUSE_1_01";

    /// <summary>vf55 (0x8C7E10): the stores in the binary's order, then the reward (slot 95 with 1): 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_WAREHOUSE_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_HORSE_3");
        cond.Flags |= 1;
        cond.PartyLevel = 29;
        cond.MinLevel = 19;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CA_WAREHOUSE";
        Answers[5] = "SN_TALK_COMMON_OK";
        Npcs2.Add("NPC_CA_WAREHOUSE");
        RewardChoices = 2;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_CA_WAREHOUSE_1",
            Item2CodeName = Source,
            Item2Count = 10,
            ItemCodeName = Item,
        };
        Missions.Add(change);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_CA_HORSE",
            Contents = "SN_CON_QNO_CA_WAREHOUSE_1",
            MonsterCount = 1,
            ItemNeed = 5,
            ItemCodeName = Source,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 100.0f;
        gather.Monsters[0] = "MOB_QT_01_ARCHER_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_CA_WAREHOUSE_QS";
        TalkProgress = "SN_TALK_QNO_CA_WAREHOUSE_1_01";
        TalkAccept = "SN_TALK_QNO_CA_WAREHOUSE_1_02";
        TalkNoReward = "SN_TALK_QNO_CA_WAREHOUSE_1_03";
        TalkCannot = "SN_TALK_QNO_CA_WAREHOUSE_1_04";
        TalkFail = "SN_TALK_QNO_CA_WAREHOUSE_1_05";
        TalkReward = "SN_TALK_QNO_CA_WAREHOUSE_1_06";
        ChatComplete = "SN_TALK_QNO_CA_WAREHOUSE_1_07";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>Slot 3 (sub_8C8620, folded): QuestScript::ResumeWithoutTimeBar.</summary>
    public override int OnAccepted(Game game, PlayerCharacter pc) => QuestScriptUtil.ResumeWithoutTimeBar(game, this, pc);

    /// <summary>Slot 37 (sub_8C8770, folded; event 23, the player first): QuestScript::ClearTimeBar.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>vf38 (0x8C86A0, event 24; group Q073 shape): QuestScript::TimeBarItemRoll (67 %, "_09").</summary>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TimeBarItemRoll(game, this, pc, 67, Item, "SN_TALK_QNO_CA_WAREHOUSE_1_09") : 0;

    /// <summary>
    /// vf103 (0x8C8580, group Q037; the quest is not read): every stack of
    /// ITEM_QNO_CA_WAREHOUSE_1_02 deleted (QuestScript::DeleteStacksByCount).
    /// </summary>
    public bool TakeQuestItems(Game game, PlayerCharacter pc) => QuestScriptUtil.DeleteStacksByCount(game, pc, Source);

    /// <summary>
    /// vf22 (0x8C8130; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page 1; running with a reward pay step 1, saved and the reward window
    /// (page 3) when CanPayQuest, else the fail text (page 0); without a reward "cannot" (page 0);
    /// status 2 the reward window. Kind 1: the spots. Kind 2, status 4: page 1 accepts (the answer
    /// 5), page 2 closes; otherwise page 3 pays and takes the source items
    /// (QuestScript::PayAndTakeItems), pages 0 / 2 close and update the spots twice; then the menu
    /// closed, COMMON_END after a pay and the spots.
    /// </summary>
    /// <remarks>
    /// The original does not test the quest data before the pay step of kind 0 (a NULL write); 0
    /// here. Without the player: 0.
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
                string? text;
                if (HasReward(game, pc) != 0)
                {
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (CanPayQuest(game, pc) != 0)
                    {
                        int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                        menu.Page = 3;
                        return nResult;
                    }
                    menu.Page = 0;
                    text = TalkFail;
                }
                else
                {
                    menu.Page = 0;
                    text = TalkCannot;
                }
                return QuestScriptUtil.ShowMenu(pc, this, text, 0, 1, handler);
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
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
        }
        bool bPaid = false;
        uint dwPage2 = menu.Page;
        if (dwPage2 == 0 || dwPage2 == 2)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (dwPage2 == 3)
        {
            bPaid = QuestScriptUtil.PayAndTakeItems(game, this, pc, obj, TakeQuestItems);
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf01 (0x8C87B0; the player, the item): the use of ITEM_QNO_CA_WAREHOUSE_1_02 while running
    /// (7 / 1), never achieved (else "cannot use"), below 10 made items, within 1000 of the place
    /// (region 27237, 1057 / 218 / 634; else "_08"), with a free slot (else "_10"): the time bar of
    /// 10 (data +4, saved). True when it started.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Source, CodeNameOf(item) ?? string.Empty) != 0)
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
        NavPlace placeTarget = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        placeTarget.Position = new System.Numerics.Vector3(1057.0f, 218.0f, 634.0f);
        placeTarget.Region = new RegionId(27237);
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 1000))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_WAREHOUSE_1_08");
            return false;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item, 2, -1)) >= 10)
            return false;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_WAREHOUSE_1_10");
            return false;
        }
        pc.SendQuestStartTimeBar(ID, 10);
        new BasicQuestData(entry.Data).RemainTime = 10;
        pc.SaveQuestNow(game, ID);
        return true;
    }
}
