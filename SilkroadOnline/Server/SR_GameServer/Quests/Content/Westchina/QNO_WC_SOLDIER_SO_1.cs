using System.Buffers.Binary;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_SOLDIER_SO_1 (QNO_WC_SOLDIER_SO_1.h/.cpp, 0x89A1A0 .. 0x89C020; vftable 0xB2FAFC, 28
/// slots, 0x1E0 bytes; the global g_QNO_WC_SOLDIER_SO_1 0xD35CE0, dynamic initializer sub_89A1A0):
/// a CQuestBase with a body of its own (not a CBasicQuest). The soldier NPC_WC_SOLDIER_SO sends
/// the player to NPC_CH_ISLAM and NPC_KT_HORSE; the items ITEM_QNO_WC_SOLDIER_SO_1_01 .. 03 are
/// handed on and turned into each other at every NPC. The first DWORD of the quest data is the
/// step: 1 Islam, 2 horse, 3 back to the soldier.
/// </summary>
/// <remarks>
/// Slots 0, 1, 5 .. 16, 18 and 19 are the CQuestBase ones. The original reads the step of the
/// quest data without a NULL check in several places (event 5, slot 3, slot 21, the soldier's
/// talk and the item turns of Islam and the horse); without quest data the port skips the write,
/// reads step 0 (slot 3) or returns 0. Where the binary returns an address the port returns 1.
/// </remarks>
public sealed class QNO_WC_SOLDIER_SO_1 : QuestObject
{
    /// <summary>SOLDIER_SO_1_NPC_SOLDIER: NPC_WC_SOLDIER_SO.</summary>
    public const int NpcSoldier = 0;
    /// <summary>SOLDIER_SO_1_NPC_ISLAM: NPC_CH_ISLAM.</summary>
    public const int NpcIslam = 1;
    /// <summary>SOLDIER_SO_1_NPC_HORSE: NPC_KT_HORSE.</summary>
    public const int NpcHorse = 2;
    /// <summary>SOLDIER_SO_1_NPC_COUNT.</summary>
    public const int NpcCount = 3;

    private const string Item01 = "ITEM_QNO_WC_SOLDIER_SO_1_01";
    private const string Item02 = "ITEM_QNO_WC_SOLDIER_SO_1_02";
    private const string Item03 = "ITEM_QNO_WC_SOLDIER_SO_1_03";

    // Slot 17's tables, in the order of the NPCs.
    private static readonly string[] s_npcs = ["NPC_WC_SOLDIER_SO", "NPC_CH_ISLAM", "NPC_KT_HORSE"];
    private static readonly string[] s_titles = ["SN_NPC_WC_SOLDIER_SO_QS", "SN_NPC_CH_ISLAM_QS", "SN_NPC_KT_HORSE_QS"];
    // Slot 20's contents.
    private static readonly string[] s_contents =
        ["SN_CON_QNO_WC_SOLDIER_SO_1_01", "SN_CON_QNO_WC_SOLDIER_SO_1_02", "SN_CON_QNO_WC_SOLDIER_SO_1_03"];
    private static readonly string[] s_ok = ["SN_TALK_COMMON_OK"];
    private static readonly string[] s_next = ["SN_TALK_COMMON_NEXT"];
    private static readonly string[] s_acceptDeny = ["SN_TALK_COMMON_ACCEPT", "SN_TALK_COMMON_DENY"];

    /// <summary>sub_89A1A0: CQuestBase with the code name, both vectors empty, the reward block.</summary>
    public QNO_WC_SOLDIER_SO_1() : base("QNO_WC_SOLDIER_SO_1")
    {
    }

    /// <summary>+030 m_pReward: the reward block (null after slot 4).</summary>
    public QuestReward? Reward = new();
    /// <summary>+034 m_apNPC: the NPCs found by slot 17.</summary>
    public readonly CharacterObject?[] Npcs = new CharacterObject?[NpcCount];
    /// <summary>+040 m_aadwHandler: per NPC the handlers of the events 1, 10 and 11 (the other 29 DWORDs are free).</summary>
    public readonly QuestEventRegistration?[,] Handlers = new QuestEventRegistration?[NpcCount, 3];
    /// <summary>+1C0 m_vecNPCName: the NPCs of <see cref="SendNpcIDs"/>.</summary>
    public List<string> NpcNames { get; } = [];
    /// <summary>+1D0 m_vecNPCName2: the NPCs of <see cref="SendNpcIDs2"/>.</summary>
    public List<string> NpcNames2 { get; } = [];

    // GetStep: the first DWORD of the quest data; null without quest data.
    private uint? GetStep(PlayerCharacter pc) =>
        pc.GetQuestData(ID) is { } entry ? BinaryPrimitives.ReadUInt32LittleEndian(entry.Data) : null;

    // *GetStep = dwStep (skipped without quest data; the original writes without a NULL check).
    private void SetStep(PlayerCharacter pc, uint dwStep)
    {
        if (pc.GetQuestData(ID) is { } entry)
            BinaryPrimitives.WriteUInt32LittleEndian(entry.Data, dwStep);
    }

    // HasItem: the number of stacks of the code name (slot 137 with 2).
    private static int HasItem(Game game, PlayerCharacter pc, string codeName) =>
        pc.InquireSameItem(game, 0, codeName, 2, 0, true);

    // FindItemSlot: the slot of a stack of the code name (slot 137 with 0).
    private static int FindItemSlot(Game game, PlayerCharacter pc, string codeName) =>
        pc.InquireSameItem(game, 0, codeName, 0, 0, true);

    // DeleteOneItem: one item of the slot deleted; the WORD result.
    private static ushort DeleteOneItem(Game game, PlayerCharacter pc, int nSlot) =>
        QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 0);

    // IsInProgress: status 1, 7 or 8.
    private bool IsInProgress(PlayerCharacter pc) =>
        pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8;

    /// <summary>
    /// Slot 2 (vf02 0x89AA00): the event raise. 1: the talk of the NPC (slot 25 / 26 / 27 by NPC);
    /// 5: the quest is given; 8: the quest is dropped; 10: slot 21; 11: the talk menu item of the
    /// quest shown or not; 60: the reward item chosen. The objects: 1 / 10 / 11 (NPC, player), 5
    /// (-, player), 8 (player).
    /// </summary>
    /// <remarks>
    /// Event 1 for another NPC returns the object in the binary (1 here, 0 without one). Without
    /// the player of an event 0.
    /// </remarks>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        switch (nEvent)
        {
            case 1:
            {
                if (arg is not PlayerCharacter pc)
                    return 0;
                if (obj == Npcs[NpcSoldier])
                    return OnTalkSoldier(game, obj, nEvent, nKind, pc);
                if (obj == Npcs[NpcIslam])
                    return OnTalkIslam(game, obj, nEvent, nKind, pc);
                if (obj == Npcs[NpcHorse])
                    return OnTalkHorse(game, obj, nEvent, nKind, pc);
                return obj != null ? 1 : 0;
            }
            case 5:
            {
                if (arg is not PlayerCharacter pc)
                    return 0;
                pc.Menu.Page = 1;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_02", s_ok, 1, Handlers[NpcSoldier, 0]);
                SetStep(pc, 1);
                pc.UpdateQuestTimeLimit(game, ID, 0, 0, 1);
                pc.UpdateQuestStatus(game, ID, 1, false, true);
                UpdateContents(game, pc, 1);
                NpcNames.Add("NPC_CH_ISLAM");
                SendNpcIDs(game, pc);
                NpcNames.Clear();
                pc.UpdateQuestStartDataAll(game, ID);
                pc.SaveQuestNow(game, ID);
                game.Quests.Server.LogChar(pc, 200, ID, 0);
                return 0;
            }
            case 8:
            {
                // the quest is dropped: every quest item goes (the first object is the player here)
                if (obj is not PlayerCharacter pc)
                    return 0;
                foreach (string item in (string[])[Item01, Item02, Item03])
                {
                    if (HasItem(game, pc, item) != 0 && DeleteOneItem(game, pc, FindItemSlot(game, pc, item)) != 1)
                        Diagnostics.AssertFail("CQNO_WC_SOLDIER_SO_1::RaiseEvent(8): " + item);
                }
                NpcNames.Clear();
                NpcNames2.Clear();
                pc.UpdateQuestStatus(game, ID, 6, false, true);
                pc.SaveQuestNow(game, ID);
                game.Quests.Server.LogChar(pc, 202, ID, 0);
                return UpdateSpots(game, pc, null);
            }
            case 10:
                return arg is PlayerCharacter leaver ? UpdateSpots(game, leaver, obj) : 0;
            case 11:
                return arg is PlayerCharacter menuOwner ? OnTalkMenu(game, obj, menuOwner) : 0;
            case 60:
                return QuestScriptUtil.ChooseRewardItem(Reward, nKind);
            default:
                // eax: the jump table index of the default (6), or nEvent - 1 outside 1 .. 60
                if (unchecked((uint)(nEvent - 1)) > 0x3B)
                    return nEvent - 1;
                return 6;
        }
    }

    // Event 11: the talk menu item of the NPC shown or not.
    private int OnTalkMenu(Game game, GameObject? npc, PlayerCharacter pc)
    {
        bool bEnable = false;
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus == 6)
            return byStatus;
        if (npc == Npcs[NpcSoldier])
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                // offered again from level 54 to a player who never finished it but finished
                // QNO_WC_GENARAL_SW_1
                if (pc.Level >= 0x36 && pc.GetQuestAchievementCount(ID) < 1)
                {
                    uint dwOther = game.Quests.Server.GetQuestIDByCodeName("QNO_WC_GENARAL_SW_1");
                    if (pc.GetQuestAchievementCount(dwOther) >= 1)
                        bEnable = true;
                }
            }
            else if (GetStep(pc) is { } dwStep)
            {
                if (dwStep == 1 || (dwStep == 3 && HasItem(game, pc, Item03) != 0))
                    bEnable = true;
            }
        }
        else if (npc == Npcs[NpcIslam])
        {
            if (IsInProgress(pc) && GetStep(pc) is { } dwStep
                && ((dwStep == 1 && HasItem(game, pc, Item01) != 0) || dwStep == 2))
                bEnable = true;
        }
        else if (npc == Npcs[NpcHorse])
        {
            if (IsInProgress(pc) && GetStep(pc) is { } dwStep
                && ((dwStep == 2 && HasItem(game, pc, Item02) != 0) || dwStep == 3))
                bEnable = true;
        }
        string name = game.Quests.Server.GetQuestName(ID);
        return pc.EnableTalkMenuItem(name, bEnable) ? 1 : 0;
    }

    /// <summary>
    /// Slot 3 (vf03 0x89A820): with status 8 the NPCs of <see cref="NpcNames2"/> are sent, else the
    /// NPC of the step (Islam at 1, the horse at 2); then the contents (slot 20).
    /// </summary>
    /// <remarks>The original reads the step without a NULL check; without quest data no NPC is added.</remarks>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        uint? step = GetStep(pc);
        if (pc.GetQuestStatus(ID) == 8)
        {
            SendNpcIDs2(game, pc);
        }
        else
        {
            if (step == 1)
                NpcNames.Add("NPC_CH_ISLAM");
            else if (step == 2)
                NpcNames.Add("NPC_KT_HORSE");
            SendNpcIDs(game, pc);
            NpcNames.Clear();
        }
        return UpdateContents(game, pc, 0);
    }

    /// <summary>
    /// Slot 4 (vf04 0x89A590, chunk 120): both vectors emptied, the reward block freed and cleared.
    /// 0 (the binary returns nothing).
    /// </summary>
    public override int Uninitialize(Game game)
    {
        NpcNames.Clear();
        NpcNames2.Clear();
        Reward = null;
        return 0;
    }

    /// <summary>
    /// Slot 17 (vf17 0x89A270): the quest ID of the code name, the achievement limit 1 and the
    /// global event flag (set before the ID test; 0 without an ID); every NPC found gets its
    /// handlers of the events 1, 10 and 11, the interaction 2, its talk menu title and item and the
    /// registration at its reference object (its result is not read). 1 when the reward was found.
    /// </summary>
    public override int Initialize(Game game)
    {
        QuestServer server = game.Quests.Server;
        ID = server.GetQuestIDByCodeName(CodeName);
        AchievementLimit = 1;
        GlobalEvent = 1;
        if (ID == 0)
            return 0;
        Array.Clear(Handlers);
        for (int i = 0; i < NpcCount; ++i)
        {
            CharacterObject? npc = server.FindNPCByCodeName(s_npcs[i]);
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
                talker.SetTalkMenuTitle(s_titles[i]);
                talker.RegisterTalkMenuItem(server.GetQuestName(ID), Handlers[i, 0], false);
            }
            RegisterAtNPC(game, s_npcs[i]);
        }
        return LoadReward(game, ID) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 20 (vf20 0x89A980): the contents string of the step (SN_CON_QNO_WC_SOLDIER_SO_1_0&lt;step&gt;,
    /// no values, kind 1). 0 without quest data; the step outside 1 .. 3 is returned.
    /// </summary>
    public int UpdateContents(Game game, PlayerCharacter pc, uint dwArg)
    {
        if (GetStep(pc) is not { } dwStep)
            return 0;
        int nStep = unchecked((int)dwStep);
        if (nStep < 1 || nStep > 3)
            return nStep;
        return pc.UpdateQuestContentsString(game, ID, 1, s_contents[nStep - 1], 0, 0, 0, 0, 1, dwArg != 0) ? 1 : 0;
    }

    /// <summary>
    /// Slot 21 (vf21 0x89BBB0): status 6 (dropped) is closed (status 4) and saved first. A closed
    /// quest drops its spots unless the soldier offers it again (the level grade to level 64 is not
    /// 4, the quest never finished, QNO_WC_GENARAL_SW_1 finished): then the soldier's spot (kind 4
    /// below level 64, else 1). In progress: the spot of <paramref name="npc"/> when it is the NPC
    /// of the step (or the one before it) and the player holds the item of the step.
    /// </summary>
    /// <remarks>
    /// The original reads the step without a NULL check and the NPC's game ID without one (both
    /// NPCs null): the port returns 0 then.
    /// </remarks>
    public int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        QuestServer server = game.Quests.Server;
        if (pc.GetQuestStatus(ID) == 6)
        {
            pc.UpdateQuestStatus(game, ID, 4, true, true);
            pc.SaveQuestNow(game, ID);
        }
        else
        {
            if (IsInProgress(pc))
            {
                if (GetStep(pc) is not { } dwStep)
                    return 0;
                uint dwKind;
                uint dwKind2;
                string item;
                if (dwStep == 1)
                {
                    item = Item01;
                    if (npc == Npcs[NpcSoldier])
                        (dwKind, dwKind2) = (1, 2);
                    else if (npc == Npcs[NpcIslam])
                        (dwKind, dwKind2) = (1, 1);
                    else
                        return 0;
                }
                else if (dwStep == 2)
                {
                    item = Item02;
                    if (npc == Npcs[NpcIslam])
                        (dwKind, dwKind2) = (1, 2);
                    else if (npc == Npcs[NpcHorse])
                        (dwKind, dwKind2) = (1, 1);
                    else
                        return 0;
                }
                else if (dwStep == 3)
                {
                    item = Item03;
                    if (npc == Npcs[NpcSoldier])
                        (dwKind, dwKind2) = (0, 3);
                    else if (npc == Npcs[NpcHorse])
                        (dwKind, dwKind2) = (1, 2);
                    else
                        return 0;
                }
                else
                {
                    return unchecked((int)(dwStep - 3));
                }
                int nResult = HasItem(game, pc, item);
                if (nResult == 0)
                    return nResult;
                if (npc == null)
                    return 0;
                return unchecked((int)pc.RegisterSpotObject(game, ID, npc.GameID, dwKind != 0, dwKind2, true));
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 4)
                return byStatus;
        }

        // closed (status 4)
        if (QuestServer.GetLevelGrade(pc.Level, 0x40) == 4)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        if (pc.GetQuestAchievementCount(ID) >= 1)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        uint dwOther = server.GetQuestIDByCodeName("QNO_WC_GENARAL_SW_1");
        if (pc.GetQuestAchievementCount(dwOther) < 1 || Npcs[NpcSoldier] is not { } soldier)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        uint dwSpotKind = pc.Level < 0x40 ? 4u : 1u;
        return unchecked((int)pc.RegisterSpotObject(game, ID, soldier.GameID, true, dwSpotKind, true));
    }

    /// <summary>
    /// Slot 22 (vf22 0x89A620): the NPC ID of every code name of <see cref="NpcNames"/> sent to the
    /// player (UpdateQuestNpcID; a missing code name asserts and ends the loop).
    /// </summary>
    public void SendNpcIDs(Game game, PlayerCharacter pc) => QuestScriptUtil.SendNpcIDs(game, pc, ID, NpcNames);

    /// <summary>Slot 23 (vf23 0x89A720): <see cref="SendNpcIDs"/> of <see cref="NpcNames2"/>.</summary>
    public void SendNpcIDs2(Game game, PlayerCharacter pc) => QuestScriptUtil.SendNpcIDs(game, pc, ID, NpcNames2);

    /// <summary>
    /// Slot 24 (vf24 0x89A3F0; the same code as CBasicQuest's 0x926B20): CQuestBase::RegisterAtRefObj
    /// of the NPC code name.
    /// </summary>
    public int RegisterAtNPC(Game game, string codeName) => RegisterAtRefObj(game, codeName);

    /// <summary>
    /// Slot 25 (vf25 0x89B0D0): the talk of the soldier: he gives the quest (item 01) and takes
    /// item 03 back for the reward.
    /// </summary>
    /// <remarks>
    /// The original reads the step without a NULL check (0 here); another step asserts (BSAssertFail's
    /// eax: 0 here), as does a failed deletion of item 03.
    /// </remarks>
    public int OnTalkSoldier(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = Handlers[NpcSoldier, 0];
        if (nKind != 0)
        {
            if (nKind != 2)
                return nKind - 2;
            switch (menu.Page)
            {
                case 0:
                {
                    if (menu.Response != 5)
                    {
                        menu.Page = 10;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_03", s_ok, 1, handler);
                    }
                    pc.AddItemExt(game, 0, Item01, 1, out ushort wResult, 0, 0, 0, 0, true);
                    if (wResult != 1)
                    {
                        menu.Page = 10;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_05", s_ok, 1, handler);
                    }
                    int nResult = pc.PrepareQuestData(game, ID);
                    if (nResult != 1)
                        return nResult;
                    menu.Page = 1;
                    QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_02", s_ok, 1, handler);
                    SetStep(pc, 1);
                    pc.UpdateQuestTimeLimit(game, ID, 0, 0, 1);
                    UpdateContents(game, pc, 1);
                    NpcNames.Add("NPC_CH_ISLAM");
                    SendNpcIDs(game, pc);
                    NpcNames.Clear();
                    pc.UpdateQuestStatus(game, ID, 1, false, true);
                    pc.UpdateQuestStartDataAll(game, ID);
                    pc.SaveQuestNow(game, ID);
                    game.Quests.Server.LogChar(pc, 200, ID, 0);
                    return 0;
                }
                case 1:
                    pc.TerminateMenu(game);
                    pc.SendQuestEventMessage("SN_TALK_QNO_WC_SOLDIER_SO_1_06");
                    return UpdateSpots(game, pc, npc);
                case 10:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                case 20:
                {
                    int nSlot = FindItemSlot(game, pc, Item03);
                    if (DeleteOneItem(game, pc, nSlot) != 1)
                    {
                        Diagnostics.AssertFail("CQNO_WC_SOLDIER_SO_1::OnTalkSoldier: " + Item03);
                        return 0;
                    }
                    GiveReward(game, npc, pc);
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                }
                default:
                    // eax: the jump table index of the default (4), or the page above 20
                    return menu.Page > 20 ? unchecked((int)menu.Page) : 4;
            }
        }

        if (pc.GetQuestStatus(ID) == 4)
        {
            menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_01", s_acceptDeny, 2, handler);
        }
        if (GetStep(pc) is not { } dwStep)
            return 0;
        if (dwStep == 1)
        {
            menu.Page = 10;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_04", s_ok, 1, handler);
        }
        if (dwStep == 3)
        {
            menu.Page = 20;
            return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_WC_SOLDIER_SO_1_22", handler);
        }
        Diagnostics.AssertFail("CQNO_WC_SOLDIER_SO_1::OnTalkSoldier: step " + dwStep);
        return 0;
    }

    /// <summary>
    /// Slot 26 (vf26 0x89B530): the talk of Islam: item 01 turns into item 02 and the player goes
    /// on to the horse. Some menus pass the quest ID 0 (as the original).
    /// </summary>
    public int OnTalkIslam(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = Handlers[NpcIslam, 0];
        if (nKind != 0)
        {
            if (nKind != 2)
                return nKind - 2;
            switch (menu.Page)
            {
                case 0:
                    menu.Page = 1;
                    // the quest ID is 0 here
                    return QuestScriptUtil.ShowMenu(pc, 0, "SN_TALK_QNO_WC_SOLDIER_SO_1_09", s_acceptDeny, 2, handler);
                case 1:
                {
                    if (menu.Response != 5)
                    {
                        menu.Page = 10;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_11", s_ok, 1, handler);
                    }
                    int nSlot = FindItemSlot(game, pc, Item01);
                    if (nSlot > 0 && pc.MutateItemAt(game, unchecked((byte)nSlot), Item02) == 0)
                    {
                        menu.Page = 10;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_13", s_ok, 1, handler);
                    }
                    SetStep(pc, 2);
                    pc.SaveQuestNow(game, ID);
                    NpcNames.Add("NPC_KT_HORSE");
                    SendNpcIDs(game, pc);
                    NpcNames.Clear();
                    UpdateContents(game, pc, 0);
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_10", s_ok, 1, handler);
                }
                case 2:
                    pc.TerminateMenu(game);
                    pc.SendQuestEventMessage("SN_TALK_QNO_WC_SOLDIER_SO_1_14");
                    return UpdateSpots(game, pc, npc);
                case 10:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                default:
                    // eax: the jump table index of the default (4), or the page above 10
                    return menu.Page > 10 ? unchecked((int)menu.Page) : 4;
            }
        }

        if (GetStep(pc) is not { } dwStep)
            return 0;
        if (dwStep == 1)
        {
            menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, 0, "SN_TALK_QNO_WC_SOLDIER_SO_1_08", s_next, 1, handler);
        }
        menu.Page = 10;
        return QuestScriptUtil.ShowMenu(pc, 0, "SN_TALK_QNO_WC_SOLDIER_SO_1_12", s_ok, 1, handler);
    }

    /// <summary>
    /// Slot 27 (vf27 0x89B870): the talk of the horse: item 02 turns into item 03, the player goes
    /// back to the soldier (status 8).
    /// </summary>
    /// <remarks>A failed turn ends the menu and asserts (BSAssertFail's eax: 0 here).</remarks>
    public int OnTalkHorse(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = Handlers[NpcHorse, 0];
        if (nKind != 0)
        {
            if (nKind != 2)
                return nKind - 2;
            switch (menu.Page)
            {
                case 0:
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_17", s_next, 1, handler);
                case 1:
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_18", s_acceptDeny, 2, handler);
                case 2:
                {
                    if (menu.Response != 5)
                    {
                        menu.Page = 10;
                        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_20", s_ok, 1, handler);
                    }
                    int nSlot = FindItemSlot(game, pc, Item02);
                    if (nSlot > 0 && pc.MutateItemAt(game, unchecked((byte)nSlot), Item03) == 0)
                    {
                        pc.TerminateMenu(game);
                        Diagnostics.AssertFail("CQNO_WC_SOLDIER_SO_1::OnTalkHorse: " + Item02);
                        return 0;
                    }
                    SetStep(pc, 3);
                    pc.SaveQuestNow(game, ID);
                    NpcNames2.Add("NPC_WC_SOLDIER_SO");
                    SendNpcIDs2(game, pc);
                    NpcNames2.Clear();
                    UpdateContents(game, pc, 0);
                    pc.UpdateQuestStatus(game, ID, 8, true, true);
                    menu.Page = 3;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_19", s_ok, 1, handler);
                }
                case 3:
                    pc.TerminateMenu(game);
                    pc.SendQuestEventMessage("SN_TALK_QNO_WC_SOLDIER_SO_1_23");
                    return UpdateSpots(game, pc, npc);
                case 10:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, npc);
                default:
                    // eax: the jump table index of the default (5), or the page above 10
                    return menu.Page > 10 ? unchecked((int)menu.Page) : 5;
            }
        }

        if (GetStep(pc) is not { } dwStep)
            return 0;
        if (dwStep != 2)
        {
            menu.Page = 10;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_21", s_ok, 1, handler);
        }
        menu.Page = 0;
        return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_SOLDIER_SO_1_16", s_next, 1, handler);
    }

    /// <summary>
    /// sub_89BE90: the reward given (exp / SP exp with the NPC's game ID, gold up to 10000000,
    /// written back), backup (0x80), the achievement counted, the quest closed (status 4), saved
    /// and logged (201). 1 (also without a reward block).
    /// </summary>
    public int GiveReward(Game game, GameObject? npc, PlayerCharacter pc)
    {
        if (Reward is not { } reward)
            return 1;
        if (reward.Exp > 0 || reward.SPExp > 0)
            pc.OffsetExpPoint(game, npc?.GameID ?? 0, reward.Exp, reward.SPExp, false);
        int nGold = reward.Gold;
        if (nGold > 0)
        {
            if (nGold >= 10000000)
                nGold = 10000000;
            reward.Gold = nGold;
            pc.QuestOffsetGold(game, reward.Gold, 1, 1, 1);
        }
        game.BackupPlayer(pc, 0x80);
        pc.AddQuestAchievementCount(game, ID);
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 201, ID, 0);
        return 1;
    }

    /// <summary>sub_89BF80: the reward block filled from the _RefQuestReward row of the quest. 1; 0 without a row.</summary>
    public int LoadReward(Game game, uint dwQuestID)
    {
        if (game.RefData.FindQuestReward(dwQuestID) is not { } row)
            return 0;
        if (Reward != null)
            QuestScriptUtil.CopyQuestReward(Reward, row);
        return 1;
    }
}
