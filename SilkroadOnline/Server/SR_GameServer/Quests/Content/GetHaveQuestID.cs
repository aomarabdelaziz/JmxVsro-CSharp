using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Content;

/// <summary>
/// CGetHaveQuestID (QEV_WINTER_EVENT_2009.h/.cpp; vftable 0xB2AAB4, 6 slots; the one object
/// g_GetHaveQuestID 0xC6769C): the lookups of the quest / event IDs registered at reference objects
/// (<see cref="QuestLookups"/>), the quest manager's event handler (+0x3C).
/// </summary>
/// <remarks>
/// The original object holds only its vftable and reads the global maps; this one reads the maps
/// of the quest manager it was made for.
/// </remarks>
public sealed class GetHaveQuestID(QuestManager manager) : IQuestEventHandler
{
    private readonly QuestManager _manager = manager;

    /// <summary>vf00 (0x8723C0, HasEventID): the event ID is one of g_mapRefObjEventIDs at the reference object of the object's code name. False without the object or its entry.</summary>
    public int CheckEvent0(uint dwID, object? arg) =>
        HasID(_manager.Lookups.RefObjEventIDs, CodeNameOf(arg), dwID) ? 1 : 0;

    /// <summary>vf01 (0x872540, GetEventIDs): every event ID of g_mapRefObjEventIDs at the object's reference object appended. True; false without the object or its entry.</summary>
    public bool GetObjEventIDs(CharacterObject obj, List<uint> ids)
    {
        if (FindRefObjIDs(_manager.Lookups.RefObjEventIDs, obj.QuestCodeName) is not { } found)
            return false;
        ids.AddRange(found);
        return true;
    }

    /// <summary>vf02 (0x8726B0, HasQuestID): as slot 0 with g_mapRefObjQuestIDs.</summary>
    public int CheckEvent2(uint dwID, GameObject obj) =>
        HasID(_manager.Lookups.RefObjQuestIDs, obj.QuestCodeName, dwID) ? 1 : 0;

    /// <summary>
    /// vf03 (0x872830, HasItemQuestID): as slot 0 with g_mapRefObjItemQuestIDs; for event 21 the
    /// argument is the code name itself, else an object (its code name).
    /// </summary>
    /// <remarks>An item argument gives its reference object's code name (the item objects are not game objects here).</remarks>
    public int CheckEvent3(uint dwID, int nEvent, object? arg)
    {
        string? codeName = nEvent == 21 ? arg as string : CodeNameOf(arg);
        return HasID(_manager.Lookups.RefObjItemQuestIDs, codeName, dwID) ? 1 : 0;
    }

    /// <summary>vf04 (0x872A40, GetKillPlayerQuestIDs): every quest ID of g_setQuestID7F4 appended; true when the list is not empty.</summary>
    public bool GetKind53EventIDs(List<uint> ids)
    {
        foreach (uint dwID in _manager.Lookups.KillPlayerQuests)
            ids.Add(dwID);
        return ids.Count != 0;
    }

    /// <summary>vf05 (0x872AE0, IsReputationQuest): the quest ID is in g_setQuestIDD74.</summary>
    public int CheckQuest5(uint dwQuestID) => _manager.Lookups.ReputationQuests.Contains(dwQuestID) ? 1 : 0;

    private static string? CodeNameOf(object? arg) => arg switch
    {
        GameObject obj => obj.QuestCodeName,
        InventoryItem item => item.Record.RefObj?.CodeName128,
        string codeName => codeName,
        _ => null,
    };

    // FindRefObjIDs (QEV_WINTER_EVENT_2009.cpp): the ID list of the reference object of the code
    // name in the map; null without the object or its entry.
    private List<uint>? FindRefObjIDs(SortedDictionary<uint, List<uint>> map, string? codeName)
    {
        if (codeName == null || _manager.Game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return null;
        return map.TryGetValue((uint)refObj.ID, out List<uint>? ids) ? ids : null;
    }

    // HasID (QEV_WINTER_EVENT_2009.cpp): the ID is in the list of the code name's reference object.
    private bool HasID(SortedDictionary<uint, List<uint>> map, string? codeName, uint dwID) =>
        FindRefObjIDs(map, codeName)?.Contains(dwID) == true;
}
