using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_ALL_POTION_3 (QSP_ALL_POTION_3.h/.cpp, 0x88E670 .. 0x8903A0; vftable 0xB2DB2C, 22 slots,
/// 0x394 bytes; the global g_QSP_ALL_POTION_3 0xD2F040, dynamic initializer sub_88E700): a
/// CQuestBase with a body of its own, a quest of the composite (premium) items. The potion
/// merchants (<see cref="QSP_ALL_POTION_1.PotionNpcs"/>) take 100 .. 500 ITEM_QSP_ALL_POTION_3_01
/// (dropped by monsters, at most 500 held) for the skill points of the reward group 4 item whose
/// count matches.
/// </summary>
/// <remarks>
/// Slots 0, 1, 5 .. 16, 18 and 19 are the CQuestBase ones; slots 20 / 21 are
/// <see cref="SendNpcIDs"/> / <see cref="RegisterAtNPC"/>. The binary's RaiseEvent returns a char
/// (the low byte of the last call's eax); the port returns the full value, 1 where the original
/// returns an address.
/// </remarks>
public sealed class QSP_ALL_POTION_3 : QuestObject
{
    private const string Item01 = "ITEM_QSP_ALL_POTION_3_01";

    // The talk texts of every merchant (slot 17 copies them).
    private static readonly string[][] s_talks =
    [
        ["SN_TALK_QSP_ALL_POTION_3_01", "SN_TALK_QSP_ALL_POTION_3_02", "SN_TALK_QSP_ALL_POTION_3_03",
         "SN_TALK_QSP_ALL_POTION_3_04", "SN_TALK_QSP_ALL_POTION_3_05", "SN_TALK_QSP_ALL_POTION_3_06",
         "SN_TALK_QSP_ALL_POTION_3_12", "SN_TALK_QSP_ALL_POTION_3_13"],
        ["SN_TALK_QSP_ALL_POTION_3_01", "SN_TALK_QSP_ALL_POTION_3_02", "SN_TALK_QSP_ALL_POTION_3_03",
         "SN_TALK_QSP_ALL_POTION_3_04", "SN_TALK_QSP_ALL_POTION_3_05", "SN_TALK_QSP_ALL_POTION_3_06",
         "SN_TALK_QSP_ALL_POTION_3_12", "SN_TALK_QSP_ALL_POTION_3_13"],
        ["SN_TALK_QSP_ALL_POTION_3_14", "SN_TALK_QSP_ALL_POTION_3_15", "SN_TALK_QSP_ALL_POTION_3_16",
         "SN_TALK_QSP_ALL_POTION_3_17", "SN_TALK_QSP_ALL_POTION_3_18", "SN_TALK_QSP_ALL_POTION_3_19",
         "SN_TALK_QSP_ALL_POTION_3_20", "SN_TALK_QSP_ALL_POTION_3_13"],
        ["SN_TALK_QSP_ALL_POTION_3_21", "SN_TALK_QSP_ALL_POTION_3_22", "SN_TALK_QSP_ALL_POTION_3_23",
         "SN_TALK_QSP_ALL_POTION_3_24", "SN_TALK_QSP_ALL_POTION_3_25", "SN_TALK_QSP_ALL_POTION_3_26",
         "SN_TALK_QSP_ALL_POTION_3_26", "SN_TALK_QSP_ALL_POTION_3_26"],
        ["SN_TALK_QSP_ALL_POTION_3_21", "SN_TALK_QSP_ALL_POTION_3_22", "SN_TALK_QSP_ALL_POTION_3_23",
         "SN_TALK_QSP_ALL_POTION_3_24", "SN_TALK_QSP_ALL_POTION_3_25", "SN_TALK_QSP_ALL_POTION_3_26",
         "SN_TALK_QSP_ALL_POTION_3_27", "SN_TALK_QSP_ALL_POTION_3_28"],
    ];

    // QSP_POTION3_TEXT_*: the common answers of the talks (m_apszCommon).
    private static readonly string[] s_common =
    [
        "SN_TALK_COMMON_OK", "SN_TALK_COMMON_ACCEPT", "SN_TALK_COMMON_DENY",
        "SN_TALK_COMMON_PREVIOUS", "SN_TALK_COMMON_NEXT", "SN_TALK_COMMON_REWARD",
    ];

    private static readonly string[] s_npcTitles =
    [
        "SN_NPC_CH_POTION_QS", "SN_NPC_WC_POTION_QS", "SN_NPC_KT_POTION_QS", "SN_NPC_EU_POTION_QS",
        "SN_NPC_CA_POTION_QS",
    ];

    private static readonly string[] s_payAnswers =
    [
        "SN_TALK_QSP_ALL_POTION_3_07", "SN_TALK_QSP_ALL_POTION_3_08", "SN_TALK_QSP_ALL_POTION_3_09",
        "SN_TALK_QSP_ALL_POTION_3_10", "SN_TALK_QSP_ALL_POTION_3_11",
    ];

    /// <summary>sub_88E700: CQuestBase with the code name, the vector empty, the reward block, m_nRequired 0.</summary>
    public QSP_ALL_POTION_3() : base("QSP_ALL_POTION_3")
    {
    }

    /// <summary>+030 m_apNPC: the merchants found by slot 17.</summary>
    public readonly CharacterObject?[] Npcs = new CharacterObject?[QSP_ALL_POTION_1.NpcCount];
    /// <summary>+044 m_aadwHandler: per merchant the handlers of its events 1, 10 and 11 (the other 29 DWORDs are free).</summary>
    public readonly QuestEventRegistration?[,] Handlers = new QuestEventRegistration?[QSP_ALL_POTION_1.NpcCount, 3];
    /// <summary>+2C4 m_aapszTalk: the talk texts per merchant (slot 17).</summary>
    public readonly string?[][] Talks = [new string?[8], new string?[8], new string?[8], new string?[8], new string?[8]];
    /// <summary>+364 m_apszCommon: the common answers (slot 17).</summary>
    public readonly string?[] Common = new string?[6];
    /// <summary>+37C m_pReward: the reward block (null after slot 4).</summary>
    public QuestReward? Reward = new();
    /// <summary>+380 m_nRequired: the count of the last choice (sub_88EDF0).</summary>
    public int Required;
    /// <summary>+384 m_vecNPCName: the NPCs of slot 20 (nothing fills it).</summary>
    public List<string> NpcNames { get; } = [];

    /// <summary>
    /// Slot 2 (vf02 0x88EE70): the event raise. 1: the talk of a merchant; 4: a monster killed (the
    /// drop chance); 5: the quest is given; 6: the monster drops the item; 8: the quest is dropped;
    /// 9: an item picked up; 11: the talk menu item; 15: an item used; 21: the contents; 60: the
    /// reward item chosen. The objects: 1 / 11 (NPC, player), 4 (player, monster), 5 (-, player), 6
    /// (monster, player), 8 (player), 9 / 15 (player, item), 21 (player, item code name).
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
            {
                bool bItem = arg is InventoryItem || arg is GameObject { IsItem: true };
                if (!bItem || obj is not PlayerCharacter picker)
                    return 0;
                int nResult = QuestServer.CompareText(BasicQuest.CodeNameOf(arg) ?? string.Empty, Item01);
                if (nResult != 0)
                    return nResult;
                return UpdateContents(game, picker, 0);
            }
            case 11:
                return arg is PlayerCharacter menuOwner ? OnTalkMenu(game, obj, menuOwner) : 0;
            case 15:
            {
                if (arg == null || obj is not PlayerCharacter user)
                    return 0;
                int nResult = QuestServer.CompareText(BasicQuest.CodeNameOf(arg) ?? string.Empty, Item01);
                if (nResult != 0)
                    return nResult;
                nResult = QuestScriptUtil.InquireItem(game, user, Item01, 2, -1);
                if (nResult < 500)
                    return nResult;
                return unchecked((int)user.SetEventResult(0));
            }
            case 21:
            {
                // the argument is the code name of the item here
                if (arg is not string codeName || obj is not PlayerCharacter holder)
                    return 0;
                int nResult = QuestServer.CompareText(codeName, Item01);
                if (nResult != 0)
                    return nResult;
                return UpdateContents(game, holder, 0);
            }
            case 60:
                return QuestScriptUtil.ChooseRewardItem(Reward, nKind);
            default:
                // for the events 1 .. 60 al holds the default index of the jump table (0x88F8C4)
                if (unchecked((uint)(nEvent - 1)) > 0x3B)
                    return nEvent - 1;
                return 10;
        }
    }

    // Event 1: the talk of a merchant. The merchant talks while the composite item is used in a gold
    // time (or uses are left); another NPC ends the talk.
    private int OnTalk(Game game, GameObject? npc, int nKind, PlayerCharacter pc)
    {
        QuestMenuContext menu = pc.Menu;
        int nNPC = 0;
        bool bFound = false;
        for (; nNPC < QSP_ALL_POTION_1.NpcCount; ++nNPC)
        {
            if (Npcs[nNPC] == npc)
            {
                bFound = true;
                break;
            }
        }
        bool bGoldTime = pc.IsQuestByCompositeItem(ID) && pc.IsUsingBonusTimeOfGoldTimeItem();
        if (!bGoldTime && pc.GetRemainCountOfQuestByCompositeItem(ID) == 0)
        {
            pc.TerminateMenu(game);
            return 0;
        }
        if (!bFound)
        {
            pc.TerminateMenu(game);
            return 0;
        }
        QuestEventRegistration? handler = Handlers[nNPC, 0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 0), Common, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1) < 100)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 3), Common, 0, 1, handler);
                }
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 5), s_payAnswers, 5, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 3), Common, 0, 1, handler);
        }
        if (nKind == 1)
        {
            pc.TerminateMenu(game);
            return 0;
        }
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            switch (menu.Page)
            {
                case 1:
                {
                    uint dwResponse = menu.Response;
                    menu.Page = 2;
                    if (dwResponse != 5)
                        return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 2), Common, 0, 1, handler);
                    int nResult = pc.PrepareQuestData(game, ID);
                    if (nResult != 1)
                        return nResult;
                    StartQuest(game, pc);
                    return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 1), Common, 0, 1, handler);
                }
                case 2:
                case 20:
                    pc.TerminateMenu(game);
                    return 0;
                default:
                    return unchecked((int)(menu.Page - 20));
            }
        }
        switch (menu.Page)
        {
            case 0:
            case 2:
                pc.TerminateMenu(game);
                return 0;
            case 10:
            {
                if (!CheckPayCount(game, unchecked((int)(menu.Response - 5)), pc))
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 4), Common, 0, 1, handler);
                }
                if (PayReward(game, pc, Required) == 1)
                {
                    if (!pc.UseQuestByCompositeItem(ID))
                    {
                        Diagnostics.AssertFail("CQSP_ALL_POTION_3::RaiseEvent: UseQuestByCompositeItem");
                        game.Quests.Server.Log(0x2000000,
                            $"fail UseQuestByCompositeItem. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
                    }
                    if (pc.GetQuestAchievementCount(ID) == 2)
                        pc.SetQuestAchievementCount(game, ID, 0);
                    else
                        pc.AddQuestAchievementCount(game, ID);
                    CloseQuest(game, pc);
                    pc.SaveQuestNow(game, ID);
                }
                else
                {
                    game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
                }
                menu.Page = 20;
                return QuestScriptUtil.ShowMenu(pc, ID, GetTalkText(npc, 6), Common, 0, 1, handler);
            }
            case 20:
                pc.SendQuestEventMessage("SN_TALK_COMMON_END");
                pc.TerminateMenu(game);
                return 0;
            default:
                return unchecked((int)menu.Page);
        }
    }

    // Event 4: a monster killed: the drop chance is 5 % of the experience level rate (Zoe with
    // percent * 100); below 500 items held the monster gets a handler of its event 6.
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
        bool bDrop = pc.Zoe(2, 0, ID, (int)(fRate * 100.0));
        uint dwCount = unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1));
        if (bDrop && dwCount < 500)
            monster.RegisterEventHandler(1, ID, 6);
        if (dwCount >= 500)
            return pc.SetEventResultInfo(ID, 6, 2) ? 1 : 0;
        return pc.SetEventResultInfo(ID, 6, 1) ? 1 : 0;
    }

    // Event 6: the monster drops one quest item while the composite item is played in a premium
    // gold time with uses left.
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
        if (!pc.IsQuestByCompositeItem(ID) || !pc.IsUsingBonusTimeOfGoldTimeItem() || !pc.IsPremiumItemPlayState() ||
            pc.GetRemainCountOfQuestByCompositeItem(ID) == 0)
            return 0;
        return monster.ForceDropItem(game, Item01, 1, pc.GameID, 0, false, false, 0, null);
    }

    // Event 11: the quest's talk menu item enabled at a merchant when the composite item has uses left.
    private int OnTalkMenu(Game game, GameObject? npc, PlayerCharacter pc)
    {
        bool bEnable = false;
        for (int i = 0; i < QSP_ALL_POTION_1.NpcCount; ++i)
        {
            if (Npcs[i] == npc)
            {
                if (pc.IsQuestByCompositeItem(ID) && pc.GetRemainCountOfQuestByCompositeItem(ID) > 0)
                    bEnable = true;
                break;
            }
        }
        string name = game.Quests.Server.GetQuestName(ID);
        return pc.EnableTalkMenuItem(name, bEnable) ? 1 : 0;
    }

    /// <summary>
    /// Slot 3 (vf03 0x88F930): in progress (status 1 with quest data): the player handlers of the
    /// events 4, 9, 15 and 21 registered again, then the contents. The status otherwise, 0 without
    /// quest data.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 1)
            return byStatus;
        if (pc.GetQuestData(ID) == null)
            return 0;
        QuestScriptUtil.RegisterPlayerHandlers(pc, ID, 4, 9, 15, 21);
        return UpdateContents(game, pc, 0);
    }

    /// <summary>Slot 4 (vf04 0x88EC90; C140 porter): the reward block freed and cleared. 0 (the binary returns nothing).</summary>
    public override int Uninitialize(Game game)
    {
        Reward = null;
        return 0;
    }

    /// <summary>
    /// Slot 17 (vf17 0x88E7C0): the quest ID of the code name, the achievement limit 3 and the
    /// global event flag (set before the ID check; 0 ends with 0), the talk tables, the merchants
    /// with the handlers of their events 1, 10 and 11, the interaction 2, their talk menu title and
    /// item and the registration at their reference objects (slot 21; a failure ends with 0), then
    /// the reward: 1 when it loaded.
    /// </summary>
    public override int Initialize(Game game)
    {
        QuestServer server = game.Quests.Server;
        ID = server.GetQuestIDByCodeName(CodeName);
        AchievementLimit = 3;
        GlobalEvent = 1;
        if (ID == 0)
            return 0;
        for (int i = 0; i < QSP_ALL_POTION_1.NpcCount; ++i)
            s_talks[i].CopyTo(Talks[i], 0);
        s_common.CopyTo(Common, 0);
        for (int i = 0; i < QSP_ALL_POTION_1.NpcCount; ++i)
        {
            string npcName = QSP_ALL_POTION_1.PotionNpcs[i];
            CharacterObject? npc = server.FindNPCByCodeName(npcName);
            Npcs[i] = npc;
            if (npc == null)
                continue;
            Handlers[i, 0] = npc.RegisterEventHandler(1, ID, 1);
            Handlers[i, 1] = npc.RegisterEventHandler(1, ID, 10);
            Handlers[i, 2] = npc.RegisterEventHandler(1, ID, 11);
            if (npc is NpcObject npcObject)
                npcObject.AddAvailableInteraction(2);
            if (npc is NpcNpcObject talker)
            {
                talker.SetTalkMenuTitle(s_npcTitles[i]);
                talker.RegisterTalkMenuItem(server.GetQuestName(ID), Handlers[i, 0], false);
            }
            if (RegisterAtNPC(game, npcName) == 0)
                return 0;
        }
        return LoadReward(game, ID) != 0 ? 1 : 0;
    }

    /// <summary>Slot 20 (vf20 0x88ECF0): the NPC ID of every code name of <see cref="NpcNames"/> sent to the player.</summary>
    public void SendNpcIDs(Game game, PlayerCharacter pc) => QuestScriptUtil.SendNpcIDs(game, pc, ID, NpcNames);

    /// <summary>Slot 21 (vf21 0x88EAF0; the code of CQuestBase::RegisterAtRefObj, 0x926B20).</summary>
    public int RegisterAtNPC(Game game, string codeName) => RegisterAtRefObj(game, codeName);

    /// <summary>sub_88ECC0: the talk text <paramref name="nIndex"/> of the merchant; null (asserted) for another NPC.</summary>
    public string? GetTalkText(GameObject? npc, int nIndex)
    {
        for (int i = 0; i < QSP_ALL_POTION_1.NpcCount; ++i)
        {
            if (Npcs[i] == npc)
                return Talks[i][nIndex];
        }
        Diagnostics.AssertFail("CQSP_ALL_POTION_3::GetTalkText: not a merchant");
        return null;
    }

    /// <summary>
    /// sub_88EDF0 (the choice is the BYTE in dl): the count of the choice (0 .. 4: 100 .. 500) into
    /// <see cref="Required"/>; true when the player holds that many items. Another choice asserts
    /// (false, <see cref="Required"/> kept).
    /// </summary>
    public bool CheckPayCount(Game game, int nChoice, PlayerCharacter pc)
    {
        int nRequired;
        switch (unchecked((byte)nChoice))
        {
            case 0: nRequired = 100; break;
            case 1: nRequired = 200; break;
            case 2: nRequired = 300; break;
            case 3: nRequired = 400; break;
            case 4: nRequired = 500; break;
            default:
                Diagnostics.AssertFail("CQSP_ALL_POTION_3::CheckPayCount: choice " + nChoice);
                return false;
        }
        Required = nRequired;
        return QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1) >= nRequired;
    }

    /// <summary>
    /// sub_88F9E0: the quest started (status 1, not notified; the handlers of the events 4, 9, 15
    /// and 21; the achievement count = the composite item's uses so far, the BYTE difference of its
    /// maximum and remaining uses; the contents, the start data, saved, logged 200). 0 (LogChar's
    /// eax).
    /// </summary>
    /// <remarks>The binary passes the count in a DWORD whose upper bytes are an uninitialised local; the BYTE here.</remarks>
    public int StartQuest(Game game, PlayerCharacter pc)
    {
        pc.UpdateQuestStatus(game, ID, 1, false, true);
        QuestScriptUtil.RegisterPlayerHandlers(pc, ID, 4, 9, 15, 21);
        byte byMax = pc.GetMaxCountOfQuestByCompositeItem(ID);
        byte byUsed = unchecked((byte)(byMax - pc.GetRemainCountOfQuestByCompositeItem(ID)));
        pc.SetQuestAchievementCount(game, ID, byUsed);
        UpdateContents(game, pc, 1);
        pc.UpdateQuestStartDataAll(game, ID);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 200, ID, 0);
        return 0;
    }

    /// <summary>sub_88FB00: the handlers removed, logged 201 with the achievement count, closed (status 4; not saved): its result.</summary>
    public int CloseQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 15, 21);
        ushort wCount = pc.GetQuestAchievementCount(ID);
        game.Quests.Server.LogChar(pc, 201, ID, wCount);
        return pc.UpdateQuestStatus(game, ID, 4, true, true) ? 1 : 0;
    }

    /// <summary>
    /// sub_88FBA0: the handlers removed, every quest item deleted (a failure ends with 0), status 4
    /// (not 6), saved, logged 202. 0 (LogChar's eax).
    /// </summary>
    public int DropQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 15, 21);
        if (!QuestScriptUtil.DeleteAllItems(game, pc, Item01))
            return 0;
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 202, ID, 0);
        return 0;
    }

    /// <summary>
    /// sub_88FCE0: the count of the quest item as the contents SN_CON_QSP_ALL_POTION_3_01 (status 1
    /// with quest data only; else the status, 0 without data); at 500 the message
    /// SN_TALK_QSP_ALL_POTION_3_13.
    /// </summary>
    public int UpdateContents(Game game, PlayerCharacter pc, uint dwArg)
    {
        if (pc.GetQuestData(ID) == null)
            return 0;
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 1)
            return byStatus;
        int nCount = QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1);
        bool bResult = pc.UpdateQuestContentsString(game, ID, 1, "SN_CON_QSP_ALL_POTION_3_01", 1, unchecked((uint)nCount),
            0, 0, 1, dwArg != 0);
        if (nCount == 500)
            return pc.SendQuestEventMessage("SN_TALK_QSP_ALL_POTION_3_13") ? 1 : 0;
        return bResult ? 1 : 0;
    }

    /// <summary>sub_88FD70: QuestScript::LoadRewardGroups into the reward block (groups 1 .. 5).</summary>
    public int LoadReward(Game game, uint dwQuestID) =>
        Reward != null ? QuestScriptUtil.LoadRewardGroups(game, dwQuestID, Reward) : 0;

    /// <summary>
    /// sub_890250: the item of reward group 4 whose count (Dw1C) is <paramref name="nCount"/>: that
    /// many of its code name (Str00) are deleted (<see cref="QSP_ALL_POTION_2.QSP_DeleteItemCount"/>,
    /// the result not checked) and Dw20 skill points given (backup 128, logged 204). 1; 1 without
    /// such an item; 0 without the group, with too few items or a negative skill point value.
    /// </summary>
    public int PayReward(Game game, PlayerCharacter pc, int nCount)
    {
        if (Reward == null || !Reward.Groups.TryGetValue(4, out List<QuestRewardGroupItem>? items))
            return 0;
        foreach (QuestRewardGroupItem item in items)
        {
            if (unchecked((int)item.Dw1C) != nCount)
                continue;
            string codeName = item.Str00;
            if (QuestScriptUtil.InquireItem(game, pc, codeName, 2, -1) < nCount)
                return 0;
            QSP_ALL_POTION_2.QSP_DeleteItemCount(game, nCount, pc, codeName);
            int nSkillPoint = unchecked((int)item.Dw20);
            if (nSkillPoint < 0)
                return 0;
            pc.OffsetSkillPoint(nSkillPoint, 1);
            game.BackupPlayer(pc, 128);
            game.Quests.Server.LogChar(pc, 204, ID, 0);
            return 1;
        }
        return 1;
    }
}
