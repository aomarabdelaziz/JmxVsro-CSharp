using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_4 (QNO_EU_EASTEU_4.cpp, C137; object g_QNO_EU_EASTEU_4 0xD3E200, dynamic
/// initializer sub_8AB6A0, template Q001): level 2 (party level 12) at NPC_EU_WITCH: one gather
/// mission (kind 1) of 35 ITEM_QNO_EU_EASTEU_4_01 from MOB_EU_KYKLOPES_CLON2 (25 %). The offer
/// starts with an intro page ("_01").
/// </summary>
public sealed class QNO_EU_EASTEU_4() : BasicQuest("QNO_EU_EASTEU_4")
{
    /// <summary>The answer of the intro page.</summary>
    private static readonly string[] IntroAnswer = ["SN_TALK_QNO_EU_EASTEU_4_02"];

    /// <summary>vf55 (0x8AB710): the stores in the binary's order; the reward (slot 95 with 0): 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 12;
        cond.MinLevel = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_EASTEU_4",
            ItemNeed = 35,
            ItemCodeName = "ITEM_QNO_EU_EASTEU_4_01",
        };
        gather.DropRatios[0] = 25.0f;
        gather.Monsters[0] = "MOB_EU_KYKLOPES_CLON2";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_4_03";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_4_04";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_4_05";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_4_06";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_4_07";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_4_08";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8AB930; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the intro "_01" (the answer "_02", page 3); running (1 / 7 / 8): without a reward
    /// m_pszTalkCannot (page 0), else pay step 1, saved, the reward window (page 3) or m_pszTalkFail
    /// (page 0); status 2 the reward window (page 3). Kind 1: the spots. Kind 2, status 4: page 3
    /// shows m_pszTalkProgress with accept / deny (page 1), page 1 accepts (m_pszChatDeliver is not
    /// set: NULL), page 2 closes. Kind 2, another status: the pay talk.
    /// </summary>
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
                menu.Page = 3;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_EASTEU_4_01", IntroAnswer, 1, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                return HelpersEAST.RewardOrFail(game, this, pc, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return HelpersEAST.RewardWindow(pc, this, handler);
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
                    return HelpersEAST.AcceptPage(game, this, pc, handler);
                case 2:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                case 3:
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
                default:
                    return unchecked((int)(menu.Page - 3));
            }
        }
        return HelpersEAST.SimplePayTalk(game, this, pc, obj);
    }
}
