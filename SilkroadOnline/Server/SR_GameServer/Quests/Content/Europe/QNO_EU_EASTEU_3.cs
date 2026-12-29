using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_3 (QNO_EU_EASTEU_3.cpp, C137; object g_QNO_EU_EASTEU_3 0xD3DC88, dynamic
/// initializer sub_8AAD20, template Q001): a repeatable quest (m_bRepeatable) after QNO_EU_EASTEU_2
/// while QNO_EU_EASTEU_1 runs (level 1, party level 11) at NPC_EU_UNION2: one gather mission (kind 1)
/// of 20 ITEM_QNO_EU_EASTEU_3_01 from MOB_EU_DOWB_CLON (20 %). After the first run the NPC gives ten
/// ITEM_QNO_EU_EASTEU_3_02 once a game day (page 20; the WORD m_w06 of the quest data).
/// </summary>
public sealed class QNO_EU_EASTEU_3() : BasicQuest("QNO_EU_EASTEU_3")
{
    /// <summary>The gift of the NPC (ten once a game day).</summary>
    private const string Gift = "ITEM_QNO_EU_EASTEU_3_02";

    /// <summary>The answer of the gift page.</summary>
    private static readonly string[] GiftAnswer = ["SN_TALK_QNO_EU_EASTEU_3_09"];

    /// <summary>vf55 (0x8AAD90): the stores in the binary's order; the reward (slot 95 with 0): 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        RunningQuests.Add("QNO_EU_EASTEU_1");
        PreQuests.Add("QNO_EU_EASTEU_2");
        Repeatable = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 11;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_UNION2";
        Npcs2.Add("NPC_EU_UNION2");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_UNION2",
            Contents = "SN_CON_QNO_EU_EASTEU_3",
            ItemNeed = 20,
            ItemCodeName = "ITEM_QNO_EU_EASTEU_3_01",
        };
        gather.DropRatios[0] = 20.0f;
        gather.Monsters[0] = "MOB_EU_DOWB_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_EU_UNION2_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_3_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_3_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_3_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_3_04";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_3_06";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_3_07";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_3_08";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8AB070; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 without an achievement m_pszTalkProgress with accept / deny (page 1); after one:
    /// holding a _02 "_11", the same game day as m_w06 "_12" (both page 2), else "_05" (the answer
    /// "_09", page 20); running (1 / 7 / 8): without a reward m_pszTalkCannot (page 0), else pay step
    /// 1, saved, then the reward window (page 3) or m_pszTalkFail (page 0); status 2 the reward window
    /// (page 3). Kind 1: the spots. Kind 2, status 4: page 1 accepts, page 2 closes, page 20 with a
    /// free slot: the game day into m_w06, saved, ten _02 given (another result asserts) and "_10",
    /// else "_06" (both page 2). Kind 2, another status: the pay talk.
    /// </summary>
    /// <remarks>
    /// The original writes the pay step and m_w06 through the quest data read at the start without a
    /// test; without the data nothing is written here. A NULL player: 0.
    /// </remarks>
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
                if (pc.GetQuestAchievementCount(ID) == 0)
                {
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
                }
                ushort wDay = HelpersEAST.GameDay(game);
                if (QuestScriptUtil.InquireItem(game, pc, Gift, 2, -1) != 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_3_11", 0, 1, handler);
                }
                if (pc.GetQuestData(ID) is { } entry && wDay == new BasicQuestData(entry.Data).W06)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_3_12", 0, 1, handler);
                }
                menu.Page = 20;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_EASTEU_3_05", GiftAnswer, 1, handler);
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
                case 20:
                {
                    if (pc.FindEmptySlotNum(0, out _) == 0)
                    {
                        menu.Page = 2;
                        return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_3_06", 0, 1, handler);
                    }
                    if (pc.GetQuestData(ID) is { } entry)
                        new BasicQuestData(entry.Data).W06 = HelpersEAST.GameDay(game);
                    pc.SaveQuestNow(game, ID);
                    pc.AddItemExt(game, 0, Gift, 10, out ushort wResult, 0, 0, 0, 0, true);
                    if (wResult != 1)
                        Diagnostics.AssertFail("QNO_EU_EASTEU_3::OnEvent01: AddItem_EXT " + Gift);
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_3_10", 0, 1, handler);
                }
                default:
                    return unchecked((int)(menu.Page - 20));
            }
        }
        return HelpersEAST.SimplePayTalk(game, this, pc, obj);
    }
}
