using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_IVY_2 (QNO_EU_IVY_3.cpp, C131; object g_QNO_EU_IVY_2 0xD44F60, dynamic initializer
/// sub_8BABE0, template Q001): the repeatable time bar item quest after QNO_EU_IVY_1 (level 20,
/// party level 30) at NPC_EU_ADVENTURER: 500 ITEM_QNO_EU_IVY_2_03 from MOB_AM_SOLDIER (25 %, paid at
/// NPC_CA_HORSE), each used within 600 of the place (region 25950, 253 / 85 / 449) starts a
/// 10-second time bar; then at least 50 of rand() % 101 gives one ITEM_QNO_EU_IVY_2_02 (14 from
/// ITEM_QNO_EU_IVY_2_01, change-item mission kind 10). After a run the NPC gives five _01 again
/// once a game day (the WORD m_w0C); the pay takes _01 .. _03.
/// </summary>
public sealed class QNO_EU_IVY_2() : BasicQuest("QNO_EU_IVY_2")
{
    private const string Ivy2Source = "ITEM_QNO_EU_IVY_2_01";
    private const string Ivy2Item = "ITEM_QNO_EU_IVY_2_02";
    private const string Ivy2Drop = "ITEM_QNO_EU_IVY_2_03";

    /// <summary>The answer of the give-again page 10.</summary>
    private static readonly string[] GiveAgainAnswer = ["SN_TALK_QNO_EU_IVY_2_11"];

    /// <summary>vf55 (0x8BAC50): the stores in the binary's order; the reward (slot 95 with 1): 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_IVY_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        Repeatable = 1;
        RunningQuests.Add("QNO_EU_IVY_1");
        cond.Flags |= 1;
        cond.PartyLevel = 30;
        cond.MinLevel = 20;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_ADVENTURER";
        Npcs2.Add("NPC_EU_ADVENTURER");
        RewardChoices = 2;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_EU_IVY_2",
            Item2CodeName = Ivy2Source,
            Item2Count = 14,
            ItemCodeName = Ivy2Item,
        };
        Missions.Add(change);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_CA_HORSE",
            Contents = "SN_CON_QNO_EU_IVY_2",
            MonsterCount = 1,
            ItemNeed = 500,
            ItemCodeName = Ivy2Drop,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 25.0f;
        gather.Monsters[0] = "MOB_AM_SOLDIER";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_EU_ADVENTURER_QS";
        TalkProgress = "SN_TALK_QNO_EU_IVY_2_01";
        TalkAccept = "SN_TALK_QNO_EU_IVY_2_02";
        TalkNoReward = "SN_TALK_QNO_EU_IVY_2_03";
        TalkCannot = "SN_TALK_QNO_EU_IVY_2_04";
        TalkFail = "SN_TALK_QNO_EU_IVY_2_06";
        TalkReward = "SN_TALK_QNO_EU_IVY_2_07";
        ChatComplete = "SN_TALK_QNO_EU_IVY_2_08";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>sub_8C8620 (slot 3, folded; QNO_CA_WAREHOUSE_1.cpp): QuestScript::ResumeWithoutTimeBar.</summary>
    public override int OnAccepted(Game game, PlayerCharacter pc) => QuestScriptUtil.ResumeWithoutTimeBar(game, this, pc);

    /// <summary>sub_8C8770 (slot 37, folded; QNO_CA_WAREHOUSE_1.cpp): QuestScript::ClearTimeBar.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>vf38 (0x8BB5F0; event 24): QuestScript::TimeBarItemRoll (at least 50, "_10").</summary>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TimeBarItemRoll(game, this, pc, 50, Ivy2Item, "SN_TALK_QNO_EU_IVY_2_10", true) : 0;

    /// <summary>vf103 (0x8BB5A0): five _01 given; a failed AddItem_EXT (the WORD result not 1) asserts. 1 when given.</summary>
    public int GiveSourceItems(Game game, PlayerCharacter pc)
    {
        if (HelpersEUR.AddQuestItem(game, pc, Ivy2Source, 5) == 1)
            return 1;
        Diagnostics.AssertFail("CQNO_EU_IVY_2::GiveSourceItems: AddItem_EXT failed");
        return 0;
    }

    /// <summary>
    /// vf01 (0x8BB6C0; the player, the item): the use of _03 while running (1 / 7; else "cannot use"
    /// with the flags 0, 1), no time bar, within 600 of the place (else "_09"), below 20 _02, with a
    /// free slot (else "_15"): the time bar of 10 (data +4), saved. True when it started.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Ivy2Drop, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        QuestEntry? entry = pc.GetQuestData(ID);
        if (entry == null || (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7))
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
            return false;
        }
        if (new BasicQuestData(entry.Data).RemainTime != 0)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeTarget = new(new RegionId(25950), new Vector3(253.0f, 85.0f, 449.0f));
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 600))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_2_09");
            return false;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Ivy2Item, 2, -1)) >= 20)
            return false;
        if (!HelpersEUR.HasEmptySlot(pc))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_2_15");
            return false;
        }
        pc.SendQuestStartTimeBar(ID, 10);
        new BasicQuestData(entry.Data).RemainTime = 10;
        pc.SaveQuestNow(game, ID);
        return true;
    }

    /// <summary>
    /// vf22 (0x8BAF60; the NPC, the event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page 1 for a first run; after a run (achievement count): holding _01
    /// "_13", without a free slot "_14", the same game day (the WORD m_w0C) "_16" (page 2 each), else
    /// the give-again page 10 ("_05", the answer "_11"); running: with a reward pay step 1, saved,
    /// the reward window (page 3) or the fail text, without one the "cannot" text (page 0); status 2
    /// the reward window. Kind 1: the spots. Kind 2, status 4 by page: 1 accepts (the answer 5; the
    /// game day in m_w0C), 2 closes, 10 shows "_12" (page 20), 20 gives five _01 (slot 103; the day,
    /// closed, the spots); otherwise: pages 0 / 2 close and update the spots, page 3 pays (the day
    /// first) and removes _01 .. _03; then the menu closed, COMMON_END after a pay and the spots.
    /// </summary>
    /// <remarks>The quest data of the top is not NULL-checked in the original; 0 here where it is used without it.</remarks>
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
                if (pc.GetQuestAchievementCount(ID) == 0)
                {
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
                }
                if (QuestScriptUtil.InquireItem(game, pc, Ivy2Source, 2, -1) != 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_2_13", 0, 1, handler);
                }
                if (!HelpersEUR.HasEmptySlot(pc))
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_2_14", 0, 1, handler);
                }
                if (entry == null)
                    return 0;
                if (new BasicQuestData(entry.Data).W0C == unchecked((ushort)game.Quests.Server.GetGameDay()))
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_2_16", 0, 1, handler);
                }
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_IVY_2_05", GiveAgainAnswer, 1, handler);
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
            switch (menu.Page)
            {
                case 1:
                {
                    uint dwResponse = menu.Response;
                    menu.Page = 2;
                    if (dwResponse != 5)
                        return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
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
                case 2:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                case 10:
                    menu.Page = 20;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_2_12", 0, 1, handler);
                case 20:
                {
                    int nGiven = GiveSourceItems(game, pc);
                    if (nGiven == 0)
                        return nGiven;
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                default:
                {
                    // 0x8BAFD5: out-of-range pages retain the biased index, holes use table entry 4.
                    uint dwIndex = menu.Page - 1;
                    return dwIndex > 19 ? unchecked((int)dwIndex) : 4;
                }
            }
        }
        bool bPaid = false;
        uint dwPage = menu.Page;
        if (dwPage == 0 || dwPage == 2)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (dwPage == 3)
        {
            if (pc.GetQuestData(ID) is not { } payEntry)
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
            }
            else
            {
                BasicQuestData pay = new(payEntry.Data);
                pay.W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
                pay.PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                {
                    QuestTemplates.RemoveItems(game, pc, Ivy2Source);
                    QuestTemplates.RemoveItems(game, pc, Ivy2Item);
                    QuestTemplates.RemoveItems(game, pc, Ivy2Drop);
                    bPaid = true;
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                }
            }
        }
        return HelpersEUR.EndTalk(game, this, pc, obj, bPaid);
    }
}
