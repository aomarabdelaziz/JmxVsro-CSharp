using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// A _RefRentItem row (RefRentItem, 60 bytes, InitMembers 0x513e80; slot 0x55), by its code name
/// (the key column, <see cref="CodeName"/>).
/// </summary>
public sealed class RefRentItem
{
    private readonly List<uint> _values = [];

    /// <summary>The key column (the hash_map key, not part of the original row).</summary>
    public string CodeName { get; internal set; } = string.Empty;
    /// <summary>dw00 (+0): the item the rent applies to (compared with the RefItemID of the drops).</summary>
    public uint RefItemID { get; internal set; }
    /// <summary>b04 (+4).</summary>
    public byte B04 { get; internal set; }
    /// <summary>b05 (+5).</summary>
    public byte B05 { get; internal set; }
    /// <summary>dwFlags (+8): bit 1 - the value list is read.</summary>
    public uint Flags { get; internal set; }
    /// <summary>ts0C (+C).</summary>
    public DBTimestamp Ts0C { get; internal set; }
    /// <summary>ts1C (+1C).</summary>
    public DBTimestamp Ts1C { get; internal set; }
    /// <summary>vecValue (+2C): up to 5 values.</summary>
    public IReadOnlyList<uint> Values => _values;

    /// <summary>sub_6AD800: bit 1 of <see cref="Flags"/> (the value list) is clear.</summary>
    public bool HasNoValueList() => (Flags & 2) == 0;

    /// <summary>
    /// sub_6AD810: 0 for an empty list, the sole value without a draw, else a random value
    /// (rand() % count).
    /// </summary>
    public uint PickValue()
    {
        int nCount = _values.Count;
        if (nCount == 0)
            return 0;
        if (nCount == 1)
            return _values[0];
        return _values[Random.Shared.Next(32768) % nCount];
    }

    /// <summary>
    /// RefRentItem::Read (0x499240): Service (DWORD), the key, the columns; with bit 1 of the flags
    /// and a count of 1..5, five value columns of which the first &lt;count&gt; are kept. 0 out of
    /// service or for a bad count (the whole row is rejected: GS 0x6AD795, SM 0x4993A5).
    /// </summary>
    internal bool Read(ref RefRowReader row, out uint dwService)
    {
        dwService = row.ReadUInt32();
        if (dwService == 0)
            return false;
        CodeName = row.ReadString();
        RefItemID = row.ReadUInt32();
        B04 = row.ReadByte();
        B05 = row.ReadByte();
        Flags = row.ReadUInt32();
        Ts0C = row.ReadTimestamp();
        Ts1C = row.ReadTimestamp();
        byte bCount = row.ReadByte();
        if ((Flags & 2) != 0)
        {
            if (bCount == 0 || bCount > 5)
                return false;
            for (int i = 0; i < 5; ++i)
            {
                if (bCount != 0)
                {
                    _values.Add(row.ReadUInt32());
                    --bCount;
                }
                else
                {
                    row.Skip();
                }
            }
        }
        return true;
    }
}
