using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// sQHwan16Text (QHwan16.h; the macros QHWAN16_TEXT / QHWAN16_TEXT_EX): the texts of a HWAN_1_6 /
/// HWAN_2_6 quest. The titles are "SN_&lt;NPC&gt;_QS", the contents "SN_CON_&lt;quest&gt;", the talks
/// "SN_TALK_&lt;quest&gt;_01 .. 10".
/// </summary>
/// <param name="QuestName">Quest: the code name the texts are built from.</param>
/// <param name="PreQuest">pszPreQuest.</param>
/// <param name="FirstNpc">pszFirstNPC: gives the quest.</param>
/// <param name="SecondNpc">pszSecondNPC: takes the item.</param>
/// <param name="EU">bEU: the second NPC goes into m_vecNPC2 (else m_vecMissionNPC).</param>
/// <param name="Level">nLevel: the level and party level (95; HWAN_2_6 100).</param>
/// <param name="Item">pszItem: the delivered item.</param>
/// <param name="FifthTalk">bFifthTalk: m_adwC0[4] set (1_6) or not (2_6).</param>
/// <param name="MissionHandler">bMissionHandler: the inventory-full page with the mission's m_adw93[10] (else m_adwNPCHandler01[1]).</param>
/// <param name="HwanLevel">dwHwanLevel: the argument of slot 197 (UpdateHwanLevel).</param>
public sealed record QHwan16Text(string QuestName, string PreQuest, string FirstNpc, string SecondNpc, bool EU,
                                 int Level, string Item, bool FifthTalk, bool MissionHandler, byte HwanLevel)
{
    /// <summary>QHWAN16_TEXT: level 95, the item ITEM_QNO_CH_HWAN_1_5_02, the fifth talk, bMissionHandler = EU, the Hwan level 1.</summary>
    public static QHwan16Text Hwan16(string questName, string preQuest, string firstNpc, string secondNpc, bool bEU) =>
        new(questName, preQuest, firstNpc, secondNpc, bEU, 95, "ITEM_QNO_CH_HWAN_1_5_02", true, bEU, 1);

    /// <summary>pszFirstTitle "SN_&lt;FirstNPC&gt;_QS".</summary>
    public string FirstTitle { get; } = "SN_" + FirstNpc + "_QS";
    /// <summary>pszSecondTitle "SN_&lt;SecondNPC&gt;_QS".</summary>
    public string SecondTitle { get; } = "SN_" + SecondNpc + "_QS";
    /// <summary>pszContents "SN_CON_&lt;quest&gt;".</summary>
    public string Contents { get; } = "SN_CON_" + QuestName;
    /// <summary>apszTalk[n] (1 .. 10; [0] is NULL).</summary>
    public string?[] Talk { get; } = QHwan131Text.MakeTalk(QuestName, 10);
}

/// <summary>
/// CQHwan16&lt;TQuest&gt; (QHwan16.h / QHwan16.inl, C135; C140 the HWAN_2_6 fields): the shape of
/// QNO_CH_HWAN_1_6 / QNO_EU_HWAN_1_6 / QNO_CH_HWAN_2_6 / QNO_EU_HWAN_2_6. After the pre-quest the
/// first NPC gives the quest and the second NPC takes the item (a deliver mission with two talk
/// pages and the pay of the quest in slot 103).
/// </summary>
public abstract class QHwan16 : BasicQuest, IQuestDeliverTalk
{
    /// <summary>The answers { "SN_TALK_COMMON_OK", "SN_TALK_COMMON_REWARD" } (two, the count passed is 1).</summary>
    private static readonly string[] OkReward = ["SN_TALK_COMMON_OK", "SN_TALK_COMMON_REWARD"];

    /// <summary>The quest with its code name and texts (TQuest::s_Text).</summary>
    protected QHwan16(string codeName, QHwan16Text text) : base(codeName) => Text = text;

    /// <summary>TQuest::s_Text.</summary>
    public QHwan16Text Text { get; }

    /// <summary>
    /// vf22 (CH sub_8F8610, EU sub_90B7C0; folded with the HWAN_2_6 quests): QuestScript::DeliverTalkAt
    /// with the second NPC.
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.DeliverTalkAt(game, this, Text.SecondNpc, obj, nEvent, nKind, pc, base.OnEvent01) : 0;

