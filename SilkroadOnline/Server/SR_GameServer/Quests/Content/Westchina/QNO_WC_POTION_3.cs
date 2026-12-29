using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_POTION_3 (QNO_WC_POTION_3.h/.cpp; the global g_QNO_WC_POTION_3 0xD33B30, dynamic
/// initializer sub_895DD0, template Q001; C134): after QNO_WC_POTION_2 (level 22, party level 32)
/// at NPC_WC_POTION; the accept gives ITEM_QNO_WC_POTION_3_01 / _02 (one each), which are delivered
/// to NPC_CH_ACCESSORY (kind 3); the delivery closes the quest at once (one achievement, status 4,
/// CloseQuest). A dropped quest may start again. Own slots 103 / 104.
/// </summary>
public sealed class QNO_WC_POTION_3() : BasicQuest("QNO_WC_POTION_3"), IQuestTwoNpcTalk
{
    /// <summary>
    /// vf55 (0x895E40): the quest lists flag, the achievement limit 1, the pre-quest
    /// QNO_WC_POTION_2 (count 1), level 22 (party level 32), the NPCs NPC_WC_POTION /
    /// NPC_CH_ACCESSORY, RetryAfterDrop, the mission NPC NPC_CH_ACCESSORY, one reward choice, the
    /// deliver mission (one each of _01 / _02 to NPC_CH_ACCESSORY; the talks
    /// SN_TALK_QNO_WC_POTION_3_15 / SN_TALK_QNO_WC_ACCESSORY_3_10; the pay flag 1, m_dw111 0), the
    /// talk menu titles and texts, then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_POTION_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_WC_POTION_2");
        PreQuestCounts[0] = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 32;
        cond.MinLevel = 22;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_WC_POTION";
        npcList.Npcs[1] = "NPC_CH_ACCESSORY";
        RetryAfterDrop = 1;
        MissionNpcs.Add("NPC_CH_ACCESSORY");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_ACCESSORY",
            Contents = "SN_CON_QNO_WC_POTION_3",
            DeliverCount = 2,
            PayFlag = 1,
            Dw111 = 0,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItemCounts[1] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_WC_POTION_3_01";
        deliver.DeliverItems[1] = "ITEM_QNO_WC_POTION_3_02";
        deliver.Talks[0] = "SN_TALK_QNO_WC_POTION_3_15";
        deliver.Talks[1] = "SN_TALK_QNO_WC_ACCESSORY_3_10";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_WC_POTION_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_ACCESSORY_QS";
        TalkAccept = "SN_TALK_QNO_WC_POTION_3_03";
        TalkFail = "SN_TALK_QNO_WC_POTION_3_06";
        ChatDeliver = "SN_TALK_QNO_WC_POTION_3_07";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (sub_8E6440, folded; QNO_TQ_BAEKRYOUNG_16.cpp's .obj): <see cref="QuestScriptUtil.TwoNPCTalk"/> (103 / 104).</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.TwoNPCTalk(game, this, obj, nEvent, nKind, other);

    /// <summary>
    /// vf103 (0x8960A0): the talk of NPC_WC_POTION (the offer and the accept), handler 0. Kind 0:
    /// status 4 the offer "_01" with NEXT (page 10); running: the first talk only marks the data
    /// started (menu closed, spots), later "_05" with OK (page 0); status 2 "_05" with REWARD (page
    /// 0). Kind 1: the menu closed, the spots. Kind 2 (status 4 only; else page 0 closes): page 10
    /// the offer "_02" with ACCEPT / DENY (page 1); page 1 with the answer 5 gives the deliver items
    /// (slot 83, handler 0, kinds 1: given -> the deliver chat, 2 -> page 2 and the end), then the
    /// quest started and "_03"; another answer "_04" (page 2); page 2 closes, the spots and slot 69.
    /// </summary>
    /// <remarks>
    /// The binary returns void: the last call's result here (0 on the paths that end on a test). The
    /// achievement count is asked and not read (not asked here). A running quest without quest data
    /// (the original dereferences it) gives 0.
    /// </remarks>
    public int OnFirstNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? data = pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_3_01", Answers, 4, 1, handler);
            }
            int nFirstAnswer;
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (data == null)
                    return 0;
                BasicQuestData quest = new(data.Data);
                if (quest.Started != 1)
                {
                    quest.Started = 1;
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                }
                nFirstAnswer = 0;
            }
            else
            {
                if (pc.GetQuestStatus(ID) != 2)
                    return 0;
                nFirstAnswer = 5;
            }
            menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_3_05", Answers, nFirstAnswer, 1, handler);
        }
        if (nKind == 1)
        {
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) != 4)
        {
            if (menu.Page != 0)
                return 0;
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        switch (menu.Page)
        {
            case 1:
            {
                if (menu.Response != 5)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_3_04", Answers, 0, 1, handler);
                }
                menu.Page = 0;
                byte byResult = GiveMissionItems(game, pc, handler, 1);
                if (byResult == 1)
                {
                    pc.SendQuestEventMessage(ChatDeliver);
                }
                else if (byResult == 2)
                {
                    menu.Page = 2;
                    return 0;
                }
                int nResult = pc.PrepareQuestData(game, ID);
                if (nResult != 1)
                    return nResult;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_3_03", Answers, 0, 1, handler);
            }
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                return CheckComplete(game, pc, 0, 0, null, 0);
            case 10:
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_POTION_3_02", Answers, 1, 2, handler);
            default:
                return 0;
        }
    }

    /// <summary>
    /// vf104 (0x896360): the talk of NPC_CH_ACCESSORY (the delivery). The first deliver mission
    /// (kind 3) gets the handler of its NPC (NpcHandlers01[Index + 1] into +0BB) and the event; a
    /// delivery that pays (the pay flag 1) sends "SN_TALK_QNO_WC_POTION_3_16", counts one
    /// achievement, sets status 4 (1, 1), saves, closes the quest (slot 62), the menu and updates
    /// the spots.
    /// </summary>
    /// <remarks>
    /// The binary returns void: the last call's result here (0 where it ends on a test). The menu
    /// context and the quest data are asked and not read (not asked here).
    /// </remarks>
    public int OnSecondNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        int nMission = 0;
        for (; nMission < MissionHandlerList.Count && nMission < Missions.Count; ++nMission)
        {
            if (Missions[nMission].Kind == QuestMissionKind.DeliverItem)
                break;
        }
        if (nMission >= MissionHandlerList.Count || nMission >= Missions.Count ||
            Missions[nMission] is not QuestMission3 mission)
            return 0;
        mission.NpcHandler = NpcHandlers01[mission.Index + 1];
        if (MissionHandlerList[nMission].OnEvent(game, mission, npc, nEvent, nKind, pc) == 0)
            return 0;
        if (mission.PayFlag != 1)
            return 0;
        pc.SendQuestEventMessage("SN_TALK_QNO_WC_POTION_3_16");
        pc.AddQuestAchievementCount(game, ID);
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        CloseQuest(game, pc);
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, npc);
    }
}
