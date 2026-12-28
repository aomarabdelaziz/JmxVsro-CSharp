using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Events;

/// <summary>
/// CNormalEvent (NormalEvent.h/.cpp; vftable 0xB3F29C, 46 slots, 0x8E4 bytes; ctor 0x92DDD0): the
/// event object of the event scripts (base of CEventAType and the CQEV_* events). Its script
/// (InsertScriptData) fills the pay items, the drop items, the NPCs and the reward; the event
/// raises reach the handler slots 36 .. 45 through <see cref="RaiseEvent"/>.
/// </summary>
/// <remarks>
/// The slots keep their numbers in the documentation. The members and the base slots are in this
/// file, the event's own slots in NormalEvent.Slots.cs. The handlers take the game, the object of
/// the event, the event, the kind and the other object of the raise (the player for most events).
/// </remarks>
public abstract partial class NormalEvent : QuestObject
{
    /// <summary>The NPCs of an event (the handler table has a row per NPC).</summary>
    public const int MaxNpcs = 5;
    /// <summary>The registrations kept per NPC (the events 1, 11 and 60, then free entries).</summary>
    public const int HandlersPerNpc = 8;

    /// <summary>
    /// CNormalEvent::ctor (0x92DDD0): the talk "SN_TALK_COMMON_OK", the ID 0, +8E0 / +8E2 1, the
    /// first drop ratio 0, event 1 to slot 30, one drop item, no pay items or ratios, the drop items
    /// cleared, the reward cleared, the reward of the pay items.
    /// </summary>
    protected NormalEvent(string codeName) : base(codeName)
    {
        ID = 0;
    }

    /// <summary>+034 m_apszMenu: the menu texts of the NPCs, 10 per NPC ([10 * n + k] is the script data's menu [n, k]).</summary>
    public readonly string?[] Menus = new string?[100];
    /// <summary>+1C4 m_apszFunction: the script functions (0 CONVERSATION_SINGLE, 1 GET_AVAILABLE_INTERACTION, 2 EVENT_NPC_SPWAN, 3 EVENT_TIMER).</summary>
    public readonly string?[] Functions = new string?[10];
    /// <summary>+1EC m_nFunctionCount.</summary>
    public int FunctionCount;
    /// <summary>+1F0 m_dwTalkMenuItem: the talk menu item of the event (SetEventOne).</summary>
    public string? TalkMenuItem;
    /// <summary>+1F4 m_apszNPCCodeName: the NPCs ([0]: the NPCs SetupNPCs uses).</summary>
    public readonly string?[] NpcCodeNames = new string?[MaxNpcs];
    /// <summary>+21C m_aadwNPCHandler: per NPC the registrations of the events 1, 11 and 60, then free entries.</summary>
    public readonly QuestEventRegistration?[,] NpcHandlers = new QuestEventRegistration?[MaxNpcs, HandlersPerNpc];
    /// <summary>+2BC m_pszTalk: "SN_TALK_COMMON_OK".</summary>
    public string Talk = "SN_TALK_COMMON_OK";
    /// <summary>+2C0 m_nPayItemCount.</summary>
    public int PayItemCount;
    /// <summary>+2C4 m_vecPayItemCount: the count of each pay item, -1 for an item without a count.</summary>
    public List<int> PayItemCounts { get; } = [];
    /// <summary>+2D4 m_nRatioCount.</summary>
    public int RatioCount;
    /// <summary>+2D8 m_nDropItemCount2: the script's drop item count (slot 18 checks the first drop item only with it).</summary>
    public int DropItemCount2;
    /// <summary>+2DC m_nDropItemCount: 1.</summary>
    public int DropItemCount = 1;
    /// <summary>+2E0 m_afCumRatio: the cumulative ratios of the pay items.</summary>
    public readonly float[] CumulativeRatios = new float[100];
    /// <summary>+470 m_afDropRatio.</summary>
    public readonly float[] DropRatios = new float[20];
    /// <summary>+4C0 m_Reward: the reward of the event's _RefEventReward row (slot 31).</summary>
    public EventReward Reward { get; } = new();
    /// <summary>+4E0 m_afRatio: the ratio of each pay item, percent.</summary>
    public readonly float[] Ratios = new float[100];
    /// <summary>+670 m_apszPayItem: the pay item code names.</summary>
    public readonly string?[] PayItems = new string?[100];
    /// <summary>+800 m_apszDropItem: the drop item code names.</summary>
    public readonly string?[] DropItems = new string?[20];
    /// <summary>
    /// +850 m_apszMenu0: the menu texts of the first NPC (InsertScriptData): [0] the talk menu title
    /// (EVENT_MENUSTRING_GREETING), [1] NOT_ACHIEVED, [2] INVENTORY_FULL, [3] ACHIEVED, [5]
    /// REQUEST_ACCEPT_QUEST.
    /// </summary>
    public readonly string?[] FirstNpcMenus = new string?[10];
    /// <summary>+878 m_adw878: [0 .. 5] the menu answers (SetEventTwo); ShowMenu gets them from [0].</summary>
    public readonly string?[] Answers = new string?[20];
    /// <summary>+8C8 m_vecNPC: the NPCs found by slot 28.</summary>
    public List<CharacterObject> NpcObjects { get; } = [];
    /// <summary>+8D8 m_nEvent01Mode: 1 event 1 goes to slot 29, else slot 30.</summary>
    public int Event01Mode;
    /// <summary>+8DC m_dw8DC: 1 the reward of the reference data (GiveReward), else the pay items.</summary>
    public uint RewardFromRefData;
    /// <summary>+8E0 m_w8E0: 1.</summary>
    public ushort W8E0 = 1;
    /// <summary>+8E2 m_w8E2: 1.</summary>
    public ushort W8E2 = 1;

