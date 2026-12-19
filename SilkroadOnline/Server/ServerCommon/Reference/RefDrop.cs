namespace OpenVSRO.ServerCommon.Reference;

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
