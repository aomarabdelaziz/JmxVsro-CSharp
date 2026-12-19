namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// CSpecialCodeList (RefDataMisc.h, the singletons dword_8a893c / dword_8a8940): code names and
/// the two flag words they add to an object (SpecialFlag1 / SpecialFlag2). The two lists hold
/// only the defaults the original registers at start-up (SpecialItemCodeList_RegisterDefaults
/// 0x4a21b0, SpecialMonsterCodeList_RegisterDefaults 0x4a25a0) and never change.
/// </summary>
public sealed class RefSpecialCodeList
{
    /// <summary>One code name and its flags (SpecialCodeEntry, 0x28 bytes).</summary>
    public readonly record struct Entry(string CodeName, uint Flag1, uint Flag2);

    private readonly Entry[] _entries;

    private RefSpecialCodeList(Entry[] entries) => _entries = entries;

    /// <summary>The entries in the order they were added.</summary>
    public IReadOnlyList<Entry> Entries => _entries;

    /// <summary>The special item code list: ITEM_COS_C_UNICORN (1, 0), ITEM_ETC_E070919_TICKET (2, 0).</summary>
    public static RefSpecialCodeList Item { get; } = new([
        new Entry("ITEM_COS_C_UNICORN", 1, 0),
        new Entry("ITEM_ETC_E070919_TICKET", 2, 0),
    ]);

    /// <summary>The special monster code list: MOB_TQ_ (0, 1).</summary>
    public static RefSpecialCodeList Monster { get; } = new([
        new Entry("MOB_TQ_", 0, 1),
    ]);

    /// <summary>
    /// SpecialItemCodeList_ApplyToItem (0x4a22e0): clears the two flag words, then takes the flags
    /// of the first entry whose code name equals the object's.
    /// </summary>
    internal void ApplyToItem(RefObjCommon obj)
    {
        obj.SpecialFlag1 = 0;
        obj.SpecialFlag2 = 0;
        foreach (Entry entry in _entries)
        {
            if (RefText.EqualsCase(entry.CodeName, obj.CodeName128))
            {
                obj.SpecialFlag1 |= entry.Flag1;
                obj.SpecialFlag2 |= entry.Flag2;
                return;
            }
        }
    }

    /// <summary>
    /// SpecialMonsterCodeList_ApplyToChar (0x4a2650): clears the two flag words, then takes the flags
    /// of the first entry the object's code name starts with.
    /// </summary>
    internal void ApplyToChar(RefObjCommon obj)
    {
        obj.SpecialFlag1 = 0;
        obj.SpecialFlag2 = 0;
        foreach (Entry entry in _entries)
        {
            if (RefText.StartsWithCase(obj.CodeName128, entry.CodeName))
            {
                obj.SpecialFlag1 |= entry.Flag1;
                obj.SpecialFlag2 |= entry.Flag2;
                return;
            }
        }
    }
}
