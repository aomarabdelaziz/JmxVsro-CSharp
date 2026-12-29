using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// sQHwan141Text (QHwan141.h): the texts of a HWAN_1_4_1 quest (the CH values in the comments of
/// the C++).
/// </summary>
/// <param name="PreQuest">pszPreQuest ("QNO_CH_HWAN_1_4").</param>
/// <param name="FirstNpc">pszFirstNPC ("NPC_CH_GENARAL_SW").</param>
/// <param name="SecondNpc">pszSecondNPC ("NPC_CH_SHAMAN").</param>
/// <param name="Contents">pszContents.</param>
/// <param name="FirstTitle">pszFirstTitle.</param>
/// <param name="SecondTitle">pszSecondTitle.</param>
/// <param name="QuestName">The quest whose talk texts "SN_TALK_&lt;quest&gt;_01 .. 14" fill apszTalk[1 .. 14].</param>
/// <param name="NoSlot">pszNoSlot: vf01's text without a free slot.</param>
/// <param name="FetchHeld">pszFetchHeld: vf01's text with the catch item held (an item code name, as the binary).</param>
/// <param name="OtherItemRings">bOtherItemRings (false for both quests).</param>
public sealed record QHwan141Text(string PreQuest, string FirstNpc, string SecondNpc, string Contents, string FirstTitle,
                                  string SecondTitle, string QuestName, string NoSlot, string FetchHeld, bool OtherItemRings)
{
    /// <summary>apszTalk[n] (1 .. 14; [0] is NULL).</summary>
    public string?[] Talk { get; } = QHwan131Text.MakeTalk(QuestName, 14);
}

/// <summary>
/// The handler namespace of a HWAN_1_4_1 quest (QNO_CH_HWAN_1_4_1 / QNO_EU_HWAN_1_4_1: g_pQuestServer,
/// g_dwQuestID): its OnPreUseItem is QUEST_ON_PRE_USE_ITEM_SLOT (template Q096) with the fetch item
/// ITEM_QNO_CH_HWAN_1_4_04, the quest's no-slot text and the held item ITEM_QNO_CH_HWAN_1_4_01.
/// </summary>
/// <param name="name">The namespace (the quest's code name).</param>
/// <param name="noSlotText">The NoSlotText of the macro ("SN_TALK_QNO_CH_HWAN_1_4_1_11" / EU _11).</param>
public sealed class QHwan141Namespace(string name, string noSlotText) : QuestNamespace(name)
{
    /// <summary>NS::OnPreUseItem (CH 0x8F4FD0 / EU 0x8FC850; QUEST_ON_PRE_USE_ITEM_SLOT).</summary>
    public override GameEventHandler? NewOnPreUseItem(Game game) =>
        new OnPreUseItemSlotHandler(game, this, QHwan141.Fetch, noSlotText, QHwan141.Catch);
}

/// <summary>
/// CQHwan141&lt;TQuest&gt; (QHwan141.h / QHwan141.inl, C133): the shape of QNO_CH_HWAN_1_4_1 and
/// QNO_EU_HWAN_1_4_1 (vf41 group Q098; one copy per .obj). QNO_EU_EASTEU_14_1's catch mission with
/// a daily fetch item plus a gather mission from MOB_TK_BONEGENERAL and a second NPC; both quests use
/// the CH items ITEM_QNO_CH_HWAN_1_4_01 / _02 / _04.
/// </summary>
public abstract class QHwan141 : BasicQuest
{
    /// <summary>s_pszHwan141Catch.</summary>
    public const string Catch = "ITEM_QNO_CH_HWAN_1_4_01";
    /// <summary>s_pszHwan141Gather.</summary>
    public const string Gather = "ITEM_QNO_CH_HWAN_1_4_02";
    /// <summary>s_pszHwan141Fetch.</summary>
    public const string Fetch = "ITEM_QNO_CH_HWAN_1_4_04";
    /// <summary>s_pszHwan141Mob.</summary>
    public const string Mob = "MOB_TK_BONEGENERAL";

    /// <summary>The answer of the fetch page 20.</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_EU_EASTEU_14_1_12"];

    /// <summary>The quest with its code name, texts and handler namespace (TQuest::s_Text, the TQuest handler types).</summary>
    protected QHwan141(string codeName, QHwan141Text text, QHwan141Namespace ns) : base(codeName)
    {
        Text = text;
        Ns = ns;
    }

    /// <summary>TQuest::s_Text.</summary>
    public QHwan141Text Text { get; }

    /// <summary>The quest's handler namespace (TQuest::QuestServer(), CSetupHandler, CAbortHandler).</summary>
    public QHwan141Namespace Ns { get; }

