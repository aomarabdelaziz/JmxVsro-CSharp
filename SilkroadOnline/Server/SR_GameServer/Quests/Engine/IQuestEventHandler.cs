using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Engine;

/// <summary>
/// Quest::IQuestEventHandler (QuestManager.h; +0x3C of the quest manager, set by slot 33 of the
/// quest server): the event checks the quest manager hands on (sub_5800D0 .. sub_580120). The
/// scripts' handler is CGetHaveQuestID (g_GetHaveQuestID).
/// </summary>
public interface IQuestEventHandler
{
    /// <summary>Slot 0: the check of events 4 / 6 for the quest of the ID.</summary>
    int CheckEvent0(uint dwID, object? arg);
    /// <summary>Slot 1: the event IDs registered at the object's reference object; true when it has any.</summary>
    bool GetObjEventIDs(CharacterObject obj, List<uint> ids);
    /// <summary>Slot 2: the check of events 1, 10, 11 for the object.</summary>
    int CheckEvent2(uint dwID, GameObject obj);
    /// <summary>Slot 3: the check of events 9, 15, 21, 22 (the use of an item) with the argument.</summary>
    int CheckEvent3(uint dwID, int nEvent, object? arg);
    /// <summary>Slot 4: the event IDs of kind 53; true when there are any.</summary>
    bool GetKind53EventIDs(List<uint> ids);
    /// <summary>Slot 5: the check of the quest of the ID.</summary>
    int CheckQuest5(uint dwQuestID);
}
