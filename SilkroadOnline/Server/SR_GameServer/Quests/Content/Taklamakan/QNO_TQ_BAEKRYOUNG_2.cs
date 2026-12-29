using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_2 (QNO_TQ_BAEKRYOUNG_2.cpp, C139 porter; object g_QNO_TQ_BAEKRYOUNG_2
/// 0xD524A8, dynamic initializer sub_8DFCC0, template Q001): after QNO_TQ_BAEKRYOUNG_1 (level 88,
/// party level 98): a dialog mission at NPC_CH_MOONSHADOW, started at NPC_CH_POTION (the texts are
/// spelt BAEKRYEONG).
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_2() : BasicQuest("QNO_TQ_BAEKRYOUNG_2")
{
    private static readonly string[] AnswersOffer = ["SN_TALK_QNO_TQ_BAEKRYEONG_2_02"];

    /// <summary>
    /// vf55 (0x8DFD30): the stores in the binary's order: the earlier quest, level 88 (party level
    /// 98), the two NPCs (the potion merchant offers, the mission is at NPC_CH_MOONSHADOW), one
    /// dialog mission, the menu titles and texts, then the reward (slot 95 with 0).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_1");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_POTION";
        npcList.Npcs[1] = "NPC_CH_MOONSHADOW";
        MissionNpcs.Add("NPC_CH_MOONSHADOW");
        Npcs2.Add("NPC_CH_POTION");
        RewardChoices = 1;
        QuestMission6 pMission = new() { Server = game.Quests.Server };
        pMission.QuestID = ID;
        pMission.Index = 0;
        pMission.NpcCodeName = "NPC_CH_MOONSHADOW";
        pMission.Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_2_01";
        pMission.PayFlag = 1;
        pMission.Talks[0] = "SN_TALK_QNO_TQ_BAEKRYEONG_2_07";
        Missions.Add(pMission);
        TalkMenuTitles[0] = "SN_NPC_CH_POTION_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_MOONSHADOW_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_2_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_2_04";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_2_05";
        TalkCannot = "SN_TALK_QNO_TQ_BAEKRYEONG_2_06";
        ChatDeliver = "SN_TALK_QNO_TQ_BAEKRYEONG_2_08";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8DFFD0; the NPC, the player last). Handler 0 for every page; the mission talks (slot
    /// 85) first (0 when they answer 0). Kind 0: status 4 the progress text with the one answer
    /// "_02" (page 10); running without a reward the "cannot" text (page 0), else the pay step 1
    /// (saved) and, like status 2, the reward window (page 3; no CanPayQuest test). Kind 1: the
    /// spots. Kind 2, status 4: page 10 the offer "_03" with accept / deny (page 1); page 1
    /// accepts (answer 5: prepared, started, the accept text; another answer the no-reward text;
    /// page 2); page 2 closes. Kind 2 otherwise: page 2 sends the deliver chat; pages 0 / 2 close
    /// the menu and update the spots twice, another page once (no pay page).
    /// </summary>
    /// <remarks>The binary does not check the quest data of the pay step (0 here without it).</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        if (OnMissionTalk(game, obj, nEvent, nKind, pc) == 0)
            return 0;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, TalkProgress, AnswersOffer, 1, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                if (pc.GetQuestData(ID) is not { } entry)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
            }
            else
            {
                byte byStatus = pc.GetQuestStatus(ID);
                if (byStatus != 2)
                    return byStatus;
            }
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
                    return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
                }
                case 2:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                case 10:
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_BAEKRYEONG_2_03", 1, 2, handler);
                default:
                    return unchecked((int)(menu.Page - 10));
            }
        }
        uint dwPage = menu.Page;
        if (dwPage == 0 || dwPage == 2)
        {
            if (dwPage == 2)
                pc.SendQuestEventMessage(ChatDeliver);
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, obj);
    }
}
