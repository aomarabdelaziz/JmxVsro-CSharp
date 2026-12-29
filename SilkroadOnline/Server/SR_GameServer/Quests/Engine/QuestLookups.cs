namespace JmxVsro.GameServer.Quests.Engine;

/// <summary>
/// The quest and event IDs registered at reference objects, and the quest ID sets, that the quest
/// objects fill when they are set up and the scripts' event handler (CGetHaveQuestID) reads. The
/// original keeps them as globals of BasicQuest.cpp; here the quest manager owns one of each.
/// </summary>
/// <remarks>
/// The maps keep the order of the original's std::map (by reference object ID); the IDs of one
/// reference object keep the order they were registered in, a repeated ID included (the original
/// pushes it again).
/// </remarks>
public sealed class QuestLookups
{
    /// <summary>
    /// g_mapRefObjQuestIDs (0xD25CF4): the quests registered at a reference object (an NPC, a
    /// monster) by its ID. Filled by <see cref="QuestObject.RegisterAtRefObj"/> (CBasicQuest slot
    /// 79); read by CGetHaveQuestID slot 2.
    /// </summary>
    public SortedDictionary<uint, List<uint>> RefObjQuestIDs { get; } = [];

    /// <summary>
    /// g_mapRefObjEventIDs (0xD24E84): the events registered at a monster's reference object
    /// (CSummonScrollEvent slot 26). Read by CGetHaveQuestID slots 0 / 1 and CMissionBase slots 20 / 21.
    /// </summary>
    public SortedDictionary<uint, List<uint>> RefObjEventIDs { get; } = [];

    /// <summary>
    /// g_mapRefObjItemQuestIDs (0xD26274): the quests and events registered at an item's reference
    /// object (<see cref="QuestObject.RegisterAtItemObj"/>: CBasicQuest slot 89, CNormalEvent slot
    /// 27, CSummonScrollEvent slot 25). Read by CGetHaveQuestID slot 3 (the use of an item).
    /// </summary>
    public SortedDictionary<uint, List<uint>> RefObjItemQuestIDs { get; } = [];

    /// <summary>g_setQuestID7F4 (0xD267F4): the quests with a kill-player mission (CBasicQuest slot 80; CGetHaveQuestID slot 4).</summary>
    public SortedSet<uint> KillPlayerQuests { get; } = [];

    /// <summary>g_setQuestIDD74 (0xD26D74): the quests with a reputation reward (CBasicQuest slot 81; CGetHaveQuestID slot 5).</summary>
    public SortedSet<uint> ReputationQuests { get; } = [];

    /// <summary>The ID added to the list of the reference object (a new list for its first ID).</summary>
    internal static void Add(SortedDictionary<uint, List<uint>> map, uint dwRefObjID, uint dwID)
    {
        if (!map.TryGetValue(dwRefObjID, out List<uint>? ids))
        {
            ids = [];
            map.Add(dwRefObjID, ids);
        }
        ids.Add(dwID);
    }
}
