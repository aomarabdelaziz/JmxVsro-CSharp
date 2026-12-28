using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Events;

/// <summary>
/// CNormalEvent (NormalEvent.h/.cpp; vftable 0xB3F29C, 46 slots, 0x8E4 bytes): the event object of
/// the event scripts (base of CEventAType and the CQEV_* events). Its script fills the pay items,
/// the drop items, the NPCs and the reward; the event raises reach the handler slots 36 .. 45.
/// </summary>
/// <remarks>Not ported yet: the slots of the event (the set-up from the script, the handlers, the reward).</remarks>
public abstract class NormalEvent : QuestObject
{
    /// <summary>CNormalEvent::ctor (0x92DDD0).</summary>
    protected NormalEvent(string codeName) : base(codeName)
    {
    }

    /// <inheritdoc/>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        QuestNotes.NotPorted("the event raise of an event (CNormalEvent::RaiseEvent)");
        return 0;
    }

    /// <inheritdoc/>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("the acceptance of an event (CNormalEvent::vf03)");
        return 0;
    }

    /// <inheritdoc/>
    public override int Uninitialize(Game game) => 0;

    /// <inheritdoc/>
    public override int Initialize(Game game)
    {
        QuestNotes.NotPorted("the set-up of an event (CNormalEvent::vf17)");
        return 0;
    }

    /// <inheritdoc/>
    public override int InitializeFromEventList(Game game, string scriptName)
    {
        QuestNotes.NotPorted("the set-up of a listed event (CNormalEvent::vf18)");
        return 1;
    }
}

/// <summary>CEventAType: an event of the event list ("EVENT_LIST()", QuestScripts_CreateEvent sub_9163B0).</summary>
public sealed class EventAType(string codeName) : NormalEvent(codeName)
{
}
