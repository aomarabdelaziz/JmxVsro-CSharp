using JmxVsro.GameServer.Events;

namespace JmxVsro.GameServer.Objects;

// The event handlers of a game object (GObj.cpp: m_EventHandlers +0x40 slot 181, the quest event
// list m_pEventHandlerList +0x144 slots 78 .. 83, GetWorldLayerEventHandlers slot 182,
// RaiseEventToWorldUsers slot 297).
public abstract partial class GameObject
{
    private EventHandlers? _eventHandlers;
    private ObjectEventHandler? _questEvents;

    /// <summary>
    /// CGObj::vf181 (0x485B60): the event handlers of the object (+0x40). Made at the first use: an
    /// object without one has no handler (the original's table is always there and empty).
    /// </summary>
    public EventHandlers EventHandlers => _eventHandlers ??= new EventHandlers();

    /// <summary>CGObj::vf182 (0x485B70): the event handlers of the object's layer, null outside a layer.</summary>
    public EventHandlers? WorldLayerEventHandlers => Layer?.EventHandlers;

    /// <summary>The global event handlers of the game (0xD15908; the world manager of the object's map holds them).</summary>
    private EventHandlers? GlobalEventHandlers => Map?.Worlds.GlobalEventHandlers;

    /// <summary>CEventHandlers::IsEventBlocked (sub_63D4A0) of the object's handlers: neither the global ones nor the object's have a handler.</summary>
    public bool IsEventBlocked(int nKind, int nEvent) =>
        _eventHandlers?.IsEventBlocked(GlobalEventHandlers, nKind, nEvent) ?? GlobalEventHandlers?.HasNoHandler(nKind, nEvent) ?? true;

    /// <summary>CEventHandlers::Fire (sub_63D190) of the object's handlers; 2 without one.</summary>
    public int FireEvent(int nKind, int nEvent, GameEventArg arg) => _eventHandlers?.Fire(nKind, nEvent, arg) ?? 2;

    /// <summary>
    /// The usual pair of the original: unless the event is blocked, it is fired with the object as
    /// the argument. 2 when blocked, else Fire's result.
    /// </summary>
    public int FireObjectEvent(int nKind, int nEvent)
    {
        if (IsEventBlocked(nKind, nEvent))
            return 2;
        GameEventArg arg = new();
        arg.WriteObject(this);
        return FireEvent(nKind, nEvent, arg);
    }

    /// <summary>The quest event registrations of the object (+0x144), null until the first registration.</summary>
    public ObjectEventHandler? QuestEvents => _questEvents;

    /// <summary>+0x13C m_dwEventResult: 1 at every RaiseEvent / RaiseEvent2 (the quests read it).</summary>
    public uint EventResult { get; set; }

    /// <summary>CGObj::vf78 (0x485F00): the registration (the list made at the first one).</summary>
    public QuestEventRegistration? RegisterEventHandler(uint dwType, uint dwID, uint dwEvent) =>
        (_questEvents ??= new ObjectEventHandler(this)).Register(dwType, dwID, dwEvent);

    /// <summary>CGObj::vf79 (0x485F40): 0 without a list.</summary>
    public int UnregisterEventHandler(QuestEventRegistration? registration) => _questEvents?.Unregister(registration) ?? 0;

    /// <summary>CGObj::vf80 (0x485F90): the event result 1, then the raise of the one ID; 0 without a list.</summary>
    public int RaiseEvent(uint dwID, uint dwEvent, uint dwArg3, object? arg4)
    {
        EventResult = 1;
        return _questEvents?.RaiseEvent(dwID, dwEvent, dwArg3, arg4) ?? 0;
    }

    /// <summary>CGObj::vf81 (0x485F60): the event result 1, then every registration of the event; 0 without a list.</summary>
    public int RaiseEvent2(int nEvent, uint dwFilterID, object? param)
    {
        EventResult = 1;
        return _questEvents?.RaiseEvent2(nEvent, dwFilterID, param) ?? 0;
    }

    /// <summary>CGObj::vf83 (0x486080): the one registration; 0 without a list.</summary>
    public int RaiseEventSingle(QuestEventRegistration? registration, uint dwArg2, object? arg3) =>
        _questEvents?.RaiseEventSingle(registration, dwArg2, arg3) ?? 0;

    /// <summary>
    /// CGObj::vf297 (0x4860B0): RaiseEvent2 of every object of the layer (its users). Outside a layer
    /// the original asserts (and crashes); nothing here.
    /// </summary>
    public void RaiseEventToWorldUsers(int nEvent, uint dwFilterID, object? param)
    {
        if (Layer is not { } layer)
        {
            Util.Diagnostics.AssertFail("CGObj::GetInstanceWorldUsers: no layer");
            return;
        }
        foreach (PlayerObject user in layer.Users.Values.ToArray())
            user.RaiseEvent2(nEvent, dwFilterID, param);
    }

    /// <summary>The release of CGObj::vf214: the quest event list goes, then (at the end) the event handlers are cleared.</summary>
    private void ReleaseEventHandlers()
    {
        _questEvents?.ClearHandlers();
        _questEvents = null;
        _eventHandlers?.Clear();
    }
}
