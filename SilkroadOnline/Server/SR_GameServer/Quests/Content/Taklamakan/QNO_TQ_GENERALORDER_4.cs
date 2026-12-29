using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_GENERALORDER_4 (QNO_TQ_GENERALORDER_4.cpp, C132; object g_QNO_TQ_GENERALORDER_4
/// 0xD4FE60, dynamic initializer sub_8D4D80, template Q001): after QNO_TQ_GENERALORDER_3 (level
/// 88, party level 90) at NPC_CH_GENARAL; a party instance quest (INS_QNO_TQ_GENERALORDER_4, 31
/// minutes) with one kill of MOB_QT_TQ_EASTGUARDIAN; the party leader opens it from the talk
/// (page 20). The handlers of the RTTI namespace QNO_TQ_GENERALORDER_4 are <see cref="TqGeneralNamespace"/>.
/// </summary>
public sealed class QNO_TQ_GENERALORDER_4() : BasicQuest("QNO_TQ_GENERALORDER_4"), IQuestCreateInstance
{
    private static readonly string[] AnswersPage20 = ["SN_TALK_QNO_TQ_GENERALORDER_4_28", HelpersTQB.CommonDeny];

    /// <summary>The handlers of the namespace QNO_TQ_GENERALORDER_4 (g_dwQuestID 0xC82728, g_InstanceWorld 0xC676B0).</summary>
    internal QuestNamespace Ns { get; } = new TqGeneralNamespace("QNO_TQ_GENERALORDER_4",
        ["MOB_QT_TQ_NORTHGUARDIAN", "MOB_QT_TQ_SOUTHGUARDIAN", "MOB_QT_TQ_WESTGUARDIAN", "MOB_QT_TQ_EASTGUARDIAN"], QuestTqRadius.General,
        ["SN_TALK_QNO_TQ_GENERALORDER_4_06", "SN_TALK_QNO_TQ_GENERALORDER_4_09", "SN_TALK_QNO_TQ_GENERALORDER_4_12", "SN_TALK_QNO_TQ_GENERALORDER_4_15"],
        "SN_TALK_QNO_TQ_GENERALORDER_4_24", "SN_TALK_QNO_TQ_GENERALORDER_4_22", "SN_TALK_QNO_TQ_GENERALORDER_4_23",
        ["SN_TALK_QNO_TQ_GENERALORDER_4_08", "SN_TALK_QNO_TQ_GENERALORDER_4_11", "SN_TALK_QNO_TQ_GENERALORDER_4_14", "SN_TALK_QNO_TQ_GENERALORDER_4_17"], false,
        ["SN_TALK_QNO_TQ_GENERALORDER_4_07", "SN_TALK_QNO_TQ_GENERALORDER_4_10", "SN_TALK_QNO_TQ_GENERALORDER_4_13"],
        "SN_TALK_QNO_TQ_GENERALORDER_4_16", QuestTqPoint.General);

    /// <summary>
    /// vf55 (0x8D4DF0): CQNO_TQ_ORNAMENT_4's set-up with the general's texts (no item registered,
    /// the deliver chat _21). Without the instance world (or one not of type 1) 0 before the
    /// handler and the mission. The stores in the binary's order.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_GENERALORDER_3");
        cond.Flags |= 1;
        cond.PartyLevel = 90;
        cond.MinLevel = 88;
        cond.Flags |= 0x10000;
        DivideType = 0;
        RetryAfterDrop = 1;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_GENARAL";
        By56C = 1;
        if (HelpersTQB.FindInstanceWorld(game, "INS_QNO_TQ_GENERALORDER_4", true) is not { } world)
            return 0;
        HelpersTQB.RegisterInstance(game, this, Ns, world, new OnSetupInstanceHandler(game, Ns));
        Npcs2.Add("NPC_CH_GENARAL");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_TQ_GENERALORDER_4_01",
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_TQ_EASTGUARDIAN";
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_CH_GENARAL_QS";
        TalkProgress = "SN_TALK_QNO_TQ_GENERALORDER_4_01";
        TalkAccept = "SN_TALK_QNO_TQ_GENERALORDER_4_02";
        TalkNoReward = "SN_TALK_QNO_TQ_GENERALORDER_4_03";
        TalkCannot = "SN_TALK_QNO_TQ_GENERALORDER_4_04";
        TalkFail = "SN_TALK_QNO_TQ_GENERALORDER_4_05";
        TalkReward = "SN_TALK_QNO_TQ_GENERALORDER_4_18";
        ChatDeliver = "SN_TALK_QNO_TQ_GENERALORDER_4_21";
        ChatComplete = "SN_TALK_QNO_TQ_GENERALORDER_4_19";
        TalkParty = "SN_TALK_QNO_TQ_GENERALORDER_4_26";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf24 (0x8D5150; the player, the monster last; CQNO_EU_EASTEU_21::OnEvent04 without the item
    /// removal): the event result info cleared; in a valid party the kill missions (kind 2): a
    /// counted kill marks the missions (100, saved), completes the quest and updates the result
    /// of mission kind 4. 0 without quest data or party, else 1.
    /// </summary>
    /// <remarks>The original returns the handler vector's address (1 here).</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        for (int i = 0; i < MissionHandlerList.Count; ++i)
        {
            QuestMission mission = Missions[i];
            if (mission.Kind != QuestMissionKind.KillMonster)
                continue;
            if (MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other) == 0)
                continue;
            new BasicQuestData(entry.Data).MissionMask = 100;
            pc.SaveQuestNow(game, ID);
            CheckComplete(game, pc, 0, 1, null, 0);
            UpdateMissionResult(game, pc, 4, mission.Index, 1);
        }
        return 1;
    }

    /// <summary>
    /// vf22 (0x8D52F0; the NPC, the player last). Kind 0: status 4 the progress page 1; running
    /// with a reward the pay step 1, saved, the reward window (page 3) or the fail text (page 0);
    /// without one in a valid party (slot 90) the party leader gets "_25" when the start state is
    /// 5 (page 0), else page 20 with "_27" (the answers "_28" / COMMON_DENY; saved); another
    /// member "_30" (page 0); no party info "_26" (page 2); an invalid party the party text (page
    /// 2). Kind 1: the spots. Kind 2, status 4: page 1 accepts (answer 5), page 2 closes.
    /// Otherwise: pages 0 / 2 close and update the spots, page 3 pays, page 10 gives the items
    /// again, page 20 with the answer 5 enters the instance (slot 104) in a shared party (else the
    /// party text, page 2), another answer "_29" (page 0); then the menu closed, COMMON_END after
    /// a pay and the spots.
    /// </summary>
    /// <remarks>The binary does not check the quest data of the pay step 1 of kind 0 (0 here without it).</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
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
                if (HasReward(game, pc) != 0)
                {
                    if (pc.GetQuestData(ID) is not { } entry)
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
                if (CheckParty(game, pc) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkParty, 0, 1, handler);
                }
                bool? bLeader = HelpersTQB.IsPartyLeader(pc);
                if (bLeader == null)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_GENERALORDER_4_26", 0, 1, handler);
                }
                if (bLeader == false)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_GENERALORDER_4_30", 0, 1, handler);
                }
                if (GetStartState(game, pc, 1) == 5)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_GENERALORDER_4_25", 0, 1, handler);
                }
                menu.Page = 20;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_GENERALORDER_4_27", AnswersPage20, 2, handler);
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
            if (menu.Page == 1)
            {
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
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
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
                bPaid = HelpersTQB.PayPage3(game, this, pc, obj);
                break;
            case 10:
                if (GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
            case 20:
                if (menu.Response != 5)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_GENERALORDER_4_29", 0, 1, handler);
                }
                if (IsInSharedParty(game, pc) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkParty, 0, 1, handler);
                }
                pc.TerminateMenu(game);
                return EnterInstance(game, pc);
        }
        return HelpersTQB.EndTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>vf103 (0x8D5920; CQNO_RM_OLDWOMAN_6::CreateInstance's copy): QuestScript::CreatePartyInstance, 31 minutes, the members' quest data first, no item test.</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1860000, "SN_TALK_QNO_TQ_GENERALORDER_4_36", null, true) ? 1 : 0;

    /// <summary>vf104 (0x8D5BB0, group Q081): QuestScript::LeaderRaiseInstance ("_21" not the leader, "_26" no shared party).</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.LeaderRaiseInstance(game, this, pc, "SN_TALK_QNO_TQ_GENERALORDER_4_21", "SN_TALK_QNO_TQ_GENERALORDER_4_26");

    /// <summary>Slot 23 (sub_8B5F90, folded; QNO_EU_EASTEU_21.cpp): QuestScript::StampDayThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.StampDayThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;
}
