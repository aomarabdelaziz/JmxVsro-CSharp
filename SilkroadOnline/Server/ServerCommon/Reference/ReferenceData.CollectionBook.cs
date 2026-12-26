using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The collection book (slots 0x68 / 0x69, RefDataMisc.cpp): the themes, their items and the
// validation that places every item in the slot of its theme.
public sealed partial class ReferenceData
{
    private readonly SortedDictionary<string, RefCollectionBookTheme> _collectionBookThemes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, RefCollectionBookItem> _collectionBookItems = new(StringComparer.Ordinal);
    private readonly SortedDictionary<uint, RefCollectionBookTheme> _collectionBookThemesByID = [];

    /// <summary>m_mapCollectionBookTheme (slot 0x68): by CodeName.</summary>
    public IReadOnlyDictionary<string, RefCollectionBookTheme> CollectionBookThemes => _collectionBookThemes;

    /// <summary>m_mapCollectionBookItem (slot 0x69): by ItemCodeName.</summary>
    public IReadOnlyDictionary<string, RefCollectionBookItem> CollectionBookItems => _collectionBookItems;

    /// <summary>CReferenceData::FindCollectionBookTheme: by CodeName (case-sensitive); null when unknown.</summary>
    public RefCollectionBookTheme? FindCollectionBookTheme(string name) => _collectionBookThemes.GetValueOrDefault(name);

    /// <summary>CReferenceData::FindCollectionBookThemeByID (sub_6a0dd0): null when unknown.</summary>
    public RefCollectionBookTheme? FindCollectionBookThemeByID(uint dwThemeID) => _collectionBookThemesByID.GetValueOrDefault(dwThemeID);

    /// <summary>Adds a theme by ID and CodeName without its table (tests; the first of an ID or name stays).</summary>
    internal void AddCollectionBookTheme(RefCollectionBookTheme theme)
    {
        _collectionBookThemesByID.TryAdd(theme.ID, theme);
        _collectionBookThemes.TryAdd(theme.CodeName, theme);
    }

    /// <summary>CReferenceData::FindCollectionBookItem (sub_6a0b30): the item at a slot (1..CompleteNum) of a theme; null for none.</summary>
    public RefCollectionBookItem? FindCollectionBookItem(uint dwThemeID, uint dwSlot)
    {
        RefCollectionBookTheme? theme = FindCollectionBookThemeByID(dwThemeID);
        if (theme == null || dwSlot < 1 || dwSlot >= (uint)theme.ItemList.Count)
            return null;
        return theme.ItemList[(int)dwSlot];
    }

    /// <summary>
    /// LoadCollectionBookTheme (slot 0x68): the rows in service by CodeName; a second row of a
    /// code name is logged and fails the build.
    /// </summary>
    private bool LoadCollectionBookTheme(DBRecord record)
    {
        RefCollectionBookTheme theme = new();
        RefRowReader row = new(record);
        if (!theme.Read(ref row))
            return true;
        if (_collectionBookThemes.TryAdd(theme.CodeName, theme))
            return true;
        ServerCommonDiagnostics.LogPrintf(0x2000000, $"Already exists '_RefCollectionBook_Theme' CodeName : {theme.CodeName}");
        return false;
    }