    /// <summary>
    /// Slot 2 (vf02 0x92E800): the event to its handler slot (the handlers' result is the result).
    /// An unknown event is asserted and logged ("UNHANDLED QUEST EVENT!! EVENTID[%d]"), 0.
    /// </summary>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        switch (nEvent)
        {
            case 1: return OnEvent01(game, obj, 1, nKind, arg);
            case 4: return OnEvent04(game, obj, 4, nKind, arg);
            case 6: return OnEvent06(game, obj, 6, nKind, arg);
            case 9: return OnEvent09(game, obj, 9, nKind, arg);
            case 11: return OnEvent11(game, obj, 11, nKind, arg);
            case 15: return OnEvent15(game, obj, 15, nKind, arg);
            case 20: return OnEvent20(game, obj, 20, nKind, arg);
            case 21: return OnEvent21(game, obj, 21, nKind, arg);
            case 28: return OnEvent28(game, obj, 28, nKind, arg);
            case 60: return OnEvent60(game, obj, 60, nKind, arg);
            default:
                Diagnostics.AssertFail($"UNHANDLED QUEST EVENT!! EVENTID[{nEvent}]");
                return 0;
        }
    }

    /// <summary>
    /// Slot 3 (vf03 0x92F460): the player's volatile data of the event gets the registrations of the
    /// events 4, 9, 15, 21 (slots 0 .. 3) and 28 (slot 5). 1 when the last one was made.
    /// </summary>
    /// <remarks>The original returns the last registration as a DWORD; without the event's data (not added yet) nothing is kept here.</remarks>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        object?[]? data = pc.Quests.FindEventData(ID);
        QuestEventRegistration? e04 = pc.RegisterEventHandler(1, ID, 4);
        QuestEventRegistration? e09 = pc.RegisterEventHandler(1, ID, 9);
        QuestEventRegistration? e15 = pc.RegisterEventHandler(1, ID, 15);
        QuestEventRegistration? e21 = pc.RegisterEventHandler(1, ID, 21);
        QuestEventRegistration? e28 = pc.RegisterEventHandler(1, ID, 28);
        if (data != null)
        {
            data[0] = e04;
            data[1] = e09;
            data[2] = e15;
            data[3] = e21;
            data[5] = e28;
        }
        return e28 != null ? 1 : 0;
    }

    /// <summary>
    /// Slot 4 (vf04 0x92E700): "Quest Uninitialize: %s[%d]" logged, every NPC drops its three
    /// registrations, the NPC list is emptied. 0.
    /// </summary>
    public override int Uninitialize(Game game)
    {
        game.Quests.Server.Log(0, $"Quest Uninitialize: {CodeName}[{(int)ID}]");
        for (int n = 0; n < NpcObjects.Count; ++n)
        {
            CharacterObject npc = NpcObjects[n];
            npc.UnregisterEventHandler(NpcHandlers[n, 0]);
            npc.UnregisterEventHandler(NpcHandlers[n, 1]);
            npc.UnregisterEventHandler(NpcHandlers[n, 2]);
        }
        NpcObjects.Clear();
        return 0;
    }

    /// <summary>Slot 16 (vf16 0x92E970): the first registration of the NPC (its index in the NPC list). The index * 32.</summary>
    public override int Slot16(QuestEventRegistration? registration, GameObject? obj)
    {
        int nIndex = FindNPCIndex(obj);
        if (nIndex < MaxNpcs)
            NpcHandlers[nIndex, 0] = registration;
        return nIndex * 32;
    }

    /// <summary>sub_92E360: the first registration of the NPC of the index.</summary>
    public QuestEventRegistration? GetNPCHandler(int nIndex) => NpcHandlers[nIndex, 0];

    /// <summary>
    /// sub_92E370: entry <paramref name="nIndex"/> of the handler table counted over the rows (four
    /// byte steps, unlike <see cref="GetNPCHandler"/>). Returns the event.
    /// </summary>
    public NormalEvent SetHandlerValue(int nIndex, QuestEventRegistration? registration)
    {
        NpcHandlers[nIndex / HandlersPerNpc, nIndex % HandlersPerNpc] = registration;
        return this;
    }

    /// <summary>sub_92F720: the menu answer of the index.</summary>
    public string? GetValue878(int nIndex) => Answers[nIndex];

    /// <summary>sub_92F730: the pay item code name of the index.</summary>
    public string? GetPayItem(int nIndex) => PayItems[nIndex];

    /// <summary>sub_92F6D0: the index of the NPC in the NPC list, its count when it is not there.</summary>
    public int FindNPCIndex(GameObject? npc)
    {
        int nIndex = 0;
        for (; nIndex < NpcObjects.Count; ++nIndex)
        {
            if (ReferenceEquals(NpcObjects[nIndex], npc))
                break;
        }
        return nIndex;
    }
}

