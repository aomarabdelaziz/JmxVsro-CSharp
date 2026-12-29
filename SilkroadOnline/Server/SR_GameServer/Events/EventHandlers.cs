using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Events;

/// <summary>
/// The events of the handler tables (<see cref="EventHandlers"/>) the ported code fires: the
/// numbers of the original's Fire / IsEventBlocked calls.
/// </summary>
public static class GameEvents
{
    /// <summary>Kind 0: fired before the action (a handler answering 3 may stop it).</summary>
    public const int KindBefore = 0;
    /// <summary>Kind 1: the notifications of a player / a monster tick.</summary>
    public const int KindNotify = 1;
    /// <summary>Kind 2: fired after the action.</summary>
    public const int KindAfter = 2;

    /// <summary>1: an object is removed from the game {object, DWORD 0} (CGame::RemoveObject).</summary>
    public const int Removed = 1;
    /// <summary>2: a character was killed {victim, attacker} (FireKillEvent, GObjPC_2.cpp).</summary>
    public const int Killed = 2;
    /// <summary>3: an object enters the world {object} (CGObj::EnterWorld).</summary>
    public const int EnterWorld = 3;
    /// <summary>4: an object leaves the world {object} (CGObj::LeaveWorld).</summary>
    public const int LeaveWorld = 4;
    /// <summary>12: a player uses an item (EVENT_USE_ITEM, GObjPC_MsgHandler.cpp).</summary>
    public const int UseItem = 12;
    /// <summary>19: the update of a layer {its first object} (CGameWorldLayer::vf06).</summary>
    public const int LayerUpdate = 19;
    /// <summary>22: the party event of a member {player, BYTE kind, DWORD value} (CGObjPC::vf419).</summary>
    public const int PartyMember = 22;
    /// <summary>23: a player entered the game {player} (CGObjPC::OnEnteredWorld, kind 1).</summary>
    public const int EnterGame = 23;
    /// <summary>24: the box office's event of a player {player, ...} (CBoxOffice, kind 1).</summary>
    public const int BoxOffice = 24;
    /// <summary>25: a character uses a teleport {character, target, flag} (CGObjChar::UseTeleport, kind 1).</summary>
    public const int UseTeleport = 25;
    /// <summary>26: a player enters the script mode {player, time} (CGObjPC::EnterScriptMode, kind 1).</summary>
    public const int ScriptMode = 26;
    /// <summary>27: a player's life mode changed {player} (CGObjChar life state, kind 1).</summary>
    public const int LifeMode = 27;
    /// <summary>28: a player selects an object {player, object} (the select 0x7045).</summary>
    public const int SelectObject = 28;
    /// <summary>29: a player asks to be resurrected (EVENT_RESURRECT).</summary>
    public const int Resurrect = 29;
    /// <summary>30: an NPC died, before its drops {NPC} (CGObjNPC::OnDeath).</summary>
    public const int NpcDeath = 30;

    /// <summary>The handler took the event: the action of the caller stops (Fire's 3).</summary>
    public const int Handled = 3;
}

/// <summary>
/// CEVENTHandler (EventHandlers.h; vftable 0xB0456C, 0x24 bytes): one handler of a handler table,
/// with its optional timer. Derived handlers override <see cref="Handle"/> (slot 1).
/// </summary>
/// <remarks>
/// The original handler gets only the argument; a handler that needs the game or a manager is
/// given it when it is made (the code that registers it has them).
/// </remarks>
public class GameEventHandler
{
    /// <summary>GetTickCount_wrap_8 (the constructor): kind 3, event 32, active, the tick taken, no timer.</summary>
    public GameEventHandler()
    {
        Tick = unchecked((uint)Environment.TickCount);
    }

    /// <summary>+04 m_dwTick: the tick of the last timer check.</summary>
    public uint Tick { get; private set; }
    /// <summary>+08 m_dwNextTick: the next fire time, 0 without a timer.</summary>
    public uint NextTick { get; private set; }
    /// <summary>+0C m_dwInterval: the interval of the timer, 0 when it fires once.</summary>
    public uint Interval { get; private set; }
    /// <summary>+10 m_dwKind (3 until it is added).</summary>
    public int Kind { get; internal set; } = 3;
    /// <summary>+14 m_dwEvent (32 until it is added).</summary>
    public int Event { get; internal set; } = 32;
    /// <summary>+18 m_pList: the link list that holds the handler.</summary>
    public EventHandlerLinks? List { get; internal set; }
    /// <summary>+1C m_pHandlers: the table of the handler.</summary>
    public EventHandlers? Handlers { get; internal set; }
    /// <summary>+20 m_byActive: RemoveHandler switches it off (the handler stays in its map).</summary>
    public bool Active { get; internal set; } = true;