    /// <summary>
    /// BuildCollectionBookItem (RefData_BuildRefCollectionBook_Item 0x4d09b0, slot 0x69): the
    /// items by ItemCodeName (a second row of a code name is logged and fails), then
    /// <see cref="ValidateCollectionBook"/>. False for an empty table.
    /// </summary>
    private bool BuildCollectionBookItem(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefCollectionBookItem item = new();
            RefRowReader row = new(record);
            if (!item.Read(ref row))
                continue;
            if (!_collectionBookItems.TryAdd(item.ItemCodeName, item))
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000, $"Already exists '_RefCollectionBook_Item' CodeName : {item.ItemCodeName}");
                ServerCommonDiagnostics.AssertFail("BuildCollectionBookItem");
                return false;
            }
        }
        return ValidateCollectionBook();
    }

    // TypeID 3/3/12/5 (not bionic): the collection book items.
    private static bool IsCollectionBookItemType(ushort wTypeID) =>
        (wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0xC && (wTypeID & 0x60) == 0x60 &&
        (wTypeID & 0x780) == 0x600 && (wTypeID & 0xF800) == 0x2800;

    /// <summary>
    /// CRefInstanceGenerator::ValidateCollectionBook: every item (in code name order) must be a
    /// collection book object with a slot index, of a known theme, within its CompleteNum and alone
    /// in its slot; then every theme must fill slots 1..CompleteNum once it has items and have an
    /// ID of its own (the themes by ID). Each failure is logged and the result is false, but the
    /// checks go on.
    /// </summary>
    private bool ValidateCollectionBook()
    {
        bool bResult = true;
        if (_collectionBookThemes.Count == 0)
        {
            ServerCommonDiagnostics.LogPrintf(0x2000000, "RefCollectionBook_Theme is empty");
            bResult = false;
        }
        if (_collectionBookItems.Count == 0)
        {
            ServerCommonDiagnostics.LogPrintf(0x2000000, "RefCollectionBook_Item is empty");
            bResult = false;
        }

        foreach (RefCollectionBookItem item in _collectionBookItems.Values)
        {
            RefObjCommon? obj = FindRefObjByCodeName(item.ItemCodeName);
            string? error = null;
            if (obj == null)
                error = $"Ilegal '_RefCollectionBook_Item' ItemCodeName : {item.ItemCodeName}";
            else if (!IsCollectionBookItemType(obj.TypeID))
                error = $"{item.ItemCodeName} is not 'CollectionBookItem'";
            else if (item.SlotIndex == 0)
                error = $"SlotIndex is 0. '_RefCollectionBook_Item' ItemCodeName : {item.ItemCodeName}";
            if (error != null)
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000, error);
                bResult = false;
                continue;
            }

            RefCollectionBookTheme? theme = _collectionBookThemes.GetValueOrDefault(item.ThemeCodeName);
            if (theme == null)
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000,
                    $"Can't find '_RefCollectionBook_Theme'. ItemCodeName : {item.ItemCodeName}  ThemeCodeName : {item.ThemeCodeName}");
                bResult = false;
                continue;
            }
            uint dwSlot = item.SlotIndex;
            if (theme.CompleteNum < dwSlot)
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000,
                    $"In 'CollectionBook_Item' {item.ItemCodeName}. 'SlotIndex({dwSlot})' is over {theme.CodeName}->CompleteNum({theme.CompleteNum})");
                bResult = false;
                continue;
            }
            List<RefCollectionBookItem?> slots = theme.ItemList;
            if ((uint)slots.Count > dwSlot && slots[(int)dwSlot] != null)
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000,
                    $"Theme '{item.ThemeCodeName}' already has this index. ItemCodeName : {item.ItemCodeName}  ThemeCodeName : {item.ThemeCodeName}");
                bResult = false;
                continue;
            }
            if ((uint)slots.Count < theme.CompleteNum + 1)
            {
                // The resize clears every slot, as the original does (only the first item gets here).
                slots.Clear();
                slots.AddRange(Enumerable.Repeat<RefCollectionBookItem?>(null, (int)theme.CompleteNum + 1));
            }
            item.ThemeID = theme.ID;
            slots[(int)dwSlot] = item;
        }

        foreach (RefCollectionBookTheme theme in _collectionBookThemes.Values)
        {
            for (int i = 1; i < theme.ItemList.Count; ++i)
            {
                if (theme.ItemList[i] == null)
                {
                    ServerCommonDiagnostics.LogPrintf(0x2000000, $"Theme '{theme.CodeName}' has empty index : {i}");
                    bResult = false;
                }
            }
            if (!_collectionBookThemesByID.TryAdd(theme.ID, theme))
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000, $"Theme '{theme.CodeName}' already has this ID : {theme.ID}");
                bResult = false;
            }
        }
        return bResult;
    }
}
