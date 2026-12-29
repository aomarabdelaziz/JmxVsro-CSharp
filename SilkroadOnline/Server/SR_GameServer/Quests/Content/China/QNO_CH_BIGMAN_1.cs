using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_BIGMAN_1 (QNO_CH_BIGMAN_1.h/.cpp, C130; the global g_QNO_CH_BIGMAN_1 0xD31A20, dynamic
/// initializer sub_8933F0, template Q001): the gambling quest of NPC_CH_BIGMAN (QNO_CH_LOTTERY_2
/// running, level 25): the player bets the lottery items (ITEM_QNO_CH_EUROPE_3_04 .. _06,
/// ITEM_QNO_CH_POTION_5_04 .. _06; each has a value 10 .. 60) until their sum hits a random target
/// (150 .. 200 in steps of 10); a hit with ITEM_QNO_WC_FERRY4_1_01 mutates it into
/// ITEM_QNO_CH_BIGMAN_1_01 (or buys it for 50000 gold) and completes QNO_CH_LOTTERY_2's step.
/// </summary>
/// <remarks>
/// As in the original the bet state lives in the quest object (+0x574 ..), not per player: every
/// player of the quest shares it.
/// </remarks>
public sealed class QNO_CH_BIGMAN_1() : BasicQuest("QNO_CH_BIGMAN_1")
{
    private const string Ferry = "ITEM_QNO_WC_FERRY4_1_01";
    private const string Prize = "ITEM_QNO_CH_BIGMAN_1_01";
    private const string Lottery = "QNO_CH_LOTTERY_2";

    private static readonly (string Item, string Answer, int Value)[] s_bet =
    [
        ("ITEM_QNO_CH_EUROPE_3_04", "SN_TALK_QNO_CH_BIGMAN_1_02", 10),
        ("ITEM_QNO_CH_EUROPE_3_05", "SN_TALK_QNO_CH_BIGMAN_1_03", 20),
        ("ITEM_QNO_CH_EUROPE_3_06", "SN_TALK_QNO_CH_BIGMAN_1_04", 40),
        ("ITEM_QNO_CH_POTION_5_04", "SN_TALK_QNO_CH_BIGMAN_1_05", 30),
        ("ITEM_QNO_CH_POTION_5_05", "SN_TALK_QNO_CH_BIGMAN_1_06", 50),
        ("ITEM_QNO_CH_POTION_5_06", "SN_TALK_QNO_CH_BIGMAN_1_07", 60),
    ];

    private static readonly string[] s_allBetItems =
    [
        "ITEM_QNO_CH_EUROPE_3_04", "ITEM_QNO_CH_EUROPE_3_05", "ITEM_QNO_CH_EUROPE_3_06",
        "ITEM_QNO_CH_POTION_5_04", "ITEM_QNO_CH_POTION_5_05", "ITEM_QNO_CH_POTION_5_06",
    ];

    private static readonly string[] s_betText =
    [
        "SN_TALK_QNO_CH_BIGMAN_1_36", "SN_TALK_QNO_CH_BIGMAN_1_37",
        "SN_TALK_QNO_CH_BIGMAN_1_38", "SN_TALK_QNO_CH_BIGMAN_1_39",
        "SN_TALK_QNO_CH_BIGMAN_1_40", "SN_TALK_QNO_CH_BIGMAN_1_41",
    ];

    private static readonly string[] s_ferryAnswers = ["SN_TALK_QNO_CH_BIGMAN_1_26", "SN_TALK_QNO_CH_BIGMAN_1_27"];
    private static readonly string[] s_buyAnswers = ["SN_TALK_QNO_CH_BIGMAN_1_29", "SN_TALK_QNO_CH_BIGMAN_1_31"];

    /// <summary>+574 m_nBetAnswerCount: the answers in <see cref="BetAnswers"/>.</summary>
    public int BetAnswerCount { get; private set; }
    /// <summary>+578 m_anBetValue[6]: the value of each answer.</summary>
    public int[] BetValues { get; } = new int[6];
    /// <summary>+590 m_nBetSum: the values bet this round.</summary>
    public int BetSum { get; private set; }
    /// <summary>+594 m_nBetTarget: 10 * (15 .. 20).</summary>
    public int BetTarget { get; private set; }
    /// <summary>+598 m_apszBetAnswer[7]: the answer texts (six items and "_15").</summary>
    public string?[] BetAnswers { get; } = new string?[7];

    /// <summary>vf55 (0x893460): the stores in the binary's order; the reward (slot 95 with 0): 1 when it loaded.</summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_BIGMAN_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        RunningQuests.Add(Lottery);
        cond.Flags |= 1;
        cond.PartyLevel = 35;
        cond.MinLevel = 25;
        cond.Flags |= 4;
        cond.AnyItems.Add("ITEM_QNO_CH_POTION_5_04");
        cond.AnyItems.Add("ITEM_QNO_CH_POTION_5_05");
        cond.AnyItems.Add("ITEM_QNO_CH_POTION_5_06");
        cond.AnyItems.Add("ITEM_QNO_CH_EUROPE_3_04");
        cond.AnyItems.Add("ITEM_QNO_CH_EUROPE_3_05");
        cond.AnyItems.Add("ITEM_QNO_CH_EUROPE_3_06");
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_BIGMAN";
        TalkMenuTitle = "SN_NPC_CH_BIGMAN_QS";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf103 (0x8937A0): the bet answers built from the lottery items the player holds
    /// (InquireSameItem 2, 0). <paramref name="bContinue"/> 0: a new round (the sum 0, the target
    /// 10 * (rand() % 6 + 15)); 1: the answer "_15" appended. The last InquireSameItem's result, or
    /// with <paramref name="bContinue"/> the count before "_15" was added.
    /// </summary>
    public int BuildBetAnswers(Game game, PlayerCharacter pc, byte bContinue)
    {
        BetAnswerCount = 0;
        if (bContinue == 0)
        {
            BetSum = 0;
            BetTarget = 10 * (game.Quests.Server.Rand() % 6 + 15);
        }
        int nResult = 0;
        foreach ((string item, string answer, int value) in s_bet)
        {
            nResult = QuestScriptUtil.InquireItem(game, pc, item, 2, 0);
            if (nResult != 0)
            {
                BetAnswers[BetAnswerCount] = answer;
                BetValues[BetAnswerCount++] = value;
            }
        }
        if (bContinue != 0)
        {
            nResult = BetAnswerCount;
            BetAnswers[nResult] = "SN_TALK_QNO_CH_BIGMAN_1_15";
            ++BetAnswerCount;
        }
        return nResult;
    }

    /// <summary>
    /// vf104 (0x8939A0): one piece of the lottery item of the value taken (InquireSameItem 0, -1;
    /// DelItem_EXT): true when it gave 1. Another value asserts and gives true.
    /// </summary>
    public static bool TakeBetItem(Game game, PlayerCharacter pc, int nValue)
    {
        string item;
        switch (nValue)
        {
            case 10: item = "ITEM_QNO_CH_EUROPE_3_04"; break;
            case 20: item = "ITEM_QNO_CH_EUROPE_3_05"; break;
            case 30: item = "ITEM_QNO_CH_POTION_5_04"; break;
            case 40: item = "ITEM_QNO_CH_EUROPE_3_06"; break;
            case 50: item = "ITEM_QNO_CH_POTION_5_05"; break;
            case 60: item = "ITEM_QNO_CH_POTION_5_06"; break;
            default:
                Diagnostics.AssertFail("CQNO_CH_BIGMAN_1::TakeBetItem: value " + nValue);
                return true;
        }
        int nSlot = QuestScriptUtil.InquireItem(game, pc, item, 0, -1);
        return QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 0) == 1;
    }

    /// <summary>
    /// vf105 (0x893B20): every stack of the six lottery items taken (per item the total, then the
    /// count of a stack and its slot deleted while it is above 0); false when a deletion fails.
    /// </summary>
    public static bool TakeAllBetItems(Game game, PlayerCharacter pc)
    {
        foreach (string item in s_allBetItems)
        {
            for (int nTotal = QuestScriptUtil.InquireItem(game, pc, item, 2, -1); nTotal > 0;)
            {
                int nCount = QuestScriptUtil.InquireItem(game, pc, item, 1, -1);
                if (nCount == 0)
                    break;
                int nSlot = QuestScriptUtil.InquireItem(game, pc, item, 0, -1);
                if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nCount, 0) != 1)
                    return false;
                nTotal -= nCount;
            }
        }
        return true;
    }

    /// <summary>
    /// The success tail of the pages 1 and 3 (inlined twice in vf22): "_33", the quest closed when
    /// SaveClearQuestNow succeeds (the achievement counted, saved, slot 62), then QNO_CH_LOTTERY_2's
    /// quest data gets the reward key 1, its contents string, the status 8 and the save.
    /// </summary>
    /// <remarks>Without the lottery quest data the update asserts and is skipped (the original stores to address 3).</remarks>
    private void CompleteLotteryStep(Game game, PlayerCharacter pc)
    {
        pc.SendQuestEventMessage("SN_TALK_QNO_CH_BIGMAN_1_33");
        if (pc.SaveClearQuestNow(game, ID) != 0)
        {
            pc.AddQuestAchievementCount(game, ID);
            pc.SaveQuestNow(game, ID);
            CloseQuest(game, pc);
        }
        uint dwLottery = game.Quests.Server.GetQuestIDByCodeName(Lottery);
        if (pc.GetQuestData(dwLottery) is not { } entry)
        {
            Diagnostics.AssertFail("CQNO_CH_BIGMAN_1: no QNO_CH_LOTTERY_2 quest data");
            return;
        }
        new BasicQuestData(entry.Data).RewardKey = 1;
        pc.UpdateQuestContentsString(game, dwLottery, 1, "SN_CON_QNO_CH_LOTTERY_2", 0, 0, 0, 0, 1, false);
        pc.UpdateQuestStatus(game, dwLottery, 8, true, true);
        pc.SaveQuestNow(game, dwLottery);
    }

    /// <summary>
    /// vf22 (0x893C20; the NPC, the event, the kind, the player). One NPC (handler 0). Kind 0
    /// (status 4, or 2 after an assert): a new round (slot 103 with 0), page 10 with the bet answers.
    /// Kind 1: the menu closed and the spots. Kind 2 with status 4, by the page: 10 bets the answer's
    /// value (page 20 "_08", or page 2 "_32" when the item could not be taken); 20: the last answer
    /// stops (the sum on the target: page 1 "_25" with the ferry item, page 3 "_28" to buy; else page 2
    /// "_16"), another bets its value ("_36" .. "_41" below the target, "_17" on it, page 2 "_32"
    /// above it or when not taken); 1: the answer 5 mutates the ferry item into the prize (a failure is
    /// logged, closed, the spots), "_42" after the success tail and slot 105; 3: the answer 5 buys the
    /// prize ("_30" without the gold, "_35" when not given), "_42" after the success tail and slot 105;
    /// 2: "_34", closed, the spots; 11: closed, the spots. Pages 1 / 3 without the answer 5 and pages
    /// 10 / 20 with an answer outside the bet values: "_34", closed, the spots. The last call's result
    /// (the binary returns void).
    /// </summary>
    /// <remarks>
    /// Without a player 0. The original asks for the quest data and does not read it (left out). A
    /// failed TakeAllBetItems asserts (0).
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) != 4)
            {
                byte byStatus0 = pc.GetQuestStatus(ID);
                if (byStatus0 != 2)
                    return byStatus0;
                Diagnostics.AssertFail("CQNO_CH_BIGMAN_1::OnEvent01: status 2");
            }
            menu.Page = 10;
            BuildBetAnswers(game, pc, 0);
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_01", BetAnswers, 0, BetAnswerCount, handler);
        }
        if (nKind == 1)
        {
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        if (nKind != 2)
            return 0;
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 4)
            return byStatus;
        switch (menu.Page)
        {
            case 1:
            {
                if (menu.Response != 5)
                    break;
                int nSlot = QuestScriptUtil.InquireItem(game, pc, Ferry, 0, 0);
                if (pc.MutateItemAt(game, unchecked((byte)nSlot), Prize) == 0)
                {
                    game.Quests.Server.Log(0x2000001, $"Item Mutate fail : {pc.Name}, {Ferry}[{nSlot}] -> {Prize}");
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                CompleteLotteryStep(game, pc);
                menu.Page = 11;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_42", Answers, 0, 1, handler);
                return TakeAllBetItemsChecked(game, pc);
            }
            case 2:
                pc.SendQuestEventMessage("SN_TALK_QNO_CH_BIGMAN_1_34");
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 3:
            {
                if (menu.Response != 5)
                    break;
                menu.Page = 11;
                if (pc.CompareGold(50000) < 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_30", Answers, 0, 1, handler);
                }
                pc.AddItemExt(game, 0, Prize, 1, out ushort wResult, 0, 0, 0, 0, true);
                if (wResult != 1)
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_35", Answers, 0, 1, handler);
                pc.QuestOffsetGold(game, -50000, 1, 1, 1);
                game.BackupPlayer(pc, 128);
                CompleteLotteryStep(game, pc);
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_42", Answers, 0, 1, handler);
                return TakeAllBetItemsChecked(game, pc);
            }
            case 10:
            {
                int nAnswer = unchecked((int)menu.Response) - 5;
                if (nAnswer < 0 || nAnswer >= 6)
                    break;
                int nValue = BetValues[nAnswer];
                BetSum += nValue;
                if (!TakeBetItem(game, pc, nValue))
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_32", Answers, 0, 1, handler);
                }
                BuildBetAnswers(game, pc, 1);
                menu.Page = 20;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_08", BetAnswers, 0, BetAnswerCount, handler);
            }
            case 11:
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 20:
            {
                int nIndex = unchecked((int)menu.Response) - 5;
                if (nIndex == BetAnswerCount - 1)
                {
                    if (BetTarget != BetSum)
                    {
                        menu.Page = 2;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_16", Answers, 0, 1, handler);
                    }
                    if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Ferry, 2, -1)) > 0)
                    {
                        menu.Page = 1;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_25", s_ferryAnswers, 0, 2, handler);
                    }
                    menu.Page = 3;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_28", s_buyAnswers, 0, 2, handler);
                }
                if (nIndex < 0 || nIndex >= 6)
                    break;
                BetSum += BetValues[nIndex];
                if (!TakeBetItem(game, pc, BetValues[nIndex]) || BetSum > BetTarget)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CH_BIGMAN_1_32", Answers, 0, 1, handler);
                }
                menu.Page = 20;
                BuildBetAnswers(game, pc, 1);
                string text = BetSum == BetTarget ? "SN_TALK_QNO_CH_BIGMAN_1_17" : s_betText[nIndex];
                return QuestScriptUtil.ShowMenu(pc, ID, text, BetAnswers, 0, BetAnswerCount, handler);
            }
            default:
                return 0;
        }
        pc.SendQuestEventMessage("SN_TALK_QNO_CH_BIGMAN_1_34");
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, obj);
    }

    // The tail of the pages 1 and 3: slot 105; a failure asserts (BSAssertFail's 0).
    private static int TakeAllBetItemsChecked(Game game, PlayerCharacter pc)
    {
        if (TakeAllBetItems(game, pc))
            return 1;
        Diagnostics.AssertFail("CQNO_CH_BIGMAN_1::OnEvent01: TakeAllBetItems");
        return 0;
    }
}