    /// <summary>
    /// CEVENTHandler::vf01 (0x63CCA0): the event. 0 / 2 go on, 1 ends the fire (0), 3 ends it with 3,
    /// 4 unlinks the handler and ends it with 4. The base answers 2.
    /// </summary>
    public virtual int Handle(GameEventArg arg) => 2;

    /// <summary>GetTickCount_wrap_9: the next fire time is now + delay, then every interval (0: once). Returns it.</summary>
    public uint SetTimer(uint dwDelay, uint dwInterval)
    {
        uint dwTick = unchecked((uint)Environment.TickCount);
        Tick = dwTick;
        NextTick = unchecked(dwDelay + dwTick);
        Interval = dwInterval;
        return NextTick;
    }

    /// <summary>
    /// GetTickCount_wrap_10: true without a fire time or when it passed (the next one moved by the
    /// interval; a timer without an interval stays due).
    /// </summary>
    public bool CheckTimer()
    {
        uint dwTick = unchecked((uint)Environment.TickCount);
        uint dwNext = NextTick;
        Tick = dwTick;
        if (dwNext == 0)
            return true;
        if (dwTick < dwNext)
            return false;
        if (Interval != 0)
            NextTick = unchecked(Interval + dwNext);
        return true;
    }

    /// <summary>sub_63CCB0: the handler leaves its list and is switched off in its table.</summary>
    public void Unlink() => List?.Unlink(this, true);
}

/// <summary>
/// CEventHandlerLinks (EventHandlers.h, a std::multimap keyed by the table): the links of handlers
/// to their tables (a table's own links, the links of a trigger data, the quests' lists).
/// </summary>
public sealed class EventHandlerLinks
{
    private readonly List<(EventHandlers Table, GameEventHandler Handler)> _links = [];

    /// <summary>The links in their order (the multimap is keyed by the table's address: the order is not kept).</summary>
    public int Count => _links.Count;

    internal void Add(EventHandlers table, GameEventHandler handler) => _links.Add((table, handler));

    /// <summary>sub_63C4A0: every link switches its handler off in its table and is erased.</summary>
    public void RemoveAll()
    {
        // The removal may not reach the list again (RemoveHandler without unlink).
        foreach ((EventHandlers table, GameEventHandler handler) in _links)
            table.RemoveHandler(handler, false);
        _links.Clear();
    }

    /// <summary>sub_63C360: the first link of the handler leaves the list (switched off in its table with <paramref name="bRemove"/>).</summary>
    public void Unlink(GameEventHandler handler, bool bRemove)
    {
        for (int i = 0; i < _links.Count; ++i)
        {
            if (!ReferenceEquals(_links[i].Handler, handler))
                continue;
            EventHandlers table = _links[i].Table;
            if (bRemove)
                table.RemoveHandler(handler, false);
            _links.RemoveAt(i);
            return;
        }
    }

    /// <summary>sub_63C400 (the quests' OnAbortQuest): the first link of a kind 0 handler of event 12 is removed from its table and leaves the list.</summary>
    public void UnlinkEvent12()
    {
        for (int i = 0; i < _links.Count; ++i)
        {
            (EventHandlers table, GameEventHandler handler) = _links[i];
            if (handler.Kind == GameEvents.KindBefore && handler.Event == GameEvents.UseItem)
            {
                table.RemoveHandler(handler, false);
                _links.RemoveAt(i);
                return;
            }
        }
    }
}

/// <summary>
/// CEventHandlers (EventHandlers.h; vftable 0xB04578, 0x34 bytes): the event handlers of a game
/// object (+0x40), of a game world layer (+0x34) and the global ones of the game (0xD15908). The
/// handlers of kinds 0 (before), 1 and 2 (after) by event, and the links of the handlers that
/// were added without a list of their own.
/// </summary>
public sealed class EventHandlers
{
    // m_amapHandler: per kind the handlers by event, each event's handlers in the order added
    // (the multimap keeps equal keys in insertion order).
    private readonly SortedDictionary<int, List<GameEventHandler>>?[] _handlers = new SortedDictionary<int, List<GameEventHandler>>?[3];

    /// <summary>+28 m_mapLink: the links of the handlers added without a list.</summary>
    public EventHandlerLinks Links { get; } = new();

    /// <summary>sub_63D450: no handler of the kind is registered for the event (switched off ones count).</summary>
    public bool HasNoHandler(int nKind, int nEvent) => _handlers[nKind] is not { } map || !map.ContainsKey(nEvent);

