using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Basic;

// The helpers of the CQuestBase content quests of the special and West China group (CQSP_ALL_POTION_1
// .. 3, CQNO_WC_PRIEST3_1, CQNO_WC_SOLDIER_SO_1): the player handlers of their own quest data and the
// reward item choice of their event 60.
public static partial class QuestScriptUtil
{
    /// <summary>
    /// RegisterPlayerHandlers (the anonymous-namespace function of QSP_ALL_POTION_1 / 2 / 3.cpp and
    /// QNO_WC_PRIEST3_1.cpp): the player's handlers of the events (IGObj::RegisterEventHandler 1,
    /// the quest ID, the event), in the given order, into the volatile quest data
    /// (sQuestPlayerHandlers, GetPlayerHandlers): events 4, 9, 14, 15 and 21.
    /// </summary>
    /// <remarks>
    /// The original writes through GetPlayerHandlers without a NULL check; without the quest of the
    /// player the handlers are registered and not kept here.
    /// </remarks>
    public static void RegisterPlayerHandlers(PlayerCharacter pc, uint dwQuestID, params ReadOnlySpan<int> events)
    {
        object?[]? handlers = pc.GetVolatileQuestData(dwQuestID);
        foreach (int nEvent in events)
        {
            QuestEventRegistration? registration = pc.RegisterEventHandler(1, dwQuestID, unchecked((uint)nEvent));
            if (handlers != null)
                handlers[PlayerHandlerSlot(nEvent)] = registration;
        }
    }

    /// <summary>
    /// UnregisterPlayerHandlers (the anonymous-namespace function of the same .cpp files): the
    /// handlers of the events, in the given order, unregistered from the player (the volatile quest
    /// data's). Nothing without the quest (the original reads through NULL).
    /// </summary>
    public static void UnregisterPlayerHandlers(PlayerCharacter pc, uint dwQuestID, params ReadOnlySpan<int> events)
    {
        if (pc.GetVolatileQuestData(dwQuestID) is not { } handlers)
            return;
        foreach (int nEvent in events)
            pc.UnregisterEventHandler(handlers[PlayerHandlerSlot(nEvent)] as QuestEventRegistration);
    }

    // The member of sQuestPlayerHandlers of the event (m_dwEvent04 .. m_dwEvent21).
    private static int PlayerHandlerSlot(int nEvent) => nEvent switch
    {
        4 => BasicQuestHandlerSlot.Event04,
        9 => BasicQuestHandlerSlot.Event09,
        14 => BasicQuestHandlerSlot.Event14,
        15 => BasicQuestHandlerSlot.Event15,
        21 => BasicQuestHandlerSlot.Event21,
        _ => throw new ArgumentOutOfRangeException(nameof(nEvent), nEvent, "no player handler slot"),
    };

    /// <summary>
    /// The event 60 case of the RaiseEvent of CQSP_ALL_POTION_1 .. 3, CQNO_WC_PRIEST3_1 and
    /// CQNO_WC_SOLDIER_SO_1 (the reward item chosen; the item ID in the kind): the reward item of the
    /// ID is marked (m_dw08 1) in a choice reward (type 1). 0 without the reward block; 1 (the
    /// original: the iterator compare's TRUE without the item, the item's address with it).
    /// </summary>
    public static int ChooseRewardItem(QuestReward? reward, int nKind)
    {
        if (reward == null)
            return 0;
        if (!reward.Items.TryGetValue(unchecked((uint)nKind), out QuestRewardItem? item))
            return 1;
        if (reward.Type == 1)
            item.Filled = 1;
        return 1;
    }
}
