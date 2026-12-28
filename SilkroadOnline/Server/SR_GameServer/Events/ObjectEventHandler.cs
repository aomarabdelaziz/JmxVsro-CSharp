using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Events;

/// <summary>
/// The quest manager's side of the object event registrations (g_pQuestManager: the checks of
/// sEventHandler::CanRaise and Quest::CQuestManager::OnQuestDataJob). The game sets the quest manager
/// (<see cref="World.GameWorldManager.QuestEvents"/>); without one a raised event reaches nobody.
/// </summary>
public interface IQuestEventSink
{
    /// <summary>g_vecGlobalEventID: the event IDs that pass the checks of events 4, 6, 9, 15 and 21.</summary>
    IReadOnlyList<uint> GlobalEventIDs { get; }
    /// <summary>sub_5800D0: the quest manager's check of events 4 / 6 (slot 0 of its object +0x3C).</summary>
    int CheckEventSlot0(uint dwID, object? arg);
    /// <summary>sub_5800E0: the check of events 1, 10, 11 (slot 2).</summary>
    int CheckEventSlot2(uint dwID, GameObject obj);
    /// <summary>sub_5800F0: the check of events 9, 15, 21 (slot 3).</summary>
    int CheckEventSlot3(uint dwID, int nEvent, object? arg);
    /// <summary>Quest::CQuestManager::OnQuestDataJob (sub_5804B0): the event reaches the quest or event of the ID.</summary>
    int OnQuestDataJob(uint dwID, object? arg, uint dwFilter, GameObject obj, int nEvent);
}

/// <summary>sEventHandler (GObjEventHandler.h, 0x14 bytes, pooled): one registration of an object's quest event list.</summary>
public sealed class QuestEventRegistration(uint dwType, uint dwID, uint dwEvent)
{
    /// <summary>+08 m_dwType: asserted 1 when the event is raised.</summary>
    public uint Type { get; } = dwType;
    /// <summary>+0C m_dwID: the quest / event ID; a list holds one registration of an ID.</summary>
    public uint ID { get; } = dwID;
    /// <summary>+10 m_dwEvent: the event (the key of the list).</summary>
    public uint Event { get; } = dwEvent;
}

/// <summary>
/// CGObjEventHandler (GObjEventHandler.cpp; vftable 0xAFA620, CGObj +0x144, slots 78 .. 83): the
/// quest event registrations of a game object by event (CEventHandlerList each). A raised event
/// reaches the quest manager with the ID of each registration that passes the filter
/// (<see cref="CanRaise"/>).
/// </summary>
/// <remarks>The pools of the original (sEventHandler, CEventHandlerList, CGObjEventHandler) are not kept.</remarks>
public sealed class ObjectEventHandler(GameObject owner)
{
    private static int s_nNoSinkNoted;

    // m_setHandler / m_mapList: every registration, and the registrations of each event in order.
    private readonly HashSet<QuestEventRegistration> _registrations = [];
    private readonly Dictionary<uint, List<QuestEventRegistration>> _lists = [];

    /// <summary>+08 m_pOwner.</summary>
    public GameObject Owner { get; } = owner;
    /// <summary>The registrations of the object.</summary>
    public int Count => _registrations.Count;

    /// <summary>sub_56B2F0: every list and registration dropped.</summary>
    public void ClearHandlers()
    {
        _lists.Clear();
        _registrations.Clear();
    }

    // sub_56B620: the list of the event (a new one when the event has none).
    private List<QuestEventRegistration> GetList(uint dwEvent)
    {
        if (!_lists.TryGetValue(dwEvent, out List<QuestEventRegistration>? list))
            _lists.Add(dwEvent, list = []);
        return list;
    }

    /// <summary>sub_56B440 (CGObj slot 78): a registration of the event; null when the event's list has one of the ID.</summary>
    public QuestEventRegistration? Register(uint dwType, uint dwID, uint dwEvent)
    {
        List<QuestEventRegistration> list = GetList(dwEvent);
        foreach (QuestEventRegistration other in list)
        {
            if (other.ID == dwID)
                return null;
        }
        QuestEventRegistration registration = new(dwType, dwID, dwEvent);
        list.Add(registration);
        _registrations.Add(registration);
        return registration;
    }

    /// <summary>sub_56B4B0 (slot 79): the registration leaves its list; 1, 0 for null or an unknown one.</summary>
    public int Unregister(QuestEventRegistration? registration)
    {
        if (registration == null || !_registrations.Remove(registration))
            return 0;
        GetList(registration.Event).Remove(registration);
        return 1;
    }

