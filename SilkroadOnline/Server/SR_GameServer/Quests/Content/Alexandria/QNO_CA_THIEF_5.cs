using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_THIEF_5 (QNO_CA_THIEF_5.cpp, C136 porter, chunk 135; object g_QNO_CA_THIEF_5 0xD48610,
/// dynamic initializer sub_8C5E90, template Q001): after QNO_CA_THIEF_4, level 21 (party level
/// 32) at NPC_CA_SPECIAL; one gather mission (kind 1): ten ITEM_QNO_CA_THIEF_5_01 from
/// MOB_CA_PERYTON (10 %). The offer has two choices (_02 / _04): the answer 5 opens the quest
/// with "_03" and reopens QNO_CA_THIEF_6_2, the other one with "_05" and QNO_CA_THIEF_6_1 (the
/// choice is kept in the quest data's m_w0C: 1 / 2). The drop moves the chosen follow-up quest
/// back to status 4.
/// </summary>
public sealed class QNO_CA_THIEF_5() : BasicQuest("QNO_CA_THIEF_5")
{
    private const string Next1 = "QNO_CA_THIEF_6_1";
    private const string Next2 = "QNO_CA_THIEF_6_2";

    private static readonly string[] Choices = ["SN_TALK_QNO_CA_THIEF_5_02", "SN_TALK_QNO_CA_THIEF_5_04"];

    /// <summary>vf55 (0x8C5F00): the stores in the binary's order (no party condition flag), then the reward: 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_THIEF_5::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_THIEF_4");
        cond.Flags |= 1;
        cond.PartyLevel = 32;
        cond.MinLevel = 21;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CA_SPECIAL";
        Npcs2.Add("NPC_CA_SPECIAL");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CA_SPECIAL",
            Contents = "SN_CON_QNO_CA_THIEF_5",
            ItemNeed = 10,
            ItemCodeName = "ITEM_QNO_CA_THIEF_5_01",
        };
        gather.DropRatios[0] = 10.0f;
        gather.Monsters[0] = "MOB_CA_PERYTON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_CA_SPECIAL_QS";
        TalkProgress = "SN_TALK_QNO_CA_THIEF_5_01";
        TalkAccept = "SN_TALK_QNO_CA_THIEF_5_02";
        TalkNoReward = "SN_TALK_QNO_CA_THIEF_5_06";
        TalkCannot = "SN_TALK_QNO_CA_THIEF_5_07";
        TalkFail = "SN_TALK_QNO_CA_THIEF_5_08";
        TalkReward = "SN_TALK_QNO_CA_THIEF_5_09";
        ChatComplete = "SN_TALK_QNO_CA_THIEF_5_10";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8C6180; the NPC, event, the answer kind, the player; from the asm). Handler 0 for
    /// every page. Kind 0: status 4 the progress text with the two choices _02 / _04 (page 1);
    /// running (1 / 7 / 8): the first talk only marks Started (not saved), closes the menu and
    /// updates the spots, later ones the reward window (the pay step 1 saved; page 4) or the
    /// cannot / fail text (page 0); status 2 the reward window (page 4). Kind 1: page 2 / 20 store
    /// the choice 1 / 2 in m_w0C (saved) and close the menu; then the spots. Kind 2, status 4: page
    /// 1 keeps the choice (answer 5: page 2, "_03", QNO_CA_THIEF_6_2; else page 20, "_05",
    /// QNO_CA_THIEF_6_1; the text is stored in TalkAccept of the shared quest object), prepares and
    /// starts the quest with that text, then a closed follow-up quest with quest data goes to
    /// status 5 (saved); page 2 closes. Kind 2 otherwise: page 2 / 20 as kind 1, page 4 pays (step
    /// 1, slot 65 with 1; the logs), every other page closes (the end chat after a pay) and
    /// updates the spots.
    /// </summary>
    /// <remarks>
    /// The original does not test the quest data read at the start (NULL is dereferenced); the
    /// paths that write it return 0 here without it. Not ready: eax is not set (0 here).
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
                return pc.ShowMenu(ID, 4, TalkProgress ?? string.Empty, Choices, 2, handler, null, 0);
            }
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
            {
                if (entry == null)
                    return 0;
                BasicQuestData data = new(entry.Data);
                if (data.Started != 1)
                {
                    data.Started = 1;
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                data.PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                menu.Page = 4;
                return nResult;
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 4;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
        {
            if (menu.Page == 2 || menu.Page == 20)
            {
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).W0C = (ushort)(menu.Page == 2 ? 1 : 2);
                pc.SaveQuestNow(game, ID);
                pc.TerminateMenu(game);
            }
            return UpdateSpots(game, pc, obj);
        }
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 2)
            {
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            if (menu.Page != 1)
                return unchecked((int)(menu.Page - 2));
            string next;
            if (menu.Response == 5)
            {
                menu.Page = 2;
                next = Next2;
                TalkAccept = "SN_TALK_QNO_CA_THIEF_5_03";
            }
            else
            {
                menu.Page = 20;
                next = Next1;
                TalkAccept = "SN_TALK_QNO_CA_THIEF_5_05";
            }
            if (pc.PrepareQuestData(game, ID) == 1)
            {
                StartQuest(game, pc);
                QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            }
            uint dwNext = game.Quests.Server.GetQuestIDByCodeName(next);
            int nPrepared = pc.PrepareClosedQuestData(game, dwNext);
            if (nPrepared != 1)
                return nPrepared;
            if (pc.GetQuestData(dwNext) == null)
                return 0;
            pc.UpdateQuestStatus(game, dwNext, 5, false, true);
            return pc.SaveQuestNow(game, dwNext) ? 1 : 0;
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 2:
            case 20:
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).W0C = (ushort)(menu.Page == 2 ? 1 : 2);
                pc.SaveQuestNow(game, ID);
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 4:
                if (pc.GetQuestData(ID) is { } payEntry)
                {
                    new BasicQuestData(payEntry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (PayQuest(game, pc, obj, 1) != 0)
                        bPaid = true;
                    else
                        game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
                }
                break;
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf63 (0x8C6640; nArg is not read): CQNO_KT_SMITH_2::DropQuest's loop (a ready quest
    /// unregisters the handlers of the gather (kind 1: the events 4, 9, 15, 21, 32, 33, 59, then
    /// every stack of the item taken; a failed deletion asserts and ends the slot) and kill (kind 2:
    /// event 4) missions; another kind asserts and the loop goes on) and the achievement
    /// (CountAchievement). Then the follow-up quest by the choice in m_w0C: 1 QNO_CA_THIEF_6_2, 2
    /// QNO_CA_THIEF_6_1, 0 the first of the two with quest data (6_1 first; none: the slot ends
    /// without the status change, 0; an unknown code name asserts). The follow-up quest goes back to
    /// status 4, this quest to status 6, both saved, logged 202. 0.
    /// </summary>
    /// <remarks>
    /// The original reads the quest data and the volatile handlers without a test (NULL reads);
    /// without quest data the handlers (kept in the quest entry here) are not unregistered and the
    /// slot returns 0 before the choice. The handler sets of the kinds 1 / 2 are
    /// UnregisterMissionHandler's (the same events).
    /// </remarks>
    public override int DropQuest(Game game, PlayerCharacter pc, int nArg)
    {
        QuestEntry? entry = pc.GetQuestData(ID);
        if (Ready != 0)
        {
            foreach (QuestMission head in Missions)
            {
                if (head.Kind == QuestMissionKind.GatherFromMonster)
                {
                    if (entry != null)
                        UnregisterMissionHandler(pc, QuestMissionKind.GatherFromMonster, entry);
                    string? item = (head as QuestMission1)?.ItemCodeName;
                    int nTotal = pc.InquireSameItem(game, 0, item, 2, -1, true);
                    while (nTotal > 0)
                    {
                        int nCount = pc.InquireSameItem(game, 0, item, 1, -1, true);
                        if (nCount == 0)
                            break;
                        int nSlot = pc.InquireSameItem(game, 0, item, 0, -1, true);
                        InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, 0);
                        if (wResult != 1)
                        {
                            Diagnostics.AssertFail("CQNO_CA_THIEF_5::DropQuest: the deletion of " + item);
                            return 0;
                        }
                        nTotal -= nCount;
                    }
                }
                else if (head.Kind == QuestMissionKind.KillMonster)
                {
                    if (entry != null)
                        UnregisterMissionHandler(pc, QuestMissionKind.KillMonster, entry);
                }
                else
                {
                    Diagnostics.AssertFail("CQNO_CA_THIEF_5::DropQuest: mission kind " + head.Kind);
                }
            }
        }
        if (Condition?.CountAchievement == 1)
            pc.AddQuestAchievementCount(game, ID);
        if (entry == null)
            return 0;
        QuestServer server = game.Quests.Server;
        uint dwNext;
        ushort wChoice = new BasicQuestData(entry.Data).W0C;
        if (wChoice == 0)
        {
            dwNext = server.GetQuestIDByCodeName(Next1);
            if (dwNext == 0)
            {
                Diagnostics.AssertFail("CQNO_CA_THIEF_5::DropQuest: no quest " + Next1);
                return 0;
            }
            if (pc.GetQuestData(dwNext) == null)
            {
                dwNext = server.GetQuestIDByCodeName(Next2);
                if (dwNext == 0)
                {
                    Diagnostics.AssertFail("CQNO_CA_THIEF_5::DropQuest: no quest " + Next2);
                    return 0;
                }
                if (pc.GetQuestData(dwNext) == null)
                    return 0;
            }
        }
        else
        {
            string? next = wChoice == 1 ? Next2 : wChoice == 2 ? Next1 : null;
            dwNext = next != null ? server.GetQuestIDByCodeName(next) : 0;
            if (dwNext == 0)
            {
                Diagnostics.AssertFail("CQNO_CA_THIEF_5::DropQuest: the follow-up quest of choice " + wChoice);
                return 0;
            }
        }
        pc.UpdateQuestStatus(game, dwNext, 4, false, true);
        pc.SaveQuestNow(game, dwNext);
        pc.UpdateQuestStatus(game, ID, 6, false, true);
        pc.SaveQuestNow(game, ID);
        server.LogChar(pc, 202, ID, 0);
        return 0;
    }
}
