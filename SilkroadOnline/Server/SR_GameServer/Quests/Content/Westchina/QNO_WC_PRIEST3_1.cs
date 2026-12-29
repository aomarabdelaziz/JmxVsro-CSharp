using System.Buffers.Binary;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// sPriest3QuestData (QNO_WC_PRIEST3_1.h): the view of the quest data of a player of
/// <see cref="QNO_WC_PRIEST3_1"/> (the 16 bytes of <see cref="QuestEntry.Data"/>).
/// </summary>
public readonly ref struct Priest3QuestData
{
    private readonly Span<byte> _data;

    /// <summary>The view of the quest data.</summary>
    public Priest3QuestData(Span<byte> data) => _data = data;

    /// <summary>+0 m_nRemainSec: the seconds left to bring the item back (15 at the pick-up).</summary>
    public int RemainSec
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_data);
        set => BinaryPrimitives.WriteInt32LittleEndian(_data, value);
    }

    /// <summary>+4 m_by04: 1 after the pick-up, 0 when the status goes back to 1.</summary>
    public byte By04 { get => _data[4]; set => _data[4] = value; }
}

/// <summary>
/// CQNO_WC_PRIEST3_1 (QNO_WC_PRIEST3_1.h/.cpp, 0x8982D0 .. 0x89A0C0; vftable 0xB2FAA4, 21 slots,
/// 0xDC bytes; the global g_QNO_WC_PRIEST3_1 0xD35C00, dynamic initializer sub_898320): a
/// CQuestBase with a body of its own (not a CBasicQuest). The priest NPC_WC_PRIEST3 gives the
/// quest; the monsters MOB_DH_NACHAL / MOB_DH_NACHAL_CLON drop ITEM_QNO_WC_PRIEST3_1_01 (20 %), the
/// player has 15 seconds after the pick-up to bring it back (event 14 counts down; at 0 the item
/// turns into ITEM_QNO_WC_PRIEST3_1_02 and the quest is dropped). The priest takes the item for 50
/// ITEM_ETC_SCROLL_RETURN_02 and the reward. Offered from level 59 to a player who never finished it.
/// </summary>
/// <remarks>
/// Slots 0, 1, 5 .. 16, 18 and 19 are the CQuestBase ones; slot 20 is <see cref="UpdateSpots"/>.
/// The binary's RaiseEvent returns a char (the low byte of the last call's eax); the port returns
/// the full value, 1 where the original returns an address.
/// </remarks>
public sealed class QNO_WC_PRIEST3_1 : QuestObject
{
    private const string Item01 = "ITEM_QNO_WC_PRIEST3_1_01";
    private const string Priest = "NPC_WC_PRIEST3";

    // sub_8985E0's monsters, in its order.
    private static readonly string[] s_mobs = ["MOB_DH_NACHAL_CLON", "MOB_DH_NACHAL"];
    private static readonly string[] s_ok = ["SN_TALK_COMMON_OK"];
    private static readonly string[] s_acceptDeny = ["SN_TALK_COMMON_ACCEPT", "SN_TALK_COMMON_DENY"];

    /// <summary>sub_898320: CQuestBase with the code name, both vectors empty, the reward block.</summary>
    public QNO_WC_PRIEST3_1() : base("QNO_WC_PRIEST3_1")
    {
    }

    /// <summary>+030 m_pReward: the reward block (null after slot 4).</summary>
    public QuestReward? Reward = new();
    /// <summary>+034 m_pPriest: the priest found by slot 17.</summary>
    public CharacterObject? PriestNpc;
    /// <summary>+038 m_adwHandler: the handlers of the events 1, 10 and 11 of the priest (the other 29 DWORDs are free).</summary>
    public readonly QuestEventRegistration?[] Handlers = new QuestEventRegistration?[3];
    /// <summary>+0B8 m_bReady: 1 after slot 17 succeeded.</summary>
    public uint Ready;
    /// <summary>+0BC m_vecNPCName2: only emptied (slot 4).</summary>
    public List<string> NpcNames2 { get; } = [];
    /// <summary>+0CC m_vecNPCName: the NPCs of <see cref="SendNpcIDs"/>.</summary>
    public List<string> NpcNames { get; } = [];