    /// <summary>
    /// sub_56B570 (slot 80): only the ID of the call is raised (the event's list is made, not
    /// walked). 0 for the check's 0, else the raise's result.
    /// </summary>
    public int RaiseEvent(uint dwID, uint dwEvent, uint dwArg3, object? arg4)
    {
        GetList(dwEvent);
        int nResult = CanRaise((int)dwEvent, Owner, dwID, arg4);
        return nResult != 0 ? RaiseToQuestManager(dwID, arg4, dwArg3, (int)dwEvent) : nResult;
    }

    /// <summary>
    /// sub_56B540 (slot 81) / CEventHandlerList::RaiseAll (sub_56AFB0): every registration of the
    /// event whose ID passes the filter (events 4, 6 and 0x35 only the filter ID, filter 0 all)
    /// and <see cref="CanRaise"/> reaches the quest manager. 1.
    /// </summary>
    public int RaiseEvent2(int nEvent, uint dwFilterID, object? param)
    {
        foreach (QuestEventRegistration registration in GetList((uint)nEvent).ToArray())
        {
            if (registration.Type != 1)
                Diagnostics.AssertFail("CEventHandlerList::RaiseAll: type");
            if ((nEvent != 4 && nEvent != 6 && nEvent != 0x35) || dwFilterID == registration.ID || dwFilterID == 0)
            {
                if (CanRaise(nEvent, Owner, registration.ID, param) != 0)
                    RaiseToQuestManager(registration.ID, param, dwFilterID, nEvent);
            }
        }
        return 1;
    }

    /// <summary>
    /// sub_56B5A0 (slot 83) / CEventHandlerList::RaiseOne (sub_56B0D0): the one registration. 0 for
    /// null, an unknown registration or a failed check, else the raise's result.
    /// </summary>
    public int RaiseEventSingle(QuestEventRegistration? registration, uint dwArg2, object? arg3)
    {
        if (registration == null || !_registrations.Contains(registration))
            return 0;
        if (!GetList(registration.Event).Contains(registration))
            return 0;
        if (registration.Type != 1)
            Diagnostics.AssertFail("CEventHandlerList::RaiseOne: type");
        if (CanRaise((int)registration.Event, Owner, registration.ID, arg3) == 0)
            return 0;
        return RaiseToQuestManager(registration.ID, arg3, dwArg2, (int)registration.Event);
    }

    /// <summary>
    /// sEventHandler::CanRaise (sub_56AD90): 0 for a player whose drop rate is not 1.0 (except event
    /// 1 and an argument of 1); 1 for IDs from 10000 and the events without a check; else the
    /// global event IDs, then the quest manager's check of the event (0 without the quests).
    /// </summary>
    public int CanRaise(int nEvent, GameObject obj, uint dwID, object? arg)
    {
        if (nEvent != 1 && !(arg is uint dwArg && dwArg == 1) && obj is PlayerCharacter pc && pc.DropRate != 1.0f)
            return 0;
        if (dwID >= 10000)
            return 1;
        IQuestEventSink? sink = Sink;
        switch (nEvent)
        {
            case 1:
            case 10:
            case 11:
                return sink?.CheckEventSlot2(dwID, obj) ?? 0;
            case 4:
            case 6:
            case 9:
            case 15:
            case 21:
                if (sink == null)
                    return 0;
                foreach (uint dwGlobal in sink.GlobalEventIDs)
                {
                    if (dwGlobal == dwID)
                        return 1;
                }
                // Event 6 hands the object, not the argument, to the check.
                return nEvent switch
                {
                    4 => sink.CheckEventSlot0(dwID, arg),
                    6 => sink.CheckEventSlot0(dwID, obj),
                    _ => sink.CheckEventSlot3(dwID, nEvent, arg),
                };
            default:
                return 1;
        }
    }

    private IQuestEventSink? Sink => Owner.Map?.Worlds.QuestEvents;

    // RaiseToQuestManager (sub_5804B0): the quest manager's OnQuestDataJob; 0 without the quests (noted once).
    private int RaiseToQuestManager(uint dwID, object? arg, uint dwFilter, int nEvent)
    {
        if (Sink is { } sink)
            return sink.OnQuestDataJob(dwID, arg, dwFilter, Owner, nEvent);
        if (Interlocked.Exchange(ref s_nNoSinkNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: the quest manager's events of the object event handlers (Quest::CQuestManager::OnQuestDataJob, Phase 8)");
        return 0;
    }
}
