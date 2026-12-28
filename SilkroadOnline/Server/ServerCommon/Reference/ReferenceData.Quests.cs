using JmxVsro.BSLib.DB;

namespace JmxVsro.ServerCommon.Reference;

// Slots 0x3C (_RefQuest) and 0x54 (_RefEvent).
public sealed partial class ReferenceData
{
    private readonly Dictionary<uint, RefQuest> _quests = [];
    private readonly Dictionary<uint, RefEvent> _events = [];

    /// <summary>m_mapQuest (slot 0x3C): the quests in service by ID.</summary>
    public IReadOnlyDictionary<uint, RefQuest> Quests => _quests;

    /// <summary>m_mapEvent (slot 0x54): the events in service by ID.</summary>
    public IReadOnlyDictionary<uint, RefEvent> Events => _events;

    /// <summary>The quest of an ID, null when unknown.</summary>
    public RefQuest? FindQuest(uint dwID) => _quests.GetValueOrDefault(dwID);

    /// <summary>The event of an ID, null when unknown.</summary>
    public RefEvent? FindEvent(uint dwID) => _events.GetValueOrDefault(dwID);

    /// <summary>Test hook: a quest in service (replaces one of the same ID).</summary>
    internal void AddQuest(RefQuest quest) => _quests[unchecked((uint)quest.ID)] = quest;

    /// <summary>AddRowUnique&lt;CRefQuest&gt; (RefData_AddRowRefQuest 0x4d2ad0): out of service dropped, a duplicate fails.</summary>
    private bool LoadQuest(DBRecord record)
    {
        RefQuest quest = new();
        RefRowReader row = new(record);
        uint dwKey = unchecked((uint)quest.Read(ref row));
        return InsertUnique(_quests, quest, dwKey);
    }

    /// <summary>AddRowUniqueStream&lt;RefEventRow&gt;: out of service / a long name dropped, a duplicate fails.</summary>
    private bool LoadEvent(DBRecord record)
    {
        RefEvent item = new();
        RefRowReader row = new(record);
        uint dwKey = item.Read(ref row);
        return InsertUnique(_events, item, dwKey);
    }
}
