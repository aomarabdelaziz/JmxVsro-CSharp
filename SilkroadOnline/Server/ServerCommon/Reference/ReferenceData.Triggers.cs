using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.ServerCommon.Reference;

// The trigger, UI string and game world group tables (slots 0x6A..0x7B): every one is a
// BuildKeyed of ReferenceData.cpp (REF_KEYED), into a map (the first row of a key wins) or a
// multimap (every row).
public sealed partial class ReferenceData
{
    /// <summary>The reader of one row: its key value for BuildKeyed (0 drops the row).</summary>
    private delegate int RowRead<in T>(T row, ref RefRowReader reader);

    private readonly RefMultiMap<string, RefKeyValueStrings> _uiStrings = new(StringComparer.Ordinal);
    private readonly RefMultiMap<int, RefTriggerBind> _gameWorldBindTriggerCategory = new();
    private readonly SortedDictionary<int, RefTriggerCategory> _triggerCategories = [];
    private readonly RefMultiMap<int, RefTriggerBind> _triggerCategoryBindTrigger = new();
    private readonly SortedDictionary<int, RefTrigger> _triggers = [];
    private readonly RefMultiMap<int, RefTriggerVariable> _triggerVariables = new();
    private readonly RefMultiMap<int, RefTriggerBind> _triggerBindEvent = new();
    private readonly RefMultiMap<int, RefTriggerBind> _triggerBindCondition = new();
    private readonly RefMultiMap<int, RefTriggerBind> _triggerBindAction = new();
    private readonly SortedDictionary<int, RefTriggerCommon> _triggerCommons = [];
    private readonly SortedDictionary<int, RefTriggerEvent> _triggerEvents = [];
    private readonly SortedDictionary<int, RefTriggerCondition> _triggerConditions = [];
    private readonly SortedDictionary<int, RefTriggerAction> _triggerActions = [];
    private readonly RefMultiMap<string, RefKeyValueStrings> _triggerConditionParams = new(StringComparer.Ordinal);
    private readonly RefMultiMap<string, RefKeyValueStrings> _triggerActionParams = new(StringComparer.Ordinal);
    private readonly SortedDictionary<int, RefTriggerBind> _gameWorldBindGameWorldGroup = [];
    private readonly SortedDictionary<int, RefGameWorldGroup> _gameWorldGroups = [];
    private readonly RefMultiMap<string, RefKeyValueStrings> _gameWorldGroupConfigs = new(StringComparer.Ordinal);

    /// <summary>m_mmapUIString (slot 0x6A): by GroupCodeName128.</summary>
    public RefMultiMap<string, RefKeyValueStrings> UIStrings => _uiStrings;
    /// <summary>m_mmapGameWorldBindTriggerCategory (slot 0x6B): by the game world (ID1).</summary>
    public RefMultiMap<int, RefTriggerBind> GameWorldBindTriggerCategory => _gameWorldBindTriggerCategory;
    /// <summary>m_mapTriggerCategory (slot 0x6C): by ID.</summary>
    public IReadOnlyDictionary<int, RefTriggerCategory> TriggerCategories => _triggerCategories;
    /// <summary>m_mmapTriggerCategoryBindTrigger (slot 0x6D): by the category (ID1).</summary>
    public RefMultiMap<int, RefTriggerBind> TriggerCategoryBindTrigger => _triggerCategoryBindTrigger;
    /// <summary>m_mapTrigger (slot 0x6E): by ID.</summary>
    public IReadOnlyDictionary<int, RefTrigger> Triggers => _triggers;
    /// <summary>m_mmapTriggerVariable (slot 0x6F): by BindTriggerID.</summary>
    public RefMultiMap<int, RefTriggerVariable> TriggerVariables => _triggerVariables;
    /// <summary>m_mmapTriggerBindEvent (slot 0x70): by the trigger (ID1).</summary>
    public RefMultiMap<int, RefTriggerBind> TriggerBindEvent => _triggerBindEvent;
    /// <summary>m_mmapTriggerBindCondition (slot 0x71): by the trigger (ID1).</summary>
    public RefMultiMap<int, RefTriggerBind> TriggerBindCondition => _triggerBindCondition;
    /// <summary>m_mmapTriggerBindAction (slot 0x72): by the trigger (ID1).</summary>
    public RefMultiMap<int, RefTriggerBind> TriggerBindAction => _triggerBindAction;
    /// <summary>m_mapTriggerCommon (slot 0x73): by ID.</summary>
    public IReadOnlyDictionary<int, RefTriggerCommon> TriggerCommons => _triggerCommons;
    /// <summary>m_mapTriggerEvent (slot 0x74): by ID.</summary>
    public IReadOnlyDictionary<int, RefTriggerEvent> TriggerEvents => _triggerEvents;
    /// <summary>m_mapTriggerCondition (slot 0x75): by ID.</summary>
    public IReadOnlyDictionary<int, RefTriggerCondition> TriggerConditions => _triggerConditions;
    /// <summary>m_mapTriggerAction (slot 0x76): by ID.</summary>
    public IReadOnlyDictionary<int, RefTriggerAction> TriggerActions => _triggerActions;
    /// <summary>m_mmapTriggerConditionParam (slot 0x77): by GroupCodeName128.</summary>
    public RefMultiMap<string, RefKeyValueStrings> TriggerConditionParams => _triggerConditionParams;
    /// <summary>m_mmapTriggerActionParam (slot 0x78): by GroupCodeName128.</summary>
    public RefMultiMap<string, RefKeyValueStrings> TriggerActionParams => _triggerActionParams;
    /// <summary>m_mapGameWorldBindGameWorldGroup (slot 0x79): by the game world (ID1), one group each.</summary>
    public IReadOnlyDictionary<int, RefTriggerBind> GameWorldBindGameWorldGroup => _gameWorldBindGameWorldGroup;
    /// <summary>m_mapGameWorldGroup (slot 0x7A): by ID.</summary>
    public IReadOnlyDictionary<int, RefGameWorldGroup> GameWorldGroups => _gameWorldGroups;
    /// <summary>m_mmapGameWorldGroupConfig (slot 0x7B): by GroupCodeName128.</summary>
    public RefMultiMap<string, RefKeyValueStrings> GameWorldGroupConfigs => _gameWorldGroupConfigs;

