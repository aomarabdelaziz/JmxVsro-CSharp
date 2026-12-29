using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Engine;

/// <summary>
/// Quest::CQuestManager (QuestManager.h, GameServer_2.cpp; the object 0xCE2610): the quest and
/// event objects of the quest scripts by ID, the quest references by code name, the event raises
/// of the game into them and the handler the scripts register. It takes the objects' quest events
/// (<see cref="IQuestEventSink"/>).
/// </summary>
/// <remarks>
/// <para>
/// The globals of the original belong to the manager: g_vecAutoQuest (<see cref="AutoQuests"/>),
/// g_vecEventObject (<see cref="EventObjects"/>), g_vecGlobalEventID (<see cref="GlobalEventIDs"/>).
/// The quests are kept ordered by ID, as the std::map of the original: the raises to every quest go
/// in that order.
/// </para>
/// <para>
/// The log functions of the original return LogPrintf's result, which no caller tests; 0 here.
/// </para>
/// </remarks>
public sealed class QuestManager : IQuestEventSink
{
    private readonly Game _game;
    private readonly SortedDictionary<uint, QuestObject> _quests = [];
    private readonly Dictionary<string, RefQuest> _codeNames = new(StringComparer.Ordinal);
    private readonly SortedDictionary<uint, uint> _values = [];
    private readonly List<uint> _valueSet = [];
    private readonly List<QuestObject> _autoQuests = [];
    private readonly List<QuestObject> _eventObjects = [];
    private readonly List<uint> _globalEventIDs = [];

    /// <summary>The dynamic initializer 0x57FC50 (and 0x57A9B0 of the quest server): the manager, its script host and server.</summary>
    public QuestManager(Game game)
    {
        _game = game;
        Scripts = new QuestScriptHost(this);
        Server = new QuestServer(game, this);
        Registry = new QuestRegistry(game, this);
    }

    /// <summary>The game of the manager (the script functions and their handlers act on it).</summary>
    internal Game Game => _game;

    /// <summary>The IDs registered at reference objects and the quest ID sets (globals of BasicQuest.cpp).</summary>
    public QuestLookups Lookups { get; } = new();

    /// <summary>+04 m_ScriptHost: the script states and their data.</summary>
    public QuestScriptHost Scripts { get; }
    /// <summary>Quest::CGameServer (g_pQuestGameServer): what the quest scripts call in the game.</summary>
    public QuestServer Server { get; }
    /// <summary>The quest and event objects of the scripts (g_vecBasicQuest) and their set-up.</summary>
    public QuestRegistry Registry { get; }
    /// <summary>+3C m_pEventHandler: the scripts' event checks (null until <see cref="QuestServer.SetQuestEventHandler"/>).</summary>
    public IQuestEventHandler? EventHandler { get; internal set; }

    /// <summary>+08 m_mapQuest: the quests (IDs below 10000) by ID.</summary>
    public IReadOnlyDictionary<uint, QuestObject> Quests => _quests;
    /// <summary>g_vecAutoQuest (0xCE25DC): the automatic quests.</summary>
    public IReadOnlyList<QuestObject> AutoQuests => _autoQuests;
    /// <summary>g_vecEventObject (0xCE25EC): the event objects (IDs from 10000).</summary>
    public IReadOnlyList<QuestObject> EventObjects => _eventObjects;
    /// <summary>g_vecGlobalEventID (0xCE25FC): the IDs every kill / pick is shared for.</summary>
    public IReadOnlyList<uint> GlobalEventIDs => _globalEventIDs;

    /// <summary>
    /// sub_57FE70 (Initialize): the quest references by code name, then the quest scripts are set
    /// up (QuestScripts_Initialize, <see cref="QuestRegistry.Initialize"/>). 1.
    /// </summary>
    public byte Initialize()
    {
        IndexCodeNames();
        Registry.Initialize();
        return 1;
    }

    /// <summary>The first part of <see cref="Initialize"/>: the quest references by code name (a test without scripts calls it alone).</summary>
    internal void IndexCodeNames()
    {
        foreach (RefQuest quest in _game.RefData.Quests.Values)
            _codeNames.TryAdd(quest.CodeName, quest);
    }