    /// <summary>
    /// vf55 (CH_1_6 0x8F8380 / EU_1_6 0x8FFA60 / CH_2_6 0x905820 / EU_2_6 0x90B530). The stores in the
    /// binary's order: the deliver mission (kind 3) takes the item at the second NPC (the reward
    /// window flag m_by110), two talk pages (m_byBF 2: _06, then _08 with the answers _07 / _09).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        QHwan16Text t = Text;
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQHwan16::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= 1;
        cond.PartyLevel = unchecked((uint)t.Level);
        cond.MinLevel = t.Level;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = t.FirstNpc;
        npcList.Npcs[1] = t.SecondNpc;
        if (t.EU)
            Npcs2.Add(t.SecondNpc);
        else
            MissionNpcs.Add(t.SecondNpc);
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = t.SecondNpc,
            Contents = t.Contents,
            PayFlag = 1,
            DeliverCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = t.Item;
        deliver.Talks[0] = t.Talk[6];
        deliver.Talks[1] = t.Talk[8];
        deliver.Talks[2] = t.Talk[8];
        deliver.Talks[3] = t.Talk[8];
        if (t.FifthTalk)
            deliver.Talks[4] = t.Talk[8];
        deliver.TalkCount = 2;
        deliver.DeliverTalks[0] = t.Talk[7];
        deliver.DeliverTalks[1] = t.Talk[9];
        Missions.Add(deliver);
        TalkMenuTitles[0] = t.FirstTitle;
        TalkMenuTitles[1] = t.SecondTitle;
        TalkProgress = t.Talk[1];
        TalkAccept = t.Talk[2];
        TalkNoReward = t.Talk[3];
        TalkCannot = t.Talk[4];
        TalkFail = t.Talk[5];
        ChatDeliver = t.Talk[10];
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf103 (CH_1_6 0x8F8700 / EU_1_6 0x8FFCF0 / sub_905AB0 of the HWAN_2_6 quests): a copy of
    /// CMissionDeliverItem::OnEvent01 with the pay of the quest. The menus carry the quest's ID and the
    /// second NPC's handler (the inventory-full page: the mission's quest and, with
    /// <see cref="QHwan16Text.MissionHandler"/>, the mission's handler m_adw93[10]); kind 0 has no
    /// reward-window branch; kind 2 has only the page 40 flow (another page: 21): past the last page
    /// (page 20) a mission without m_dw10C ends at once; else the free slots are tested, the items of
    /// list 1 taken (m_dw111), nothing given, the quest data m_bStarted 2 (saved), the completion
    /// checked (slot 69 with 0), the pay step 1 (saved) and the quest paid at the NPC (slot 65 with 1:
    /// COMMON_END, the menu closed, the spots; else the pay log); then the Hwan level is updated (slot
    /// 197 with <see cref="QHwan16Text.HwanLevel"/>), the menu closed and 1 returned.
    /// </summary>
    /// <remarks>The single-answer menus of the pages build a one-element list per call.</remarks>
    public int DeliverTalk(Game game, QuestMission3 mission, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        QuestMission3 p = mission;
        if (pc.GetQuestStatus(p.QuestID) == 4)
            return 0;
        if (pc.GetQuestData(p.QuestID) is not { } entry)
            return 0;
        if (QuestServer.CompareText(CodeNameOf(npc) ?? string.Empty, p.NpcCodeName ?? string.Empty) != 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        bool bResult = true;
        QuestEventRegistration? second = NpcHandlers01[1];
        if (nKind == 0)
        {
            for (int i = 0; i < p.DeliverCount; ++i)
            {
                if (pc.InquireSameItem(game, 0, p.DeliverItems[i], 2, 0, true) < p.DeliverItemCounts[i])
                    bResult = false;
            }
            for (int i = 0; i < p.Deliver2Count; ++i)
            {
                if (pc.InquireSameItem(game, 0, p.Deliver2Items[i], 2, 0, true) == p.Deliver2ItemCounts[i])
                    bResult = false;
            }
            if (new BasicQuestData(entry.Data).Started == 1 && bResult)
            {
                menu.Page = 10;
                if (p.TalkCount != 0)
                {
                    menu.Page = 40;
                    menu.Flag = 1;
                    pc.ShowMenu(ID, 4, p.Talks[0] ?? string.Empty, [p.TalkAt(10) ?? string.Empty], 1, second, null, 0);
                    return 0;
                }
                // two answers, the count pushed is 1
                pc.ShowMenu(ID, 4, p.Talks[0] ?? string.Empty, OkReward, 1, second, null, 0);
            }
            else
            {
                menu.Page = 9;
                pc.ShowMenu(ID, 4, p.Talks[1] ?? string.Empty, HelpersHWAN.AnswerOK, 1, second, null, 0);
            }
            return 0;
        }
        if (nKind != 2)
            return 0;
        if (menu.Page != 40)
        {
            menu.Page = 21;
            return 0;
        }
        byte byPage = menu.Flag;
        if (byPage != p.TalkCount)
        {
            if (byPage >= p.TalkCount)
            {
                Diagnostics.AssertFail("CQHwan16::DeliverTalk: page " + byPage);
                return 0;
            }
            ++byPage;
            menu.Flag = byPage;
            menu.Page = 40;
            pc.ShowMenu(ID, 4, p.TalkAt(byPage) ?? string.Empty, [p.TalkAt(9 + byPage) ?? string.Empty], 1, second, null, 0);
            return 0;
        }
        menu.Page = 20;
        if (p.Dw10C != 0)
        {
            if (pc.FindEmptySlotNum(0, out _) < p.Deliver2Count - p.DeliverCount && p.Talks[2] != null)
            {
                menu.Page = 9;
                QuestEventRegistration? handler = Text.MissionHandler ? p.NpcHandler : second;
                pc.ShowMenu(p.QuestID, 4, p.Talks[2]!, HelpersHWAN.AnswerOK, 1, handler, null, 0);
                return 0;
            }
            menu.Page = 20;
            if (p.Dw111 != 0)
            {
                for (int i = 0; i < p.DeliverCount; ++i)
                {
                    int nHave = pc.InquireSameItem(game, 0, p.DeliverItems[i], 0, 0, true);
                    if (QuestScriptUtil.DeleteItem(game, pc, unchecked((byte)nHave), p.DeliverItemCounts[i], 0) != 1)
                    {
                        new BasicQuestData(entry.Data).Started = 1;
                        return 0;
                    }
                }
            }
            new BasicQuestData(entry.Data).Started = 2;
            pc.SaveQuestNow(game, ID);
            CheckComplete(game, pc, 0, 0, null, 0);
            new BasicQuestData(entry.Data).PayStep = 1;
            pc.SaveQuestNow(game, ID);
            if (PayQuest(game, pc, npc, 1) != 0)
            {
                pc.SendQuestEventMessage("SN_TALK_COMMON_END");
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
            }
            else
            {
                HelpersHWAN.LogPayFailed(game, this, pc);
            }
        }
        pc.UpdateHwanLevel(game, Text.HwanLevel);
        pc.TerminateMenu(game);
        return 1;
    }
}
