using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The drop tables of the magic option tables (slots 0x28..0x34, RefDataDrop.h): the gold and
// option level draws, the class draws and the drop classes of _RefDropItemAssign. The builders
// are in ReferenceData.Drops.cs.

/// <summary>_RefDropGold (12 bytes, Read 0x4961e0): the gold of a level.</summary>
public sealed class RefDropGold
{
    /// <summary>Prob: the probability * 100, truncated.</summary>
    public uint Prob { get; internal set; }
    public uint GoldMin { get; internal set; }
    public uint GoldMax { get; internal set; }
}

/// <summary>_RefDropOptLevelSel (12 bytes, Read 0x4962b0): the draw of an option level.</summary>
public sealed class RefDropOptLevelSel
{
    /// <summary>Level: the column + 1 (the key).</summary>
    public byte Level { get; internal set; }
    /// <summary>Prob: the probability * 1000000, truncated.</summary>
    public uint Prob { get; internal set; }
    public uint Dw08 { get; internal set; }
}

/// <summary>The parsed _RefDropItemAssign row (RefDropItemAssign, 16 bytes) an entry keeps.</summary>
public sealed class RefDropItemAssign
{
    /// <summary>pItem.</summary>
    public required RefObjCommon Item { get; init; }
    /// <summary>Weight: added to the entry's total.</summary>
    public uint Weight { get; init; }
    /// <summary>dw08: the percent chance the item is kept once drawn.</summary>
    public uint Dw08 { get; init; }
    public uint Dw0C { get; init; }
}

/// <summary>
/// DropClassEntry (28 bytes): the items of one class index. <see cref="Prob"/> is keyed by the
/// running total of the weights; <see cref="ItemsByType"/> lists the equipment by TypeID.
/// </summary>
public sealed class RefDropClassEntry
{
    internal readonly SortedDictionary<uint, RefDropItemAssign> ProbMap = [];
    internal readonly SortedDictionary<uint, List<RefDropItemAssign>> ItemMap = [];

    /// <summary>dwCount: the total weight.</summary>
    public uint Count { get; private set; }
    /// <summary>mapProb: the items by running total.</summary>
    public IReadOnlyDictionary<uint, RefDropItemAssign> Prob => ProbMap;
    /// <summary>mapItem: the equipment by TypeID (each the item at its running total).</summary>
    public IReadOnlyDictionary<uint, List<RefDropItemAssign>> ItemsByType => ItemMap;

    /// <summary>
    /// DropClassEntry_AddItem (0x51de70): adds the weight; the item goes in by the new total (a
    /// weight of 0 keeps the item that is there, and the TypeID list gets that one).
    /// </summary>
    internal void AddItem(RefDropItemAssign assign)
    {
        Count += assign.Weight;
        ProbMap.TryAdd(Count, assign);
        ushort wTypeID = assign.Item.TypeID;
        if (!RefMagicOptTables.IsDropEquip(wTypeID))
            return;
        if (!ItemMap.TryGetValue(wTypeID, out List<RefDropItemAssign>? items))
        {
            items = [];
            ItemMap.Add(wTypeID, items);
        }
        items.Add(ProbMap[Count]);
    }
}

/// <summary>RefDropClassSlot (SlotGroup 0x50f0d0): one drop class, per country (0..2) the entries by class index.</summary>
public sealed class RefDropClassSlot
{
    internal readonly List<RefDropClassEntry>[] EntryLists = [[], [], []];

    /// <summary>aEntry[3]: the entries of each country by class index.</summary>
    public IReadOnlyList<IReadOnlyList<RefDropClassEntry>> Entries => EntryLists;
    /// <summary>b30: the class step of the fall-back (3 for rare equipment, 1 otherwise).</summary>
    public byte ClassStep { get; internal set; }

    /// <summary>DropClassTable_AddItem (0x51dda0): the entry of the class index in the table of the item's country, or in all three for country 3.</summary>
    internal void AddItem(int nClass, RefDropItemAssign assign)
    {
        byte btCountry = assign.Item.Country;
        if (btCountry > 3)
        {
            // The original indexes past the three tables; the item is skipped.
            ServerCommonDiagnostics.AssertFail("drop class country " + btCountry);
            return;
        }
        if (btCountry == 3)
        {
            foreach (List<RefDropClassEntry> entries in EntryLists)
                entries[nClass].AddItem(assign);
            return;
        }
        EntryLists[btCountry][nClass].AddItem(assign);
    }
}

public sealed partial class RefMagicOptTables
{
    /// <summary>REF_DROP_CLASS_SEL_COUNT: the class draw maps (map 7 is never filled).</summary>
    public const int DropClassSelCount = 11;
    /// <summary>REF_DROP_GROUP_COUNT: the group bits of _RefDropItemAssign.</summary>
    public const int DropGroupCount = 2;
    /// <summary>REF_DROP_CLASS_PER_GROUP.</summary>
    public const int DropClassPerGroup = 11;
    /// <summary>REF_DROP_CLASS_SLOT_COUNT.</summary>
    public const int DropClassSlotCount = DropGroupCount * DropClassPerGroup;

    // The class index count of each drop class (BuildDropClassTables).
    private static readonly byte[] s_dropClassIndexCounts = [36, 36, 7, 14, 6, 3, 2, 12, 12, 12, 12];