    /// <summary>
    /// sub_57FFE0 (RegisterQuest): an event object goes to the event objects; a quest into the map
    /// unless its ID is there (logged), an automatic one also to the automatic quests. A global
    /// event (slot 12 == 1) adds the ID to the global IDs.
    /// </summary>
    public void RegisterQuest(uint dwQuestID, QuestObject quest)
    {
        if (quest.IsEvent != 0)
        {
            _eventObjects.Add(quest);
        }
        else
        {
            if (_quests.ContainsKey(dwQuestID))
            {
                // "RegisterQuest error: the quest is not registered or a duplicate quest"
                Diagnostics.Log(LogFlags.Warning,
                    $"RegisterQuest\uC5D0\uB7EC : \uD018\uC2A4\uD2B8 \uB4F1\uB85D \uC774 \uC548\uB418\uC5C8\uAC70\uB098 \uC911\uBCF5 \uD018\uC2A4\uD2B8  [{(int)dwQuestID}][{quest.CodeName}]");
                return;
            }
            _quests.Add(dwQuestID, quest);
            if (quest.AutoQuest != 0)
                _autoQuests.Add(quest);
        }
        if (quest.GlobalEvent == 1)
            _globalEventIDs.Add(dwQuestID);
    }

    // sub_5800D0 .. sub_580120: the slots of the event handler with the caller's arguments. The
    // original calls through the handler unchecked; without one (not set yet) the check says 0.

    /// <summary>sub_5800D0: slot 0 of the event handler.</summary>
    public int CheckEventSlot0(uint dwID, object? arg) => Handler()?.CheckEvent0(dwID, arg) ?? 0;

    /// <summary>sub_580110: slot 1 of the event handler.</summary>
    public bool GetObjEventIDs(CharacterObject obj, List<uint> ids) => Handler()?.GetObjEventIDs(obj, ids) ?? false;

    /// <summary>sub_5800E0: slot 2 of the event handler.</summary>
    public int CheckEventSlot2(uint dwID, GameObject obj) => Handler()?.CheckEvent2(dwID, obj) ?? 0;

    /// <summary>sub_5800F0: slot 3 of the event handler.</summary>
    public int CheckEventSlot3(uint dwID, int nEvent, object? arg) => Handler()?.CheckEvent3(dwID, nEvent, arg) ?? 0;

    /// <summary>sub_580120: slot 4 of the event handler.</summary>
    public bool GetKind53EventIDs(List<uint> ids) => Handler()?.GetKind53EventIDs(ids) ?? false;

    /// <summary>sub_580100: slot 5 of the event handler.</summary>
    public int CheckQuest5(uint dwQuestID) => Handler()?.CheckQuest5(dwQuestID) ?? 0;

    // The quest manager's +0x3C: the event handler (CGetHaveQuestID), installed by the registry;
    // null only before QuestRegistry.Initialize (the original reads it unchecked).
    private IQuestEventHandler? Handler() => EventHandler;

    /// <summary>sub_580130: the minimum level of the quest (slot 8), 0 without one.</summary>
    public int GetQuestMinLevel(uint dwQuestID) => FindQuest(dwQuestID)?.MinLevel ?? 0;

    /// <summary>
    /// sub_580150 (slot 22 of the quest server): the value is added to the key's value; a new key
    /// needs a positive value (else asserted, 0). 1.
    /// </summary>
    public int AddValue(uint dwKey, uint dwValue)
    {
        if (!_values.TryGetValue(dwKey, out uint dwOld))
        {
            if ((int)dwValue <= 0)
            {
                Diagnostics.AssertFail("CQuestManager::Sub580150: value");
                return 0;
            }
            _values.Add(dwKey, dwValue);
            return 1;
        }
        _values[dwKey] = unchecked(dwOld + dwValue);
        return 1;
    }

    /// <summary>sub_5801E0 (slot 23): the key's value, 0 without one.</summary>
    public int GetValue(uint dwKey) => _values.TryGetValue(dwKey, out uint dwValue) ? (int)dwValue : 0;

