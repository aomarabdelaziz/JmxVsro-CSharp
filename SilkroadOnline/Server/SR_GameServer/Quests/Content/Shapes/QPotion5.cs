using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// sQPotion5Text (QPotion5.h, C134): the texts and code names of a POTION_5 quest (the
/// QNO_CH_POTION_5 values in the comments).
/// </summary>
/// <param name="Npc">pszNPC: "NPC_CH_POTION" (EUROPE_3: "NPC_CH_EUROPE").</param>
/// <param name="Contents">apszContents[3]: "SN_CON_QNO_CH_POTION_5_01" .. "_03".</param>
/// <param name="Monsters">apszMonster[3]: the monster of each gather mission.</param>
/// <param name="Items">apszItem[3]: the gathered items.</param>
/// <param name="Gifts">apszGift[3]: the daily items _04 .. _06.</param>
/// <param name="Title">pszTitle: the talk menu title.</param>
/// <param name="Accept">pszAccept: also m_pszTalkAccept.</param>
/// <param name="Complete">pszComplete: m_pszChatComplete.</param>
/// <param name="First">pszFirst: the offer before the first achievement.</param>
/// <param name="FirstAnswer">pszFirstAnswer: the answer of page 10; null: the offer is page 1 (EUROPE_3).</param>
/// <param name="Intro">pszIntro: page 10 -> 1 (EUROPE_3: null, no page 10).</param>
/// <param name="NoAccept">pszNoAccept: page 1 without the answer 5.</param>
/// <param name="NoReward">pszNoReward: running without the reward.</param>
/// <param name="CannotPay">pszCannotPay: CanPayQuest failed.</param>
/// <param name="Reward">pszReward: the reward window (running).</param>
/// <param name="Reward2">pszReward2: the reward window (status 2).</param>
/// <param name="SameDay">pszSameDay: the items were given today.</param>
/// <param name="Given">pszGiven: the daily items given.</param>
/// <param name="NoSlot">pszNoSlot: the daily items do not fit.</param>
/// <param name="PageBeforeReward2">bPageBeforeReward2: page 3 stored before the status 2 reward window (CH_POTION_5) or after it (EUROPE_3).</param>
public sealed record QPotion5Text(
    string Npc, string[] Contents, string[] Monsters, string[] Items, string[] Gifts, string Title,
    string Accept, string Complete, string First, string? FirstAnswer, string? Intro, string NoAccept,
    string NoReward, string CannotPay, string Reward, string Reward2, string SameDay, string Given,
    string NoSlot, bool PageBeforeReward2);

/// <summary>
/// CQPotion5&lt;TQuest&gt; (QPotion5.h/.inl, C134): the shape of QNO_CH_POTION_5 and QNO_CH_EUROPE_3
/// (the binary has the same code twice, groups Q064 .. Q066 and the two slots 22): a repeatable quest
/// of one NPC after QNO_CH_LOTTERY_1 without an achievement of QNO_CH_LOTTERY_2 (level 25, party level
/// 35), three gather missions (100 items each; drop ratio 50 / 50 / 100). Once the quest was achieved
/// the NPC gives the three daily items once a game day (the WORD m_w06 of the quest data). The quest
/// supplies its texts (<see cref="Text"/>, the template's TQuest::s_Text).
/// </summary>
public abstract class QPotion5(string codeName) : BasicQuest(codeName)
{
    /// <summary>TQuest::s_Text: the texts of the quest.</summary>
    protected abstract QPotion5Text Text { get; }

