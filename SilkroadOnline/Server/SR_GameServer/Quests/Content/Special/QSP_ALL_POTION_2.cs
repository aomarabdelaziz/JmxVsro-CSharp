using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_ALL_POTION_2 (QSP_ALL_POTION_2.h/.cpp, 0x88CBF0 .. 0x88E670; vftable 0xB2DACC, 22 slots,
/// 0x174 bytes; the global g_QSP_ALL_POTION_2 0xD2EEC8, dynamic initializer sub_88CD20; C125): a
/// CQuestBase with a body of its own, the potion quest of the merchants NPC_EU_POTION /
/// NPC_CA_POTION (the last two of <see cref="QSP_ALL_POTION_1.PotionNpcs"/>; players of level 20
/// and up). The merchants turn every 10 herbs ITEM_QSP_ALL_POTION_2_02 (dropped by monsters) into
/// potions ITEM_QSP_ALL_POTION_2_01 (capped by 30 minus the ITEM_QSP_ALL_POTION_1_01 held).
/// </summary>
/// <remarks>
/// <para>
/// Slots 0, 1, 5 .. 16, 18 and 19 are the CQuestBase ones; slots 20 / 21 are
/// <see cref="SendNpcIDs"/> / <see cref="RegisterAtNPC"/>. The binary's RaiseEvent returns a char
/// (the low byte of the last call's eax); the port returns the full value, 1 where the original
/// returns an address.
/// </para>
/// <para>
/// The .obj also holds the helpers sub_88CBF0 (<see cref="QSP_DeleteItemCount"/>),
/// <see cref="QSP_ExchangePotionStack"/> and sub_88E5A0 (<see cref="QSP_GivePotionItem"/>) that
/// CQSP_ALL_POTION_1 / 3 use.
/// </para>
/// </remarks>
public sealed class QSP_ALL_POTION_2 : QuestObject
{
    /// <summary>QSP_POTION2_NPC_COUNT: the two merchants.</summary>
    public const int NpcCount = 2;
    /// <summary>QSP_POTION2_NPC_FIRST: their first index in <see cref="QSP_ALL_POTION_1.PotionNpcs"/> (0xC805E8).</summary>
    public const int NpcFirst = 3;

    private const string Potion = "ITEM_QSP_ALL_POTION_2_01";
    private const string Herb = "ITEM_QSP_ALL_POTION_2_02";
    private const string Potion1 = "ITEM_QSP_ALL_POTION_1_01";
    private const string FirstTalk = "SN_TALK_QSP_ALL_POTION_2_01";
    // The client message the merchant sends when the player holds potions (AllocMsgForPeer).
    private const ushort Msg3204 = 0x3204;

    // The talk texts of both merchants (slot 17 copies them).
    private static readonly string[][] s_talks =
    [
        ["SN_TALK_QSP_ALL_POTION_2_02", "SN_TALK_QSP_ALL_POTION_2_03", "SN_TALK_QSP_ALL_POTION_2_04",
         "SN_TALK_QSP_ALL_POTION_2_05", "SN_TALK_QSP_ALL_POTION_2_08"],
        ["SN_TALK_QSP_ALL_POTION_2_02", "SN_TALK_QSP_ALL_POTION_2_03", "SN_TALK_QSP_ALL_POTION_2_04",
         "SN_TALK_QSP_ALL_POTION_2_05", "SN_TALK_QSP_ALL_POTION_2_08"],
    ];

    private static readonly string[] s_acceptDeny = ["SN_TALK_COMMON_ACCEPT", "SN_TALK_COMMON_DENY"];
    private static readonly string[] s_firstAnswers = ["SN_QSP_ALL_POTION_1", "SN_TALK_QSP_ALL_POTION_2_07"];
    private static readonly string[] s_ok = ["SN_TALK_COMMON_OK"];

    /// <summary>sub_88CD20: CQuestBase with the code name, the vector empty, the reward block.</summary>
    public QSP_ALL_POTION_2() : base("QSP_ALL_POTION_2")
    {
    }

    /// <summary>+030 m_apNPC: the merchants found by slot 17.</summary>
    public readonly CharacterObject?[] Npcs = new CharacterObject?[NpcCount];
    /// <summary>+038 m_aadwHandler: per merchant the handlers of its events 18, 1 and 11 (the other 29 DWORDs are free).</summary>
    public readonly QuestEventRegistration?[,] Handlers = new QuestEventRegistration?[NpcCount, 3];
    /// <summary>+138 m_pReward: the reward block (null after slot 4).</summary>
    public QuestReward? Reward = new();
    /// <summary>+13C m_aapszTalk: the talk texts per merchant (slot 17).</summary>
    public readonly string?[][] Talks = [new string?[5], new string?[5]];
    /// <summary>+164 m_vecNPCName: the NPCs of slot 20 (nothing fills it).</summary>
    public List<string> NpcNames { get; } = [];

    /// <summary>
    /// Slot 2 (vf02 0x88D240): the event raise. 1: the talk of a merchant; 4: a monster killed (the
    /// drop chance); 5: the quest is given; 6: the monster drops the herb; 8: the quest is dropped;
    /// 9 / 21: the contents; 11: the talk menu item; 18: the first talk page; 60: the reward item
    /// chosen. The objects: 1 / 11 / 18 (NPC, player), 4 (player, monster), 5 (-, player), 6
    /// (monster, player), 8 / 9 / 21 (player). Every talk needs level 20.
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
                // for the events 1 .. 60 al holds the default index of the jump table (0x88DAE8)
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
                if (dwResponse == 6)
                {
                    if (QuestScriptUtil.InquireItem(game, pc, Potion, 2, -1) > 0)
                    {
                        if (pc.AllocClientMsg(Msg3204) is not { } msg)
                            return 0;
                        pc.SendClientMsg(msg);
                        return 1;
                    }
                    menu.Page = 3;
                    return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 4), s_ok, 1, GetTalkHandler(npc));
                }
                if (dwResponse != 5)
                    return unchecked((int)(dwResponse - 6));
                if (!QuestScriptUtil.IsInProgress(pc, ID))
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 0), s_acceptDeny, 2, GetTalkHandler(npc));
                }
                uint nPotion1 = unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Potion1, 2, -1));
                if (nPotion1 > 29)
                    return unchecked((int)nPotion1);
                int nHerb = QuestScriptUtil.InquireItem(game, pc, Herb, 2, -1);
                if (nHerb < 10)
                {
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 1), s_ok, 1, GetTalkHandler(npc));
                }
                int nUnits = nHerb / 10;
                int nGive = nUnits;
                if (nUnits != 0)
                {
                    int nHeld = QuestScriptUtil.InquireItem(game, pc, Potion1, 2, -1);
                    if (nHeld + nUnits > 30)
                        nGive = 30 - nHeld;
                }
                // both operations only validate the capped exchange here (the delete's last
                // argument 1, the add's mode 1); page 4 exchanges
                bool bOk = true;
                int nDelete = 10 * nGive;
                int nCursor = 0;
                while (nDelete > 0)
                {
                    int nStack = QuestScriptUtil.InquireItem(game, pc, Herb, 1, nCursor);
                    int nSlot = QuestScriptUtil.InquireItem(game, pc, Herb, 0, nCursor);
                    nCursor = nSlot;
                    if (nStack == 0)
                    {
                        bOk = false;
                        break;
                    }
                    if (nStack > nDelete)
                    {
                        if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nDelete, 1) != 1)
                        {
                            bOk = false;
                            break;
                        }
                        nDelete = 0;
                    }
                    else
                    {
                        if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nStack, 1) != 1)
                        {
                            bOk = false;
                            break;
                        }
                        nDelete -= nStack;
                    }
                }
                for (int nLeft = nGive; bOk && nLeft > 0;)
                {
                    int nCount = nLeft >= 5 ? 5 : nLeft;
                    pc.AddItemExt(game, 0, Potion, nCount, out ushort wResult, 0, 0, 1, 0, true);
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

    // Event 4: a monster killed: the drop chance is 5 % of the experience level rate (Zoe with
    // percent * 100); a hit gives the monster a handler of its event 6.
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
        // the constant is the double of the float 0.05 (dbl_B45F60); x87 precision is not reproduced
        float fRate = (float)(game.Quests.Server.GetExpLevelRate(pc, monster) * (double)0.05f);
        if (!pc.Zoe(2, 0, ID, (int)(fRate * 100.0)))
            return 0;
        // the original returns the registration
        return monster.RegisterEventHandler(1, ID, 6) != null ? 1 : 0;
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
        return monster.ForceDropItem(game, Herb, 1, pc.GameID, 0, false, false, 0, null);
    }

    /// <summary>
    /// Slot 3 (vf03 0x88DB40): in progress (status 1 with quest data): the player handlers of the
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

    /// <summary>Slot 4 (vf04 0x88D110; group Q036): the reward block freed and cleared. 0 (the binary returns nothing).</summary>
    public override int Uninitialize(Game game)
    {
        Reward = null;
        return 0;
    }

    /// <summary>
    /// Slot 17 (vf17 0x88CE40): the quest ID of the code name (0 ends with 0), the talk tables, the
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
            string npcName = QSP_ALL_POTION_1.PotionNpcs[NpcFirst + i];
            CharacterObject? npc = server.FindNPCByCodeName(npcName);
            Npcs[i] = npc;
            Handlers[i, 0] = null;
            Handlers[i, 1] = null;
            if (npc == null)
                continue;
            Handlers[i, 0] = npc.RegisterEventHandler(1, ID, 18);
            Handlers[i, 1] = npc.RegisterEventHandler(1, ID, 1);
            Handlers[i, 2] = npc.RegisterEventHandler(1, ID, 11);
            RegisterAtNPC(game, npcName);
        }
        return LoadReward(game, ID) != 0 ? 1 : 0;
    }

    /// <summary>Slot 20 (vf20 0x88D140): the NPC ID of every code name of <see cref="NpcNames"/> sent to the player.</summary>
    public void SendNpcIDs(Game game, PlayerCharacter pc) => QuestScriptUtil.SendNpcIDs(game, pc, ID, NpcNames);

    /// <summary>Slot 21 (vf21 0x88CF70; the code of CQuestBase::RegisterAtRefObj, 0x926B20).</summary>
    public int RegisterAtNPC(Game game, string codeName) => RegisterAtRefObj(game, codeName);

    /// <summary>sub_88CDD0: the handler of the merchant's event 1; null (asserted) for another NPC.</summary>
    public QuestEventRegistration? GetTalkHandler(GameObject? npc)
    {
        for (int i = 0; i < NpcCount; ++i)
        {
            if (Npcs[i] == npc)
                return Handlers[i, 1];
        }
        Diagnostics.AssertFail("CQSP_ALL_POTION_2::GetTalkHandler: not a merchant");
        return null;
    }

    /// <summary>sub_88CE00: the talk text <paramref name="nIndex"/> of the merchant; null (asserted) for another NPC.</summary>
    public string? GetTalkText(GameObject? npc, int nIndex)
    {
        for (int i = 0; i < NpcCount; ++i)
        {
            if (Npcs[i] == npc)
                return Talks[i][nIndex];
        }
        Diagnostics.AssertFail("CQSP_ALL_POTION_2::GetTalkText: not a merchant");
        return null;
    }

    /// <summary>
    /// sub_88DBE0: the quest started (status 1, not notified; the handlers of the events 4, 9 and 21,
    /// the contents, the start data, saved, logged 200). 0 (LogChar's eax).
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

    /// <summary>
    /// sub_88C270 (CQSP_ALL_POTION_1's function, identical code folding): the handlers removed,
    /// logged 201 with the achievement count, closed (status 4; not saved): its result.
    /// </summary>
    public int CloseQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 21);
        ushort wCount = pc.GetQuestAchievementCount(ID);
        game.Quests.Server.LogChar(pc, 201, ID, wCount);
        return pc.UpdateQuestStatus(game, ID, 4, true, true) ? 1 : 0;
    }

    /// <summary>
    /// sub_88DCB0: the handlers removed, every herb deleted (a failure ends with 0), status 4 (not
    /// 6), saved, logged 202. 0 (LogChar's eax).
    /// </summary>
    public int DropQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 21);
        if (!QuestScriptUtil.DeleteAllItems(game, pc, Herb))
            return 0;
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 202, ID, 0);
        return 0;
    }

    /// <summary>
    /// sub_88DDE0: the count of the herbs as the contents SN_CON_QSP_ALL_POTION_2 (status 1 with
    /// quest data only; else the status, 0 without data).
    /// </summary>
    public int UpdateContents(Game game, PlayerCharacter pc, uint dwArg)
    {
        if (pc.GetQuestData(ID) == null)
            return 0;
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 1)
            return byStatus;
        int nCount = QuestScriptUtil.InquireItem(game, pc, Herb, 2, -1);
        return pc.UpdateQuestContentsString(game, ID, 1, "SN_CON_QSP_ALL_POTION_2", 1, unchecked((uint)nCount), 0, 0, 1,
            dwArg != 0) ? 1 : 0;
    }

    /// <summary>sub_88DE50: QuestScript::LoadRewardGroups into the reward block, group 0 included.</summary>
    public int LoadReward(Game game, uint dwQuestID) =>
        Reward != null ? QuestScriptUtil.LoadRewardGroups(game, dwQuestID, Reward, bIncludeGroupZero: true) : 0;

    /// <summary>
    /// sub_88E330 (group Q063; GS-3712: page 4 exchanges group 0, which LoadReward includes): every
    /// item of reward group 0: the units of its code name (Str00, Dw1C per unit, capped by 30 minus
    /// the ITEM_QSP_ALL_POTION_1_01 held) are exchanged stack by stack (MaxStack of the reward
    /// item's object) for the reward item. 1 when an item was exchanged; 0 without the reward block
    /// or group 0, an unknown object, a bad unit or stack, or a failed exchange.
    /// </summary>
    public int ExchangeGroupItems(Game game, PlayerCharacter pc) => ExchangeGroupItems(game, pc, Reward, 0);

    /// <summary>
    /// The body of sub_88E330 / sub_88C980 (CQSP_ALL_POTION_1's copy with group 5): the exchange of
    /// the reward group <paramref name="byGroup"/>.
    /// </summary>
    internal static int ExchangeGroupItems(Game game, PlayerCharacter pc, QuestReward? reward, byte byGroup)
    {
        if (reward == null || !reward.Groups.TryGetValue(byGroup, out List<QuestRewardGroupItem>? items))
            return 0;
        bool bExchanged = false;
        foreach (QuestRewardGroupItem item in items)
        {
            string codeName = item.Str00;
            string rentCodeName = item.RentCodeName;
            if (game.RefData.FindRefObj(unchecked((int)item.ItemObjID)) is not RefObjItem refItem)
                return 0;
            string output = refItem.CodeName128;
            int nMaxStack = refItem.MaxStack;
            int nPerUnit = unchecked((int)item.Dw1C);
            if (nPerUnit <= 0 || nMaxStack <= 0)
                return 0;
            int nUnits = QuestScriptUtil.InquireItem(game, pc, codeName, 2, -1) / nPerUnit;
            int nHeld = QuestScriptUtil.InquireItem(game, pc, Potion1, 2, -1);
            if (nUnits >= 30 - nHeld)
                nUnits = 30 - nHeld;
            if (nUnits <= 0)
                continue;
            while (nUnits > 0)
            {
                int nStack = nUnits < nMaxStack ? nUnits : nMaxStack;
                if (!QSP_ExchangePotionStack(game, pc, codeName, nStack * nPerUnit, output, nStack, rentCodeName))
                    return 0;
                nUnits -= nStack;
            }
            bExchanged = true;
        }
        return bExchanged ? 1 : 0;
    }

    /// <summary>
    /// sub_88CBF0 (count in eax, player in esi, code name pushed): <paramref name="nCount"/> items of
    /// the code name deleted from the player's stacks in turn. True for a count of 0 or less; false
    /// when the player has no such item or a deletion fails (asserted).
    /// </summary>
    public static bool QSP_DeleteItemCount(Game game, int nCount, PlayerCharacter pc, string codeName)
    {
        while (nCount > 0)
        {
            int nStack = pc.InquireSameItem(game, 0, codeName, 1, -1, true);
            if (nStack == 0)
                return false;
            int nSlot = pc.InquireSameItem(game, 0, codeName, 0, -1, true);
            if (nCount < nStack)
            {
                if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nCount, 0) == 1)
                    return true;
                Diagnostics.AssertFail("QSP_DeleteItemCount: " + codeName);
                return false;
            }
            if (QuestScriptUtil.DeleteItem(game, pc, nSlot, nStack, 0) != 1)
            {
                Diagnostics.AssertFail("QSP_DeleteItemCount: " + codeName);
                return false;
            }
            nCount -= nStack;
        }
        return true;
    }

    /// <summary>
    /// QSP_ExchangePotionStack (QSP_ALL_POTION_2.cpp): the configured output is validated before any
    /// input is consumed (a free slot; AddItem_EXT mode 1 with the binding option of the rent code
    /// name when it is one), then <paramref name="nInput"/> of the input deleted
    /// (<see cref="QSP_DeleteItemCount"/>) and <paramref name="nOutput"/> of the output given
    /// (<see cref="QSP_GivePotionItem"/>). False when a step fails.
    /// </summary>
    public static bool QSP_ExchangePotionStack(Game game, PlayerCharacter pc, string input, int nInput, string output,
                                               int nOutput, string rentCodeName)
    {
        if (pc.FindEmptySlotNum(0, out _) == 0)
            return false;
        string? rent = game.RefData.FindRentItem(rentCodeName) != null ? rentCodeName : null;
        pc.AddItemExt(game, 0, output, nOutput, out ushort wResult, 0, 0, 1, 0, true, 0, rent);
        if (wResult != 1 || !QSP_DeleteItemCount(game, nInput, pc, input))
            return false;
        return QSP_GivePotionItem(game, nOutput, pc, output, rentCodeName) != 0;
    }

    /// <summary>
    /// sub_88E5A0 (count in ebx, player in edi, code name and rent code name pushed; C137):
    /// <paramref name="nCount"/> of the item given (a new stack, with the binding option of the rent
    /// code name when it is one); 1, else logged " don`t have QuestItem! ..." and 0.
    /// </summary>
    public static int QSP_GivePotionItem(Game game, int nCount, PlayerCharacter pc, string codeName, string rentCodeName)
    {
        string? rent = game.RefData.FindRentItem(rentCodeName) != null ? rentCodeName : null;
        pc.AddItemExt(game, 0, codeName, nCount, out ushort wResult, 0, 0, 0, 0, true, 0, rent);
        if (wResult == 1)
            return 1;
        game.Quests.Server.Log(0x1000000, $" don`t have QuestItem! CharName[{pc.Name}] PayQuestItem code[{wResult}]");
        return 0;
    }
}
