using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_1 (QNO_EU_EASTEU_1.cpp, C127; object g_QNO_EU_EASTEU_1 0xD3D198, dynamic
/// initializer sub_8A9DD0): level 11 at NPC_EU_WITCH; 25 kills of MOB_QT_01_BAROI, and 5 items
/// ITEM_QNO_EU_EASTEU_1_02 made from ITEM_QNO_EU_EASTEU_3_02 (change-item mission, kind 10): the
/// item use (slot 1) near the witch's place starts a 10-second bar (the data +4, slot 38), then a
/// 50 % chance of one item. Own slot 103 (<see cref="TakeQuestItems"/>).
/// </summary>
public sealed class QNO_EU_EASTEU_1() : BasicQuest("QNO_EU_EASTEU_1")
{
    /// <summary>The source item the use turns into the made item.</summary>
    private const string Source = "ITEM_QNO_EU_EASTEU_3_02";

    /// <summary>The made item.</summary>
    private const string Item = "ITEM_QNO_EU_EASTEU_1_02";

    /// <summary>The "not now" text of the use.</summary>
    private const string NotNow = "SN_TALK_QNO_EU_EASTEU_3_13";

    /// <summary>vf55 (0x8A9E40): the stores in the binary's order (the kill and change-item missions); the reward: 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 11;
        cond.MinLevel = 1;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 2;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_EU_EASTEU_1_01",
            MonsterCount = 1,
            Dw149 = 25,
        };
        kill.Monsters[0] = "MOB_QT_01_BAROI";
        Missions.Add(kill);
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_EU_EASTEU_1_02",
            Item2CodeName = Source,
            Item2Count = 5,
            ItemCodeName = Item,
        };
        Missions.Add(change);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_1_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_1_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_1_04";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_1_06";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_1_07";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_1_08";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 3 (sub_8C8620, QNO_CA_WAREHOUSE_1.cpp by address; folded with CQNO_CA_WAREHOUSE_1 / 3,
    /// CQNO_EU_EASTEU_19, CQNO_EU_IVY_2, CQNO_TQ_ORNAMENT_3): QuestScript::ResumeWithoutTimeBar.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc) => QuestScriptUtil.ResumeWithoutTimeBar(game, this, pc);

    /// <summary>
    /// vf22 (0x8AA0C0; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page (1); running: without a reward the "cannot" text of the quest
    /// (m_pszTalkCannot, shared by every player) switched by the source items: "_05" with some (page
    /// 0), "_04" without (page 10); with a reward and 5 made items pay step 1, saved, the reward window
    /// (page 3) or the fail text (page 0); fewer the "cannot" text (page 0); status 2 the reward window.
    /// Kind 1: the spots. Kind 2, status 4: page 1 accepts, page 2 closes; another status: pages 0 / 2
    /// close, page 3 pays and deletes the source items (slot 103, a failure logged); then the close.
    /// </summary>
    /// <remarks>The original writes the pay step through the data read at the start without a test.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                uint dwPage = menu.Page;
                if (dwPage == 2)
                {
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                if (dwPage != 1)
                    return unchecked((int)(dwPage - 2));
                return HelpersEAST.AcceptPage(game, this, pc, handler);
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
            return HelpersEAST.CloseTalk(game, this, pc, obj, bPaid);
        }
        if (nKind != 0)
            return nKind - 2;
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
                    TalkCannot = "SN_TALK_QNO_EU_EASTEU_1_05";
                }
                else
                {
                    menu.Page = 10;
                    TalkCannot = "SN_TALK_QNO_EU_EASTEU_1_04";
                }
            }
            else if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item, 2, -1)) >= 5)
            {
                return HelpersEAST.RewardOrFail(game, this, pc, handler);
            }
            else
            {
                menu.Page = 0;
            }
            return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
        }
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 2)
            return byStatus;
        menu.Page = 3;
        return HelpersEAST.RewardWindow(pc, this, handler);
    }

    /// <summary>vf103 (0x8AA590; group Q037; the quest is not read): every stack of ITEM_QNO_EU_EASTEU_3_02 deleted (QuestScript::DeleteStacksByCount): true when deleted.</summary>
    public bool TakeQuestItems(Game game, PlayerCharacter pc) => QuestScriptUtil.DeleteStacksByCount(game, pc, Source);

    /// <summary>Slot 37 (sub_8C8770, folded; QNO_CA_WAREHOUSE_1.cpp): QuestScript::ClearTimeBar.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>
    /// vf38 (0x8AA630, event 24; group Q073): QuestScript::TimeBarItemRoll: the time bar counted down;
    /// at 0 a 50 % chance of ITEM_QNO_EU_EASTEU_1_02 (then slot 69), else "_12".
    /// </summary>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TimeBarItemRoll(game, this, pc, 50, Item, "SN_TALK_QNO_EU_EASTEU_1_12") : 0;

    /// <summary>
    /// vf01 (0x8AA700; the player, the item): the use of ITEM_QNO_EU_EASTEU_3_02 by a running player
    /// without a time bar (else "_3_13"): within 200 of the place (region 27211, 249 / 24 / 759; else
    /// "_09"), below 5 made items (else "_11"), with a free slot (else "_10"): the time bar of 10 (the
    /// data +4), saved. True when it started.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Source, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) is not { } entry)
        {
            pc.SendQuestEventMessage(NotNow);
            return false;
        }
        if (!QuestScriptUtil.IsInProgress(pc, ID) || new BasicQuestData(entry.Data).RemainTime != 0)
        {
            pc.SendQuestEventMessage(NotNow);
            return false;
        }
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeTarget = new(new RegionId(27211), new Vector3(249.0f, 24.0f, 759.0f));
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 200))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_1_09");
            return false;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item, 2, -1)) >= 5)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_1_11");
            return false;
        }
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_1_10");
            return false;
        }
        pc.SendQuestStartTimeBar(ID, 10);
        new BasicQuestData(entry.Data).RemainTime = 10;
        pc.SaveQuestNow(game, ID);
        return true;
    }
}