    /// <summary>
    /// vf55 (CH 0x8F53E0 / EU 0x8FCC60). The stores in the binary's order: QNO_EU_EASTEU_14_1's
    /// setup with two NPCs, the handler server and the OnSetupQuest (17, QUEST_ON_SETUP_PRE_USE_ITEM)
    /// / OnAbortQuest (18, QUEST_ON_ABORT_PRE_USE_ITEM3 with _01, _02, _04) handlers, the catch
    /// mission (kind 8: one of 100, the fetch item _04, 30, then _01) and a gather mission (kind 1:
    /// one _02 from the bone general, index 1, not all taken, 10 per item). The fail text is
    /// QNO_EU_EASTEU_14_1's. LoadReward with 1; its result when 0, else whether RegisterAtItem of
    /// _04 is not 0.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        QHwan141Text t = Text;
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQHwan141::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        cond.ResetBlock = 0;
        BlockOperation = 0;
        npcList.Flags |= 1;
        npcList.Count = 2;
        cond.TimerKind = 1;
        npcList.Npcs[0] = t.FirstNpc;
        npcList.Npcs[1] = t.SecondNpc;
        Ns.Server = game.Quests.Server;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupPreUseItemHandler(game, Ns), HandlerLinks);
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(18, new OnAbortPreUseItemHandler(game, Ns, Catch, Gather, Fetch), HandlerLinks);
        Npcs2.Add(t.SecondNpc);
        RewardChoices = 2;
        QuestMission8 catchMission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = t.SecondNpc,
            Contents = t.Contents,
            Dw6D = 30,
            By79 = 1,
            CatchItemCodeName = Catch,
        };
        catchMission.Dw19[0] = 1;
        catchMission.Dw19[1] = 100;
        catchMission.Items[0] = Fetch;
        Missions.Add(catchMission);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = t.Contents,
            MonsterCount = 1,
            NpcCodeName = t.SecondNpc,
            ItemNeed = 1,
            TakeAll = 0,
            GoldPerItem = 10,
            ItemCodeName = Gather,
        };
        gather.DropRatios[0] = 0.0f;
        gather.Monsters[0] = Mob;
        Missions.Add(gather);
        TalkMenuTitles[0] = t.FirstTitle;
        TalkMenuTitles[1] = t.SecondTitle;
        TalkProgress = t.Talk[1];
        TalkAccept = t.Talk[2];
        TalkNoReward = t.Talk[10];
        TalkFail = "SN_TALK_QNO_EU_EASTEU_14_1_06";
        TalkCannot = t.Talk[3];
        TalkReward = t.Talk[6];
        ChatDeliver = t.Talk[7];
        int nResult = LoadReward(game, ID, 1);
        if (nResult == 0)
            return nResult;
        return RegisterAtItem(game, Fetch) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (CH 0x8F5810 / EU 0x8FD090; the NPC, the event, the answer kind, the player). The first
    /// NPC (handler 0) takes the quest and hands out the daily fetch item _04, the second NPC
    /// (handler 1) pays. Kind 0: status 4 page 1 (the progress text, answers 1 / 2). Running with a
    /// reward and _01 held: at the first NPC "_13" (page 2); elsewhere the pay step saved, then without
    /// _01 the "cannot" text (page 0), a full inventory the fail text (page 0), else the reward window
    /// of handler 1 (page 3). Running otherwise: at the second NPC "_12" (handler 1, page 2); elsewhere
    /// with _04 held the "cannot" text (page 0), on the day of the last fetch "_05" (page 0), else
    /// "_04" with the answer "SN_TALK_QNO_EU_EASTEU_14_1_12" (page 20) and the day saved. Status 2: the
    /// reward window (page 3, handler 1). Kind 1: the spots. Kind 2, status 4: page 1 accepts; page 2
    /// closes. Kind 2 otherwise: page 0 closes, 2 closes, 3 pays (_01 needed), 10 gives the fetch
    /// item, 20 shows "SN_TALK_QNO_EU_EASTEU_14_1_13" (page 10); then the menu closed, COMMON_END after
    /// a pay, and the spots.
    /// </summary>
    /// <remarks>
    /// The running paths use the quest data read at the start; the original dereferences a NULL one,
    /// the port returns 0 there. Without the player: 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QHwan141Text t = Text;
        if (Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        QuestEventRegistration? first = NpcHandlers01[0];
        QuestEventRegistration? second = NpcHandlers01[1];
        string npcCode = CodeNameOf(obj) ?? string.Empty;
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, first);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                int nCount = QuestScriptUtil.InquireItem(game, pc, Catch, 2, -1);
                if (HasReward(game, pc) != 0 && nCount > 0)
                {
                    if (QuestServer.CompareText(t.FirstNpc, npcCode) == 0)
                    {
                        menu.Page = 2;
                        return QuestScriptUtil.ShowMenu(pc, this, t.Talk[13], 0, 1, first);
                    }
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (QuestScriptUtil.InquireItem(game, pc, Catch, 2, -1) == 0)
                    {
                        int nCannot = QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, first);
                        menu.Page = 0;
                        return nCannot;
                    }
                    if (CanPayQuest(game, pc) == 0)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, first);
                    }
                    int nWindow = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, second);
                    menu.Page = 3;
                    return nWindow;
                }
                if (QuestServer.CompareText(t.SecondNpc, npcCode) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, t.Talk[12], 0, 1, second);
                }
                if (QuestScriptUtil.InquireItem(game, pc, Fetch, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, first);
                }
                if (entry == null)
                    return 0;
                ushort wDay = unchecked((ushort)game.Quests.Server.GetGameDay());
                if (new BasicQuestData(entry.Data).W0C == wDay)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, t.Talk[5], 0, 1, first);
                }
                menu.Page = 20;
                QuestScriptUtil.ShowMenu(pc, ID, t.Talk[4], FetchAnswer, 1, first);
                new BasicQuestData(entry.Data).W0C = wDay;
                return pc.SaveQuestNow(game, ID) ? 1 : 0;
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, second);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return HelpersHWAN.Minus2(unchecked((uint)nKind));
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return HelpersHWAN.Minus2(menu.Page);
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, first);
            byte byKinds = GetMissionKinds(pc);
            if ((byKinds & 8) != 0 && GiveMissionItems(game, pc, first, byKinds) == 2)
                return 2;
            if (pc.PrepareQuestData(game, ID) == 1)
            {
                StartQuest(game, pc);
                QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, first);
                if (pc.GetQuestData(ID) != null)
                    pc.SaveQuestNow(game, ID);
            }
            return pc.SendQuestEventMessage(ChatDeliver) ? 1 : 0;
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 2:
                // The binary goes to the status 4 page 2 code: one TerminateMenu, then slot 70.
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 3:
            {
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    HelpersHWAN.LogPayNoData(game, this, pc);
                    break;
                }
                if (QuestScriptUtil.InquireItem(game, pc, Catch, 2, -1) == 0)
                {
                    // The menu stays.
                    return game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have Catch Mob : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                    bPaid = true;
                else
                    HelpersHWAN.LogPayFailed(game, this, pc);
                break;
            }
            case 10:
                if (GiveMissionItems(game, pc, first, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
            case 20:
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_14_1_13", 0, 1, first);
            default:
                break;
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf41 (group Q098; CH 0x8F5F80 / EU 0x8FD800; event 29: the player, the caught monster last).
    /// Quest data, the status 7 or 1 and MOB_TK_BONEGENERAL; without a free slot "_10". The roll
    /// rand() % 101: 30 and up "_09"; below 2 one _01 (W0A 10), else one _02. A WORD result other than
    /// 1 asserts. Then slot 69, "_08" (_01) or "_14" (_02), the monster's REH_OnTrapped (the kind, 0,
    /// 0). Every roll ends with the save. The failing check's result, the message's, or SaveQuestNow's.
    /// </summary>
    /// <remarks>
    /// The player's slot 73 (GetLevel) the original calls with an unused result is left out. A caught
    /// object that is not a monster answers REH_OnTrapped with 0 (CGObjChar's slot 184).
    /// </remarks>
    public override int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QHwan141Text t = Text;
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        if (pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 1)
                return byStatus;
        }
        int nResult = QuestServer.CompareText(CodeNameOf(other) ?? string.Empty, Mob);
        if (nResult != 0)
            return nResult;
        if (pc.FindEmptySlotNum(0, out _) == 0)
            return pc.SendQuestEventMessage(t.Talk[10]) ? 1 : 0;
        int nRoll = game.Quests.Server.Rand() % 101;
        if (nRoll >= 30)
        {
            pc.SendQuestEventMessage(t.Talk[9]);
        }
        else
        {
            ushort wResult;
            if (nRoll < 2)
            {
                pc.AddItemExt(game, 0, Catch, 1, out wResult, 0, 0, 0, 0, true);
                new BasicQuestData(entry.Data).W0A = 10;
            }
            else
            {
                pc.AddItemExt(game, 0, Gather, 1, out wResult, 0, 0, 0, 0, true);
            }
            if (wResult != 1)
            {
                Diagnostics.AssertFail("CQHwan141::OnEvent29: AddItem_EXT " + CodeName);
                return 0;
            }
            CheckComplete(game, pc, 0, 0, null, 0);
            pc.SendQuestEventMessage(nRoll < 2 ? t.Talk[8] : t.Talk[14]);
            if (other is MonsterObject mob)
                mob.REH_OnTrapped(unchecked((uint)nKind), out _, out _);
        }
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// vf01 (CH 0x8F61C0 / EU 0x8FDA40; the player, the item). The fetch item _04 used by a player with
    /// quest data: without a free slot <see cref="QHwan141Text.NoSlot"/>; with _01 held
    /// <see cref="QHwan141Text.FetchHeld"/> (an item code name sent as the message text, as the
    /// binary). Always false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        QHwan141Text t = Text;
        int nOther = QuestServer.CompareText(Fetch, CodeNameOf(item) ?? string.Empty);
        if (t.OtherItemRings ? nOther == 0 : nOther != 0)
            return false;
        if (pc.GetQuestData(ID) == null)
            return false;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage(t.NoSlot);
            return false;
        }
        if (QuestScriptUtil.InquireItem(game, pc, Catch, 2, -1) != 0)
            pc.SendQuestEventMessage(t.FetchHeld);
        return false;
    }

    /// <summary>70 (sub_8F4770, folded; C135, QNO_CH_HWAN_1_4.cpp): CBasicQuest::UpdateHwanSpots.</summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc) => UpdateHwanSpots(game, pc, npc);
}
