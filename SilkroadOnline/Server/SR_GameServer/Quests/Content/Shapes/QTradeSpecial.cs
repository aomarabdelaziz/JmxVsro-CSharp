using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// sQTradeSpecialText (QTradeSpecial.h, C135): the texts of a special trade quest (the CH values in
/// the comments).
/// </summary>
/// <param name="FirstNpc">pszFirstNPC ("NPC_CH_SPECIAL2").</param>
/// <param name="SecondNpc">pszSecondNPC ("NPC_CH_KISAENG3").</param>
/// <param name="Mob">pszMob ("MOB_CH_WHITETIGER").</param>
/// <param name="FirstTitle">pszFirstTitle ("SN_NPC_CH_SPECIAL2_QS").</param>
/// <param name="SecondTitle">pszSecondTitle ("SN_NPC_CH_KISAENG3_QS").</param>
/// <param name="MinLevel">nMinLevel: 20 (WC 30, TK 60, RM 70, AM 20).</param>
/// <param name="AM">bAM: m_dwTalkMenuTitle and the free slot test of the accept.</param>
/// <param name="Contents">apszContents[2]: "SN_CON_&lt;quest&gt;_01" / "_02".</param>
/// <param name="Items">apszItem[2]: "ITEM_&lt;quest&gt;_01" / "_02".</param>
/// <param name="Talks">apszTalk[14]: [n] "SN_TALK_&lt;quest&gt;_&lt;nn&gt;" (1 .. 13; [0] null).</param>
public sealed record QTradeSpecialText(
    string FirstNpc, string SecondNpc, string Mob, string FirstTitle, string SecondTitle, int MinLevel, bool AM,
    string[] Contents, string[] Items, string?[] Talks)
{
    /// <summary>
    /// QTRADE_SPECIAL_TEXT (QTradeSpecial.h): the texts of a special trade quest from its code name
    /// and values (the macro's string pasting).
    /// </summary>
    public static QTradeSpecialText Make(string quest, string firstNpc, string secondNpc, string mob, int nLevel, bool bAM)
    {
        string?[] talks = new string?[14];
        for (int i = 1; i < 14; ++i)
            talks[i] = "SN_TALK_" + quest + "_" + i.ToString("D2");
        return new QTradeSpecialText(firstNpc, secondNpc, mob, "SN_" + firstNpc + "_QS", "SN_" + secondNpc + "_QS",
            nLevel, bAM, ["SN_CON_" + quest + "_01", "SN_CON_" + quest + "_02"],
            ["ITEM_" + quest + "_01", "ITEM_" + quest + "_02"], talks);
    }
}

/// <summary>
/// CQTradeSpecialBase / CQTradeSpecial&lt;TQuest&gt; (QTradeSpecial.h/.inl, C135): the shape of the
/// special trade quests QNO_TRADE_CH_SPECIAL2_1, _WC_SPECIAL2_1, _TK_SPECIAL_1, _RM_SPECIAL_1 and
/// _AM_SPECIAL_1 (the binary has the same code five times): the first NPC (the trade special NPC)
/// gives the quest, the second NPC takes ITEM_&lt;quest&gt;_01 (a deliver mission that gives
/// ITEM_&lt;quest&gt;_02), 20 kills of the quest's monster. The AM copy also stores the single NPC's talk
/// menu title and its accept tests a free inventory slot first. Slot 22 is Q018
/// (<see cref="QuestTemplates.TradeOnEvent01"/>). The quest supplies its texts (<see cref="Text"/>,
/// the template's TQuest::s_Text).
/// </summary>
public abstract class QTradeSpecial : BasicQuest
{
    private readonly Func<Game, PlayerCharacter, GameObject, int, int> _talkFirstNpc;
    private readonly Func<Game, GameObject, int, int, PlayerCharacter, int> _talkSecondNpc;

    /// <summary>CQTradeSpecial(pszCodeName): CBasicQuest's constructor.</summary>
    protected QTradeSpecial(string codeName) : base(codeName)
    {
        _talkFirstNpc = TalkFirstNPC;
        _talkSecondNpc = TalkSecondNPC;
    }

    /// <summary>TQuest::s_Text: the texts of the quest.</summary>
    protected abstract QTradeSpecialText Text { get; }