    /// <summary>
    /// sub_63D4A0: true when the event is not fired: neither the global table
    /// (<paramref name="global"/>, sub_63E5D0) nor this one has a handler of the kind for it.
    /// </summary>
    public bool IsEventBlocked(EventHandlers? global, int nKind, int nEvent)
    {
        if (global != null && !global.HasNoHandler(nKind, nEvent))
            return false;
        return HasNoHandler(nKind, nEvent);
    }

    /// <summary>
    /// sub_63D070: the handler gets its kind, event and table, joins the event and is linked in
    /// <paramref name="list"/> (null: the table's own <see cref="Links"/>). 0.
    /// </summary>
    public int AddHandler(int nKind, int nEvent, GameEventHandler handler, EventHandlerLinks? list = null)
    {
        handler.Kind = nKind;
        handler.Event = nEvent;
        handler.Handlers = this;
        SortedDictionary<int, List<GameEventHandler>> map = _handlers[nKind] ??= [];
        if (!map.TryGetValue(nEvent, out List<GameEventHandler>? handlers))
            map.Add(nEvent, handlers = []);
        handlers.Add(handler);
        handler.List = list ?? Links;
        handler.List.Add(this, handler);
        return 0;
    }

    /// <summary>
    /// sub_63E5A0 (AddBeforeHandler): a null handler asserts; AddHandler of kind 0 with the list
    /// (null: the table's own links). 0.
    /// </summary>
    public int AddBeforeHandler(int nEvent, GameEventHandler? handler, EventHandlerLinks? list = null)
    {
        if (handler == null)
        {
            Diagnostics.AssertFail("CEventHandlers::AddBeforeHandler: no handler");
            return 0;
        }
        return AddHandler(GameEvents.KindBefore, nEvent, handler, list);
    }

    /// <summary>
    /// sub_63D0D0: with <paramref name="bUnlink"/> the handler first leaves its list; then it is
    /// switched off where a map holds it (0), else 2. It stays in the map.
    /// </summary>
    public int RemoveHandler(GameEventHandler handler, bool bUnlink)
    {
        if (bUnlink && handler.List != null)
            handler.List.Unlink(handler, false);
        foreach (SortedDictionary<int, List<GameEventHandler>>? map in _handlers)
        {
            if (map == null)
                continue;
            foreach (List<GameEventHandler> handlers in map.Values)
            {
                if (handlers.Contains(handler))
                {
                    handler.Active = false;
                    return 0;
                }
            }
        }
        return 2;
    }

    /// <summary>
    /// sub_63D190: fires the event. 2 without a handler of the kind for it. The active handlers are
    /// copied first (a handler may change the table); each one still active runs when its timer is
    /// due, with the argument rewound: 1 ends the fire with 0, 3 with 3, 4 unlinks the handler and
    /// ends it with 4; 0 / 2 go on, another answer asserts. 0 after the last handler.
    /// </summary>
    public int Fire(int nKind, int nEvent, GameEventArg arg)
    {
        if (_handlers[nKind] is not { } map || !map.TryGetValue(nEvent, out List<GameEventHandler>? handlers))
            return 2;
        GameEventHandler[] queue = handlers.FindAll(static h => h.Active).ToArray();
        foreach (GameEventHandler handler in queue)
        {
            arg.Rewind();
            if (!handler.Active)
                continue;
            int nResult = handler.CheckTimer() ? handler.Handle(arg) : 2;
            switch (nResult)
            {
                case 0:
                case 2:
                    break;
                case 1:
                    return 0;
                case 3:
                    return 3;
                case 4:
                    handler.Unlink();
                    return 4;
                default:
                    Diagnostics.AssertFail("CEventHandlers::Fire: result " + nResult);
                    break;
            }
        }
        return 0;
    }

    /// <summary>sub_63E560: Fire; a result above 2 other than 3 asserts (and is returned).</summary>
    public int FireChecked(int nKind, int nEvent, GameEventArg arg)
    {
        int nResult = Fire(nKind, nEvent, arg);
        if (nResult > 2 && nResult != 3)
            Diagnostics.AssertFail("CEventHandlers::FireChecked: result " + nResult);
        return nResult;
    }

    /// <summary>sub_63CF70: the links removed, then every handler of the three kinds dropped and the maps emptied.</summary>
    public void Clear()
    {
        Links.RemoveAll();
        for (int i = 0; i < _handlers.Length; ++i)
            _handlers[i] = null;
    }

    /// <summary>The handlers of the kind for the event (switched off ones too), in their order.</summary>
    public IReadOnlyList<GameEventHandler> GetHandlers(int nKind, int nEvent) =>
        _handlers[nKind] is { } map && map.TryGetValue(nEvent, out List<GameEventHandler>? handlers) ? handlers : [];
}