/// <summary>CEventAType (QEV_WINTER_EVENT_2009.h; ctor 0x872220): an event of the event list ("EVENT_LIST()", QuestScripts_CreateEvent sub_9163B0).</summary>
public sealed class EventAType(string codeName) : NormalEvent(codeName)
{
    /// <summary>Slot 21 (ReturnConst_1_3 0x5ECFD0): 1.</summary>
    public override int SetupConfig(Game game) => 1;
}

/// <summary>
/// sEventRewardItem (NormalEvent.h, 0x2C bytes; ctor sub_92DB00): a reward item of an event, from
/// the _RefEventRewardItems row of the item (slot 31).
/// </summary>
public sealed class EventRewardItem
{
    /// <summary>+00 m_dwRefItemID: ItemObjID.</summary>
    public uint RefItemID;
    /// <summary>+04 m_dwCount: the row's dw08.</summary>
    public uint Count;
    /// <summary>+08 m_bSelected: chosen for the player (PickRandomReward / event 60).</summary>
    public uint Selected;
    /// <summary>+0C m_fRatio: the row's f0C, percent.</summary>
    public float Ratio;
    /// <summary>+10 m_strRentCodeName.</summary>
    public string RentCodeName = string.Empty;
}

/// <summary>
/// sEventReward (NormalEvent.h, 0x20 bytes at CNormalEvent +0x4C0; ctor sub_92DB70): the reward of
/// an event, from the _RefEventReward row of the event (slot 31).
/// </summary>
public sealed class EventReward
{
    /// <summary>+00 m_nGold: dw08.</summary>
    public int Gold;
    /// <summary>+04 m_nExp: dw0C.</summary>
    public int Exp;
    /// <summary>+08 m_nSPExp: dw10.</summary>
    public int SPExp;
    /// <summary>+0C m_nSkillPoint: dw14.</summary>
    public int SkillPoint;
    /// <summary>+10 m_byHwanLevel: b18.</summary>
    public byte HwanLevel;
    /// <summary>+11 m_byInventoryExpand: b19.</summary>
    public byte InventoryExpand;
    /// <summary>+12 m_byItemCount: b05.</summary>
    public byte ItemCount;
    /// <summary>+13 m_byType: b04; 0 every item, 1 the player's choice (event 60), 2 one random item.</summary>
    public byte Type;
    /// <summary>+14 m_mapItem: the items by ItemObjID.</summary>
    public SortedDictionary<uint, EventRewardItem> Items { get; } = [];

    /// <summary>sub_92DCC0 (Clear): the values zero, the items emptied.</summary>
    public void Clear()
    {
        Gold = 0;
        Exp = 0;
        SPExp = 0;
        SkillPoint = 0;
        HwanLevel = 0;
        InventoryExpand = 0;
        ItemCount = 0;
        Type = 0;
        Items.Clear();
    }
}
