using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Engine;

/// <summary>
/// CQuestBase (QuestBase.h; IQuest, vftable 0xB2A7FC, 20 slots, 0x30 bytes): the base of the quest
/// and event objects of the quest scripts (CBasicQuest / CQuestAType, CNormalEvent / CEventAType
/// and the content classes). The quest manager keeps them by ID.
/// </summary>
/// <remarks>
/// <para>
/// The slots keep their numbers in the documentation. The ones of the original that hand objects
/// as DWORDs take the objects here: the game, the player, the item.
/// </para>
/// <para>
/// Slots 2, 3, 4 and 17 are pure in the original (abstract here). The other slots with a body are
/// the folded one-line functions of the binary (slot 0 0x9856E0, 1 0x559000, 13 / 14 / 16 0x9371F0,
/// 15 0x66B100, 18 0x677A00, 19 0x5ECFD0) and the getters 0x871B80 .. 0x871BE0.
/// </para>
/// </remarks>
public abstract class QuestObject
{
    /// <summary>sub_871AE0: the code name; the ID and the automatic flag 0, the minimum level 1, the flags 0.</summary>
    protected QuestObject(string codeName)
    {
        ArgumentNullException.ThrowIfNull(codeName);
        CodeName = codeName;
    }

    /// <summary>+04 m_strCodeName (slot 5, GetName 0x871B80).</summary>
    public string CodeName { get; }
    /// <summary>+20 m_dwID (slot 6, GetID 0x871B90).</summary>
    public uint ID { get; protected internal set; }
    /// <summary>+24 m_nAutoQuest (slot 7, IsAutoQuest 0x871BA0): a quest every player gets (g_vecAutoQuest).</summary>
    public int AutoQuest { get; protected internal set; }
    /// <summary>+28 m_nMinLevel (slot 8, GetMinLevel 0x823DB0): 1.</summary>
    public int MinLevel { get; protected internal set; } = 1;
    /// <summary>+2C m_byEvent (slot 9, IsEvent 0x871BB0): an event object (g_vecEventObject), not a quest.</summary>
    public byte IsEvent { get; protected internal set; }
    /// <summary>
    /// +2D m_by2D (slot 10, 0x871BC0): the achievement limit of a quest (the script block's
    /// LuaSetAchievementLimit), the event script data's +0x768 of an event. Read by
    /// <see cref="QuestManager.GetAchievementLimit"/> (sub_580A90).
    /// </summary>
    public byte AchievementLimit { get; protected internal set; }
    /// <summary>
    /// +2E m_by2E (slot 11, 0x871BD0): the divide type of a quest (LuaSetDivideType, the party's
    /// share of it). Read by <see cref="QuestManager.GetDivideType"/> (sub_580AB0).
    /// </summary>
    public byte DivideType { get; protected internal set; }
    /// <summary>+2F m_byGlobalEvent (slot 12, 0x871BE0): 1 for an event every kill / pick is shared for (g_vecGlobalEventID).</summary>
    public byte GlobalEvent { get; protected internal set; }

    /// <summary>
    /// CQuestBase::RegisterAtRefObj (CBasicQuest::vf79 0x926B20; the same code is a slot of
    /// CQNO_WC_SOLDIER_SO_1 and CQSP_ALL_POTION_1 .. 3): the ID is added to the IDs of the reference
    /// object of the code name (<see cref="QuestLookups.RefObjQuestIDs"/>). 1; without such an
    /// object asserted, 0.
    /// </summary>
    public int RegisterAtRefObj(Game game, string codeName) =>
        RegisterAt(game, game.Quests.Lookups.RefObjQuestIDs, codeName, "CQuestBase::RegisterAtRefObj");

    /// <summary>
    /// CQuestBase::RegisterAtItemObj (the code of CBasicQuest vf89 0x926CC0, CNormalEvent vf27
    /// 0x92E9A0 and CSummonScrollEvent vf25 0x934B20, inlined in each): the same with the map the
    /// use of an item reads (<see cref="QuestLookups.RefObjItemQuestIDs"/>).
    /// </summary>
    public int RegisterAtItemObj(Game game, string codeName) =>
        RegisterAt(game, game.Quests.Lookups.RefObjItemQuestIDs, codeName, "CQuestBase::RegisterAtItemObj");

    private int RegisterAt(Game game, SortedDictionary<uint, List<uint>> map, string codeName, string where)
    {
        if (game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
        {
            Diagnostics.AssertFail(where + ": " + codeName);
            return 0;
        }
        QuestLookups.Add(map, (uint)refObj.ID, ID);
        return 1;
    }

    /// <summary>Slot 0 (mov eax, 1 / ret 8): 1. Its callers are not known.</summary>
    public virtual int Slot00(object? arg1, object? arg2) => 1;

    /// <summary>Slot 1 (xor eax, eax / ret 8): true when the object takes the use of the item (RaiseUseItemEvent).</summary>
    public virtual bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item) => false;

    /// <summary>
    /// Slot 2: the event raise (Quest::CQuestManager::OnQuestDataJob): the object of the event, the
    /// event, the kind, the argument of the raise (CNormalEvent::RaiseEvent dispatches on the event).
    /// </summary>
    public abstract int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg);

    /// <summary>Slot 3: the object was accepted by the player.</summary>
    public abstract int OnAccepted(Game game, PlayerCharacter pc);

    /// <summary>Slot 4: the object is taken down (CNormalEvent::Uninitialize).</summary>
    public abstract int Uninitialize(Game game);

    /// <summary>Slot 13 (0x9371F0): the script data of the quest was reloaded (ID, code name; QuestManager.ResetScripts).</summary>
    public virtual void OnScriptReset13(Game game, uint dwID, string codeName)
    {
    }

    /// <summary>Slot 14 (0x9371F0): the second notice of the reload.</summary>
    public virtual void OnScriptReset14(Game game, uint dwID, string codeName)
    {
    }

    /// <summary>Slot 15 (0x66B100): called for the first object of the registry before it is set up.</summary>
    public virtual void Slot15(Game game)
    {
    }

    /// <summary>
    /// Slot 16: a registration for the slot of an object (CNormalEvent: the first handler of the
    /// NPC). The base (0x9371F0, ret 8) does not set eax; 0 here. No caller is known.
    /// </summary>
    public virtual int Slot16(QuestEventRegistration? registration, GameObject? obj) => 0;

    /// <summary>Slot 17: the set-up of the object (not listed by a script; CNormalEvent::Initialize). 0 for a failure.</summary>
    public abstract int Initialize(Game game);

    /// <summary>Slot 18 (mov eax, 1 / ret 4): the set-up of an object the event list names (its script function).</summary>
    public virtual int InitializeFromEventList(Game game, string scriptName) => 1;

    /// <summary>Slot 19 (mov eax, 1 / ret): the set-up of an object the quest list names.</summary>
    public virtual int InitializeFromQuestList(Game game) => 1;

    /// <inheritdoc/>
    public override string ToString() => $"{CodeName} [{ID}]";
}
