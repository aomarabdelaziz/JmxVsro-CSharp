using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_ALL_POTION_1 (QSP_ALL_POTION_1.h/.cpp, 0x88B0C0 .. 0x88CBF0; vftable 0xB2DA6C, 22 slots,
/// 0x350 bytes; the global g_QSP_ALL_POTION_1 0xD2EB78, dynamic initializer sub_88B180): a
/// CQuestBase with a body of its own: the potion merchants of the five towns
/// (<see cref="PotionNpcs"/>) turn every 10 herbs ITEM_QSP_ALL_POTION_1_02 (dropped by monsters
/// below 300 held) into potions ITEM_QSP_ALL_POTION_1_01 (at most 30 held) for players of level 20
/// and up.
/// </summary>
/// <remarks>
/// Slots 0, 1, 5 .. 16, 18 and 19 are the CQuestBase ones; slots 20 / 21 are
/// <see cref="SendNpcIDs"/> / <see cref="RegisterAtNPC"/>. The binary's RaiseEvent returns a char
/// (the callers read al); the port returns the whole value of the call, 1 where the original
/// returns an address.
/// </remarks>
public sealed class QSP_ALL_POTION_1 : QuestObject
{
    /// <summary>QSP_POTION_NPC_COUNT: the merchants.</summary>
    public const int NpcCount = 5;

    /// <summary>
    /// g_apszQSPPotionNPC (0xC805D4): the merchants of the quests QSP_ALL_POTION_* (the order of
    /// m_apNPC, m_aadwHandler and the talk tables; QSP_ALL_POTION_2 uses the last two).
    /// </summary>
    public static readonly IReadOnlyList<string> PotionNpcs =
        ["NPC_CH_POTION", "NPC_WC_POTION", "NPC_KT_POTION", "NPC_EU_POTION", "NPC_CA_POTION"];

    private const string Item02 = "ITEM_QSP_ALL_POTION_1_02";
    private const string Item01 = "ITEM_QSP_ALL_POTION_1_01";
    private const string FirstTalk = "SN_TALK_QSP_ALL_POTION_1_00";
    // The client message the merchant sends when the player holds potions (AllocMsgForPeer).
    private const ushort Msg3204 = 0x3204;

    // The talk texts of every merchant (slot 17 copies them).
    private static readonly string[][] s_talks =
    [
        ["SN_TALK_QSP_ALL_POTION_1_01", "SN_TALK_QSP_ALL_POTION_1_02", "SN_TALK_QSP_ALL_POTION_1_03",
         "SN_TALK_QSP_ALL_POTION_1_04", "SN_TALK_QSP_ALL_POTION_1_05", "SN_TALK_QSP_ALL_POTION_1_23"],
        ["SN_TALK_QSP_ALL_POTION_1_01", "SN_TALK_QSP_ALL_POTION_1_02", "SN_TALK_QSP_ALL_POTION_1_03",
         "SN_TALK_QSP_ALL_POTION_1_04", "SN_TALK_QSP_ALL_POTION_1_05", "SN_TALK_QSP_ALL_POTION_1_23"],
        ["SN_TALK_QSP_ALL_POTION_1_13", "SN_TALK_QSP_ALL_POTION_1_14", "SN_TALK_QSP_ALL_POTION_1_15",
         "SN_TALK_QSP_ALL_POTION_1_16", "SN_TALK_QSP_ALL_POTION_1_17", "SN_TALK_QSP_ALL_POTION_1_24"],
        ["SN_TALK_QSP_ALL_POTION_1_18", "SN_TALK_QSP_ALL_POTION_1_19", "SN_TALK_QSP_ALL_POTION_1_20",
         "SN_TALK_QSP_ALL_POTION_1_21", "SN_TALK_QSP_ALL_POTION_1_22", "SN_TALK_QSP_ALL_POTION_1_25"],
        ["SN_TALK_QSP_ALL_POTION_1_18", "SN_TALK_QSP_ALL_POTION_1_19", "SN_TALK_QSP_ALL_POTION_1_20",
         "SN_TALK_QSP_ALL_POTION_1_21", "SN_TALK_QSP_ALL_POTION_1_22", "SN_TALK_QSP_ALL_POTION_1_25"],
    ];

    private static readonly string[] s_acceptDeny = ["SN_TALK_COMMON_ACCEPT", "SN_TALK_COMMON_DENY"];
    private static readonly string[] s_firstAnswers = ["SN_QSP_ALL_POTION_1", "SN_TALK_QSP_ALL_POTION_1_07"];
    private static readonly string[] s_ok = ["SN_TALK_COMMON_OK"];

    /// <summary>sub_88B180: CQuestBase with the code name, the vector empty, the reward block.</summary>
    public QSP_ALL_POTION_1() : base("QSP_ALL_POTION_1")
    {
    }

    /// <summary>+030 m_apNPC: the merchants found by slot 17.</summary>
    public readonly CharacterObject?[] Npcs = new CharacterObject?[NpcCount];
    /// <summary>+044 m_aadwHandler: per merchant the handlers of its events 18, 1 and 11 (the other 29 DWORDs are free).</summary>
    public readonly QuestEventRegistration?[,] Handlers = new QuestEventRegistration?[NpcCount, 3];
    /// <summary>+2C4 m_aapszTalk: the talk texts per merchant (slot 17).</summary>
    public readonly string?[][] Talks = [new string?[6], new string?[6], new string?[6], new string?[6], new string?[6]];
    /// <summary>+33C m_vecNPCName: the NPCs of slot 20 (nothing fills it).</summary>
    public List<string> NpcNames { get; } = [];
    /// <summary>+34C m_pReward: the reward block (null after slot 4).</summary>
    public QuestReward? Reward = new();

    /// <summary>
    /// Slot 2 (vf02 0x88B760; C141): the event raise. The objects: 1 / 11 / 18 (NPC, player), 4
    /// (player, monster), 5 (-, player), 6 (monster, player), 8 / 9 / 21 (player). Every talk needs
    /// level 20.
    /// </summary>
    /// <remarks>Without the player of an event (the original dereferences it) 0.</remarks>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        switch (nEvent)
        {
            case 1:
                return arg is PlayerCharacter talker ? OnTalk(game, obj, nKind, talker) : 0;
            case 4:
                return obj is PlayerCharacter killer && arg is GameObject monster ? OnMonsterKilled(game, killer, monster) : 0;
            case 5:
                if (arg is not PlayerCharacter given)
                    return 0;
                StartQuest(game, given);
                given.TerminateMenu(game);
                return 0;
            case 6:
                return obj is CharacterObject dropper && arg is PlayerCharacter owner ? OnMonsterDrop(game, dropper, owner) : 0;
            case 8:
                return obj is PlayerCharacter dropping ? DropQuest(game, dropping) : 0;
            case 9:
            case 21:
                return obj is PlayerCharacter holder ? UpdateContents(game, holder, 0) : 0;
            case 11:
            {
                if (arg is not PlayerCharacter pc)
                    return 0;
                byte byLevel = pc.Level;
                if (byLevel < 20)
                    return byLevel;
                return obj is NpcNpcObject npc && npc.SetAvailableInteractionPerGObj(10) ? 1 : 0;
            }
            case 18:
            {
                if (arg is not PlayerCharacter pc)
                    return 0;
                if (pc.Level < 20)
                {
                    pc.TerminateMenu(game);
                    return 0;
                }
                pc.Menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, FirstTalk, s_firstAnswers, 2, GetTalkHandler(obj));
            }
            case 60:
                return QuestScriptUtil.ChooseRewardItem(Reward, nKind);
            default:
                // for the events 1 .. 60 al holds the default index of the jump table (0x88C0A4)
                if (unchecked((uint)(nEvent - 1)) > 0x3B)
                    return nEvent - 1;
                return 9;
        }
    }

    // Event 1: the talk of a merchant (kind 0: the talk starts with event 18; the menu context is returned).
    private int OnTalk(Game game, GameObject? npc, int nKind, PlayerCharacter pc)
    {
        QuestMenuContext menu = pc.Menu;
        if (nKind == 0)
            return 1;
        if (pc.Level < 20)
        {
            pc.TerminateMenu(game);
            return 0;
        }
        switch (menu.Page)
        {
            case 0:
            {
                if (nKind != 2)
                {
                    pc.TerminateMenu(game);
                    return 0;
                }
                uint dwResponse = menu.Response;
                if (dwResponse == 5)
                    return OnExchangeAnswer(game, npc, pc);
                if (dwResponse != 6)
                    return unchecked((int)(dwResponse - 6));
                if (QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1) != 0)
                {
                    if (pc.AllocClientMsg(Msg3204) is not { } msg)
                        return 0;
                    pc.SendClientMsg(msg);
                    return 1;
                }
                menu.Page = 3;
                return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 4), s_ok, 1, GetTalkHandler(npc));
            }
            case 1:
                pc.TerminateMenu(game);
                return 0;
            case 2:
            {
                if (nKind == 1)
                {
                    pc.TerminateMenu(game);
                    return 0;
                }
                uint dwResponse = menu.Response;
                if (dwResponse == 5)
                {
                    int nResult = pc.PrepareQuestData(game, ID);
                    if (nResult != 1)
                        return nResult;
                    StartQuest(game, pc);
                    pc.TerminateMenu(game);
                    return 0;
                }
                if (dwResponse != 6)
                    return unchecked((int)(dwResponse - 6));
                // falls through to page 3
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, FirstTalk, s_firstAnswers, 2, GetTalkHandler(npc));
            }
            case 3:
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, FirstTalk, s_firstAnswers, 2, GetTalkHandler(npc));
            case 4:
            {
                if (ExchangeGroupItems(game, pc) == 0)
                    return 0;
                return CloseQuest(game, pc);
            }
            default:
                return unchecked((int)menu.Page);
        }
    }

    // Page 0, answer 5: not in progress the offer (page 2); 30 potions held text 5, fewer than 10
    // herbs text 1 (page 1); else the exchange is validated (page 4, the reward window) or text 2.
    private int OnExchangeAnswer(Game game, GameObject? npc, PlayerCharacter pc)
    {
        QuestMenuContext menu = pc.Menu;
        if (!QuestScriptUtil.IsInProgress(pc, ID))
        {
            menu.Page = 2;
            return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 0), s_acceptDeny, 2, GetTalkHandler(npc));
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1)) > 29)
        {
            menu.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 5), s_ok, 1, GetTalkHandler(npc));
        }
        int nHerb = QuestScriptUtil.InquireItem(game, pc, Item02, 2, -1);
        if (nHerb < 10)
        {
            menu.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 1), s_ok, 1, GetTalkHandler(npc));
        }
        int nUnits = nHerb / 10;
        if (nUnits != 0)
        {
            int nHeld = QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1);
            if (nHeld + nUnits > 30)
                nUnits = 30 - nHeld;
        }
        // both operations only validate here (the delete's last argument 1, the add's mode 1);
        // page 4 performs the exchange
        bool bOk = true;
        int nDelete = 10 * nUnits;
        int nCursor = 0;
        while (nDelete > 0)
        {
            int nStack = QuestScriptUtil.InquireItem(game, pc, Item02, 1, nCursor);
            int nSlot = QuestScriptUtil.InquireItem(game, pc, Item02, 0, nCursor);
            nCursor = nSlot;
            if (nStack == 0)
            {
                bOk = false;
                break;
            }
            if (nStack <= nDelete)
            {
                if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nStack, 1) != 1)
                {
                    bOk = false;
                    break;
                }
                nDelete -= nStack;
            }
            else
            {
                if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nDelete, 1) != 1)
                {
                    bOk = false;
                    break;
                }
                nDelete = 0;
            }
        }
        for (int nLeft = nUnits; bOk && nLeft > 0;)
        {
            int nCount = nLeft >= 5 ? 5 : nLeft;
            pc.AddItemExt(game, 0, Item01, nCount, out ushort wResult, 0, 0, 1, 0, true);
            if (wResult != 1)
                bOk = false;
            nLeft -= nCount;
        }
        if (!bOk)
        {
            menu.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 2), s_ok, 1, GetTalkHandler(npc));
        }
        menu.Page = 4;
        QuestEventRegistration? handler = GetTalkHandler(npc);
        return pc.ShowRewardWindow(ID, 4, GetTalkText(npc, 3) ?? string.Empty, handler);
    }

    // Event 4: a monster killed: below 300 herbs the drop chance is 5 % of the experience level rate
    // (Zoe with percent * 100); a hit gives the monster a handler of its event 6 and the result 1,
    // else the result 2.
    private int OnMonsterKilled(Game game, PlayerCharacter pc, GameObject monster)
    {
        if (pc.GetQuestData(ID) == null)
            return 0;
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item02, 2, -1)) >= 300)
            return pc.SetEventResultInfo(ID, 6, 2) ? 1 : 0;
        // the constant is the double of the float 0.05 (dbl_B45F60); x87 precision is not reproduced
        float fRate = (float)(game.Quests.Server.GetExpLevelRate(pc, monster) * (double)0.05f);
        if (pc.Zoe(2, 0, ID, (int)(fRate * 100.0)))
        {
            monster.RegisterEventHandler(1, ID, 6);
            return pc.SetEventResultInfo(ID, 6, 1) ? 1 : 0;
        }
        return pc.SetEventResultInfo(ID, 6, 2) ? 1 : 0;
    }

    // Event 6: the monster drops one herb for a player of level 20 and up in progress.
    private int OnMonsterDrop(Game game, CharacterObject monster, PlayerCharacter pc)
    {
        if (pc.GetQuestData(ID) == null)
            return 0;
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        byte byLevel = pc.Level;
        if (byLevel < 20)
            return byLevel;
        return monster.ForceDropItem(game, Item02, 1, pc.GameID, 0, false, false, 0, null);
    }

    /// <summary>
    /// Slot 3 (vf03 0x88C100): in progress (status 1 with quest data): the player handlers of the
    /// events 4, 9 and 21 registered again, then the contents. The status otherwise, 0 without
    /// quest data.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 1)
            return byStatus;
        if (pc.GetQuestData(ID) == null)
            return 0;
        QuestScriptUtil.RegisterPlayerHandlers(pc, ID, 4, 9, 21);
        return UpdateContents(game, pc, 0);
    }

    /// <summary>Slot 4 (vf04 0x88B630; C140 porter): the reward block freed and cleared. 0 (the binary returns nothing).</summary>
    public override int Uninitialize(Game game)
    {
        Reward = null;
        return 0;
    }

    /// <summary>
    /// Slot 17 (vf17 0x88B2A0): the quest ID of the code name (0 ends with 0), the talk tables, the
    /// achievement limit 1, the global event flag, the merchants (the first two handlers zeroed
    /// before the lookup) with the handlers of their events 18, 1 and 11 and the registration at
    /// their reference objects (slot 21, not checked), then the reward: 1 when it loaded.
    /// </summary>
    public override int Initialize(Game game)
    {
        QuestServer server = game.Quests.Server;
        ID = server.GetQuestIDByCodeName(CodeName);
        if (ID == 0)
            return 0;
        for (int i = 0; i < NpcCount; ++i)
            s_talks[i].CopyTo(Talks[i], 0);
        AchievementLimit = 1;
        GlobalEvent = 1;
        for (int i = 0; i < NpcCount; ++i)
        {
            CharacterObject? npc = server.FindNPCByCodeName(PotionNpcs[i]);
            Npcs[i] = npc;
            Handlers[i, 0] = null;
            Handlers[i, 1] = null;
            if (npc == null)
                continue;
            Handlers[i, 0] = npc.RegisterEventHandler(1, ID, 18);
            Handlers[i, 1] = npc.RegisterEventHandler(1, ID, 1);
            Handlers[i, 2] = npc.RegisterEventHandler(1, ID, 11);
            RegisterAtNPC(game, PotionNpcs[i]);
        }
        return LoadReward(game, ID) != 0 ? 1 : 0;
    }

    /// <summary>Slot 20 (vf20 0x88B660): the NPC ID of every code name of <see cref="NpcNames"/> sent to the player.</summary>
    public void SendNpcIDs(Game game, PlayerCharacter pc) => QuestScriptUtil.SendNpcIDs(game, pc, ID, NpcNames);

    /// <summary>Slot 21 (vf21 0x88B490; the code of CQuestBase::RegisterAtRefObj, 0x926B20).</summary>
    public int RegisterAtNPC(Game game, string codeName) => RegisterAtRefObj(game, codeName);

    /// <summary>sub_88B230: the handler of the merchant's event 1; null (asserted) for another NPC.</summary>
    public QuestEventRegistration? GetTalkHandler(GameObject? npc)
    {
        for (int i = 0; i < NpcCount; ++i)
        {
            if (Npcs[i] == npc)
                return Handlers[i, 1];
        }
        Diagnostics.AssertFail("CQSP_ALL_POTION_1::GetTalkHandler: not a merchant");
        return null;
    }

    /// <summary>sub_88B260: the talk text <paramref name="nIndex"/> of the merchant; null (asserted) for another NPC.</summary>
    public string? GetTalkText(GameObject? npc, int nIndex)
    {
        for (int i = 0; i < NpcCount; ++i)
        {
            if (Npcs[i] == npc)
                return Talks[i][nIndex];
        }
        Diagnostics.AssertFail("CQSP_ALL_POTION_1::GetTalkText: not a merchant");
        return null;
    }

    /// <summary>
    /// sub_88C1A0: the quest started (status 1, not notified; the handlers of the events 4, 9 and
    /// 21, the contents, the start data, saved, logged 200). 0 (LogChar's eax).
    /// </summary>
    public int StartQuest(Game game, PlayerCharacter pc)
    {
        pc.UpdateQuestStatus(game, ID, 1, false, true);
        QuestScriptUtil.RegisterPlayerHandlers(pc, ID, 4, 9, 21);
        UpdateContents(game, pc, 1);
        pc.UpdateQuestStartDataAll(game, ID);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 200, ID, 0);
        return 0;
    }

    /// <summary>sub_88C270: the handlers removed, logged 201 with the achievement count, closed (status 4; not saved): its result.</summary>
    public int CloseQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 21);
        ushort wCount = pc.GetQuestAchievementCount(ID);
        game.Quests.Server.LogChar(pc, 201, ID, wCount);
        return pc.UpdateQuestStatus(game, ID, 4, true, true) ? 1 : 0;
    }

    /// <summary>
    /// sub_88C300: the handlers removed, every herb deleted (a failure ends with 0), status 4 (not
    /// 6), saved, logged 202. 0 (LogChar's eax).
    /// </summary>
    public int DropQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 21);
        if (!QuestScriptUtil.DeleteAllItems(game, pc, Item02))
            return 0;
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 202, ID, 0);
        return 0;
    }

    /// <summary>
    /// sub_88C430: the count of the herbs as the contents SN_CON_QSP_ALL_POTION_1 (status 1 with
    /// quest data only; else the status, 0 without data).
    /// </summary>
    public int UpdateContents(Game game, PlayerCharacter pc, uint dwArg)
    {
        if (pc.GetQuestData(ID) == null)
            return 0;
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 1)
            return byStatus;
        int nCount = QuestScriptUtil.InquireItem(game, pc, Item02, 2, -1);
        return pc.UpdateQuestContentsString(game, ID, 1, "SN_CON_QSP_ALL_POTION_1", 1, unchecked((uint)nCount), 0, 0, 1,
            dwArg != 0) ? 1 : 0;
    }

    /// <summary>sub_88C4A0: QuestScript::LoadRewardGroups into the reward block (groups 1 .. 5).</summary>
    public int LoadReward(Game game, uint dwQuestID) =>
        Reward != null ? QuestScriptUtil.LoadRewardGroups(game, dwQuestID, Reward) : 0;

    /// <summary>
    /// sub_88C980 (C141; CQSP_ALL_POTION_2::ExchangeGroupItems sub_88E330 with reward group 5):
    /// every item of the group exchanges the units of its code name (Dw1C per unit, capped by 30
    /// minus the ITEM_QSP_ALL_POTION_1_01 held) stack by stack (MaxStack of the reward item's
    /// object) for the reward item. 1; 0 without the reward block or group 5, an unknown object, no
    /// free slot or a failed give.
    /// </summary>
    public int ExchangeGroupItems(Game game, PlayerCharacter pc) => QSP_ALL_POTION_2.ExchangeGroupItems(game, pc, Reward, 5);
}
