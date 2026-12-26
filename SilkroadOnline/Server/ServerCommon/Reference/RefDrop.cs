namespace JmxVsro.ServerCommon.Reference;

/// <summary>
/// The part of a _RefMonster_AssignedItemDrop row a monster keeps (RefMonsterAssignedItemDropEntry,
/// 48 bytes, Init 0x514b30; the vector at RefObjChar +0x288, slot 0x56).
/// </summary>
public sealed class RefMonsterAssignedItemDropEntry
{
    private readonly List<ushort> _magicOptIDs = [];
    private readonly List<uint> _magicOptValues = [];

    /// <summary>The monster of the row (RefMonsterAssignedItemDropRow::RefMonsterID, not kept by the original's entry).</summary>
    public uint RefMonsterID { get; internal set; }
    /// <summary>RefItemID (+0).</summary>
    public uint RefItemID { get; internal set; }
    /// <summary>DropGroupType (+4).</summary>
    public byte DropGroupType { get; internal set; }
    /// <summary>OptLevel (+5).</summary>
    public byte OptLevel { get; internal set; }
    /// <summary>DropAmountMin (+6).</summary>
    public byte DropAmountMin { get; internal set; }
    /// <summary>DropAmountMax (+7).</summary>
    public byte DropAmountMax { get; internal set; }
    /// <summary>DropRatio (+8).</summary>
    public float DropRatio { get; internal set; }
    /// <summary>vecMagicOptID (+C): the RefMagicOptionID columns that are not 0.</summary>
    public IReadOnlyList<ushort> MagicOptIDs => _magicOptIDs;
    /// <summary>vecMagicOptValue (+1C): their CustomValue columns.</summary>
    public IReadOnlyList<uint> MagicOptValues => _magicOptValues;
    /// <summary>pRentItem (+2C): the rent item of the RentCodeName column, null for "xxx".</summary>
    public RefRentItem? RentItem { get; internal set; }

    internal void AddMagicOpt(ushort wID, uint dwValue)
    {
        _magicOptIDs.Add(wID);
        _magicOptValues.Add(dwValue);
    }
}

/// <summary>
/// The part of a _RefCustomizingReservedItemDropForMonster row a monster keeps
/// (RefCustomizingReservedItemDropEntry, 32 bytes; the vectors by group at RefObjChar +0x2A8,
/// slot 0x57). Column names are not known.
/// </summary>
public sealed class RefCustomizingReservedItemDropEntry
{
    private readonly uint[] _values = new uint[5];

    /// <summary>The object of the row (RefCommonID, not kept by the original's entry).</summary>
    public uint RefCommonID { get; internal set; }
    /// <summary>b00 (+0): below 9.</summary>
    public byte B00 { get; internal set; }
    /// <summary>dw04 (+4): at most 4.</summary>
    public uint Dw04 { get; internal set; }
    /// <summary>GroupID (+8): 0..15.</summary>
    public byte GroupID { get; internal set; }
    /// <summary>adw0C (+C): the five values.</summary>
    public IReadOnlyList<uint> Dw0C => _values;

    internal uint[] ValueArray => _values;
}

/// <summary>_RefDropItemGroup (44 bytes, InitMembers 0x514870): one item of a drop item group.</summary>
public sealed class RefDropItemGroupRow
{
    /// <summary>ID: the group (key of the group map).</summary>
    public uint ID { get; internal set; }
    public string CodeName { get; internal set; } = string.Empty;
    public uint RefItemID { get; internal set; }
    public float SelectRatio { get; internal set; }
    /// <summary>RefMagicGroupID: a _RefMagicOptGroup, 0 for none.</summary>
    public uint RefMagicGroupID { get; internal set; }
}

/// <summary>
/// The part of a _RefMonster_AssignedItemRndDrop row a monster keeps
/// (RefMonsterAssignedItemRndDropEntry, 48 bytes, Init 0x5149c0; the vector at RefObjChar +0x298,
/// slot 0x36). Column names are not known.
/// </summary>
public sealed class RefMonsterAssignedItemRndDropEntry
{
    /// <summary>The monster of the row (RefMonsterAssignedItemRndDropRow::MonsterID).</summary>
    public uint MonsterID { get; internal set; }
    public uint ItemGroupID { get; internal set; }
    public string Str04 { get; internal set; } = string.Empty;
    public byte B20 { get; internal set; }
    public byte DropAmountMin { get; internal set; }
    public byte DropAmountMax { get; internal set; }
    public float F24 { get; internal set; }
    public uint Dw28 { get; internal set; }
    public uint Dw2C { get; internal set; }
}