    /// <summary>
    /// vf55 (CH 0x8CB1D0 / WC 0x8CBDC0 / TK 0x8CCBA0 / RM 0x8CD790 / AM 0x8CE380): the stores in the
    /// binary's order: level, job 1 (equal), two NPCs, the deliver mission (kind 3: ITEM_01 to the
    /// second NPC, ITEM_02 given, the talks _09 .. _11) and 20 kills of the monster (kind 2, mission
    /// index 1); two reward choices; the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        QTradeSpecialText t = Text;
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTradeSpecial::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.MinLevel = t.MinLevel;
        cond.Flags |= 0x1000;
        cond.Job = 1;
        cond.JobEqual = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = t.FirstNpc;
        npcList.Npcs[1] = t.SecondNpc;
        MissionNpcs.Add(t.SecondNpc);
        Npcs2.Add(t.FirstNpc);
        RewardChoices = 2;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = t.SecondNpc,
            Contents = t.Contents[0],
            DeliverCount = 1,
            Deliver2Count = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = t.Items[0];
        deliver.Deliver2ItemCounts[0] = 1;
        deliver.Deliver2Items[0] = t.Items[1];
        deliver.Talks[0] = t.Talks[9];
        deliver.Talks[1] = t.Talks[10];
        deliver.Talks[2] = t.Talks[11];
        Missions.Add(deliver);
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = t.Contents[1],
            MonsterCount = 1,
            Dw149 = 20,
        };
        kill.Monsters[0] = t.Mob;
        Missions.Add(kill);
        TalkMenuTitles[0] = t.FirstTitle;
        if (t.AM)
            TalkMenuTitle = t.FirstTitle;
        TalkMenuTitles[1] = t.SecondTitle;
        TalkProgress = t.Talks[1];
        TalkAccept = t.Talks[2];
        TalkNoReward = t.Talks[3];
        TalkCannot = t.Talks[4];
        TalkFail = t.Talks[7];
        TalkReward = t.Talks[12];
        ChatComplete = t.Talks[13];
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>vf22 (Q018, CH 0x8CB810 / WC 0x8CC400 / TK 0x8CD1E0 / RM 0x8CDDD0 / AM 0x8CE9C0): <see cref="QuestTemplates.TradeOnEvent01"/>.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.TradeOnEvent01(game, this, obj, nEvent, nKind, other, _talkFirstNpc, _talkSecondNpc);

    /// <summary>
    /// vf70 (CH 0x8CB500 / WC 0x8CC0F0 / TK 0x8CCED0 / RM 0x8CDAC0 / AM 0x8CE6B0; the player, the NPC):
    /// CBasicQuest::UpdateSpots' shape: status 4: the start conditions (CanStart with 1, the level
    /// grade of the condition's MinLevel, not 4) or the quest's spots are removed; the first NPC gets
    /// mark 1 (not by level); another NPC gets 3 with a reward. Running (1, 7, 8) without an NPC: the
    /// spots removed. At the first NPC: 3 with a reward, else 2; at the second NPC the spot of
    /// m_apNPC[1]: 1 while the player holds ITEM_01, else 2; another NPC returns CompareText's result.
    /// Dropped (6) without RetryAfterDrop: status 4, saved, then mark 1 at the first NPC when the start
    /// conditions hold, else the spots removed.
    /// </summary>
    /// <remarks>
    /// Not ready: 0 (eax not set in the original). Where the original returns the first NPC: 1 when it
    /// is set, else 0. Without m_apNPC[1] (not NULL-checked in the binary) 0.
    /// </remarks>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0 || Condition is not { } cond || NpcList is not { } list)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)cond.MinLevel));
            if (CanStart(game, pc, npc, 1) == 0 || nGrade == 4)
                return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
            CharacterObject? first = Npcs[0];
            if (first != null && ReferenceEquals(first, npc))
                return unchecked((int)pc.RegisterSpotObject(game, ID, first.GameID, true, 1, true));
            if (npc == null || ReferenceEquals(first, npc))
                return first != null ? 1 : 0;
            if (HasReward(game, pc) == 0)
                return 0;
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 3, true));
        }
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8)
        {
            if (pc.GetQuestStatus(ID) == 6 && RetryAfterDrop == 0)
            {
                pc.UpdateQuestStatus(game, ID, 4, true, true);
                pc.SaveQuestNow(game, ID);
                int nGrade = QuestServer.GetLevelGrade(pc.Level, unchecked((byte)cond.MinLevel));
                if (CanStart(game, pc, npc, 1) != 0 && nGrade != 4 && Npcs[0] is { } first)
                    return unchecked((int)pc.RegisterSpotObject(game, ID, first.GameID, true, 1, true));
            }
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        }
        if (npc == null)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        string codeName = CodeNameOf(npc) ?? string.Empty;
        if (HasReward(game, pc) != 0)
        {
            if (QuestServer.CompareText(codeName, list.Npcs[0] ?? string.Empty) == 0)
                return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 3, true));
        }
        else if (QuestServer.CompareText(codeName, list.Npcs[0] ?? string.Empty) == 0)
        {
            return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, true, 2, true));
        }
        int nResult = QuestServer.CompareText(codeName, list.Npcs[1] ?? string.Empty);
        if (nResult != 0)
            return nResult;
        int nItems = pc.InquireSameItem(game, 0, Text.Items[0], 2, -1, true);
        if (Npcs[1] is not { } second)
            return 0;
        return unchecked((int)pc.RegisterSpotObject(game, ID, second.GameID, true, unchecked((uint)nItems) > 0 ? 1u : 2u, true));
    }

    /// <summary>
    /// TalkFirstNPC (CH sub_8CB8A0 / WC sub_8CC490 / TK sub_8CD270 / RM sub_8CDE60 / AM sub_8CEA50;
    /// the player, the NPC, the kind). Kind 0: status 4 the progress page 1 (two answers); running: a
    /// quest not started yet is marked started, the menu closed and the spots updated; else with the
    /// missions done the pay step 1 is saved and, when the quest can pay, the reward window (page 3),
    /// or "_08" (page 0); missions open: "_04" / "_05" / "_06" by the reward key bits 1 / 2 (page 0);
    /// status 2 the reward window (page 3). Kind 1: the spots. Kind 2, status 4: page 1 with the
    /// answer 5 (AM: a free inventory slot first, else "_11") gives the mission items (1), prepares the
    /// quest data and starts it with the accept text; another answer the no-reward text; page 2 closes
    /// and updates the spots. Kind 2 otherwise: page 3 pays (step 1, slot 65 with 1; logged on
    /// failures); then the menu closes, COMMON_END after a pay (m_dw48C) and the spots. The last
    /// call's result (or the status / kind - 2 / page - 2 the binary leaves).
    /// </summary>
    /// <remarks>A running quest without quest data (the original writes through NULL) returns 0.</remarks>
    public int TalkFirstNPC(Game game, PlayerCharacter pc, GameObject npc, int nKind)
    {
        QTradeSpecialText t = Text;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, TalkProgress, Answers, 1, 2, handler);
            }
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
            {
                if (pc.GetQuestData(ID) is not { } entry)
                    return 0;
                BasicQuestData data = new(entry.Data);
                if (data.Started != 1)
                {
                    data.Started = 1;
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                }
                if (HasReward(game, pc) != 0)
                {
                    data.PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (CanPayQuest(game, pc) != 0)
                    {
                        int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                        menu.Page = 3;
                        return nResult;
                    }
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, t.Talks[8], Answers, 0, 1, handler);
                }
                string? text;
                if ((data.RewardKey & 1) != 0)
                    text = t.Talks[4];
                else if ((data.RewardKey & 2) != 0)
                    text = t.Talks[5];
                else
                    text = t.Talks[6];
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, text, Answers, 0, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                int nAnswer = unchecked((int)menu.Response) - 5;
                menu.Page = 2;
                if (nAnswer != 0)
                    return QuestScriptUtil.ShowMenu(pc, ID, TalkNoReward, Answers, 0, 1, handler);
                if (t.AM && pc.FindEmptySlotNum(0, out _) == 0)
                    return QuestScriptUtil.ShowMenu(pc, ID, t.Talks[11], Answers, 0, 1, handler);
                byte byGiven = GiveMissionItems(game, pc, handler, 1);
                if (byGiven != 1)
                    return byGiven;
                int nPrepared = pc.PrepareQuestData(game, ID);
                if (nPrepared != 1)
                    return nPrepared;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, ID, TalkAccept, Answers, 0, 1, handler);
            }
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        bool bPaid = false;
        if (menu.Page == 3)
        {
            if (pc.GetQuestData(ID) is { } pay)
            {
                new BasicQuestData(pay.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, npc, 1) != 0)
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
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// CQTradeSpecialBase::TalkSecondNPC (sub_8CC8D0, QNO_TRADE_TK_SPECIAL_1.cpp; the NPC, the event,
    /// the kind, the player): CBasicQuest::OnMissionTalk's deliver part without the NPC index and the
    /// pay flag: the first deliver mission (3) whose NPC is <paramref name="npc"/> gets the handler of
    /// the second NPC (NpcHandlers01[1]) and its handler's event; a counted talk marks the quest
    /// started (saved), closes the menu, updates the spots and checks the completion (slot 69 with 0,
    /// 1); a talk not counted closes the menu and updates the spots unless the page is 10, 9 or 40
    /// (the page returned).
    /// </summary>
    /// <remarks>
    /// Not ready: 0 (eax not set in the original). No mission matching: 1 (the original returns the
    /// address of m_vecMissionHandler). A counted talk without quest data skips the started mark (the
    /// original writes through NULL).
    /// </remarks>
    public int TalkSecondNPC(Game game, GameObject npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        string codeName = CodeNameOf(npc) ?? string.Empty;
        for (int nMission = 0; nMission < MissionHandlerList.Count && nMission < Missions.Count; ++nMission)
        {
            if (Missions[nMission] is not QuestMission3 mission || mission.Kind != QuestMissionKind.DeliverItem)
                continue;
            if (QuestServer.CompareText(mission.NpcCodeName ?? string.Empty, codeName) != 0)
                continue;
            mission.NpcHandler = NpcHandlers01[1];
            if (MissionHandlerList[nMission].OnEvent(game, mission, npc, nEvent, nKind, pc) != 0)
            {
                if (pc.GetQuestData(ID) is { } entry)
                    new BasicQuestData(entry.Data).Started = 1;
                pc.SaveQuestNow(game, ID);
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, npc);
                return CheckComplete(game, pc, 0, 1, null, 0);
            }
            uint dwPage = menu.Page;
            if (dwPage == 10 || dwPage == 9 || dwPage == 40)
                return unchecked((int)dwPage);
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        return 1;
    }
}