    /// <summary>
    /// sub_580240 (slot 24): flag 0 removes every match of the value from the set; a set flag
    /// asserts on a present value and appends it.
    /// </summary>
    public void SetValueFlag(uint dwFlag, uint dwValue)
    {
        if (dwFlag == 0)
        {
            _valueSet.RemoveAll(v => v == dwValue);
            return;
        }
        if (_valueSet.Contains(dwValue))
            Diagnostics.AssertFail("CQuestManager::Sub580240: present");
        _valueSet.Add(dwValue);
    }

    /// <summary>sub_5802D0 (slot 25): 0 when the value is in the set, else 1.</summary>
    public int IsValueFree(uint dwValue) => _valueSet.Contains(dwValue) ? 0 : 1;

    /// <summary>sub_580320: the quest of the ID, null without one.</summary>
    public QuestObject? FindQuest(uint dwQuestID) => _quests.GetValueOrDefault(dwQuestID);

    /// <summary>
    /// sub_580380 (RaiseUseItemEvent): the use of the item is offered to the quests, then to the
    /// event objects, whose check of event 22 passes (slot 3 of the handler); true when one took it
    /// (slot 1).
    /// </summary>
    public bool RaiseUseItemEvent(PlayerCharacter pc, InventoryItem item)
    {
        foreach ((uint dwID, QuestObject quest) in _quests)
        {
            if (CheckEventSlot3(dwID, 22, item) == 0)
                continue;
            if (quest.CheckRaise(_game, pc, item))
                return true;
        }
        foreach (QuestObject evt in _eventObjects)
        {
            if (CheckEventSlot3(evt.ID, 22, item) != 0 && evt.CheckRaise(_game, pc, item))
                return true;
        }
        return false;
    }

    /// <inheritdoc/>
    int IQuestEventSink.OnQuestDataJob(uint dwID, object? arg, uint dwFilter, GameObject obj, int nEvent) =>
        OnQuestDataJob(dwID, arg, (int)dwFilter, obj, nEvent, false);

    /// <summary>
    /// sub_5804B0 (OnQuestDataJob): the event reaches slot 2 of the quest (IDs below 10000) or the
    /// event object of the ID; with <paramref name="all"/> every quest and event object (0).
    /// A missing one is logged (0).
    /// </summary>
    /// <param name="dwQuestID">The quest or event of the event.</param>
    /// <param name="arg">The argument of the raise (a player, an item, a value).</param>
    /// <param name="nKind">The kind (the filter of the raise).</param>
    /// <param name="obj">The object the event belongs to.</param>
    /// <param name="nEvent">The event.</param>
    /// <param name="all">Every quest and event object, not the one of the ID.</param>
    public int OnQuestDataJob(uint dwQuestID, object? arg, int nKind, GameObject? obj, int nEvent, bool all)
    {
        if (!all)
        {
            QuestObject? target;
            if (dwQuestID >= 10000)
            {
                target = FindEventObject(dwQuestID);
                if (target == null)
                {
                    // "Event:RaiseEvent error: the event cannot be found"
                    Diagnostics.Log(LogFlags.Warning, $"Event:RaiseEvent\uC5D0\uB7EC : \uD574\uB2F9 Event\uB97C \uCC3E\uC744 \uC218 \uC5C6\uB2E4 [{(int)dwQuestID}]");
                    return 0;
                }
            }
            else
            {
                target = FindQuest(dwQuestID);
                if (target == null)
                {
                    // "Quest:RaiseEvent error: the quest cannot be found"
                    Diagnostics.Log(LogFlags.Warning, $"Quest:RaiseEvent\uC5D0\uB7EC : \uD574\uB2F9 \uD018\uC2A4\uD2B8\uB97C \uCC3E\uC744 \uC218 \uC5C6\uB2E4 [{(int)dwQuestID}]");
                    return 0;
                }
            }
            return target.RaiseEvent(_game, obj, nEvent, nKind, arg);
        }
        // A raise may change the lists: the quests and events of the start are raised.
        foreach (QuestObject quest in _quests.Values.ToArray())
            quest.RaiseEvent(_game, obj, nEvent, nKind, arg);
        foreach (QuestObject evt in _eventObjects.ToArray())
            evt.RaiseEvent(_game, obj, nEvent, nKind, arg);
        return 0;
    }