    /// <summary>The builder of a trigger / UI string / game world group slot; false when the slot is not one of them.</summary>
    private bool TryBuildTriggerSlot(RefTableEntry table, RefTableSlot slot, out bool result)
    {
        static int Bind(RefTriggerBind r, ref RefRowReader row) => r.Read(ref row);
        static int Strings(RefKeyValueStrings r, ref RefRowReader row) => r.ReadWithService(ref row);

        result = slot switch
        {
            RefTableSlot.UIString => BuildKeyed(table, _uiStrings, static (RefKeyValueStrings r, ref RefRowReader row) => r.ReadColumns(ref row), static r => r.GroupCodeName128),
            RefTableSlot.GameWorldBindTriggerCategory => BuildKeyed(table, _gameWorldBindTriggerCategory, Bind, static r => r.ID1),
            RefTableSlot.TriggerCategory => BuildKeyed(table, _triggerCategories, static (RefTriggerCategory r, ref RefRowReader row) => r.Read(ref row), static r => r.ID),
            RefTableSlot.TriggerCategoryBindTrigger => BuildKeyed(table, _triggerCategoryBindTrigger, Bind, static r => r.ID1),
            RefTableSlot.Trigger => BuildKeyed(table, _triggers, static (RefTrigger r, ref RefRowReader row) => r.Read(ref row), static r => r.ID),
            RefTableSlot.TriggerVariable => BuildKeyed(table, _triggerVariables, static (RefTriggerVariable r, ref RefRowReader row) => r.Read(ref row), static r => r.BindTriggerID),
            RefTableSlot.TriggerBindEvent => BuildKeyed(table, _triggerBindEvent, Bind, static r => r.ID1),
            RefTableSlot.TriggerBindCondition => BuildKeyed(table, _triggerBindCondition, Bind, static r => r.ID1),
            RefTableSlot.TriggerBindAction => BuildKeyed(table, _triggerBindAction, Bind, static r => r.ID1),
            RefTableSlot.TriggerCommon => BuildKeyed(table, _triggerCommons, static (RefTriggerCommon r, ref RefRowReader row) => r.Read(ref row), static r => r.ID),
            RefTableSlot.TriggerEvent => BuildKeyed(table, _triggerEvents, static (RefTriggerEvent r, ref RefRowReader row) => r.Read(ref row), static r => r.ID),
            RefTableSlot.TriggerCondition => BuildKeyed(table, _triggerConditions, static (RefTriggerCondition r, ref RefRowReader row) => r.Read(ref row), static r => r.ID),
            RefTableSlot.TriggerAction => BuildKeyed(table, _triggerActions, static (RefTriggerAction r, ref RefRowReader row) => r.Read(ref row), static r => r.ID),
            RefTableSlot.TriggerConditionParam => BuildKeyed(table, _triggerConditionParams, Strings, static r => r.GroupCodeName128),
            RefTableSlot.TriggerActionParam => BuildKeyed(table, _triggerActionParams, Strings, static r => r.GroupCodeName128),
            RefTableSlot.GameWorldBindGameWorldGroup => BuildKeyed(table, _gameWorldBindGameWorldGroup, Bind, static r => r.ID1),
            RefTableSlot.GameWorldGroup => BuildKeyed(table, _gameWorldGroups, static (RefGameWorldGroup r, ref RefRowReader row) => r.Read(ref row), static r => r.ID),
            RefTableSlot.GameWorldGroup_Config => BuildKeyed(table, _gameWorldGroupConfigs, Strings, static r => r.GroupCodeName128),
            _ => true,
        };
        return slot is >= RefTableSlot.UIString and <= RefTableSlot.GameWorldGroup_Config;
    }

    /// <summary>
    /// BuildKeyed into a map (ReferenceData.cpp, e.g. 0x4d0b40): false for an empty table; a row
    /// the reader rejects is dropped; a key that is already in the map keeps the first row.
    /// </summary>
    private static bool BuildKeyed<TKey, T>(RefTableEntry table, IDictionary<TKey, T> map, RowRead<T> read, Func<T, TKey> key)
        where TKey : notnull where T : new()
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            T row = new();
            RefRowReader reader = new(record);
            if (read(row, ref reader) != 0)
                map.TryAdd(key(row), row);
        }
        return true;
    }

    /// <summary>BuildKeyed into a multimap: false for an empty table; every row the reader accepts is kept.</summary>
    private static bool BuildKeyed<TKey, T>(RefTableEntry table, RefMultiMap<TKey, T> map, RowRead<T> read, Func<T, TKey> key)
        where TKey : notnull where T : new()
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            T row = new();
            RefRowReader reader = new(record);
            if (read(row, ref reader) != 0)
                map.Add(key(row), row);
        }
        return true;
    }
}
