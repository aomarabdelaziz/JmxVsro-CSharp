namespace JmxVsro.ServerCommon.Reference;

// The collection book tables (slots 0x68 / 0x69, ReferenceData.h).

/// <summary>_RefCollectionBook_Theme (slot 0x68): a theme and its items by slot index.</summary>
public sealed class RefCollectionBookTheme
{
    internal readonly List<RefCollectionBookItem?> ItemList = [];

    public byte Service { get; internal set; }
    public uint ID { get; internal set; }
    /// <summary>CodeName: the key of the theme map.</summary>
    public string CodeName { get; internal set; } = string.Empty;
    public string Str24 { get; internal set; } = string.Empty;
    public string Str40 { get; internal set; } = string.Empty;
    public string Str5C { get; internal set; } = string.Empty;
    /// <summary>CompleteNum: the highest slot index.</summary>
    public uint CompleteNum { get; internal set; }
    /// <summary>vecItem: the items by slot index (0 is not used); empty until an item is placed.</summary>
    public IReadOnlyList<RefCollectionBookItem?> Items => ItemList;

    /// <summary>RefCollectionBookTheme::Read (0x499e10): Service (BYTE), ID, four strings, CompleteNum; false out of service.</summary>
    internal bool Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return false;
        ID = row.ReadUInt32();
        CodeName = row.ReadString();
        Str24 = row.ReadString();
        Str40 = row.ReadString();
        Str5C = row.ReadString();
        CompleteNum = row.ReadUInt32();
        return true;
    }
}

/// <summary>_RefCollectionBook_Item (slot 0x69, 152 bytes): an object of a theme at a slot.</summary>
public sealed class RefCollectionBookItem
{
    public byte Service { get; internal set; }
    /// <summary>ItemCodeName: the key of the item map, an object.</summary>
    public string ItemCodeName { get; internal set; } = string.Empty;
    public string Str20 { get; internal set; } = string.Empty;
    public string ThemeCodeName { get; internal set; } = string.Empty;
    public uint SlotIndex { get; internal set; }
    public string Str5C { get; internal set; } = string.Empty;
    public string Str78 { get; internal set; } = string.Empty;
    /// <summary>ThemeID: set by ValidateCollectionBook.</summary>
    public uint ThemeID { get; internal set; }

    /// <summary>RefCollectionBookItem::Read (0x499ee0): Service (BYTE), three strings, SlotIndex, two strings; false out of service.</summary>
    internal bool Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return false;
        ItemCodeName = row.ReadString();
        Str20 = row.ReadString();
        ThemeCodeName = row.ReadString();
        SlotIndex = row.ReadUInt32();
        Str5C = row.ReadString();
        Str78 = row.ReadString();
        return true;
    }
}