    /// <summary>
    /// sub_580630 (OnQuestAdded): event 17 {player, quest} to the global handlers (kind 0; 3
    /// stops), slot 3 of the quest, event 17 again (kind 2). 0 without the quest.
    /// </summary>
    public int OnQuestAdded(uint dwQuestID, PlayerCharacter pc)
    {
        EventHandlers handlers = _game.Worlds.GlobalEventHandlers;
        GameEventArg before = new();
        before.WriteObject(pc).WriteUInt32(dwQuestID);
        int nResult = handlers.FireChecked(GameEvents.KindBefore, 17, before);
        if (nResult == 3)
            return nResult;
        QuestObject? quest = FindQuest(dwQuestID);
        if (quest == null)
            return 0;
        quest.OnAccepted(_game, pc);
        GameEventArg after = new();
        after.WriteObject(pc).WriteUInt32(dwQuestID);
        return handlers.FireChecked(GameEvents.KindAfter, 17, after);
    }

    /// <summary>sub_580900 (FindQuestByCodeName): the quest reference of the code name, null without one.</summary>
    public RefQuest? FindQuestByCodeName(string codeName) => _codeNames.GetValueOrDefault(codeName);

    /// <summary>sub_580A00 (FindEventObject): the event object of the ID; asserted and null without one.</summary>
    public QuestObject? FindEventObject(uint dwEventID)
    {
        foreach (QuestObject evt in _eventObjects)
        {
            if (evt.ID == dwEventID)
                return evt;
        }
        Diagnostics.AssertFail("CQuestManager::FindEventObject");
        return null;
    }

    /// <summary>sub_580A70 (OnEventAdded): slot 3 of the event object, 0 without one.</summary>
    public int OnEventAdded(uint dwEventID, PlayerCharacter pc) => FindEventObject(dwEventID)?.OnAccepted(_game, pc) ?? 0;

    /// <summary>sub_580A90: the achievement limit of the quest (slot 10), 0 without one.</summary>
    public byte GetAchievementLimit(uint dwQuestID) => FindQuest(dwQuestID)?.AchievementLimit ?? 0;

    /// <summary>sub_580AB0: the divide type of the quest (slot 11), 0 without one.</summary>
    public byte GetDivideType(uint dwQuestID) => FindQuest(dwQuestID)?.DivideType ?? 0;

    /// <summary>loc_580620 (Update): the quest timers (<see cref="QuestServer.UpdateTimers"/>).</summary>
    public int Update() => Server.UpdateTimers();

    /// <summary>
    /// sub_580AD0 (ResetScripts; the server window's frame command): the quest script files are run
    /// again and the quest list is read; every listed quest with a reference and an object hears
    /// it (slots 13 / 14).
    /// </summary>
    public int ResetScripts()
    {
        Diagnostics.Log(LogFlags.Warning, "Quest Script Data Reset Start");
        QuestScriptData data = Scripts.QuestData;
        data.ResetQuestBlock();
        Scripts.LoadQuestFiles();
        Scripts.QuestState.DoString("QUEST_LIST()");
        int nCount = data.ListB.Count;
        for (int i = 0; i < nCount; ++i)
        {
            RefQuest? refQuest = FindQuestByCodeName(data.ListB.Names[i]);
            if (refQuest == null)
                continue;
            // A listed quest without a quest object is skipped (the original calls through NULL).
            if (FindQuest((uint)refQuest.ID) is not { } quest)
                continue;
            quest.OnScriptReset13(_game, (uint)refQuest.ID, refQuest.CodeName);
            quest.OnScriptReset14(_game, (uint)refQuest.ID, refQuest.CodeName);
        }
        Diagnostics.Log(LogFlags.Warning, "Quest Script Data Reset End");
        return 0;
    }
}
