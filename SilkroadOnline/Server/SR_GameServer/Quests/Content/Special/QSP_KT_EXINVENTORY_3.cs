using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_KT_EXINVENTORY_3 (QSP_KT_EXINVENTORY_3.h/.cpp; the global g_QSP_KT_EXINVENTORY_3 0xD4D818,
/// dynamic initializer sub_8CF5A0, C139 porter): the extra-inventory quest of NPC_KT_ACCESSORY.
/// SetupConfig vf55 0x8CF610 (<see cref="QspExInventoryQuest"/>): after QSP_WC_EXINVENTORY_2 or
/// QSP_CA_EXINVENTORY_2 (any), level 60, country 3, 30 ITEM_QSP_KT_EXINVENTORY_3_01 from
/// MOB_KK_GWHITESPIDER (drop ratio 10), the reward text _06. The reward costs 10000 gold (slot 22).
/// </summary>
public sealed class QSP_KT_EXINVENTORY_3() : QspExInventoryQuest("QSP_KT_EXINVENTORY_3", null,
    ["QSP_WC_EXINVENTORY_2", "QSP_CA_EXINVENTORY_2"], 60, 3, "NPC_KT_ACCESSORY", 10.0f, "MOB_KK_GWHITESPIDER", 30, 6)
{
    /// <summary>The gold the reward costs.</summary>
    private const int RewardGold = 10000;

    /// <summary>
    /// vf22 (0x8CF8F0; C139 porter, from the asm): CBasicQuest::OnEvent01 without the script, the
    /// NPC index (handler 0 always) and the daily-count test, plus the gold: a running quest with a
    /// reward and a player with less than 10000 gold gets "SN_TALK_QSP_KT_EXINVENTORY_3_05" (page 0)
    /// before the pay step is set; a paid reward (page 3, slot 65) takes 10000 gold (OffsetGold
    /// -10000, 1, 1, 1) and backs the player up (128). Pages 0 and 2 close the menu and update the
    /// spots twice (the case body, then the common tail).
    /// </summary>
    /// <remarks>
    /// The original reads the quest data at the start without a NULL check (the pay step of a
    /// running quest); without it the pay step is not set here. Without the player 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? data = pc.GetQuestData(ID);
        if (OnMissionTalk(game, obj, nEvent, nKind, pc) == 0)
            return 0;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
            return OnTalkAnswer(game, pc, obj, handler);
        if (nKind != 0)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (Condition is not { } cond)
                return 0;
            if (cond.RepeatMax > 0 && cond.RepeatLeft == 0)
            {
                menu.Page = 2;
                return ShowQuestMenu(pc, TalkRepeat, 0, 1, handler);
            }
            if (DivideType == 1 && CheckParty(game, pc) == 0)
            {
                menu.Page = 2;
                return ShowQuestMenu(pc, TalkParty, 0, 1, handler);
            }
            menu.Page = 1;
            if (cond.AcceptTextCounted == 1 && pc.GetQuestAchievementCount(ID) != 0)
                return ShowQuestMenu(pc, TalkStarted, 1, 2, handler);
            return ShowQuestMenu(pc, TalkProgress, 1, 2, handler);
        }
        if (QuestScriptUtil.IsInProgress(pc, ID))
        {
            if (HasReward(game, pc) == 0)
            {
                menu.Page = 0;
                return ShowQuestMenu(pc, TalkCannot, 0, 1, handler);
            }
            if (pc.CompareGold(RewardGold) < 0)
            {
                menu.Page = 0;
                return ShowQuestMenu(pc, "SN_TALK_QSP_KT_EXINVENTORY_3_05", 0, 1, handler);
            }
            if (data != null)
                new BasicQuestData(data.Data).PayStep = 1;
            pc.SaveQuestNow(game, ID);
            if (CanPayQuest(game, pc) == 0)
            {
                menu.Page = 0;
                return ShowQuestMenu(pc, TalkFail, 0, 1, handler);
            }
            int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
            menu.Page = 3;
            return nResult;
        }
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 2)
            return byStatus;
        menu.Page = 3;
        return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
    }

    // The answer part (kind 2) of vf22.
    private int OnTalkAnswer(Game game, PlayerCharacter pc, GameObject? npc, QuestEventRegistration? handler)
    {
        QuestMenuContext menu = pc.Menu;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return ShowQuestMenu(pc, TalkNoReward, 0, 1, handler);
                byte byKinds = GetMissionKinds(pc);
                bool bDeliver = (byKinds & 1) != 0;
                if ((byKinds & 1) != 0 || (byKinds & 0xA) != 0)
                {
                    byte byResult = GiveMissionItems(game, pc, handler, byKinds);
                    if (byResult == 1)
                    {
                        if (bDeliver && ChatDeliver != null)
                            pc.SendQuestEventMessage(ChatDeliver);
                    }
                    else if (byResult == 2)
                    {
                        return 2;
                    }
                }
                int nPrepared = pc.PrepareQuestData(game, ID);
                if (nPrepared != 1)
                    return nPrepared;
                StartQuest(game, pc);
                return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
            }
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                break;
            case 3:
                if (pc.GetQuestData(ID) is not { } payData)
                {
                    // %s for the code name (as CBasicQuest::OnEvent01)
                    game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
                    break;
                }
                new BasicQuestData(payData.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, npc, 1) != 0)
                {
                    bPaid = true;
                    pc.QuestOffsetGold(game, -RewardGold, 1, 1, 1);
                    game.BackupPlayer(pc, 128);
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                }
                break;
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, npc);
    }
}