    /// <summary>
    /// Slot 2 (vf02 0x898B80): the event raise. 1: the talk of the priest; 4: a monster killed: 20 %
    /// for a handler of its event 6; 5: the quest is given; 6: the monster drops the item; 8: the
    /// quest is dropped; 9: an item picked up: the countdown starts; 10: slot 20; 11: the talk menu
    /// item; 14: the second timer; 15: an item used; 20: the block operation of the item; 21: the
    /// contents; 60: the reward item chosen. The objects: 1 / 10 / 11 (NPC, player), 4 (player,
    /// monster), 5 (-, player), 6 (monster, player), 8 / 14 / 20 (player), 9 / 15 (player, item), 21
    /// (player, flag).
    /// </summary>
    /// <remarks>
    /// Without the player of an event (the original dereferences it) 0. Event 21's flag is the
    /// fourth DWORD of the raise (the code name pointer of the player's event 21): a non-null
    /// argument other than a 0 number is set.
    /// </remarks>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        switch (nEvent)
        {
            case 1:
                return arg is PlayerCharacter talker ? OnTalk(game, obj, nKind, talker) : 0;
            case 4:
                return obj is PlayerCharacter killer && arg is GameObject monster ? OnMonsterKilled(game, killer, monster) : 0;
            case 5:
            {
                if (Ready == 0 || arg is not PlayerCharacter pc)
                    return 0;
                pc.Menu.Page = 4;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_PRIEST3_1_02", s_ok, 1, Handlers[0]);
                return StartQuest(game, pc);
            }
            case 6:
            {
                if (obj is not CharacterObject dropper || arg is not PlayerCharacter pc)
                    return 0;
                if (pc.GetQuestData(ID) == null)
                    return 0;
                dropper.ForceDropItem(game, Item01, 1, pc.GameID, 0, false, false, 0, null);
                return pc.SetEventResultInfo(ID, 6, 1) ? 1 : 0;
            }
            case 8:
            {
                if (obj is not PlayerCharacter pc)
                    return 0;
                DropQuest(game, pc);
                return UpdateSpots(game, pc, null);
            }
            case 9:
                return obj is PlayerCharacter picker ? OnItemPicked(game, picker, arg) : 0;
            case 10:
                return arg is PlayerCharacter leaver ? UpdateSpots(game, leaver, obj) : 0;
            case 11:
                return arg is PlayerCharacter menuOwner ? OnTalkMenu(game, menuOwner) : 0;
            case 14:
                return obj is PlayerCharacter timed ? OnSecond(game, timed) : 0;
            case 15:
            {
                if (obj is not PlayerCharacter pc)
                    return 0;
                string code = BasicQuest.CodeNameOf(arg) ?? string.Empty;
                int nResult = pc.InquireSameItem(game, 0, code, 2, 0, true);
                if (nResult <= 0)
                    return nResult;
                // Util_StrCmpNoCase: 0 when equal (the sign of the difference otherwise)
                nResult = Math.Sign(string.Compare(Item01, code, StringComparison.OrdinalIgnoreCase));
                if (nResult != 0)
                    return nResult;
                return unchecked((int)pc.SetEventResult(0));
            }
            case 20:
            {
                if (obj is not PlayerCharacter pc)
                    return 0;
                if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
                {
                    byte byStatus = pc.GetQuestStatus(ID);
                    if (byStatus != 8)
                        return byStatus;
                }
                if (pc.GetQuestData(ID) == null)
                    return 0;
                if (QuestScriptUtil.InquireItem(game, pc, Item01, 2, 0) == 0)
                    return 0;
                return unchecked((int)pc.ForceBlockOperation(0x60000));
            }
            case 21:
            {
                if (obj is not PlayerCharacter pc)
                    return 0;
                uint dwReset = arg switch
                {
                    null => 0u,
                    int n => unchecked((uint)n),
                    uint n => n,
                    _ => 1u,
                };
                return UpdateContents(game, pc, 0, dwReset);
            }
            case 60:
                return QuestScriptUtil.ChooseRewardItem(Reward, nKind);
            default:
                // for the events 1 .. 60 al holds the default index of the jump table (0x899424)
                if (unchecked((uint)(nEvent - 1)) > 0x3B)
                    return nEvent - 1;
                return 13;
        }
    }

    // Event 1: the talk of the priest.
    private int OnTalk(Game game, GameObject? npc, int nKind, PlayerCharacter pc)
    {
        QuestMenuContext menu = pc.Menu;
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_PRIEST3_1_01", s_acceptDeny, 2, Handlers[0]);
            }
            if (QuestScriptUtil.InquireItem(game, pc, Item01, 2, -1) != 0)
            {
                if (ExchangeItem(game, pc))
                {
                    menu.Page = 2;
                    return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_WC_PRIEST3_1_06", Handlers[0]);
                }
                menu.Page = 3;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_PRIEST3_1_05", s_ok, 1, Handlers[0]);
            }
            menu.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_PRIEST3_1_04", s_ok, 1, Handlers[0]);
        }
        if (nKind != 2)
            return nKind - 2;
        switch (menu.Page)
        {
            case 0:
            {
                if (menu.Response != 5)
                {
                    menu.Page = 4;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_PRIEST3_1_03", s_ok, 1, Handlers[0]);
                }
                int nResult = pc.PrepareQuestData(game, ID);
                if (nResult != 1)
                    return nResult;
                menu.Page = 4;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_PRIEST3_1_02", s_ok, 1, Handlers[0]);
                return StartQuest(game, pc);
            }
            case 2:
                GiveReward(game, pc, npc);
                pc.AddQuestAchievementCount(game, ID);
                CloseQuest(game, pc);
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, npc);
            case 1:
            case 3:
            case 4:
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, npc);
            default:
                return unchecked((int)menu.Page);
        }
    }

    // Event 4: a monster killed: MOB_DH_NACHAL(_CLON) has a 20 % chance to get a handler of its
    // event 6 (its drop).
    private int OnMonsterKilled(Game game, PlayerCharacter pc, GameObject monster)
    {
        if (pc.GetQuestData(ID) == null)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        QuestServer server = game.Quests.Server;
        string code = monster.QuestCodeName;
        if (QuestServer.CompareText(code, "MOB_DH_NACHAL_CLON") != 0)
        {
            int nResult = QuestServer.CompareText(code, "MOB_DH_NACHAL");
            if (nResult != 0)
                return nResult;
        }
        if (!server.CheckPercent(0.2f))
            return 0;
        // the original returns the registration
        return monster.RegisterEventHandler(1, ID, 6) != null ? 1 : 0;
    }

    // Event 9: the quest item picked up: 15 seconds to bring it to the priest.
    private int OnItemPicked(Game game, PlayerCharacter pc, object? item)
    {
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        int nResult = QuestServer.CompareText(BasicQuest.CodeNameOf(item) ?? string.Empty, Item01);
        if (nResult != 0)
            return nResult;
        Priest3QuestData data = new(entry.Data);
        data.RemainSec = 15;
        data.By04 = 1;
        pc.SaveQuestNow(game, ID);
        pc.UpdateQuestTimeLimit(game, ID, unchecked((uint)(data.RemainSec / 60)), unchecked((uint)(data.RemainSec % 60)), 0);
        SendNpcIDs(game, pc);
        pc.UpdateQuestStatus(game, ID, 8, true, true);
        UpdateContents(game, pc, 0, 0);
        pc.SendQuestEventMessage("SN_TALK_QNO_WC_PRIEST3_1_07");
        pc.Quests.ResetQuestBlock(game);
        return 0;
    }

    // Event 11: the talk menu item shown in progress, when offered, or after a drop (back to status 4).
    private int OnTalkMenu(Game game, PlayerCharacter pc)
    {
        bool bEnable = false;
        if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8 || CanOffer(pc))
        {
            bEnable = true;
        }
        else if (pc.GetQuestStatus(ID) == 6)
        {
            pc.UpdateQuestStatus(game, ID, 4, true, true);
            pc.SaveQuestNow(game, ID);
            bEnable = true;
        }
        string name = game.Quests.Server.GetQuestName(ID);
        return pc.EnableTalkMenuItem(name, bEnable) ? 1 : 0;
    }

    // Event 14: the second timer: at 0 the item held turns into _02 and the quest is dropped; every
    // 10 seconds the time limit is sent again.
    private int OnSecond(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        Priest3QuestData data = new(entry.Data);
        if (data.RemainSec >= 1)
            --data.RemainSec;
        int nRemain = data.RemainSec;
        if (nRemain != 0)
        {
            int nMin = nRemain / 60;
            int nSec = nRemain % 60;
            if (nSec % 10 == 0 && unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item01, 2, 0)) > 0)
                pc.UpdateQuestTimeLimit(game, ID, unchecked((uint)nMin), unchecked((uint)nSec), 0);
        }
        else if (QuestScriptUtil.InquireItem(game, pc, Item01, 2, 0) > 0)
        {
            int nCount = QuestScriptUtil.InquireItem(game, pc, Item01, 1, 0);
            int nSlot = QuestScriptUtil.InquireItem(game, pc, Item01, 0, 0);
            if (nCount != 0 && pc.MutateItemAt(game, unchecked((byte)nSlot), "ITEM_QNO_WC_PRIEST3_1_02") == 0)
            {
                // the log names the items without "WC_"
                game.Quests.Server.Log(0x2000001,
                    $"Item Mutate fail : {pc.Name}, ITEM_QNO_PRIEST3_1_01[{nSlot}] -> ITEM_QNO_PRIEST3_1_02");
            }
            DropQuest(game, pc);
            UpdateSpots(game, pc, null);
            pc.SendQuestEventMessage("SN_TALK_QNO_WC_PRIEST3_1_08");
        }
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 3 (vf03 0x899480): in progress (1 / 7 / 8, else the status) with quest data (else 0):
    /// the player handlers registered again, the priest's ID sent when the item is held (status 8),
    /// the time limit (with the item) and the contents, the quest blocks reset. 0.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        QuestScriptUtil.RegisterPlayerHandlers(pc, ID, 4, 9, 15, 21, 14);
        if (pc.GetQuestStatus(ID) == 8)
        {
            NpcNames.Add(Priest);
            SendNpcIDs(game, pc);
            NpcNames.Clear();
        }
        int nRemainSec = new Priest3QuestData(entry.Data).RemainSec;
        int nSec = nRemainSec % 60;
        int nMin = nRemainSec / 60;
        if (QuestScriptUtil.InquireItem(game, pc, Item01, 2, 0) != 0)
            pc.UpdateQuestTimeLimit(game, ID, unchecked((uint)nMin), unchecked((uint)nSec), 1);
        UpdateContents(game, pc, 0, 0);
        pc.Quests.ResetQuestBlock(game);
        return 0;
    }

    /// <summary>
    /// Slot 4 (vf04 0x8989F0, chunk 120): both vectors emptied, the reward block freed and cleared.
    /// 0 (the binary returns nothing).
    /// </summary>
    public override int Uninitialize(Game game)
    {
        NpcNames2.Clear();
        NpcNames.Clear();
        Reward = null;
        return 0;
    }

    /// <summary>
    /// Slot 17 (vf17 0x8983F0): not ready; the quest ID of the code name (0 ends with 0), the global
    /// event flag, the achievement limit 1, the priest and its code name into
    /// <see cref="NpcNames"/>, the registration at the monsters (a failure ends with 0), the
    /// handlers cleared; with the priest its handlers of the events 1, 10 and 11, the interaction 2,
    /// its talk menu title and item and the registration at its reference object (a failure ends
    /// with 0); the reward (a failure ends with 0). Ready, 1.
    /// </summary>
    public override int Initialize(Game game)
    {
        QuestServer server = game.Quests.Server;
        Ready = 0;
        ID = server.GetQuestIDByCodeName(CodeName);
        if (ID == 0)
            return 0;
        GlobalEvent = 1;
        AchievementLimit = 1;
        PriestNpc = server.FindNPCByCodeName(Priest);
        NpcNames.Add(Priest);
        if (RegisterAtMobs(game) == 0)
            return 0;
        Array.Clear(Handlers);
        if (PriestNpc is { } npc)
        {
            Handlers[0] = npc.RegisterEventHandler(1, ID, 1);
            Handlers[1] = npc.RegisterEventHandler(1, ID, 10);
            Handlers[2] = npc.RegisterEventHandler(1, ID, 11);
            if (npc is NpcObject npcObject)
                npcObject.AddAvailableInteraction(2);
            if (npc is NpcNpcObject talker)
            {
                talker.SetTalkMenuTitle("SN_NPC_WC_PRIEST3_QS");
                talker.RegisterTalkMenuItem(server.GetQuestName(ID), Handlers[0], false);
            }
            if (RegisterAtPriest(game) == 0)
                return 0;
        }
        if (LoadReward(game, ID) == 0)
            return 0;
        Ready = 1;
        return 1;
    }

    /// <summary>
    /// Slot 20 (vf20 0x899A80): the spot of the priest for the player (<paramref name="npc"/> is not
    /// read). Status 6 is closed (4) and saved first. Closed: the priest's spot (kind 4 below level
    /// 69, else 1) when he offers the quest and the level grade to 69 is not 4, else every spot goes.
    /// In progress: the priest's spot (kind 3 with the item, 2 without). 0 when not ready or without
    /// the priest.
    /// </summary>
    /// <remarks>The binary returns nothing (eax is the last call's or garbage on the early exit: 0 here).</remarks>
    public int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0 || PriestNpc is not { } priest)
            return 0;
        if (pc.GetQuestStatus(ID) == 6)
        {
            pc.UpdateQuestStatus(game, ID, 4, true, true);
            pc.SaveQuestNow(game, ID);
        }
        else if (pc.GetQuestStatus(ID) != 4)
        {
            uint dwKind = unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item01, 2, 0)) > 0 ? 3u : 2u;
            return unchecked((int)pc.RegisterSpotObject(game, ID, priest.GameID, true, dwKind, true));
        }
        int nGrade = QuestServer.GetLevelGrade(pc.Level, 0x45);
        if (!CanOffer(pc) || nGrade == 4)
            return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
        uint dwOfferKind = pc.Level < 0x45 ? 4u : 1u;
        return unchecked((int)pc.RegisterSpotObject(game, ID, priest.GameID, true, dwOfferKind, true));
    }

    /// <summary>
    /// sub_8985E0: the quest ID into g_mapRefObjEventIDs at both monsters (once per monster). 1; 0
    /// (asserted) without a reference object.
    /// </summary>
    public int RegisterAtMobs(Game game)
    {
        SortedDictionary<uint, List<uint>> map = game.Quests.Lookups.RefObjEventIDs;
        foreach (string mob in s_mobs)
        {
            if (game.RefData.FindRefObjByCodeName(mob) is not { } refObj)
            {
                Diagnostics.AssertFail("CQNO_WC_PRIEST3_1::RegisterAtMobs: " + mob);
                return 0;
            }
            uint dwRefObjID = unchecked((uint)refObj.ID);
            if (!map.TryGetValue(dwRefObjID, out List<uint>? ids))
                map.Add(dwRefObjID, [ID]);
            else if (!ids.Contains(ID))
                ids.Add(ID);
        }
        return 1;
    }

    /// <summary>sub_898850: CQuestBase::RegisterAtRefObj of NPC_WC_PRIEST3 (an inlined copy).</summary>
    public int RegisterAtPriest(Game game) => RegisterAtRefObj(game, Priest);

    /// <summary>sub_898A80: the NPC ID of every code name of <see cref="NpcNames"/> sent to the player.</summary>
    public void SendNpcIDs(Game game, PlayerCharacter pc) => QuestScriptUtil.SendNpcIDs(game, pc, ID, NpcNames);

    // TakeQuestItem (QNO_WC_PRIEST3_1.cpp): one quest item taken when the player has one (asserted on failure).
    private static void TakeQuestItem(Game game, PlayerCharacter pc)
    {
        if (QuestScriptUtil.InquireItem(game, pc, Item01, 2, 0) == 0)
            return;
        if (QuestScriptUtil.DeleteItem(game, pc, QuestScriptUtil.InquireItem(game, pc, Item01, 0, 0), 1, 0) != 1)
            Diagnostics.AssertFail("CQNO_WC_PRIEST3_1::TakeQuestItem");
    }

    /// <summary>
    /// sub_899680: the quest started for the player (status 1, not notified; the handlers of the
    /// events 4, 9, 15, 21 and 14; one quest item taken; the contents; the start data; saved; logged
    /// 200; the quest blocks reset). 0 (ResetQuestBlock's eax).
    /// </summary>
    public int StartQuest(Game game, PlayerCharacter pc)
    {
        pc.UpdateQuestStatus(game, ID, 1, false, true);
        QuestScriptUtil.RegisterPlayerHandlers(pc, ID, 4, 9, 15, 21, 14);
        TakeQuestItem(game, pc);
        UpdateContents(game, pc, 1, 0);
        pc.UpdateQuestStartDataAll(game, ID);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 200, ID, 0);
        pc.Quests.ResetQuestBlock(game);
        return 0;
    }

    /// <summary>
    /// sub_899800: the handlers removed, logged 201 with the achievement count, closed (status 4)
    /// and saved, the quest blocks reset. 0.
    /// </summary>
    public int CloseQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 15, 21, 14);
        ushort wCount = pc.GetQuestAchievementCount(ID);
        game.Quests.Server.LogChar(pc, 201, ID, wCount);
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        pc.Quests.ResetQuestBlock(game);
        return 0;
    }

    /// <summary>
    /// sub_8998D0: the handlers removed, the quest item taken, dropped (status 6, not notified),
    /// saved, logged 202, the quest blocks reset. 0.
    /// </summary>
    public int DropQuest(Game game, PlayerCharacter pc)
    {
        QuestScriptUtil.UnregisterPlayerHandlers(pc, ID, 4, 9, 15, 21, 14);
        TakeQuestItem(game, pc);
        pc.UpdateQuestStatus(game, ID, 6, false, true);
        pc.SaveQuestNow(game, ID);
        game.Quests.Server.LogChar(pc, 202, ID, 0);
        pc.Quests.ResetQuestBlock(game);
        return 0;
    }

    /// <summary>
    /// sub_8999F0: the count of the quest item as the contents SN_CON_QNO_WC_PRIEST3_1; with
    /// <paramref name="bReset"/> and status 8 the data's m_by04 0 and status 1 (1, 1) first. The
    /// kind is "no item held" (the low byte of the eighth argument; the original keeps the upper
    /// bytes of <paramref name="dwArg"/>, which the BYTE drops).
    /// </summary>
    /// <remarks>The original writes the quest data without a NULL check; without it the write is skipped.</remarks>
    public int UpdateContents(Game game, PlayerCharacter pc, uint dwArg, uint bReset)
    {
        QuestEntry? entry = pc.GetQuestData(ID);
        if (bReset != 0 && pc.GetQuestStatus(ID) == 8)
        {
            if (entry != null)
                new Priest3QuestData(entry.Data).By04 = 0;
            pc.UpdateQuestStatus(game, ID, 1, true, true);
        }
        int nCount = QuestScriptUtil.InquireItem(game, pc, Item01, 2, 0);
        byte byKind = nCount < 1 ? (byte)1 : (byte)0;
        return pc.UpdateQuestContentsString(game, ID, 1, "SN_CON_QNO_WC_PRIEST3_1", 1, unchecked((uint)nCount), 0, 0,
            byKind, dwArg != 0) ? 1 : 0;
    }

    /// <summary>sub_899BA0: true when the priest offers the quest (not dropped, level 59, never finished).</summary>
    public bool CanOffer(PlayerCharacter pc) =>
        pc.GetQuestStatus(ID) != 6 && pc.Level >= 0x3B && pc.GetQuestAchievementCount(ID) == 0;

    /// <summary>
    /// sub_899BE0: the quest item for 50 ITEM_ETC_SCROLL_RETURN_02 (the deletion's last argument 1
    /// and the add's mode 1: both only validate); true when both worked.
    /// </summary>
    public bool ExchangeItem(Game game, PlayerCharacter pc)
    {
        int nSlot = QuestScriptUtil.InquireItem(game, pc, Item01, 0, 0);
        if (QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 1) != 1)
            return false;
        pc.AddItemExt(game, 0, "ITEM_ETC_SCROLL_RETURN_02", 50, out ushort wResult, 0, 0, 1, 0, true);
        return wResult == 1;
    }

    /// <summary>sub_899EA0: 1 when the player has a free slot per reward item; 0 without the reward block.</summary>
    public int HasRewardSlots(PlayerCharacter pc)
    {
        if (Reward == null)
            return 0;
        int nCount = Reward.Items.Count;
        return pc.FindEmptySlotNum(0, out _) >= nCount ? 1 : 0;
    }

    /// <summary>
    /// sub_899C60: the quest item taken first (one), then the reward items (a new stack each, with
    /// the binding option of the rent code name when it is one), experience (with the NPC's game ID),
    /// gold (at most 10000000, written back), backup (128), logged 204. 1 (also without a reward
    /// block); 0 when the slots, the deletion or an item fails.
    /// </summary>
    public int GiveReward(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Reward is not { } reward)
            return 1;
        if (HasRewardSlots(pc) == 0)
            return 0;
        if (QuestScriptUtil.DeleteItem(game, pc, QuestScriptUtil.InquireItem(game, pc, Item01, 0, 0), 1, 0) != 1)
            return 0;
        foreach (QuestRewardItem item in reward.Items.Values)
        {
            if (game.RefData.FindRefObj(unchecked((int)item.ItemObjID)) is not { } refObj)
                return 0;
            string? rent = game.RefData.FindRentItem(item.RentCodeName) != null ? item.RentCodeName : null;
            pc.AddItemExt(game, 0, refObj.CodeName128, unchecked((int)item.Count), out ushort wResult, 0, 0, 0, 0, true, 0, rent);
            if (wResult != 1)
                return 0;
        }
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
        game.BackupPlayer(pc, 128);
        game.Quests.Server.LogChar(pc, 204, ID, 0);
        return 1;
    }

    /// <summary>
    /// sub_899ED0: the reward block from _RefQuestReward and the first row of every group of
    /// _RefQuestRewardItems as a reward item (keyed by its ItemObjID; an existing key keeps its
    /// item). 1, or 0 without a _RefQuestReward row.
    /// </summary>
    public int LoadReward(Game game, uint dwQuestID)
    {
        if (game.RefData.FindQuestReward(dwQuestID) is not { } row || Reward is not { } reward)
            return 0;
        QuestScriptUtil.CopyQuestReward(reward, row);
        if (game.RefData.FindQuestRewardItems(dwQuestID) is not { } groups)
            return 1;
        foreach (List<RefQuestRewardItem> rows in groups.Values)
        {
            if (rows.Count == 0)
                continue;
            RefQuestRewardItem first = rows[0];
            reward.Items.TryAdd(unchecked((uint)first.ItemObjID), new QuestRewardItem
            {
                ItemObjID = unchecked((uint)first.ItemObjID),
                Count = first.Dw2C,
                Filled = 1,
                RentCodeName = first.Str30,
            });
        }
        return 1;
    }
}