    internal readonly SortedDictionary<uint, RefDropGold> DropGoldMap = [];
    internal readonly SortedDictionary<uint, RefDropOptLevelSel> DropOptLevelSelMap = [];
    internal readonly SortedDictionary<uint, SortedDictionary<uint, uint>>[] DropClassSelMaps = NewDropClassSelMaps();
    internal readonly RefDropClassSlot[] DropClassSlots = NewDropClassSlots();

    /// <summary>m_mapDropGold (slot 0x28): by level.</summary>
    public IReadOnlyDictionary<uint, RefDropGold> DropGold => DropGoldMap;

    /// <summary>RefMagicOptTables::GetDropGoldMin (sub_7243E0): the GoldMin of the level's row, 0 without one.</summary>
    public int GetDropGoldMin(uint dwLevel) => DropGoldMap.TryGetValue(dwLevel, out RefDropGold? row) ? unchecked((int)row.GoldMin) : 0;
    /// <summary>m_mapDropOptLevelSel (slot 0x29): by level.</summary>
    public IReadOnlyDictionary<uint, RefDropOptLevelSel> DropOptLevelSel => DropOptLevelSelMap;
    /// <summary>
    /// m_amapDropClassSel (slots 0x2A..0x33): by ID, the cumulative probability * 1000000 → class
    /// index of the classes whose probability is above 0.000001.
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<uint, SortedDictionary<uint, uint>>> DropClassSel => DropClassSelMaps;
    /// <summary>m_aDropClass (slot 0x34): the 22 drop classes (2 groups of 11).</summary>
    public IReadOnlyList<RefDropClassSlot> DropClasses => DropClassSlots;

    /// <summary>The class index count of a drop class (0..10).</summary>
    public static int GetDropClassIndexCount(int nDropClass) => s_dropClassIndexCounts[nDropClass];

    // TID1 3 (item), not a cash item (bit 1).
    internal static bool IsDropItem(ushort wTypeID) => (wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0xC;

    // ... and TID2 1 (equipment).
    internal static bool IsDropEquip(ushort wTypeID) => IsDropItem(wTypeID) && (wTypeID & 0x60) == 0x20;

    // ... and TID2 3 (expendable) with the given TID3 bits.
    private static bool IsDropExpendable(ushort wTypeID, int nTID3) =>
        IsDropItem(wTypeID) && (wTypeID & 0x60) == 0x60 && (wTypeID & 0x780) == nTID3;

    // RefTypeID_Is_3_3_11_<n>.
    private static bool IsDropAlchemy(ushort wTypeID, int nTID4) => IsDropExpendable(wTypeID, 0x580) && (wTypeID & 0xF800) == nTID4;

    /// <summary>The drop class of an item (0..10), -1 for an item no drop class takes.</summary>
    public static int GetDropClass(RefObjCommon item)
    {
        ushort wTypeID = item.TypeID;
        if (IsDropEquip(wTypeID))
            return item.Rarity == 2 ? 1 : 0;
        if (IsDropExpendable(wTypeID, 0x80))
            return 2;
        if (IsDropExpendable(wTypeID, 0x100))
            return 3;
        if (IsDropExpendable(wTypeID, 0x200))
            return 4;
        if (IsDropExpendable(wTypeID, 0x180))
            return 5;
        if (IsDropExpendable(wTypeID, 0x500))
            return 6;
        if (IsDropExpendable(wTypeID, 0x580))
        {
            if (IsDropAlchemy(wTypeID, 0x800) || IsDropAlchemy(wTypeID, 0x3800))
                return 8;
            if (IsDropAlchemy(wTypeID, 0x1000))
                return 9;
            if (IsDropAlchemy(wTypeID, 0x1800))
                return 10;
            return 7;
        }
        return -1;
    }

    // BuildDropClassTables: the 22 classes sized, b30 3 for rare equipment, 1 for the others.
    internal void ResetDropClasses()
    {
        for (int nGroup = 0; nGroup < DropGroupCount; ++nGroup)
        {
            for (int nClass = 0; nClass < DropClassPerGroup; ++nClass)
            {
                RefDropClassSlot slot = DropClassSlots[nGroup * DropClassPerGroup + nClass];
                foreach (List<RefDropClassEntry> entries in slot.EntryLists)
                {
                    // vector::resize keeps the entries that are there.
                    while (entries.Count < s_dropClassIndexCounts[nClass])
                        entries.Add(new RefDropClassEntry());
                    if (entries.Count > s_dropClassIndexCounts[nClass])
                        entries.RemoveRange(s_dropClassIndexCounts[nClass], entries.Count - s_dropClassIndexCounts[nClass]);
                }
                slot.ClassStep = (byte)(nClass == 1 ? 3 : 1);
            }
        }
    }

    private static SortedDictionary<uint, SortedDictionary<uint, uint>>[] NewDropClassSelMaps()
    {
        var maps = new SortedDictionary<uint, SortedDictionary<uint, uint>>[DropClassSelCount];
        for (int i = 0; i < maps.Length; ++i)
            maps[i] = [];
        return maps;
    }

    private static RefDropClassSlot[] NewDropClassSlots()
    {
        var slots = new RefDropClassSlot[DropClassSlotCount];
        for (int i = 0; i < slots.Length; ++i)
            slots[i] = new RefDropClassSlot();
        return slots;
    }
}
