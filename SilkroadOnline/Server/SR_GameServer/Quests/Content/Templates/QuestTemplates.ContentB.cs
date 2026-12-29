using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Templates;

// The class macros of QuestTemplates.h the area ContentB adds (C140 porter: Q090 / Q091, the
// quests CQNO_CH_HWAN_1_3 and CQNO_EU_HWAN_1_3). The handler shapes are the QuestHandlers.*.cs
// classes.
public static partial class QuestTemplates
{
    /// <summary>
    /// Q090 (QUEST_HWAN_1_3_SETUP; CQNO_CH_HWAN_1_3 0x8F31A0, CQNO_EU_HWAN_1_3 0x8FAF70): SetupConfig
    /// of the Hwan 1_3 quests. The pre-quest <paramref name="preQuest"/> (achievement limit 1),
    /// PartyLevel / minimum level 95, the counted accept text, the NPCs <paramref name="giver"/> and
    /// NPC_CH_PRIEST (Npcs2), RewardChoices 1, one gather mission (kind 1): ITEM_QNO_CH_HWAN_1_3_01
    /// from three monsters (MOB_TQ_TOMBSTONEGHOST_CLON2 / _CLON / MOB_TQ_TOMBSTONEGHOST, 50 % each),
    /// one needed, paid at the priest (PayKind 0); the menu titles SN_&lt;giver&gt;_QS /
    /// SN_NPC_CH_PRIEST_QS and the talk texts SN_TALK_&lt;quest&gt;_01 .. 07, then the reward (slot
    /// 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>
    /// The stores are in the binary's order. Without the set-up blocks of slot 17 the set-up asserts
    /// and fails (0).
    /// </remarks>
    public static int SetupHwan13(Game game, BasicQuest quest, string questName, string preQuest, string giver)
    {
        if (quest.Condition is not { } cond || quest.NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QUEST_HWAN_1_3_SETUP: no set-up blocks " + quest.CodeName);
            return 0;
        }
        cond.Flags |= 2;
        quest.AchievementLimit = 1;
        quest.PreQuests.Add(preQuest);
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        cond.AcceptTextCounted = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = giver;
        npcList.Npcs[1] = "NPC_CH_PRIEST";
        quest.Npcs2.Add("NPC_CH_PRIEST");
        quest.RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            ItemNeed = 1,
            QuestID = quest.ID,
            Index = 0,
            NpcCodeName = "NPC_CH_PRIEST",
            Contents = "SN_CON_" + questName,
            MonsterCount = 3,
            PayKind = 0,
            ItemCodeName = "ITEM_QNO_CH_HWAN_1_3_01",
        };
        gather.DropRatios[0] = 50.0f;
        gather.DropRatios[1] = 50.0f;
        gather.DropRatios[2] = 50.0f;
        gather.Monsters[0] = "MOB_TQ_TOMBSTONEGHOST_CLON2";
        gather.Monsters[1] = "MOB_TQ_TOMBSTONEGHOST_CLON";
        gather.Monsters[2] = "MOB_TQ_TOMBSTONEGHOST";
        quest.Missions.Add(gather);
        quest.TalkMenuTitles[0] = "SN_" + giver + "_QS";
        quest.TalkMenuTitles[1] = "SN_NPC_CH_PRIEST_QS";
        quest.TalkProgress = "SN_TALK_" + questName + "_01";
        quest.TalkAccept = "SN_TALK_" + questName + "_02";
        quest.TalkNoReward = "SN_TALK_" + questName + "_03";
        quest.TalkCannot = "SN_TALK_" + questName + "_04";
        quest.TalkReward = "SN_TALK_" + questName + "_05";
        quest.ChatDeliver = "SN_TALK_" + questName + "_06";
        quest.ChatComplete = "SN_TALK_" + questName + "_07";
        return quest.LoadReward(game, quest.ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Q091 (QUEST_HWAN_1_3_TALK; CQNO_CH_HWAN_1_3 0x8F3460, CQNO_EU_HWAN_1_3 0x8FB230): slot 22
    /// (OnEvent01; the NPC, the event, the answer kind, the player). The quest data is read once
    /// (unused). Kind 0: status 4 the progress page 1 (two answers from ACCEPT); running at
    /// <paramref name="giver"/> the "cannot" text (page 2), at another NPC holding
    /// ITEM_QNO_CH_HWAN_1_3_01 with a reward the reward window (page 3, handler 1), else page 2
    /// without a menu (0); status 2 the reward window; another status is returned. Kind 1: the
    /// spots. Kind 2, status 4: page 1 with the answer 5 gives the mission items (kinds 8: result 2
    /// ends), prepares the quest data, starts it with the accept text (saved when there is data) and
    /// sends the deliver text; another answer the no-reward text; page 2 closes and updates the
    /// spots. Kind 2 otherwise: page 2 closes (and the spots), page 3 pays (step 1, slot 65 with 1;
    /// the logs as in the item quests); then the menu closes, COMMON_END after a pay (m_dw48C) and
    /// the spots. 0 when not ready.
    /// </summary>
    /// <remarks>
    /// The binary returns void: the result is the last call's (the status / kind / page values it
    /// leaves otherwise). Without the player: 0.
    /// </remarks>
    public static int Hwan13Talk(Game game, BasicQuest quest, GameObject? npc, int nKind, object? other, string giver)
    {
        if (quest.Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc)
            return 0;
        uint dwID = quest.ID;
        QuestMenuContext context = pc.Menu;
        pc.GetQuestData(dwID);
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(dwID) == 4)
            {
                context.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkProgress, 1, 2, quest.NpcHandlers01[0]);
            }
            if (pc.GetQuestStatus(dwID) == 1 || pc.GetQuestStatus(dwID) == 7 || pc.GetQuestStatus(dwID) == 8)
            {
                if (Engine.QuestServer.CompareText(giver, BasicQuest.CodeNameOf(npc) ?? string.Empty) == 0)
                {
                    context.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkCannot, 0, 1, quest.NpcHandlers01[0]);
                }
                if ((uint)QuestScriptUtil.InquireItem(game, pc, "ITEM_QNO_CH_HWAN_1_3_01", 2, -1) < 1 ||
                    quest.HasReward(game, pc) == 0)
                {
                    context.Page = 2;
                    return 0;
                }
            }
            else
            {
                byte byStatus = pc.GetQuestStatus(dwID);
                if (byStatus != 2)
                    return byStatus;
            }
            context.Page = 3;
            return pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, quest.NpcHandlers01[1]);
        }
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(dwID) == 4)
        {
            if (context.Page == 1)
            {
                int nAnswer = (int)context.Response - 5;
                context.Page = 2;
                if (nAnswer != 0)
                    return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkNoReward, 0, 1, quest.NpcHandlers01[0]);
                byte byKinds = quest.GetMissionKinds(pc);
                if ((byKinds & 8) != 0 && quest.GiveMissionItems(game, pc, quest.NpcHandlers01[0], byKinds) == 2)
                    return 2;
                if (pc.PrepareQuestData(game, dwID) == 1)
                {
                    quest.StartQuest(game, pc);
                    QuestScriptUtil.ShowMenu(pc, quest, quest.TalkAccept, 0, 1, quest.NpcHandlers01[0]);
                    if (pc.GetQuestData(dwID) != null)
                        pc.SaveQuestNow(game, dwID);
                }
                return pc.SendQuestEventMessage(quest.ChatDeliver) ? 1 : 0;
            }
            if (context.Page != 2)
                return (int)(context.Page - 2);
            pc.TerminateMenu(game);
            return quest.UpdateSpots(game, pc, npc);
        }
        bool bPaid = false;
        if (context.Page == 2)
        {
            pc.TerminateMenu(game);
            quest.UpdateSpots(game, pc, npc);
        }
        else if (context.Page == 3)
        {
            if (pc.GetQuestData(dwID) is { } entry)
            {
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, dwID);
                if (quest.PayQuest(game, pc, npc, 1) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{dwID}] -> {pc.Name}");
            }
            else
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{dwID}] - >{pc.Name}");
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && quest.Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return quest.UpdateSpots(game, pc, npc);
    }
}