    /// <summary>
    /// vf55 (group Q064; CH 0x890930 / EU 0x891750): the stores in the binary's order; the three
    /// gather missions in a loop over m_dw484 (3); the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        QPotion5Text t = Text;
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQPotion5::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        Repeatable = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 35;
        cond.MinLevel = 25;
        PreQuests.Add("QNO_CH_LOTTERY_1");
        NoAchievementQuests.Add("QNO_CH_LOTTERY_2");
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = t.Npc;
        Npcs2.Add(t.Npc);
        RewardChoices = 3;
        for (int i = 0; i < (int)RewardChoices; ++i)
        {
            QuestMission1 gather = new()
            {
                Server = game.Quests.Server,
                Index = (byte)i,
                QuestID = ID,
                NpcCodeName = t.Npc,
                Contents = t.Contents[i],
                ItemCodeName = t.Items[i],
                MonsterCount = 1,
                ItemNeed = 100,
            };
            gather.Monsters[0] = t.Monsters[i];
            gather.DropRatios[0] = i == 2 ? 100.0f : 50.0f;
            Missions.Add(gather);
        }
        TalkMenuTitle = t.Title;
        TalkAccept = t.Accept;
        ChatComplete = t.Complete;
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (CH 0x890C60 / EU 0x891A80; the NPC, the event, the kind, the player). One NPC (handler
    /// 0). Kind 0: status 4 without an achievement the offer (CH: page 10 with the first answer, EU:
    /// page 1 with accept / deny); with one, page 2 and once a game day (m_w06 against GetGameDay)
    /// the daily items (slot 103 tests them, the "given" text first, then slot 104 gives them (a
    /// failure asserts), the day stored and saved); otherwise the "same day" / "no slot" texts.
    /// Running: the first talk only marks the data started (closes the menu, the spots); then without
    /// the reward the "no reward" text (page 0), else saved and the reward window (page 3) when
    /// CanPayQuest passes or there is no fail text, else the "cannot pay" text (page 0). Status 2: the
    /// reward window (page 3). Kind 1: the menu closed, the spots. Kind 2, status 4: page 1 accepts
    /// (answer 5: the quest started, the accept text; else the "no accept" text; page 2 both), page 2
    /// closes, page 10 (CH) shows the intro (page 1). Otherwise page 0 closes, page 3 pays (pay step
    /// 1, the day stored, saved, slot 65 with 0; logged on failures); then the menu closed,
    /// COMMON_END after a pay (m_dw48C) and the spots. The last call's result (the binary returns
    /// void).
    /// </summary>
    /// <remarks>
    /// Without a player 0. The original reads the quest data without a NULL check (status 4 with an
    /// achievement, and running): without it this asserts and returns 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QPotion5Text t = Text;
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
                    if (t.FirstAnswer != null)
                    {
                        menu.Page = 10;
                        return QuestScriptUtil.ShowMenu(pc, ID, t.First, [t.FirstAnswer], 1, handler);
                    }
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, ID, t.First, Answers, 1, 2, handler);
                }
                menu.Page = 2;
                if (entry == null)
                    return NoQuestData();
                BasicQuestData data = new(entry.Data);
                ushort wDay = unchecked((ushort)game.Quests.Server.GetGameDay());
                if (wDay == data.W06)
                    return QuestScriptUtil.ShowMenu(pc, ID, t.SameDay, Answers, 0, 1, handler);
                if (!CanGiveDailyItems(game, pc))
                    return QuestScriptUtil.ShowMenu(pc, ID, t.NoSlot, Answers, 0, 1, handler);
                QuestScriptUtil.ShowMenu(pc, ID, t.Given, Answers, 0, 1, handler);
                if (!GiveDailyItems(game, pc))
                    Diagnostics.AssertFail("CQPotion5::OnEvent01: GiveDailyItems");
                data.W06 = wDay;
                return pc.SaveQuestNow(game, ID) ? 1 : 0;
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (entry == null)
                    return NoQuestData();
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
                    return QuestScriptUtil.ShowMenu(pc, ID, t.NoReward, Answers, 0, 1, handler);
                }
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0 && TalkFail != null)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, t.CannotPay, Answers, 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(ID, 4, t.Reward, handler);
                menu.Page = 3;
                return nResult;
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            if (t.PageBeforeReward2)
                menu.Page = 3;
            int nResult2 = pc.ShowRewardWindow(ID, 4, t.Reward2, handler);
            menu.Page = 3;
            return nResult2;
        }
        if (nKind == 1)
        {
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, ID, t.NoAccept, Answers, 0, 1, handler);
                int nResult = pc.PrepareQuestData(game, ID);
                if (nResult != 1)
                    return nResult;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, ID, t.Accept, Answers, 0, 1, handler);
            }
            if (menu.Page == 2)
            {
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            if (menu.Page == 10 && t.Intro != null)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, t.Intro, Answers, 1, 2, handler);
            }
            return 0;
        }
        bool bPaid = false;
        if (menu.Page == 0)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (menu.Page == 3)
        {
            if (pc.GetQuestData(ID) is { } pay)
            {
                BasicQuestData payData = new(pay.Data);
                payData.PayStep = 1;
                payData.W06 = unchecked((ushort)game.Quests.Server.GetGameDay());
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 0) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
            }
            else
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf103 (group Q065; CH 0x891190 / EU 0x891F50): three of each daily item in test runs
    /// (AddItem_EXT mode 1; the result must be 1), then at least three free slots.
    /// </summary>
    public virtual bool CanGiveDailyItems(Game game, PlayerCharacter pc)
    {
        foreach (string gift in Text.Gifts)
        {
            pc.AddItemExt(game, 0, gift, 3, out ushort wResult, 0, 0, 1, 0, true);
            if (wResult != 1)
                return false;
        }
        return pc.FindEmptySlotNum(0, out _) >= 3;
    }

    /// <summary>
    /// vf104 (group Q066; CH 0x891260 / EU 0x892020): three of each daily item given; false at the
    /// first failed AddItem_EXT.
    /// </summary>
    public virtual bool GiveDailyItems(Game game, PlayerCharacter pc)
    {
        foreach (string gift in Text.Gifts)
        {
            pc.AddItemExt(game, 0, gift, 3, out ushort wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
                return false;
        }
        return true;
    }

    // Deviation: the original reads the quest data through NULL; this asserts and returns 0.
    private int NoQuestData()
    {
        Diagnostics.AssertFail("CQPotion5::OnEvent01: no quest data of " + CodeName);
        return 0;
    }
}
